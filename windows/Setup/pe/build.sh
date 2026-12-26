#!/bin/bash
# Builds SwitcherPE.exe (the installer that runs from the install stick) with mingw-w64: apt install gcc-mingw-w64-x86-64
cd "$(dirname "$0")"
x86_64-w64-mingw32-gcc -O2 -s -municode -mwindows -Wall -Wextra -Wno-missing-field-initializers -Wno-misleading-indentation -o SwitcherPE.exe pe.c -lsetupapi -lgdi32 -luser32 -lshell32 -ladvapi32 -static && ls -la SwitcherPE.exe
