@echo off
rem ============================================================
rem  Dong goi ban phat hanh cho may san xuat (khong can cai .NET)
rem  Ket qua: deploy\MinhScada  -> copy ca thu muc sang may san xuat
rem ============================================================
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0.."
if not exist "%~dp0out" mkdir "%~dp0out"
set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
set "NUGET_PACKAGES=D:\.nuget\packages"
set "LOG=%~dp0out\publish_log.txt"
if exist "%~dp0out\publish.done" del "%~dp0out\publish.done"
(
echo ===== PUBLISH %date% %time% =====
"%DOTNET%" publish src\Scada.UI\Scada.UI.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o deploy\MinhScada
echo PUBLISH_EXIT=!errorlevel!
) > "%LOG%" 2>&1
echo done > "%~dp0out\publish.done"
