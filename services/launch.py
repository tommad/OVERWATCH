"""Load OVERWATCH recognition code using a separately verified model/runtime bank."""
import argparse
import os
from pathlib import Path
import runpy
import sys


def build_plan(root, arguments, environment=None):
    data = Path(root).resolve()
    environment = os.environ if environment is None else environment
    parser = argparse.ArgumentParser(add_help=False)
    parser.add_argument("--stt-backend", choices=["auto", "cpu", "cuda", "rocm"], default=environment.get("OVERWATCH_STT_BACKEND", "cpu"))
    choice, forward = parser.parse_known_args(arguments)
    backend = choice.stt_backend
    if backend not in ("auto", "cpu", "cuda", "rocm"):
        raise ValueError("Invalid recognition backend.")
    external = environment.get("OVERWATCH_VERIFIED_NVIDIA_SPEECH")
    gpu = (Path(external).resolve() / "sidecar") if external else data
    dependencies = [data / "deps"]
    native = []
    warnings = []
    if backend == "rocm":
        if (data / "deps-rocm/ctranslate2").is_dir() and (data / "rocm/bin").is_dir():
            dependencies.insert(0, data / "deps-rocm")
            native.append(data / "rocm/bin")
        else:
            backend = "cpu"
            warnings.append("ROCm runtime unavailable. Using CPU recognition.")
    if external and backend in ("auto", "cuda"):
        model = gpu / "models/large-v3-turbo"
        required = [model / name for name in ("model.bin", "config.json", "tokenizer.json")]
        required += [gpu / "cuda" / name for name in ("cublas64_12.dll", "cudnn64_9.dll", "cudart64_12.dll")]
        if not all(path.is_file() for path in required):
            backend = "cpu"
            warnings.append("Incomplete NVIDIA speech add-on. Using CPU recognition. Run Verify and repair.")
    if backend in ("auto", "cuda") and (gpu / "cuda").is_dir():
        native.append(gpu / "cuda")
    for dependency in dependencies:
        if not dependency.is_dir():
            raise FileNotFoundError("Recognition dependencies are missing: " + str(dependency))
        if (dependency / "ctranslate2").is_dir():
            native.append(dependency / "ctranslate2")
    cpu = data / "models/base.en"
    disabled = "--stt-model" in forward and forward.index("--stt-model") + 1 < len(forward) and forward[forward.index("--stt-model") + 1] == ""
    if not disabled and not all((cpu / name).is_file() for name in ["model.bin", "config.json", "tokenizer.json"]):
        raise FileNotFoundError("The offline CPU model is incomplete: " + str(cpu))
    if "--stt-model" not in forward:
        candidate = gpu / "models/large-v3-turbo"
        forward += ["--stt-model", str(candidate if backend != "cpu" and (candidate / "model.bin").is_file() else cpu)]
    if "--stt-cpu-model" not in forward:
        forward += ["--stt-cpu-model", str(cpu)]
    if backend == "cpu":
        if "--stt-device" in forward:
            at = forward.index("--stt-device") + 1
            if at == len(forward):
                raise ValueError("Missing recognition device value.")
            forward[at] = "cpu"
        else:
            forward += ["--stt-device", "cpu"]
    elif backend in ("cuda", "rocm") and "--stt-device" not in forward:
        forward += ["--stt-device", "cuda"]
    # Executable Python is shipped with this plugin, not selected from a downloaded data bank.
    service = Path(__file__).with_name("server.py")
    if not service.is_file():
        raise FileNotFoundError("OVERWATCH recognition code is missing.")
    return dict(server=str(service), backend=backend, arguments=forward,
                dependency_paths=[str(path) for path in dict.fromkeys(dependencies)],
                dll_paths=[str(path) for path in dict.fromkeys(native)], warnings=warnings,
                cache_root=str(Path(environment.get("LOCALAPPDATA", data)) / "OVERWATCH/model-cache"))


def main():
    data = os.environ.get("OVERWATCH_RECOGNITION_DATA")
    if not data:
        raise RuntimeError("The game must supply the verified recognition data directory.")
    log_file = Path(os.environ.get("LOCALAPPDATA", data)) / "OVERWATCH/speech.log"
    log_file.parent.mkdir(exist_ok=True, parents=True)
    with log_file.open("a", encoding="utf-8", buffering=1) as log:
        sys.stdout = sys.stderr = log
        plan = build_plan(data, sys.argv[1:])
        for warning in plan["warnings"]:
            print(warning)
        sys.path[:0] = plan["dependency_paths"]
        os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", TOKENIZERS_PARALLELISM="false", HF_HOME=plan["cache_root"], OVERWATCH_ACTIVE_STT_BACKEND=plan["backend"])
        os.environ.setdefault("OMP_NUM_THREADS", "2")
        os.environ.setdefault("MKL_NUM_THREADS", "2")
        handles = [os.add_dll_directory(path) for path in plan["dll_paths"]] if hasattr(os, "add_dll_directory") else []
        os.environ["PATH"] = os.pathsep.join(plan["dll_paths"] + [os.environ.get("PATH", "")])
        sys.argv = [plan["server"], *plan["arguments"]]
        runpy.run_path(plan["server"], run_name="__main__")
        for handle in handles:
            handle.close()


if __name__ == "__main__":
    main()
