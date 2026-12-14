@echo off
cd /d "%~dp0"
echo [1/2] Applying Planetary Life mod loader patch...
"%~dp0PlanetaryLifeModManager.exe" patch
if errorlevel 1 (
  echo.
  echo Patch failed. Read the message above.
  pause
  exit /b 1
)
echo [2/2] Launching Planetary Life...
"%~dp0PlanetaryLifeModManager.exe" launch
if errorlevel 1 (
  echo.
  echo Launch failed. Read the message above.
  pause
  exit /b 1
)
timeout /t 2 >nul
