@echo off
cd /d "%~dp0"

echo NexRestore build started...
echo.

powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\build.ps1"

if %errorlevel%==0 (
  echo.
  echo Build succeeded: release\NexRestore-0.2.exe
  explorer "release"
) else (
  echo.
  echo Build failed. See csc output above.
)

echo.
pause
