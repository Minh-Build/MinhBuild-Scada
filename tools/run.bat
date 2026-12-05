@echo off
rem Chay phan mem (ban Debug vua build)
set "EXE=%~dp0..\src\Scada.UI\bin\Debug\net10.0-windows\MinhScada.exe"
if not exist "%EXE%" (
  echo Chua build. Hay chay tools\build.bat truoc.
  pause
  exit /b 1
)
start "" "%EXE%"
