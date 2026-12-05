@echo off
rem ============================================================
rem  Dong goi ban phat hanh cho may san xuat (khong can cai .NET)
rem  Ket qua: deploy\MinhScada  -> copy ca thu muc sang may san xuat
rem ============================================================
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0.."
set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
set "NUGET_PACKAGES=D:\.nuget\packages"
set "LOG=%~dp0publish_log.txt"
if exist "%~dp0publish.done" del "%~dp0publish.done"
(
echo ===== PUBLISH %date% %time% =====
"%DOTNET%" publish src\Scada.UI\Scada.UI.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o deploy\MinhScada
echo PUBLISH_EXIT=!errorlevel!
) > "%LOG%" 2>&1
echo done > "%~dp0publish.done"
