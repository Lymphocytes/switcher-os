#!/bin/bash
# fakewin.sh <class> [steam id]: opens a pretend app window and tells the shell about every one, the way gamescope does.
export DISPLAY=:7;[ -n "$1" ]&&{ SteamAppId=$2 xclock -name "$1" -xrm "*title: $1" -geometry 600x400 & sleep .5; }
L="";for w in $(xwininfo -root -children | grep -E '"XClock"' | awk '{print $1}');do p=$(xprop -id $w _NET_WM_PID | grep -oE '[0-9]+$');[ -z "$p" ]&&p=$(cat /tmp/fw_$w 2>/dev/null || (pgrep -n xclock | tee /tmp/fw_$w));L="$L,$((w)),0,$p";done
[ -n "$L" ]&&xprop -root -f GAMESCOPE_FOCUSABLE_WINDOWS 32c -set GAMESCOPE_FOCUSABLE_WINDOWS "${L#,}"||xprop -root -remove GAMESCOPE_FOCUSABLE_WINDOWS
