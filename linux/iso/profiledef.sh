#!/usr/bin/env bash
iso_name="switcher-os-linux"
iso_label="SWITCHER_$(date +%Y%m)"
iso_publisher="Switcher OS"
iso_application="Switcher OS for Linux, try and install"
iso_version="2.0.0"
install_dir="arch"
buildmodes=('iso')
bootmodes=('uefi.systemd-boot')
arch="x86_64"
pacman_conf="pacman.conf"
airootfs_image_type="squashfs"
airootfs_image_tool_options=('-comp' 'zstd' '-Xcompression-level' '19' '-b' '1M')
file_permissions=(["/root"]="0:0:750")
