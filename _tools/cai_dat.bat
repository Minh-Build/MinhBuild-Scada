@echo off
chcp 65001 >nul
set LOG=%~dp0cai_dat_log.txt
echo Dang cai .NET 10 SDK, Git, VS Code... Neu Windows hoi quyen Admin, hay bam YES.
(
echo ===== .NET 10 SDK =====
winget install --id Microsoft.DotNet.SDK.10 -e --silent --accept-package-agreements --accept-source-agreements
echo ===== GIT =====
winget install --id Git.Git -e --silent --accept-package-agreements --accept-source-agreements
echo ===== VS CODE =====
winget install --id Microsoft.VisualStudioCode -e --silent --accept-package-agreements --accept-source-agreements
echo ===== NUGET CACHE -> D: =====
setx NUGET_PACKAGES "D:\.nuget\packages"
echo ===== DONE =====
) > "%LOG%" 2>&1
echo Xong. Xem ket qua trong cai_dat_log.txt
pause
