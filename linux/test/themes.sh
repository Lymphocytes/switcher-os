#!/bin/bash
# themes.sh: pictures of Home, the menu and Settings in every theme, on a virtual screen, for checking fonts and sizes.
rm -rf /tmp/data; mkdir -p /tmp/data; cp -r /sw/fonts /tmp/data/; mkdir -p /tmp/shots; C=/tmp/home/.config/switcher-os/config.json
[[ -p /tmp/ctl ]] || mkfifo /tmp/ctl; pgrep -f mock.py >/dev/null || { python3 /sw/test/mock.py & sleep 1; }
for t in ${*:-Switcher Green Midnight Slate Red}; do
  rm -f /tmp/shell.log; echo "{\"theme\":\"$t\"}" > $C; SWITCHER_NOBOOT=1 /sw/test/gox.sh & for i in {1..40}; do grep -q "Switcher OS:" /tmp/shell.log 2>/dev/null && break; sleep .3; done; sleep 2.5
  printf '%s\n' "|.3|$t-home" "home|1|$t-menu" "B|.5|" "qam|.9|$t-modes" "B|.5|" "Down Down Down|.4|" "Right Right A|.9|$t-settings" | /sw/test/shots.sh
  echo quit > /tmp/ctl; sleep .6; pkill -x switcher-shell; for i in {1..20}; do pgrep Xvfb >/dev/null || break; sleep .2; done; pkill Xvfb; sleep .4
done
pkill -f '^python3 /sw/test/mock.py'
