@echo off
title PC Cleaner
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0PC-Cleaner.ps1" %*
echo.
pause
