@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0make-voice.ps1" %*
pause
