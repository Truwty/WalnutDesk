@echo off
rem Installs the desk for the current user (no administrator rights). The setting "-ExecutionPolicy Bypass" is for this one run only; nothing on the computer is changed.
rem Run it again with -WhatIf at the end of the line to see what it would do without doing it.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
if errorlevel 1 (
  echo.
  echo The install did not finish. Nothing was left half-done; the message above says why.
  pause
)
