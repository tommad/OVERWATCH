"""Start the offline OVERWATCH speech worker using the bundled runtime."""
from pathlib import Path
import argparse
import os
import runpy
import sys


def build_plan(root, arguments, environment=None):
    root = Path(root).resolve()
    environment = os.environ if environment is None else environment
    options = argparse.ArgumentParser(add_help=False)
    options.add_argument("--stt-backend", choices=("auto", "cpu", "cuda", "rocm"),
                         default=environment.get("OVERWATCH_STT_BACKEND", "auto"))
    selected, remaining = options.parse_known_args(arguments)
    if selected.stt_backend not in ("auto", "cpu", "cuda", "rocm"):
        raise ValueError("OVERWATCH_STT_BACKEND must be auto, cpu, cuda or rocm")
    deps = []
    if (root / "deps").is_dir():
        deps.append(root / "deps")
    dlls = []
    warnings = []
    backend = selected.stt_backend
    downloaded_gpu = environment.get("OVERWATCH_VERIFIED_NVIDIA_SPEECH")
    gpu_root = Path(downloaded_gpu).resolve() / "sidecar" if downloaded_gpu else root
    gpu_model = gpu_root / "models/large-v3-turbo"
    if backend == "rocm":
        if (root / "deps-rocm/ctranslate2").is_dir() and (root / "rocm/bin").is_dir():
            deps.insert(0, root / "deps-rocm")
            dlls.insert(0, root / "rocm/bin")
        else:
            backend = "cpu"
            warnings.append("AMD ROCm runtime is not bundled; using offline CPU recognition.")
    if backend != "cpu" and (gpu_root / "cuda").is_dir():
        dlls.append(gpu_root / "cuda")
    for dep in deps:
        if (dep / "ctranslate2").is_dir():
            dlls.append(dep / "ctranslate2")
    for dep in deps:
        if not dep.is_dir():
            raise FileNotFoundError(f"Recognition dependency directory is missing: {dep}")
    for folder in dlls:
        if not folder.is_dir():
            raise FileNotFoundError(f"Recognition DLL directory is missing: {folder}")
    server = root / "server.py"
    if not server.is_file():
        raise FileNotFoundError(f"Recognition service is missing: {server}")
    cpu_model = root / "models/base.en"
    stt_disabled = "--stt-model" in remaining and remaining.index("--stt-model") + 1 < len(remaining) and remaining[remaining.index("--stt-model") + 1] == ""
    if not stt_disabled and not all((cpu_model / name).is_file() for name in ("model.bin", "config.json", "tokenizer.json")):
        raise FileNotFoundError(f"Offline CPU fallback model is missing: {cpu_model}. Install the complete service pack.")
    if "--stt-model" not in remaining:
        # Prefer the bundled GPU model only when complete; CPU-only packs need
        # not download it. The engine still probes hardware before loading it.
        chosen = gpu_model if backend != "cpu" and (gpu_model / "model.bin").is_file() else cpu_model
        remaining += ["--stt-model", str(chosen)]
    if "--stt-cpu-model" not in remaining:
        remaining += ["--stt-cpu-model", str(cpu_model)]
    if backend == "cpu":
        if "--stt-device" in remaining:
            position = remaining.index("--stt-device")
            if position + 1 >= len(remaining):
                raise ValueError("--stt-device needs a value")
            remaining[position + 1] = "cpu"
        else:
            remaining += ["--stt-device", "cpu"]
    elif backend in ("cuda", "rocm") and "--stt-device" not in remaining:
        remaining += ["--stt-device", "cuda"]
    return dict(server=str(server), backend=backend,
                dependency_paths=[str(x) for x in dict.fromkeys(deps)],
                dll_paths=[str(x) for x in dict.fromkeys(dlls)], arguments=remaining,
                warnings=warnings,
                cache_root=str(Path(environment.get("LOCALAPPDATA", root)) / "OVERWATCH/model-cache"))


def main():
    root = Path(__file__).resolve().parent
    log_path = Path(os.environ.get("LOCALAPPDATA", root)) / "OVERWATCH/speech.log"
    log_path.parent.mkdir(parents=True, exist_ok=True)
    log = log_path.open("a", encoding="utf-8", buffering=1)
    sys.stdout = sys.stderr = log
    plan = build_plan(root, sys.argv[1:])
    for warning in plan["warnings"]:
        print(warning, flush=True)
    sys.path[:0] = plan["dependency_paths"]
    os.environ.update(TOKENIZERS_PARALLELISM="false", HF_HUB_OFFLINE="1",
                      HF_HOME=plan["cache_root"], OVERWATCH_ACTIVE_STT_BACKEND=plan["backend"])
    os.environ.setdefault("OMP_NUM_THREADS", "2")
    os.environ.setdefault("MKL_NUM_THREADS", "2")
    handles = []
    if hasattr(os, "add_dll_directory"):
        handles = [os.add_dll_directory(path) for path in plan["dll_paths"]]
    os.environ["PATH"] = os.pathsep.join([*plan["dll_paths"], os.environ.get("PATH", "")])
    sys.argv = [plan["server"], *plan["arguments"]]
    runpy.run_path(plan["server"], run_name="__main__")


if __name__ == "__main__":
    main()
