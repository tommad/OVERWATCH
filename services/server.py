#!/usr/bin/env python3
"""Offline OVERWATCH recognition over the launching game's private process streams."""

from __future__ import annotations

import argparse
import base64
import io
import gc
import json
import os
import sys
import threading
import time
from concurrent.futures import ThreadPoolExecutor, TimeoutError as FutureTimeoutError
from pathlib import Path


def _log(message: str) -> None:
    """Write a log line without ever raising: logging must not take down the server."""
    try:
        sys.stdout.write(message + "\n")
        sys.stdout.flush()
    except (OSError, ValueError, AttributeError):
        pass


class LoadState:
    """Shared recognition state, available while the model initializes."""

    def __init__(self):
        self.lock = threading.Lock()
        self.engine = None
        self.status = "loading"  # loading | ok | error | disabled
        self.error = ""

    def snapshot(self):
        with self.lock:
            return self.engine, self.status, self.error


STT_STATE = LoadState()
STT_EXECUTOR = ThreadPoolExecutor(max_workers=1, thread_name_prefix="stt-serial")
STT_REQUEST_LOCK = threading.Lock()
STT_REQUEST_TIMEOUT_SECONDS = 14.0


class WhisperSttEngine:
    """Local STT with optional GPU decoding and a bounded lightweight CPU fallback."""

    def __init__(self, model_name: str, device: str = "auto", beam_size: int = 5,
                 compute_type: str = "auto", without_timestamps: bool = True,
                 cpu_model: str | None = None):
        try:
            from faster_whisper import WhisperModel
            import ctranslate2
        except Exception as exc:  # pragma: no cover - startup diagnostics
            raise RuntimeError(
                "The bundled faster-whisper dependencies could not be loaded"
            ) from exc

        self._factory = WhisperModel
        self.beam_size = max(1, min(8, beam_size))
        self.cpu_model_name = cpu_model or self._default_cpu_model()
        self.fallback_reason = ""
        try:
            gpu_count = ctranslate2.get_cuda_device_count() if device == "auto" else 0
        except Exception as exc:
            gpu_count = 0
            self.fallback_reason = f"GPU discovery unavailable: {type(exc).__name__}: {exc}"
            _log(self.fallback_reason)
        self.device = "cuda" if device == "auto" and gpu_count > 0 else "cpu" if device == "auto" else device
        self.model_name = model_name
        self.without_timestamps = without_timestamps
        if self.device == "cuda":
            try:
                supported = ctranslate2.get_supported_compute_types("cuda")
            except Exception as exc:
                supported = set()
                self.fallback_reason = f"GPU precision discovery unavailable: {type(exc).__name__}: {exc}"
                _log(self.fallback_reason)
                self.device = "cpu"
            self.compute_type = ("int8_float16" if "int8_float16" in supported else "float16") if compute_type == "auto" else compute_type
            if self.device == "cuda" and self.compute_type not in supported:
                if compute_type != "auto":
                    raise ValueError(f"STT compute type {self.compute_type!r} is not supported on this GPU")
                self.device = "cpu"
                self.fallback_reason = "GPU has no supported low-memory recognition precision"
                _log(self.fallback_reason)
        else:
            self.compute_type = "int8"
        # Never fall back to a large CPU model while the game is running.
        if self.device == "cpu" and self._needs_small_cpu_model(model_name):
            self.model_name = self.cpu_model_name
            self.beam_size = 2
        if self.device == "cpu":
            self.compute_type = "int8"
        try:
            self.model = self._factory(self.model_name, device=self.device, compute_type=self.compute_type, cpu_threads=4, num_workers=1)
        except Exception as exc:
            if self.device != "cuda":
                raise RuntimeError(f"CPU recognition could not load {self.model_name!r}. Verify the bundled base.en model and CPU runtime. {exc}") from exc
            self._fallback_to_cpu(f"GPU model load failed: {type(exc).__name__}: {exc}")

    @staticmethod
    def _default_cpu_model():
        bundled = Path(__file__).with_name("models") / "base.en"
        return str(bundled) if (bundled / "model.bin").is_file() else "base.en"

    @staticmethod
    def _needs_small_cpu_model(name):
        # Inspect model metadata as well as its folder name. An arbitrary renamed
        # Turbo directory must not load a large model on a four-thread CPU path.
        if "large" in str(name).lower() or str(name).lower() == "turbo":
            return True
        config = Path(name) / "config.json"
        if config.is_file():
            try:
                data = json.loads(config.read_text(encoding="utf-8"))
                return int(data.get("d_model", 0)) >= 1024 or int(data.get("num_layers", 0)) >= 24
            except (ValueError, TypeError, OSError):
                pass
        return False

    def _fallback_to_cpu(self, reason="GPU inference unavailable"):
        self.model = None
        gc.collect()
        self.device, self.model_name, self.beam_size = "cpu", self.cpu_model_name, 2
        self.compute_type = "int8"
        self.fallback_reason = reason
        _log(f"{reason}; using {self.model_name} CPU recognition with four threads.")
        self.model = self._factory(self.model_name, device="cpu", compute_type="int8", cpu_threads=4, num_workers=1)

    def transcribe(self, wav_bytes: bytes, prompt: str) -> str:
        def decode():
            segments, _info = self.model.transcribe(
                io.BytesIO(wav_bytes), language="en", beam_size=self.beam_size,
                # PTT already bounds the utterance and rejects silent microphone captures.
                # A second Silero gate can remove quiet words or shouted speech mid-command.
                vad_filter=False, condition_on_previous_text=False,
                # Use the vocabulary once. Giving the same callsign-heavy list as
                # both initial_prompt and hotwords encouraged repeated digits/phrases.
                initial_prompt=None, hotwords=prompt or None,
                temperature=0.0, repetition_penalty=1.12, no_repeat_ngram_size=5,
                without_timestamps=self.without_timestamps,
            )
            return " ".join(segment.text.strip() for segment in segments).strip()
        try:
            return decode()
        except Exception as exc:
            if self.device != "cuda":
                raise
            if not any(word in str(exc).lower() for word in ("cuda", "cudnn", "cublas", "gpu", "hip", "rocblas", "out of memory")):
                # A malformed WAV or invalid request is not evidence that the
                # GPU failed. Do not permanently downgrade a healthy model.
                raise
            self._fallback_to_cpu(f"GPU decode failed: {type(exc).__name__}: {exc}")
            return decode()


class InvalidRequest(ValueError):
    pass


def recognition_health():
    engine, status, error = STT_STATE.snapshot()
    return {"status": "ok", "stt": status, "stt_device": getattr(engine, "device", None),
            "stt_error": error, "stt_phase": getattr(STT_STATE, "phase", status)}


def serve_requests():
    request_stream = sys.stdin.buffer
    reply_stream = sys.__stdout__.buffer
    maximum = 4 * 1024 * 1024 + 256 * 1024
    while True:
        line = request_stream.readline(maximum + 1)
        if not line:
            return
        if len(line) > maximum or not line.endswith(b"\n"):
            return
        try:
            payload = json.loads(line)
            op = payload.get("op") if isinstance(payload, dict) else None
            if op == "health":
                answer = recognition_health()
            elif op == "transcribe":
                answer = transcribe_request(payload)
            else:
                answer = {"error": "Unsupported speech worker operation"}
        except (ValueError, UnicodeError):
            answer = {"error": "Invalid speech worker request"}
        try:
            reply_stream.write(json.dumps(answer).encode("ascii") + b"\n")
            reply_stream.flush()
        except BrokenPipeError:
            return


def transcribe_request(payload):
    engine, status, error = STT_STATE.snapshot()
    if engine is None:
        return {"error": error or f"speech-to-text is {status}", "stt": status}

    try:
        audio_b64 = payload.get("audio_b64", "")
        prompt = payload.get("prompt", "")
        if not isinstance(audio_b64, str) or not isinstance(prompt, str) or len(prompt) > 32000:
            raise InvalidRequest("Invalid audio or recognition vocabulary")
        prompt = prompt.strip()
        if not audio_b64:
            return {"error": "audio_b64 is required"}

        try:
            wav_bytes = base64.b64decode(audio_b64, validate=True)
        except ValueError as exc:
            raise InvalidRequest("Invalid base64 audio") from exc
        if not wav_bytes or len(wav_bytes) > 3 * 1024 * 1024:
            raise InvalidRequest("Empty or excessively long audio")
        if not STT_REQUEST_LOCK.acquire(blocking=False):
            _log("STT busy: rejected overlapping request; no inference was queued.")
            return {"error": "Recognition is still finishing the previous transmission. Try again shortly.",
                             "code": "stt_busy", "retry_after_seconds": 1}
        started = time.monotonic()
        request_id = str(time.time_ns())

        def decode():
            decode_start = time.monotonic()
            utc = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
            _log(f"STT request={request_id} utc={utc} queue_ms={(decode_start - started) * 1000:.1f} bytes={len(wav_bytes)} device={getattr(engine, 'device', 'unknown')} compute={getattr(engine, 'compute_type', 'unknown')}")
            try:
                return engine.transcribe(wav_bytes, prompt)
            finally:
                _log(f"STT request={request_id} decode_seconds={time.monotonic() - decode_start:.3f}")

        try:
            future = STT_EXECUTOR.submit(decode)
        except Exception:
            STT_REQUEST_LOCK.release()
            raise
        # Native inference cannot be safely cancelled mid-kernel. Keep the
        # slot occupied until the worker exits, even if the request times out.
        future.add_done_callback(lambda _done: STT_REQUEST_LOCK.release())
        text = future.result(timeout=STT_REQUEST_TIMEOUT_SECONDS)
        _log(f"Transcribed {len(wav_bytes)} bytes in {time.monotonic() - started:.2f}s: {text!r}")
        return {"text": text}
    except InvalidRequest as exc:
        return {"error": str(exc)}
    except FutureTimeoutError:
        _log(f"STT request={request_id} response timed out; inference slot remains held until worker completes.")
        return {"error": "Recognition took too long. Let the previous transmission finish, then try again.",
                         "code": "stt_timeout"}
    except Exception as exc:
        return {"error": f"{type(exc).__name__}: {exc}"}


def _force_hf_offline() -> None:
    """Switch huggingface_hub to offline mode in-process.

    The env var is read into huggingface_hub.constants at import time, so patch the
    already-imported module too; re-exec is not an option once the port is bound.
    """
    os.environ["HF_HUB_OFFLINE"] = "1"
    try:
        from huggingface_hub import constants as hf_constants

        hf_constants.HF_HUB_OFFLINE = True
    except Exception:
        pass


def _create_with_offline_fallback(factory, label: str):
    """Load an engine, falling back to HF offline mode so a warm cache still boots
    when huggingface.co is unreachable or a download stalls."""
    try:
        return factory()
    except Exception as exc:
        if os.environ.get("HF_HUB_OFFLINE") == "1":
            raise
        _log(f"{label} load failed ({type(exc).__name__}: {exc}); retrying with HF_HUB_OFFLINE=1...")
        _force_hf_offline()
        return factory()


def _load_background(state: LoadState, factory, label: str, loaded_message) -> None:
    """Load an engine on a background thread so /health can answer immediately.

    Retries transient local model initialization failures without restarting the game."""
    while True:
        with state.lock:
            state.status = "loading"
        try:
            engine = _create_with_offline_fallback(factory, label)
            if label == "STT model":
                warmup = Path(__file__).with_name("stt-warmup.wav")
                if warmup.is_file():
                    # Populate native inference caches on the persistent STT
                    # worker before health reports ready, not on the first PTT.
                    state.phase = "warming"
                    STT_EXECUTOR.submit(engine.transcribe, warmup.read_bytes(), "").result()
                    _log("STT first-inference warm-up complete.")
        except Exception as exc:
            message = f"{type(exc).__name__}: {exc}"
            with state.lock:
                state.status = "error"
                state.error = message
            _log(f"{label} load failed: {message}; retrying in 60s...")
            time.sleep(60)
            continue

        with state.lock:
            state.engine = engine
            state.status = "ok"
            state.phase = "ready"
            state.error = ""
        _log(loaded_message(engine))
        return


def watch_game_owner():
    """Exit only this owned service when its launching game exits, including crashes."""
    owner = os.environ.get("RADIOCHATTER_GAME_PID", "")
    if os.name != "nt" or not owner.isdigit():
        return
    import ctypes
    from ctypes import wintypes
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
    kernel.OpenProcess.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    handle = kernel.OpenProcess(0x00100000, False, int(owner))
    if not handle:
        if ctypes.get_last_error() == 87:
            os._exit(0)
        return
    def wait():
        result = kernel.WaitForSingleObject(handle, 0xFFFFFFFF)
        kernel.CloseHandle(handle)
        if result == 0:
            os._exit(0)
    threading.Thread(target=wait, name="game-owner", daemon=True).start()


def main() -> int:
    watch_game_owner()
    parser = argparse.ArgumentParser()
    parser.add_argument("--stt-model", default="base.en",
                        help="faster-whisper model for local speech recognition; empty string disables STT")
    parser.add_argument("--stt-device", default="auto", choices=("auto", "cpu", "cuda"))
    parser.add_argument("--stt-beam-size", type=int, default=5)
    parser.add_argument("--stt-compute-type", default="auto", choices=("auto", "float16", "int8_float16"),
                        help="CUDA recognition precision; auto prefers the lower-memory int8_float16 mode when supported")
    parser.add_argument("--stt-with-timestamps", action="store_true",
                        help="Generate unused word/segment timestamp tokens (legacy comparison only)")
    parser.add_argument("--stt-cpu-model", default=None,
                        help="Offline small CPU model directory, also used if GPU initialization fails")
    args = parser.parse_args()

    if args.stt_model:
        _log(f"Loading speech-to-text model '{args.stt_model}' in the background...")
        stt_loader = threading.Thread(
            target=_load_background,
            args=(
                STT_STATE,
                lambda: WhisperSttEngine(args.stt_model, args.stt_device, args.stt_beam_size, args.stt_compute_type, not args.stt_with_timestamps, args.stt_cpu_model),
                "STT model",
                lambda engine: f"Loaded STT model: {engine.model_name} on {engine.device}, compute {engine.compute_type}, beam {engine.beam_size}, timestamps {not engine.without_timestamps}",
            ),
            name="stt-loader",
            daemon=True,
        )
        stt_loader.start()
    else:
        with STT_STATE.lock:
            STT_STATE.status = "disabled"
        _log("Speech-to-text is disabled (--stt-model '').")
    serve_requests()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
