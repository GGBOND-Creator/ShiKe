"""组装同一份可移植程序，供 .deb 和 .tar.gz 复用。只复制发布清单列出的文件。"""

import json
import os
import shutil
import struct
import sys
from pathlib import Path

published, app = map(Path, sys.argv[1:3])
nuget = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget" / "packages"))
app.mkdir(parents=True)
deps = json.loads((published / "shike.deps.json").read_text(encoding="utf-8-sig"))
target = deps["targets"][deps["runtimeTarget"]["name"]]
files = {"shike", "shike.deps.json", "shike.runtimeconfig.json"}
for library in target.values():
    for field in ("native", "runtime"):
        files.update(Path(name).name for name in library.get(field, {}))
for name in sorted(files):
    shutil.copyfile(published / name, app / name)

for name in ("LICENSE", "examples/week.md", "docs/linux.md"):
    (app / name).parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(name, app / name)
shutil.copyfile("packaging/linux/shike-plan", app / "shike-plan")

# Windows 图标含多张原尺寸 PNG。直接提取 256 像素帧，避免二次缩放。
icon = Path("src/Desktop/Assets/Shike.ico").read_bytes()
count = struct.unpack_from("<H", icon, 4)[0]
for i in range(count):
    width, height, size, start = struct.unpack_from("<BB6xII", icon, 6 + i * 16)
    if width == height == 0 and icon[start:start + 8] == b"\x89PNG\r\n\x1a\n":
        (app / "shike.png").write_bytes(icon[start:start + size])
        break
else:
    raise ValueError("Shike.ico 缺少 256 像素 PNG 帧")

notices = app / "licenses"
notices.mkdir()
mit = Path("LICENSE").read_text(encoding="utf-8").split("Permission is hereby", 1)[1]
copyrights = """Avalonia and Avalonia.* — Copyright 2013-2026 © The AvaloniaUI Project
MicroCom.Runtime — Copyright 2021 © Nikita Tsukanov
Tmds.DBus.Protocol — Copyright (c) Tom Deseyn

MIT License

Permission is hereby"""
(notices / "MIT.txt").write_text(copyrights + mit, encoding="utf-8")
for package in deps["libraries"]:
    name, version = package.split("/")
    if name.startswith("runtimepack."):
        name = name.removeprefix("runtimepack.")
    elif not name.endswith(".NativeAssets.Linux"):
        continue
    directory = nuget / name.lower() / version
    if not directory.is_dir() and name.startswith("Microsoft.NETCore.App.Runtime."):
        directory = Path(os.environ["DOTNET_ROOT"]) / "packs" / name / version
    for filename in ("license.txt", "third-party-notices.txt"):
        original = next((p for p in directory.iterdir() if p.name.lower() == filename), None)
        if not original:
            raise ValueError(f"缺少依赖许可 {package} {filename}")
        shutil.copyfile(original, notices / f"{name}-{filename}")
(notices / "components.txt").write_text("\n".join(sorted(deps["libraries"])) + "\n", encoding="utf-8")

for path in app.rglob("*"):
    if path.is_file():
        path.chmod(0o755 if path.name in {"shike", "shike-plan", "createdump"} else 0o644)
