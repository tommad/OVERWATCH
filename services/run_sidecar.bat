@echo off
setlocal
if not exist "%LOCALAPPDATA%\OVERWATCH" mkdir "%LOCALAPPDATA%\OVERWATCH"
if not exist "%LOCALAPPDATA%\OVERWATCH" exit /b 1
if not exist "%~dp0launch.py" goto incomplete
if exist "%~dp0runtime\python.exe" (
  "%~dp0runtime\python.exe" -u "%~dp0launch.py" %* >> "%LOCALAPPDATA%\OVERWATCH\speech.log" 2>&1
  exit /b
)
if exist "%~dp0local-runtime.json" if exist "%~dp0.venv\Scripts\python.exe" (
  "%~dp0.venv\Scripts\python.exe" -u "%~dp0launch.py" %* >> "%LOCALAPPDATA%\OVERWATCH\speech.log" 2>&1
  exit /b
)
:incomplete
echo OVERWATCH recognition cannot start: the service runtime or launch.py is missing. Install the complete service pack; an existing development install also needs local-runtime.json. >> "%LOCALAPPDATA%\OVERWATCH\speech.log"
exit /b 2
