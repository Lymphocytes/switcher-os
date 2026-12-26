#!/bin/bash
# Builds the packages and the USB image. Run as root on CachyOS with archiso, linux-cachyos-headers, cargo and acpica installed.  build.sh [output folder]
# GOVERNOR_BIN is the built cyan-skillfish-governor-smu (github.com/filippor/cyan-skillfish-governor, branch smu).
set -e; H=$(cd "$(dirname "$0")/.." && pwd); O=${1:-/tmp/out}; id builder >/dev/null 2>&1 || useradd -m builder
rm -rf /tmp/pk /tmp/pkb /tmp/repo /tmp/prof /tmp/work; mkdir -p /tmp/pk /tmp/pkb /tmp/repo "$O"; cp "$H/pkg/PKGBUILD" /tmp/pk; cp "$H"/bc250/{PKGBUILD,switcher-bc250.install} /tmp/pkb; chown -R builder /tmp/pk /tmp/pkb
(cd /tmp/pkb && su builder -c "SWITCHER_SRC=$H ${GOVERNOR_BIN:+GOVERNOR_BIN=$GOVERNOR_BIN} makepkg -df" >/tmp/pkb.log 2>&1) || { tail -20 /tmp/pkb.log; exit 1; }
(cd /tmp/pk && su builder -c "SWITCHER_SRC=$H BC250_PKG=$(ls /tmp/pkb/*.pkg.tar.zst) makepkg -df" >/tmp/pk.log 2>&1) || { tail -20 /tmp/pk.log; exit 1; }
[[ -n ${PKGONLY:-} ]] && exit 0
cp /tmp/pk/*.pkg.tar.zst /tmp/repo; repo-add -q /tmp/repo/switcher.db.tar.gz /tmp/repo/*.pkg.tar.zst
cp -r "$H/iso" /tmp/prof; rm /tmp/prof/build.sh
sed -i "s/'19'/'${LEVEL:-19}'/" /tmp/prof/profiledef.sh   # LEVEL=3 builds faster for tests
mkarchiso -v -w /tmp/work -o "$O" /tmp/prof
