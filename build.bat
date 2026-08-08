@echo off
setlocal
cd /d "%~dp0"

echo === M365BmsFlash build ===
dotnet build -c Release
if errorlevel 1 (
  echo.
  echo BUILD FAILED
  pause
  exit /b 1
)

echo.
echo OK: %~dp0bin\Release\net10.0-windows\M365BmsFlash.exe
pause
endlocal
