"""Package the Mac version from the Windows build and the signed launcher.

python tools/package_mac.py --pin                     after each Windows build, before building on the Mac
python tools/package_mac.py --helper MacHelper.zip    write the ZIP for players

The launcher is compiled by .github/workflows/mac.yml, started by a push to a build/mac-* branch:
gh run download <run> -n MacHelper-arm64 -D build/mac
"""
import argparse
from copy import copy
from hashlib import sha256
from pathlib import Path
import plistlib
import re
import struct
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
P5, MAC = ROOT / "build/p5", ROOT / "src/mac"
APP = "WC4-ZH.app/Contents/"
WINE = ("1_安裝.command", "2_啟動 中文版.command", "3_啟動 英文版.command", "runtime/tools/env.sh", "runtime/tools/swap.sh",
        "runtime/tools/dependencies.sh", "runtime/tools/nx.tsv", "runtime/licenses/README.txt")


def need(condition, problem):
    if not condition:
        raise SystemExit(f"Mac 打包失敗：{problem}")


def digest(data):
    return sha256(data).hexdigest()


def version():
    return re.search(r'Version = "([^"]+)"', (ROOT / "src/launcher/Launcher.cs").read_text("utf8")).group(1)


def pin():
    """Bind the launcher to this exact list of files, and keep its version in step."""
    name, build = re.fullmatch(r"([\d.]+)-beta(\d+)", version()).groups()
    edits = {MAC / "Install.swift": [(r'let version = "[^"]*"', f'let version = "{version()}"'),
                                     (r'let manifestHash = "[0-9a-f]{64}"', f'let manifestHash = "{digest((P5 / "files.tsv").read_bytes())}"')],
             MAC / "Info.plist": [(r"(ShortVersionString</key><string>)[^<]*", rf"\g<1>{name}"),
                                  (r"(CFBundleVersion</key><string>)[^<]*", rf"\g<1>{build}")]}
    for path, rules in edits.items():
        text = path.read_text("utf8")
        for pattern, value in rules:
            text, count = re.subn(pattern, value, text)
            need(count == 1, f"{path.name}：{pattern}")
        path.write_text(text, "utf8", newline="\n")
    print(f"已鎖定 {version()}")


def package(helper):
    windows = P5 / f"WC4-ZH-{version()}-Windows.zip"
    name = f"WC4-ZH-{version()}-Mac-AppleSilicon"
    manifest = (P5 / "files.tsv").read_bytes()
    patch = {row[1]: row[2] for row in (line.split("\t") for line in manifest.decode().splitlines()) if row[0] == "patch"}
    readme = (ROOT / "reports/mac-readme.txt").read_text("utf8")
    need(version() in readme.splitlines()[0], "mac-readme.txt 的版本號不同")
    files = {"Files.tsv": manifest, "README.txt": readme.encode()}
    with ZipFile(helper) as app, ZipFile(windows) as pc:
        binary, info = app.read(APP + "MacOS/WC4-ZH"), plistlib.loads(app.read(APP + "Info.plist"))
        need(struct.unpack_from("<II", binary) == (0xFEEDFACF, 0x0100000C), "啟動器不是 arm64")
        need(digest(manifest).encode() in binary and version().encode() in binary, "啟動器和這次的 Windows 建置不符，請先 --pin 再重新編譯")
        need(app.read(APP + "Info.plist") == (MAC / "Info.plist").read_bytes().replace(b"\r\n", b"\n") and info["CFBundleExecutable"] == "WC4-ZH", "Info.plist 不同")
        need(app.read(APP + "Resources/WC4-ZH.icns") == (MAC / "WC4-ZH.icns").read_bytes(), "圖示不同")
        need(all(n.startswith("WC4-ZH.app/") for n in app.namelist()), "啟動器 ZIP 有多餘的檔案")
        need(manifest in pc.read("WC4-ZH.exe"), "Windows ZIP 和 files.tsv 不是同一次建置")
        for item, checksum in patch.items():
            files["Patch/" + item] = pc.read("Patch/" + item)
            need(digest(files["Patch/" + item]) == checksum, item)
        files["操作速查卡.pdf"] = pc.read("02_操作速查卡.pdf")
        for item in WINE:
            text = (MAC / "wine" / item).read_text("utf8").replace("@VERSION@", version()).replace("@MANIFEST_SHA@", digest(manifest))
            need(not re.search(r"@[A-Z_]+@", text) and "quarantine" not in text, item)
            files[item] = text.encode()
        out = P5 / f"{name}.zip"
        with ZipFile(out, "w", ZIP_DEFLATED, compresslevel=9) as archive:
            for source in app.infolist():
                entry = copy(source)  # keeps the executable bit
                entry.filename = f"{name}/{source.filename}"
                archive.writestr(entry, app.read(source))
            for item, data in files.items():
                entry = ZipInfo(f"{name}/{item}", pc.getinfo("WC4-ZH.exe").date_time)
                entry.create_system, entry.compress_type = 3, ZIP_DEFLATED
                entry.external_attr = (0o100755 if item.endswith(".command") else 0o100644) << 16
                archive.writestr(entry, data)
        with ZipFile(out) as test:
            need(test.testzip() is None and len(test.namelist()) == len(files) + len(app.namelist()), "ZIP 內容")
            need(all(test.read(f"{name}/{n}") == app.read(n) for n in app.namelist()), "App 內容")
            need(all(test.read(f"{name}/{n}") == d for n, d in files.items()), "檔案內容")
            need(test.getinfo(f"{name}/{APP}MacOS/WC4-ZH").external_attr >> 16 & 0o111, "啟動器沒有執行權限")
    lines = [f"{digest(p.read_bytes())}  {p.name}\n" for p in (windows, out)]
    (P5 / "SHA256SUMS.txt").write_text("".join(lines), "ascii", newline="\n")
    print(f"{out}\n{len(files)} 個檔案，{out.stat().st_size:,} bytes\n{''.join(lines)}", end="")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--pin", action="store_true")
    group.add_argument("--helper", type=Path)
    args = parser.parse_args()
    pin() if args.pin else package(args.helper)
