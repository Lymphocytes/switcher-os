#!/bin/sh
# Builds the BC-250 program. Same needs as the shell.
cd "$(dirname "$0")" && g++ -std=c++20 -O2 -Wall -Wno-misleading-indentation -Wno-unused-result -o "${1:-switcher-bc250}" main.cpp $(pkg-config --cflags --libs sdl3 sdl3-ttf sdl3-image x11 libsystemd)
