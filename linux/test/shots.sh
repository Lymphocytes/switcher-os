#!/bin/bash
# shots.sh: reads "button|wait|name" steps: "Down Down A|0.6|settings"
while IFS='|' read k w n;do for b in $k;do case $b in *=*)echo "${b/=/ }">/tmp/ctl;;home|qam|qamhold)echo $b>/tmp/ctl;;*)echo "nav $b">/tmp/ctl;;esac;sleep .06;done;sleep ${w:-.6};[ -n "$n" ]&&{ echo "shot /tmp/shots/$n.png">/tmp/ctl;sleep .7; };done
