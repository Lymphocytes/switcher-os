#!/usr/bin/env python3
"""Lists the software in a built image as a Markdown table: version, licence, project, where the package's source is.
software-list.py <airootfs folder>     Run on CachyOS, so that it can see which packages are CachyOS's own."""
import subprocess, sys
from pathlib import Path

root = Path(sys.argv[1]); groups = {}
sync = subprocess.run(["pacman", "-Sl", "cachyos"], capture_output=True, text=True).stdout.split("\n")
cachy = {(p[1], p[2]) for p in map(str.split, sync) if len(p) > 2}
for d in sorted((root / "var/lib/pacman/local").iterdir()):
    if not (d / "desc").is_file(): continue
    k, v = None, {}
    for line in (d / "desc").read_text().splitlines():
        if line.startswith("%") and line.endswith("%"): k = line.strip("%"); v[k] = []
        elif line and k: v[k].append(line)
    name, ver = v["NAME"][0], v["VERSION"][0]
    if name.startswith("switcher-"): continue
    base = v.get("BASE", [name])[0]
    source = "https://github.com/CachyOS/CachyOS-PKGBUILDS" if (name, ver) in cachy else f"https://gitlab.archlinux.org/archlinux/packaging/packages/{base.replace('+', 'plus')}"
    g = groups.setdefault((base, ver, source), {"names": [], "lic": [], "url": v.get("URL", [""])[0]})
    g["names"].append(name)
    for x in v.get("LICENSE", ["not stated"]):
        x = x.replace("LicenseRef-", "").replace("custom:", ""); x = "its own licence" if x in ("custom", "none", "None") else x
        if x not in g["lic"]: g["lic"].append(x)
print("| Software | Version | Licence | Project | Package source |\n|---|---|---|---|---|")
for (base, ver, source), g in sorted(groups.items()):
    n = ", ".join(g["names"]); n = n if len(g["names"]) < 5 else f"{base} ({len(g['names'])} packages)"
    print(f"| {n} | {ver} | {', '.join(g['lic'])} | {g['url']} | [{'CachyOS' if 'CachyOS' in source else 'Arch'}]({source}) |")
