#!/bin/bash
# go.sh <wide> <high>: the shell in a headless gamescope. Then: say nav Down; shot name
export HOME=/tmp/home XDG_RUNTIME_DIR=/tmp/run SWITCHERD_SOCK=/tmp/sock SWITCHER_DATA=/tmp/data SWITCHER_TEST=1 LIBGL_ALWAYS_SOFTWARE=1 VK_DRIVER_FILES=/usr/share/vulkan/icd.d/lvp_icd.json
mkdir -p $HOME $XDG_RUNTIME_DIR;chmod 700 $XDG_RUNTIME_DIR
exec gamescope --backend headless -W ${1:-1920} -H ${2:-1080} --xwayland-count 1 -- ${SH:-/tmp/switcher-shell} > /tmp/gs.log 2>&1
