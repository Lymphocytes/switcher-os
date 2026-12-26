@echo off
rem Switcher OS Extras: optional drivers (opens the Snappy Driver Installer Origin page if you ask it to).
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0SwitcherOS-Extras.ps1"
