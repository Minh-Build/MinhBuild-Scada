@echo off
rem Push_GitHub.bat - day du an SCADA len GitHub (Minh-Build/MinhBuild-Scada)
rem Lan dau Git se mo cua so dang nhap GitHub (Git Credential Manager).
cd /d "%~dp0"
set LOG=%~dp0push_log.txt
echo === %date% %time% === > "%LOG%"
where git >> "%LOG%" 2>&1
if errorlevel 1 (
  echo Git for Windows chua duoc cai. Tai tai https://git-scm.com >> "%LOG%"
  echo Git for Windows chua duoc cai.
  goto end
)
git --version >> "%LOG%" 2>&1
rem repo duoc tao tu moi truong khac -> khai bao thu muc an toan cho Git tren Windows
git config --global --add safe.directory "%CD:\=/%" >> "%LOG%" 2>&1
git remote remove origin >nul 2>&1
git remote add origin https://github.com/Minh-Build/MinhBuild-Scada.git >> "%LOG%" 2>&1
git status --short >> "%LOG%" 2>&1
echo --- push --- >> "%LOG%"
git push -u origin main >> "%LOG%" 2>&1
echo PUSH_EXIT=%errorlevel% >> "%LOG%"
git log --oneline -3 >> "%LOG%" 2>&1
git branch -vv >> "%LOG%" 2>&1
:end
echo.
type "%LOG%"
echo.
echo Xong - cua so tu dong sau 30 s
timeout /t 30
