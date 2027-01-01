#!/usr/bin/env python3
"""OVERWATCH owned-process recognition worker. Protocol replies alone use stdout."""
from __future__ import annotations
import argparse
import base64
import gc
import io
import json
import os
import sys
import threading
from concurrent.futures import ThreadPoolExecutor, TimeoutError
from pathlib import Path

STT_REQUEST_TIMEOUT_SECONDS = 14.0
STT_WARMUP_TIMEOUT_SECONDS = 14.0
MAX_MESSAGE_BYTES = 4 * 1024 * 1024 + 256 * 1024
MAX_AUDIO_BYTES = 3 * 1024 * 1024
STT_EXECUTOR = ThreadPoolExecutor(max_workers=1, thread_name_prefix="overwatch-recognition")
STT_REQUEST_LOCK = threading.Lock()


def diagnostic(message):
    try:
        print(message, file=sys.stderr, flush=True)
    except (OSError, ValueError):
        pass


class RecognitionState:
    def __init__(self):
        self.lock = threading.Lock()
        self.engine = None
        self.status = "loading"
        self.error = ""
        self.phase = "loading"

    def snapshot(self):
        with self.lock:
            return self.engine, self.status, self.error


STT_STATE = RecognitionState()


class LocalRecognizer:
    def __init__(self, options):
        from faster_whisper import WhisperModel
        import ctranslate2
        self.factory = WhisperModel
        self.options = options
        self.cpu_path = options.stt_cpu_model or str(Path(__file__).parent / "models" / "base.en")
        self.beam_size = max(1, min(options.stt_beam_size, 8))
        self.device = options.stt_device
        if self.device == "auto":
            try:
                self.device = "cuda" if ctranslate2.get_cuda_device_count() > 0 else "cpu"
            except Exception:
                self.device = "cpu"
        self.model_name = options.stt_model
        if self.device == "cpu" and self.large_cpu_model(self.model_name):
            self.model_name = self.cpu_path
            self.beam_size = min(2, self.beam_size)
        self.compute_type = "int8" if self.device == "cpu" else options.stt_compute_type
        try:
            # The driver can enumerate a GPU and still fail the capability query.
            if self.compute_type == "auto":
                supported = ctranslate2.get_supported_compute_types("cuda")
                self.compute_type = next((kind for kind in ("int8_float16", "float16", "int8", "float32")
                                          if kind in supported), None)
                if self.compute_type is None:
                    raise RuntimeError("No supported GPU compute type")
            self.model = self.load()
        except Exception:
            if self.device != "cuda":
                raise
            self.use_cpu()

    @staticmethod
    def large_cpu_model(location):
        label = str(location).lower()
        if "large" in label or label == "turbo":
            return True
        try:
            info = json.loads((Path(location) / "config.json").read_text(encoding="utf-8"))
            return int(info.get("d_model", 0)) >= 1024 or int(info.get("num_layers", 0)) >= 24
        except (OSError, ValueError, TypeError):
            return False

    def load(self):
        return self.factory(self.model_name, device=self.device, compute_type=self.compute_type,
                            cpu_threads=4, num_workers=1, local_files_only=True)

    def use_cpu(self):
        self.model = None
        gc.collect()
        self.device = "cpu"
        self.compute_type = "int8"
        self.model_name = self.cpu_path
        self.beam_size = min(self.beam_size, 2)
        diagnostic("GPU recognition unavailable; loading the bundled CPU model.")
        self.model = self.load()

    def transcribe(self, audio, vocabulary):
        def infer():
            chunks, _ = self.model.transcribe(io.BytesIO(audio), language="en", beam_size=self.beam_size,
                vad_filter=False, temperature=0.0, initial_prompt=None, hotwords=vocabulary or None,
                condition_on_previous_text=False, without_timestamps=not self.options.stt_with_timestamps,
                repetition_penalty=1.12, no_repeat_ngram_size=5)
            return " ".join(chunk.text.strip() for chunk in chunks).strip()
        try:
            return infer()
        except Exception as failure:
            gpu_failure = any(label in str(failure).lower() for label in ("cuda", "cudnn", "cublas", "gpu", "out of memory", "rocblas", "hip"))
            if self.device != "cuda" or not gpu_failure:
                raise
            self.use_cpu()
            return infer()


def recognition_health():
    engine, status, detail = STT_STATE.snapshot()
    return dict(status="ok", stt=status, stt_error=detail, stt_device=getattr(engine, "device", None), stt_phase=STT_STATE.phase)


def transcribe_request(payload):
    recognizer, status, detail = STT_STATE.snapshot()
    if recognizer is None:
        return dict(error=detail or "Recognition is not ready.", stt=status)
    try:
        encoded, vocabulary = payload.get("audio_b64"), payload.get("prompt", "")
        if not isinstance(encoded, str) or not isinstance(vocabulary, str) or len(vocabulary) > 32000:
            return dict(error="Invalid recognition request.")
        audio = base64.b64decode(encoded, validate=True)
        if not audio or len(audio) > MAX_AUDIO_BYTES:
            return dict(error="Audio size is invalid.")
    except (ValueError, TypeError):
        return dict(error="Audio encoding is invalid.")
    if not STT_REQUEST_LOCK.acquire(blocking=False):
        return dict(error="Recognition is busy.", code="stt_busy", retry_after_seconds=1)
    try:
        job = STT_EXECUTOR.submit(recognizer.transcribe, audio, vocabulary.strip())
    except Exception:
        STT_REQUEST_LOCK.release()
        return dict(error="Recognition worker could not start.")
    job.add_done_callback(lambda completed: STT_REQUEST_LOCK.release())
    try:
        text = job.result(timeout=STT_REQUEST_TIMEOUT_SECONDS)
        return dict(text=text)
    except TimeoutError:
        diagnostic("Recognition exceeded its deadline; retiring this worker.")
        return dict(error="Recognition timed out. Restarting the worker.", code="stt_timeout")
    except Exception as failure:
        diagnostic("Recognition failed: " + type(failure).__name__)
        return dict(error="Recognition failed. Try again when ready.")


def serve_requests():
    input_pipe, output_pipe = sys.stdin.buffer, sys.__stdout__.buffer
    # Python dependencies may print diagnostic messages. They never own the protocol pipe.
    sys.stdout = sys.stderr
    while True:
        message = input_pipe.readline(MAX_MESSAGE_BYTES + 1)
        if not message or len(message) > MAX_MESSAGE_BYTES or not message.endswith(b"\n"):
            return
        try:
            request = json.loads(message)
            operation = request.get("op") if isinstance(request, dict) else None
            response = recognition_health() if operation == "health" else transcribe_request(request) if operation == "transcribe" else dict(error="Unknown recognition operation.")
        except (ValueError, UnicodeError):
            response = dict(error="Malformed recognition request.")
        try:
            output_pipe.write((json.dumps(response, ensure_ascii=True) + "\n").encode("ascii"))
            output_pipe.flush()
        except (BrokenPipeError, OSError):
            return
        if response.get("code") == "stt_timeout":
            os._exit(75)


def initialize(options):
    try:
        engine = LocalRecognizer(options)
        warmup = Path(os.environ.get("OVERWATCH_RECOGNITION_DATA", str(Path(__file__).parent))) / "stt-warmup.wav"
        if warmup.is_file():
            STT_STATE.phase = "warming"
            try:
                STT_EXECUTOR.submit(engine.transcribe, warmup.read_bytes(), "").result(timeout=STT_WARMUP_TIMEOUT_SECONDS)
            except TimeoutError:
                diagnostic("Recognition warm-up exceeded its deadline.")
                os._exit(75)
        with STT_STATE.lock:
            STT_STATE.engine, STT_STATE.status, STT_STATE.phase = engine, "ok", "ready"
        diagnostic("Recognition ready on " + engine.device)
    except Exception as failure:
        with STT_STATE.lock:
            STT_STATE.status = "error"
            STT_STATE.error = "Local recognition could not initialize: " + type(failure).__name__
        diagnostic(STT_STATE.error)


def watch_game_owner():
    owner = os.environ.get("OVERWATCH_GAME_PID", os.environ.get("RADIOCHATTER_GAME_PID", ""))
    if os.name != "nt" or not owner.isdecimal():
        return
    import ctypes
    from ctypes import wintypes
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    api.OpenProcess.restype = wintypes.HANDLE
    api.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    api.CloseHandle.argtypes = [wintypes.HANDLE]
    handle = api.OpenProcess(0x00100000, False, int(owner))
    if not handle:
        if ctypes.get_last_error() == 87:
            os._exit(0)
        return
    def await_owner():
        outcome = api.WaitForSingleObject(handle, 0xFFFFFFFF)
        api.CloseHandle(handle)
        if outcome == 0:
            os._exit(0)
    threading.Thread(target=await_owner, daemon=True, name="overwatch-owner").start()


def main():
    sys.stdout = sys.stderr
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    watch_game_owner()
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stt-model", default=str(Path(__file__).parent / "models" / "base.en"))
    parser.add_argument("--stt-cpu-model", default=None)
    parser.add_argument("--stt-device", choices=["auto", "cpu", "cuda"], default="auto")
    parser.add_argument("--stt-compute-type", choices=["auto", "float16", "int8_float16"], default="auto")
    parser.add_argument("--stt-beam-size", type=int, default=5)
    parser.add_argument("--stt-with-timestamps", action="store_true")
    options = parser.parse_args()
    if options.stt_model:
        threading.Thread(target=initialize, args=(options,), daemon=True, name="overwatch-model").start()
    else:
        STT_STATE.status = STT_STATE.phase = "disabled"
    serve_requests()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
