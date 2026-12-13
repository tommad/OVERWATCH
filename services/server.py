#!/usr/bin/env python3
"""RadioChatter Pocket TTS sidecar.

HTTP contract:
  GET  /health -> 200 {"status":"ok","voices":[...],"stt":"ok"|"loading"|"error"|"disabled"} when ready
                  503 {"status":"loading","phase":"downloading"|"loading"} while the model loads
                  503 {"status":"error","error":"..."} when the model failed to load
                  ("status" reflects TTS only; speech-to-text readiness is the "stt" field)
  POST /speak  -> WAV bytes, JSON body {"text":"...", "voice":"awacs"}; 503 while not ready
  POST /transcribe -> {"text":"..."}, JSON body {"audio_b64":"<base64 WAV>", "prompt":"..."};
                  503 while the STT model is loading/failed/disabled or already decoding; 504 on decode timeout

Inference runs on persistent worker threads. Overlapping /speak requests queue
FIFO; /transcribe accepts only one outstanding decode and rejects overlaps
until that decode has actually stopped, including after a client timeout.
"""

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
import wave
from concurrent.futures import ThreadPoolExecutor, TimeoutError as FutureTimeoutError
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Dict, Tuple


def _log(message: str) -> None:
    """Write a log line without ever raising: logging must not take down the server."""
    try:
        sys.stdout.write(message + "\n")
        sys.stdout.flush()
    except (OSError, ValueError, AttributeError):
        pass


def _ensure_std_streams() -> None:
    """Bind stdout/stderr to log files when the process has no console.

    Launched from the game plugin (a GUI process) with CreateNoWindow, the
    interpreter starts with sys.stdout/sys.stderr set to None; any direct
    write would raise and kill the request handler mid-response.
    """
    base = Path(__file__).resolve().parent
    if sys.stdout is None or sys.stdout.closed:
        sys.stdout = (base / "sidecar.stdout.log").open("a", buffering=1, encoding="utf-8")
    if sys.stderr is None or sys.stderr.closed:
        sys.stderr = (base / "sidecar.stderr.log").open("a", buffering=1, encoding="utf-8")


def _load_json(path: Path) -> Dict[str, str]:
    with path.open("r", encoding="utf-8") as handle:
        data = json.load(handle)
    if not isinstance(data, dict):
        raise ValueError(f"{path} must contain a JSON object")
    return {str(key): str(value) for key, value in data.items()}


def _audio_to_wav_bytes(sample_rate: int, audio) -> bytes:
    """Convert Pocket TTS output tensor/array to mono 16-bit PCM WAV."""
    if hasattr(audio, "detach"):
        audio = audio.detach().cpu().numpy()

    import numpy as np

    pcm = np.asarray(audio)
    if pcm.ndim > 1:
        pcm = pcm.reshape(-1)

    if pcm.dtype.kind == "f":
        pcm = np.clip(pcm, -1.0, 1.0)
        pcm16 = (pcm * 32767.0).astype("<i2")
    else:
        pcm16 = np.clip(pcm, -32768, 32767).astype("<i2")

    buf = io.BytesIO()
    with wave.open(buf, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(int(sample_rate))
        wav.writeframes(pcm16.tobytes())
    return buf.getvalue()


class LoadState:
    """Shared load status the HTTP handlers report while an engine loads in the
    background. One instance per engine (TTS and STT) so the two paths cannot
    drift apart."""

    def __init__(self):
        self.lock = threading.Lock()
        self.engine = None
        self.status = "loading"  # loading | ok | error | disabled
        self.error = ""

    def snapshot(self):
        with self.lock:
            return self.engine, self.status, self.error


STATE = LoadState()

class RecordedOnlyEngine:
    voice_names = []

    def speak(self, text, voice):
        raise RuntimeError("Live speech synthesis is disabled; use the recorded radio bank")


# The TTS and STT loader threads import overlapping dependency graphs (beartype,
# typing_extensions, huggingface_hub, ...). Concurrent first-time imports of the same
# module from two threads can expose a partially initialized module and permanently
# poison sys.modules, so all heavy engine imports are serialized through this lock.
IMPORT_LOCK = threading.Lock()

# PyTorch's native libraries (MKL fast memory manager, Intel OpenMP, oneDNN) keep
# per-thread caches that are never released when the owning OS thread exits. Any
# torch work executed on a short-lived thread therefore leaks a few MB of native
# memory per thread — invisible to gc/tracemalloc, unrecoverable by _heapmin().
# Pocket TTS spawns two fresh threads inside every generate_audio() call, and
# ThreadingHTTPServer runs each request handler (which drives the rest of the
# generation) on its own throwaway thread, so a long game session grew by roughly
# 3-10 MB per synthesized line (see plan/PocketTtsMemoryInvestigation.md).
# The fix is thread reuse: all torch work runs on the small persistent pools below.
#
# One worker per model also serializes generation, which Pocket TTS requires anyway
# (generate_audio is documented as not thread-safe); overlapping HTTP requests now
# queue FIFO instead of corrupting each other.
TTS_EXECUTOR = ThreadPoolExecutor(max_workers=1, thread_name_prefix="tts-serial")
STT_EXECUTOR = ThreadPoolExecutor(max_workers=1, thread_name_prefix="stt-serial")
# Keep timed-out inference from accumulating behind a persistent worker.
# The completion callback owns release, not the HTTP handler.
STT_REQUEST_LOCK = threading.Lock()
STT_REQUEST_TIMEOUT_SECONDS = 14.0  # the game HTTP timeout is 15 seconds

# Pocket TTS internally starts a decoder thread and a generation thread per call
# (pocket_tts/models/tts_model.py). With /speak serialized above, at most two run
# concurrently; a third worker absorbs the brief overlap while the previous call's
# generation thread finishes its final log line.
_POCKET_TTS_INTERNAL_POOL = ThreadPoolExecutor(max_workers=3, thread_name_prefix="tts-internal")


class _PooledThread:
    """threading.Thread stand-in that runs the target on a persistent pool worker."""

    def __init__(self, group=None, target=None, name=None, args=(), kwargs=None, *, daemon=None):
        self._target = target
        self._args = args
        self._kwargs = kwargs or {}
        self._future = None

    def start(self):
        self._future = _POCKET_TTS_INTERNAL_POOL.submit(self._target, *self._args, **self._kwargs)

    def join(self, timeout=None):
        if self._future is None:
            return
        try:
            self._future.result(timeout)
        except Exception as exc:  # Thread.join never raises; report like the default excepthook
            _log(f"Pocket TTS worker thread failed: {type(exc).__name__}: {exc}")

    def is_alive(self):
        return self._future is not None and not self._future.done()


class _ThreadingProxy:
    """Forwards to the real threading module but hands out pooled threads."""

    Thread = _PooledThread

    def __getattr__(self, name):
        return getattr(threading, name)


def _patch_pocket_tts_threading() -> None:
    """Make Pocket TTS run its per-call worker threads on the persistent pool."""
    import types

    from pocket_tts.models import tts_model

    # This only intercepts thread creation while tts_model resolves Thread through its
    # module-level `threading` name. A pocket-tts upgrade that switches to
    # `from threading import Thread` would silently bypass the proxy and bring the
    # per-call native-memory leak back — detect that and say so at startup.
    if getattr(tts_model, "Thread", None) is not None:
        _log("WARNING: pocket_tts.models.tts_model imports Thread directly; the "
             "thread-pool patch cannot intercept it and per-call torch threads will "
             "leak native memory again (see plan/PocketTtsMemoryInvestigation.md).")
    elif not isinstance(getattr(tts_model, "threading", None), types.ModuleType):
        _log("WARNING: pocket_tts.models.tts_model no longer has a module-level "
             "'threading' import; the thread-pool patch may have no effect "
             "(see plan/PocketTtsMemoryInvestigation.md).")

    tts_model.threading = _ThreadingProxy()
    _log("Pocket TTS threading patched to use the persistent worker pool.")


# Speech-to-text load status, independent of the TTS engine.
STT_STATE = LoadState()


def _cache_is_warm() -> bool:
    """Best-effort guess whether the model still has to be downloaded.

    A completed HuggingFace snapshot means we are loading from disk; missing
    snapshots or *.incomplete blobs mean bytes are still coming over the wire.
    """
    try:
        if os.environ.get("HF_HUB_OFFLINE") == "1":
            return True
        hf_home = Path(os.environ.get("HF_HOME", str(Path.home() / ".cache" / "huggingface")))
        hub = hf_home / "hub"
        if not hub.is_dir():
            return False
        if any(hub.rglob("*.incomplete")):
            return False
        for _ in hub.glob("models--*/snapshots/*/*"):
            return True
        return False
    except OSError:
        return False


class PocketTtsEngine:
    def __init__(self, voices: Dict[str, str], language: str | None):
        try:
            with IMPORT_LOCK:
                from pocket_tts import TTSModel

                _patch_pocket_tts_threading()
        except Exception as exc:  # pragma: no cover - startup diagnostics
            raise RuntimeError(
                "pocket-tts is not installed. Install with: python -m pip install -r requirements.txt"
            ) from exc

        kwargs = {}
        if language:
            kwargs["language"] = language

        self.model = TTSModel.load_model(**kwargs)
        self.sample_rate = int(self.model.sample_rate)
        self.voice_prompts = voices
        self.voice_states = {}

        for prompt in sorted(set(voices.values())):
            self.voice_states[prompt] = self.model.get_state_for_audio_prompt(prompt)

    @property
    def voice_names(self):
        return sorted(self.voice_prompts.keys())

    def speak(self, text: str, voice: str) -> Tuple[int, bytes]:
        prompt = self.voice_prompts.get(voice, self.voice_prompts.get("default", "eve"))
        state = self.voice_states.get(prompt)
        if state is None:
            state = self.model.get_state_for_audio_prompt(prompt)
            self.voice_states[prompt] = state

        audio = self.model.generate_audio(state, text)
        return self.sample_rate, _audio_to_wav_bytes(self.sample_rate, audio)


class WhisperSttEngine:
    """Local STT with optional GPU decoding and a bounded lightweight CPU fallback."""

    def __init__(self, model_name: str, device: str = "auto", beam_size: int = 5,
                 compute_type: str = "auto", without_timestamps: bool = True,
                 cpu_model: str | None = None):
        try:
            with IMPORT_LOCK:
                from faster_whisper import WhisperModel
                import ctranslate2
        except Exception as exc:  # pragma: no cover - startup diagnostics
            raise RuntimeError(
                "faster-whisper is not installed. Install with: python -m pip install -r requirements.txt"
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


class Handler(BaseHTTPRequestHandler):
    server_version = "RadioChatterPocketTTS/0.1"

    def log_message(self, fmt, *args):
        _log("%s - %s" % (self.address_string(), fmt % args))

    def _reject_non_loopback(self) -> bool:
        host = self.client_address[0]
        if host in ("127.0.0.1", "::1", "localhost"):
            return False
        self.send_error(403, "loopback only")
        return True

    def _json(self, status: int, payload: dict):
        data = json.dumps(payload).encode("utf-8")
        try:
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return True
        except ConnectionError:
            # A PTT timeout/game exit closes this socket. Do not attempt a
            # second HTTP 500 on the already disconnected client.
            _log("Speech response discarded: client disconnected.")
            return False

    def _request_json(self, maximum):
        try:
            length = int(self.headers.get("Content-Length", "0"))
        except ValueError as exc:
            raise InvalidRequest("Invalid request length") from exc
        if not 0 < length <= maximum:
            raise InvalidRequest("Request body is missing or too large")
        self.connection.settimeout(5)
        try:
            body = self.rfile.read(length)
        except (TimeoutError, OSError) as exc:
            raise InvalidRequest("Incomplete request body") from exc
        if len(body) != length:
            raise InvalidRequest("Incomplete request body")
        try:
            payload = json.loads(body.decode("utf-8"))
        except (ValueError, UnicodeError) as exc:
            raise InvalidRequest("Expected a JSON object") from exc
        if not isinstance(payload, dict):
            raise InvalidRequest("Expected a JSON object")
        return payload

    def do_GET(self):
        if self._reject_non_loopback():
            return
        if self.path != "/health":
            self.send_error(404)
            return

        engine, status, error = STATE.snapshot()
        _stt_engine, stt_status, _stt_error = STT_STATE.snapshot()
        if engine is not None:
            self._json(200, {"status": "ok", "voices": engine.voice_names, "stt": stt_status,
                             "stt_model": getattr(_stt_engine, "model_name", None), "stt_device": getattr(_stt_engine, "device", None),
                             "stt_compute": getattr(_stt_engine, "compute_type", None), "stt_busy": STT_REQUEST_LOCK.locked(),
                             "stt_backend": ("cpu" if getattr(_stt_engine, "device", None) == "cpu" else os.environ.get("OVERWATCH_ACTIVE_STT_BACKEND", "cuda")),
                             "stt_fallback_reason": getattr(_stt_engine, "fallback_reason", ""),
                             "stt_error": _stt_error, "stt_phase": getattr(STT_STATE, "phase", stt_status)})
        elif status == "error":
            self._json(503, {"status": "error", "error": error, "stt": stt_status})
        else:
            phase = "loading" if _cache_is_warm() else "downloading"
            self._json(503, {"status": "loading", "phase": phase, "stt": stt_status})

    def do_POST(self):
        if self._reject_non_loopback():
            return
        if self.path == "/transcribe":
            self._handle_transcribe()
            return
        if self.path != "/speak":
            self.send_error(404)
            return

        engine, _status, error = STATE.snapshot()
        if engine is None:
            self._json(503, {"error": error or "voice model is not ready yet"})
            return

        try:
            payload = self._request_json(16384)
            text = payload.get("text", "")
            voice = payload.get("voice", "default")
            if not isinstance(text, str) or len(text) > 1000 or not isinstance(voice, str) or len(voice) > 128:
                raise InvalidRequest("Invalid speech text or voice")
            text = text.strip()
            voice = voice.strip() or "default"
            if not text:
                self._json(400, {"error": "text is required"})
                return

            # Run on the persistent TTS worker: torch on this throwaway handler
            # thread would leak native per-thread caches, and the single worker
            # serializes generation (Pocket TTS is not thread-safe).
            _, wav_bytes = TTS_EXECUTOR.submit(engine.speak, text, voice).result()
            self.send_response(200)
            self.send_header("Content-Type", "audio/wav")
            self.send_header("Content-Length", str(len(wav_bytes)))
            self.end_headers()
            self.wfile.write(wav_bytes)
        except InvalidRequest as exc:
            self._json(400, {"error": str(exc)})
        except Exception as exc:
            self._json(500, {"error": f"{type(exc).__name__}: {exc}"})

    def _handle_transcribe(self):
        engine, status, error = STT_STATE.snapshot()
        if engine is None:
            self._json(503, {"error": error or f"speech-to-text is {status}", "stt": status})
            return

        try:
            payload = self._request_json(4 * 1024 * 1024)
            audio_b64 = payload.get("audio_b64", "")
            prompt = payload.get("prompt", "")
            if not isinstance(audio_b64, str) or not isinstance(prompt, str) or len(prompt) > 32000:
                raise InvalidRequest("Invalid audio or recognition vocabulary")
            prompt = prompt.strip()
            if not audio_b64:
                self._json(400, {"error": "audio_b64 is required"})
                return

            try:
                wav_bytes = base64.b64decode(audio_b64, validate=True)
            except ValueError as exc:
                raise InvalidRequest("Invalid base64 audio") from exc
            if not wav_bytes or len(wav_bytes) > 3 * 1024 * 1024:
                raise InvalidRequest("Empty or excessively long audio")
            if not STT_REQUEST_LOCK.acquire(blocking=False):
                _log("STT busy: rejected overlapping request; no inference was queued.")
                self._json(503, {"error": "Recognition is still finishing the previous transmission. Try again shortly.",
                                 "code": "stt_busy", "retry_after_seconds": 1})
                return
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
            # slot occupied until the worker exits, even if this socket closes.
            future.add_done_callback(lambda _done: STT_REQUEST_LOCK.release())
            text = future.result(timeout=STT_REQUEST_TIMEOUT_SECONDS)
            _log(f"Transcribed {len(wav_bytes)} bytes in {time.monotonic() - started:.2f}s: {text!r}")
            self._json(200, {"text": text})
        except InvalidRequest as exc:
            self._json(400, {"error": str(exc)})
        except FutureTimeoutError:
            _log(f"STT request={request_id} response timed out; inference slot remains held until worker completes.")
            self._json(504, {"error": "Recognition took too long. Let the previous transmission finish, then try again.",
                             "code": "stt_timeout"})
        except Exception as exc:
            self._json(500, {"error": f"{type(exc).__name__}: {exc}"})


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

    Keeps retrying every 60s so a transient failure (no internet on first run)
    recovers without a game restart. Shared by the TTS and STT loaders so the two
    retry/fallback paths cannot diverge."""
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
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=5075)
    parser.add_argument("--voices", default=str(Path(__file__).with_name("voices.json")))
    parser.add_argument("--language", default="english")
    parser.add_argument("--stt-model", default="base.en",
                        help="faster-whisper model for /transcribe; empty string disables STT")
    parser.add_argument("--stt-device", default="auto", choices=("auto", "cpu", "cuda"))
    parser.add_argument("--stt-beam-size", type=int, default=5)
    parser.add_argument("--stt-compute-type", default="auto", choices=("auto", "float16", "int8_float16"),
                        help="CUDA recognition precision; auto prefers the lower-memory int8_float16 mode when supported")
    parser.add_argument("--stt-with-timestamps", action="store_true",
                        help="Generate unused word/segment timestamp tokens (legacy comparison only)")
    parser.add_argument("--stt-cpu-model", default=None,
                        help="Offline small CPU model directory, also used if GPU initialization fails")
    parser.add_argument("--recorded-only", action="store_true", help="Recognition only; use the recorded radio bank")
    args = parser.parse_args()

    _ensure_std_streams()

    voices = _load_json(Path(args.voices))
    if "default" not in voices:
        voices["default"] = "eve"

    server = ThreadingHTTPServer((args.host, args.port), Handler)
    _log(f"RadioChatter Pocket TTS sidecar listening on http://{args.host}:{args.port}")

    if args.recorded_only:
        with STATE.lock:
            STATE.engine = RecordedOnlyEngine()
            STATE.status = "ok"
        _log("Recorded-only mode: no synthesized fallback voice is loaded.")
    else:
        _log("Loading Pocket TTS model and voices in the background...")
        loader = threading.Thread(
            target=_load_background,
            args=(
                STATE,
                lambda: PocketTtsEngine(voices, args.language),
                "Model",
                lambda engine: f"Loaded voices: {', '.join(engine.voice_names)}",
            ),
            name="model-loader",
            daemon=True,
        )
        loader.start()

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
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        _log("Stopping sidecar.")
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
