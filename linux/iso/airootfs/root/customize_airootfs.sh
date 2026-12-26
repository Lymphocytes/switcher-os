#!/bin/bash
# Runs once inside the image while it's being made.
set -e
sed -i 's/^#en_US.UTF-8/en_US.UTF-8/' /etc/locale.gen; locale-gen >/dev/null
useradd -m -U -G wheel,video,input,audio -s /bin/bash -c "Player" player
passwd -d player >/dev/null; passwd -l root >/dev/null
(cd /home/player; mkdir -p {Pictures/Screenshots,Videos/Captures,Documents,Downloads,Music,Reports}; chown -R player:player .)
printf '%%wheel ALL=(ALL:ALL) ALL\n' > /etc/sudoers.d/wheel; chmod 440 /etc/sudoers.d/wheel
/usr/bin/switch-mode-setup enable player
systemctl preset-all >/dev/null 2>&1 || true
systemctl is-enabled switcherd switch-mode NetworkManager bluetooth >/dev/null
setcap cap_sys_nice+ep /usr/bin/gamescope || true
# what a games PC doesn't need on it
rm -rf /usr/share/{doc,gtk-doc,man,info,gir-1.0}/* /usr/share/locale/[a-df-z]* /var/cache/pacman/pkg/*
ln -sf /usr/share/zoneinfo/UTC /etc/localtime   # Home asks for the real one until it is set
# all of this was just made, so the first start needn't make it again (reading every library from a USB stick takes long)
ldconfig; touch /etc/.updated /var/.updated
