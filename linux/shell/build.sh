#!/bin/sh
# Builds the shell. Needs sdl3 sdl3_ttf sdl3_image libx11 systemd-libs nlohmann-json.
cd "$(dirname "$0")" && g++ -std=c++20 -O2 -Wall -Wno-misleading-indentation -Wno-unused-result -o "${1:-switcher-shell}" main.cpp $(pkg-config --cflags --libs sdl3 sdl3-ttf sdl3-image x11 libsystemd)
