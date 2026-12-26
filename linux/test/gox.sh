#!/bin/bash
# gox.sh <wide> <high>: the shell on a virtual screen that looks like gamescope to it.
export HOME=/tmp/home XDG_RUNTIME_DIR=/tmp/run SWITCHERD_SOCK=/tmp/sock SWITCHER_DATA=/tmp/data SWITCHER_TEST=1 LIBGL_ALWAYS_SOFTWARE=1 DISPLAY=:7
mkdir -p $HOME $XDG_RUNTIME_DIR;chmod 700 $XDG_RUNTIME_DIR
Xvfb :7 -screen 0 ${1:-1920}x${2:-1080}x24 +extension Composite & X=$!
sleep 1.5;[ -z "$SINGLE" ]&&{ xprop -root -f GAMESCOPE_XWAYLAND_SERVER_ID 32c -set GAMESCOPE_XWAYLAND_SERVER_ID 1;xprop -root -f GAMESCOPE_DISPLAY_SUPPORTS_HDR 32c -set GAMESCOPE_DISPLAY_SUPPORTS_HDR 1; }
/tmp/switcher-shell $SINGLE > /tmp/shell.log 2>&1;echo "exit $?" >> /tmp/shell.log;kill $X
