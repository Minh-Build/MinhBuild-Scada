@echo off
set OUT=%~dp0check_cai_dat.txt
(
echo ===== SDK =====
"C:\Program Files\dotnet\dotnet.exe" --list-sdks
echo ===== RUNTIMES =====
"C:\Program Files\dotnet\dotnet.exe" --list-runtimes
echo ===== GIT =====
"C:\Program Files\Git\cmd\git.exe" --version
echo ===== VSCODE =====
if exist "%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe" (echo VS Code OK) else (echo VS Code KHONG THAY)
echo ===== NUGET_PACKAGES =====
reg query HKCU\Environment /v NUGET_PACKAGES
echo ===== DONE =====
) > "%OUT%" 2>&1
