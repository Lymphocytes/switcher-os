#!/bin/bash
# up.sh: builds and restarts the shell with the pretend service. Run inside the container.
/sw/shell/build.sh /tmp/switcher-shell 2>&1 | grep -E "error|warning";echo quit>/tmp/ctl;sleep .8
