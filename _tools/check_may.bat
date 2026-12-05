@echo off
chcp 65001 >nul
set OUT=%~dp0check_result.txt
(
echo ===== OS =====
powershell -NoProfile -Command "$o=Get-CimInstance Win32_OperatingSystem; $o.Caption+' | '+$o.Version+' | '+$o.OSArchitecture"
echo ===== CPU / RAM / GPU =====
powershell -NoProfile -Command "(Get-CimInstance Win32_Processor).Name; 'RAM GB: '+[math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory/1GB,1); (Get-CimInstance Win32_VideoController).Name"
echo ===== DISKS =====
powershell -NoProfile -Command "Get-PSDrive -PSProvider FileSystem | ForEach-Object { $_.Name+': free '+[math]::Round($_.Free/1GB,1)+' GB / used '+[math]::Round($_.Used/1GB,1)+' GB' }"
echo ===== DOTNET SDK =====
where dotnet 2>&1
dotnet --list-sdks 2>&1
echo ===== DOTNET RUNTIMES =====
dotnet --list-runtimes 2>&1
echo ===== GIT =====
git --version 2>&1
echo ===== VS CODE =====
where code 2>&1
echo ===== WINGET =====
winget --version 2>&1
echo ===== PYTHON =====
python --version 2>&1
echo ===== VISUAL STUDIO =====
if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" ("%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -all -format text -property displayName) else (echo khong co)
echo ===== APPS LIEN QUAN =====
powershell -NoProfile -Command "$k='HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*'; Get-ItemProperty $k -EA 0 | Where-Object { $_.DisplayName -match 'Visual Studio|\.NET|Git|Python|pylon|MVS|Hikrobot|Basler|Cognex|Halcon|MVTec|Keyence|KV STUDIO|GX Works|MELSOFT|CX-One|Sysmac|AutoCAD|DWG|LibreCAD|Office|Excel|SQLite|OpenCV|Node' } | Select-Object -ExpandProperty DisplayName -Unique | Sort-Object"
echo ===== NETWORK =====
powershell -NoProfile -Command "Get-NetIPAddress -AddressFamily IPv4 | Where-Object {$_.IPAddress -ne '127.0.0.1'} | ForEach-Object { $_.InterfaceAlias+' : '+$_.IPAddress }"
echo ===== DONE =====
) > "%OUT%" 2>&1
