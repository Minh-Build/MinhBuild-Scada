@echo off
rem ============================================================
rem  Build + chay kiem thu. Ket qua ghi vao tools\build_log.txt
rem ============================================================
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0.."
set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
set "NUGET_PACKAGES=D:\.nuget\packages"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
set "LOG=%~dp0build_log.txt"
if exist "%~dp0build.done" del "%~dp0build.done"
echo Dang build va kiem thu... (cua so tu dong khi xong)
(
echo ===== BUILD %date% %time% =====
"%DOTNET%" build MinhScada.slnx -c Debug -v:minimal
echo BUILD_EXIT=!errorlevel!
echo ===== TEST =====
"%DOTNET%" test tests\Scada.Tests\Scada.Tests.csproj -c Debug --no-build -v:minimal --logger "console;verbosity=normal"
echo TEST_EXIT=!errorlevel!
echo ===== END %date% %time% =====
) > "%LOG%" 2>&1
echo done > "%~dp0build.done"
