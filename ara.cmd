@echo off
rem The engine's command line. "ara help" lists what it does.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0core\cli\start.ps1" %*
exit /b %errorlevel%
