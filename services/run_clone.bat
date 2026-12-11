@echo off
setlocal
if not exist "%LOCALAPPDATA%\OVERWATCH" mkdir "%LOCALAPPDATA%\OVERWATCH"
if not exist "%LOCALAPPDATA%\OVERWATCH" exit /b 1
if not exist "%~dp0launch_clone.py" goto incomplete
if exist "%~dp0runtime\python.exe" (
  "%~dp0runtime\python.exe" -u "%~dp0launch_clone.py" %* >> "%LOCALAPPDATA%\OVERWATCH\clone.log" 2>&1
  exit /b
)
if exist "%~dp0local-runtime.json" if exist "%~dp0.venv\Scripts\python.exe" (
  "%~dp0.venv\Scripts\python.exe" -u "%~dp0launch_clone.py" %* >> "%LOCALAPPDATA%\OVERWATCH\clone.log" 2>&1
  exit /b
)
:incomplete
echo OVERWATCH approved clone service cannot start: install its complete runtime/model/profile component. >> "%LOCALAPPDATA%\OVERWATCH\clone.log"
exit /b 2
