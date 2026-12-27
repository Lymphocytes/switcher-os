#!/bin/bash
# Builds SwitcherOS-Setup.exe from this source. Runs on Linux, or in Git Bash or WSL on Windows.
#   ./build.sh            everything, into dist/SwitcherOS-Setup.exe
#   ./build.sh programs   only the programs, into dist/kit/SC2Switcher
# Needs Microsoft's .NET 8 SDK, curl, unzip, zip, sha256sum, and for the setup mingw-w64 (x86_64-w64-mingw32-gcc).
# Settings, all optional:
#   LINK_APK=file        the Link to Switch phone app (link-to-switch/phone), so the PC can hand it to a phone
#   REPORT_MAILBOX=url   where "Report a problem" sends to. Without it, reports are only saved on the PC.
set -euo pipefail
cd "$(dirname "$0")"
D=$PWD/dist; K=$D/kit; C=$D/downloads
rm -rf "$K"; mkdir -p "$K/SC2Switcher" "$C"
mail=(); [ -z "${REPORT_MAILBOX:-}" ] || mail=("-p:ReportMailbox=$REPORT_MAILBOX")

dotnet run --project Tests
dotnet run --project UpdateTests
for p in SC2Switcher SwitcherBrowser SwitcherSignal; do
  dotnet publish $p -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false ${mail[@]+"${mail[@]}"} -o "$K/SC2Switcher"
done
mkdir -p "$K/SC2Switcher/Fonts"; cp SC2Switcher/Fonts/LICENSES.txt "$K/SC2Switcher/Fonts/"
dotnet publish ../link-to-switch/pc/LinkToSwitch -c Release -o "$K/SC2Switcher/Link to Switch"
cp ../link-to-switch/NOTICES.txt "$K/SC2Switcher/Link to Switch/"
if [ -n "${LINK_APK:-}" ]; then cp "$LINK_APK" "$K/SC2Switcher/Link to Switch/LinkToSwitch.apk"; else echo "No LINK_APK: the PC won't have the phone app to hand out."; fi
if [ "${1:-}" = programs ]; then echo "Programs are in $K/SC2Switcher"; exit 0; fi

# Other people's installers and cursors, from their own release pages, each checked against the copy this version was made with.
get() { [ -f "$C/$1" ] && echo "$2  $C/$1" | sha256sum -c --quiet 2>/dev/null || curl -fL --retry 2 -o "$C/$1" "$3"; echo "$2  $C/$1" | sha256sum -c -; }
get ViGEmBus_1.22.0_x64_x86_arm64.exe 89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe
get HidHide_1.5.230_x64.exe f4bbbcb82e6258641b887c74bc81c4c5f66e4aa811808dfc304347687b7605f6 https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe
get VC_redist.x64.exe cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b https://download.visualstudio.microsoft.com/download/pr/ced55bd0-7b56-4221-832d-ba87f2f40e8c/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe
get BreezeX-Black-Windows.zip 6f9428a29ca73f66710ea26a1c8c6b80f6ad4bda628af1aef889e9c6335005e1 https://github.com/ful1e5/BreezeX_Cursor/releases/download/v2.0.1/BreezeX-Black-Windows.zip
cp -r kit/. "$K/"; mkdir -p "$K/payload/drivers"; cp "$C"/*.exe "$K/payload/drivers/"
rm -rf "$C/cursors"; mkdir "$C/cursors" "$K/payload/breeze-cursor/BreezeX-Black"; unzip -q "$C/BreezeX-Black-Windows.zip" -d "$C/cursors"
cp "$C"/cursors/BreezeX-Black-Regular-Windows/*.{cur,ani} "$K/payload/breeze-cursor/BreezeX-Black/"
dotnet build ShakeCursor -c Release -o "$D/shake"; cp "$D/shake/ShakeCursor.exe" "$K/payload/breeze-cursor/"

bash Setup/pe/build.sh
rm -f upgrade-payload.zip; (cd "$K" && zip -qr ../../upgrade-payload.zip .)
dotnet publish Setup -c Release ${mail[@]+"${mail[@]}"} -o "$D"
ls -l "$D/SwitcherOS-Setup.exe"
