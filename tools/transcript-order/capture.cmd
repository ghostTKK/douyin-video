@echo off
setlocal
if not exist "%~dp0bin\View.exe" (
    powershell.exe -NoProfile -File "%~dp0build.ps1"
    if errorlevel 1 (
        pause
        exit /b 1
    )
)
node "%~dp0order.cjs" capture %*
set "code=%errorlevel%"
pause
exit /b %code%
