@echo off
rem ============================================================
rem  Luu phien ban (git commit). Noi dung commit lay tu tools\commit_msg.txt
rem ============================================================
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0.."
set "GIT=C:\Program Files\Git\cmd\git.exe"
set "LOG=%~dp0git_log.txt"
if exist "%~dp0git.done" del "%~dp0git.done"
(
if not exist ".git" "%GIT%" init -b main
"%GIT%" config user.name >nul 2>&1 || "%GIT%" config user.name "MinhBuild"
"%GIT%" config user.email >nul 2>&1 || "%GIT%" config user.email "minhbuild@local"
"%GIT%" config core.autocrlf true
"%GIT%" add -A
"%GIT%" commit -F "%~dp0commit_msg.txt"
echo GIT_EXIT=!errorlevel!
"%GIT%" log --oneline -5
) > "%LOG%" 2>&1
echo done > "%~dp0git.done"
