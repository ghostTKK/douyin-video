@echo off
setlocal
node "%~dp0order.cjs" export %*
set "code=%errorlevel%"
pause
exit /b %code%
