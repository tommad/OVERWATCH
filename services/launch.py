"""Offline OVERWATCH service entry point for portable and explicit local runtimes.

No package installation or model download is performed at launch. A development
install may supply local-runtime.json; it is never part of a distributable pack.
"""
from pathlib import Path
import argparse
import json
import os
import runpy
import subprocess
import sys


def build_plan(root, arguments, environment=None):
    root = Path(root).resolve()
    environment = os.environ if environment is None else environment
    options = argparse.ArgumentParser(add_help=False)
    options.add_argument("--launcher-check", action="store_true")
    options.add_argument("--stt-backend", choices=("auto", "cpu", "cuda", "rocm"),
                         default=environment.get("OVERWATCH_STT_BACKEND", "auto"))
    selected, remaining = options.parse_known_args(arguments)
    if selected.stt_backend not in ("auto", "cpu", "cuda", "rocm"):
        raise ValueError("OVERWATCH_STT_BACKEND must be auto, cpu, cuda or rocm")
    config_path = Path(environment.get("OVERWATCH_LOCAL_RUNTIME_CONFIG", root / "local-runtime.json"))
    local = json.loads(config_path.read_text(encoding="utf-8-sig")) if config_path.is_file() else {}
    if local and local.get("schema") != 1:
        raise ValueError("Unsupported local-runtime.json schema")
    python = Path(local.get("python", sys.executable)).resolve()
    deps = [Path(x).resolve() for x in local.get("dependency_paths", [])]
    if (root / "deps").is_dir():
        deps.append(root / "deps")
    dlls = [Path(x).resolve() for x in local.get("dll_paths", [])]
    warnings = []
    backend = selected.stt_backend
    downloaded_gpu = environment.get("OVERWATCH_VERIFIED_NVIDIA_SPEECH")
    gpu_root = Path(downloaded_gpu).resolve() / "sidecar" if downloaded_gpu else root
    gpu_model = Path(local.get("gpu_model", gpu_root / "models/large-v3-turbo")).resolve()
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
    if not python.is_file():
        raise FileNotFoundError(f"Configured Python runtime is missing: {python}")
    server = root / "server.py"
    if not server.is_file():
        raise FileNotFoundError(f"Recognition service is missing: {server}")
    cpu_model = Path(local.get("cpu_model", root / "models/base.en")).resolve()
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
    if local.get("recorded_only", True) and "--recorded-only" not in remaining:
        remaining.insert(0, "--recorded-only")
    return dict(root=str(root), python=str(python), server=str(server), backend=backend,
                dependency_paths=[str(x) for x in dict.fromkeys(deps)],
                dll_paths=[str(x) for x in dict.fromkeys(dlls)], arguments=remaining,
                warnings=warnings, check_only=selected.launcher_check,
                cache_root=str(Path(local.get("cache_root", Path(environment.get("LOCALAPPDATA", root)) / "OVERWATCH/model-cache"))))


def main():
    root = Path(__file__).resolve().parent
    plan = build_plan(root, sys.argv[1:])
    if plan["check_only"]:
        print(json.dumps(plan, indent=2))
        return
    for warning in plan["warnings"]:
        print(warning, flush=True)
    if Path(plan["python"]).resolve() != Path(sys.executable).resolve():
        # The local .venv can bootstrap stdlib-only selection even if its ML
        # packages are absent. Re-enter once under the explicitly saved runtime.
        raise SystemExit(subprocess.run([plan["python"], str(root / "launch.py"), *sys.argv[1:]]).returncode)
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
