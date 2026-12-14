@echo off
setlocal
rem Builds PlanetaryLifeModLoader (separate loader assembly) and PlanetaryLifeModManager (launcher+patcher),
rem then assembles a ready-to-run dist\ folder.

set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1

set DOTNET=dotnet
if exist "%USERPROFILE%\dotnet-sdk-10.0.405\dotnet.exe" set DOTNET=%USERPROFILE%\dotnet-sdk-10.0.405\dotnet.exe

"%DOTNET%" build "%~dp0PlanetaryLifeModLoader\PlanetaryLifeModLoader.csproj" -c Release
if errorlevel 1 goto :error

"%DOTNET%" build "%~dp0PlanetaryLifeModManager\PlanetaryLifeModManager.csproj" -c Release
if errorlevel 1 goto :error

set DIST=%~dp0dist
if exist "%DIST%" rmdir /s /q "%DIST%"
mkdir "%DIST%"

rem manager output (exe + deps + Mono.Cecil)
xcopy /y /e "%~dp0PlanetaryLifeModManager\bin\Release\net10.0\*" "%DIST%\" >nul

rem loader assembly (built by Godot.NET.Sdk into .godot\mono\temp\bin\Release)
for /f "delims=" %%i in ('dir /s /b "%~dp0PlanetaryLifeModLoader\.godot\mono\temp\bin\Release\PlanetaryLifeModLoader.dll"') do set LOADER=%%i
copy /y "%LOADER%" "%DIST%\PlanetaryLifeModLoader.dll" >nul

copy /y "%~dp0README.md" "%DIST%\README.txt" >nul
copy /y "%~dp0GUIDE.md" "%DIST%\GUIDE.txt" >nul
copy /y "%~dp0THIRD-PARTY-NOTICES.txt" "%DIST%\THIRD-PARTY-NOTICES.txt" >nul
if exist "%~dp0Launch.bat" copy /y "%~dp0Launch.bat" "%DIST%\Launch.bat" >nul

echo.
echo Done. Run from: "%DIST%"
echo   PlanetaryLifeModManager.exe patch
echo   PlanetaryLifeModManager.exe launch
goto :eof

:error
echo.
echo Build failed.
exit /b 1
