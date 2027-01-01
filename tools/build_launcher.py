"""Build the Windows launcher and, optionally, test and package it.

python tools/build_launcher.py                          compile only
python tools/build_launcher.py --check <WC4_Enhanced>   also try installs from this original
python tools/build_launcher.py --check-online           also query and download from GitHub
python tools/build_launcher.py --package                also write the ZIP for players

Run build_patch.py and stage_game.py first. --package also draws the PDFs. The package holds translation files
only, picked from a fixed list. The game copy is never walked for contents.
"""
import argparse
import csv
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import subprocess
from zipfile import ZIP_DEFLATED, ZipFile

import build_docs
import stage_game

ROOT = stage_game.ROOT
OUT = ROOT / "build/p5"
SRC = ROOT / "src/launcher"
# Settings and saves differ per player, so the original may hold any version.
MUTABLE = {"wc4w_en.ini", "wc4w_en_ingame.ini", "wc4w_en_alt_music.ini", "wc4.cfg", "sfosaved.dat"}


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def patch_files():
    config = json.loads((ROOT / "config/typography.json").read_text("utf8"))
    font = Path(config["font"])
    if digest(font) != config["sha256"]:
        raise SystemExit("粉圓字型版本不符")
    files = {"dwrap.dll": ROOT / "build/patch/src/dwrap.dll",
             f"zh-TW/fonts/{font.name}": font,
             "License_Files/wc4enh-MIT.txt": ROOT / "references/wc4enh/LICENSE"}
    for notice in config["notices"]:
        files[f"zh-TW/fonts/{notice}"] = ROOT / "licenses/fonts" / notice
    for source in sorted((ROOT / "translations/zh-TW/subtitles").glob("*.zh-TW.srt")):
        name = source.name.replace(".zh-TW.srt", ".en.srt")
        for folder in ("Master_FMVs_Upscaled", "vob"):
            files[f"{folder}/subtitles/{name}"] = source
    for name, source in files.items():
        staged = stage_game.COPY / name
        if not name.startswith("License_Files/") and (not staged.is_file() or digest(staged) != digest(source)):
            raise SystemExit(f"遊戲副本不是最新版，請先執行 build_patch.py 與 stage_game.py：{name}")
    return files


def write_manifest(path, patch):
    # The inventory is lower case. Take the real spelling from the staged copy.
    spelling = {p.relative_to(stage_game.COPY).as_posix().lower(): p.relative_to(stage_game.COPY).as_posix()
                for p in stage_game.COPY.rglob("*") if p.is_file()}
    rows = []
    with (ROOT / "reports/inventory.csv").open(encoding="utf-8-sig") as stream:
        for row in csv.DictReader(stream):
            folder, _, name = row["path"].partition("/")
            if folder != "wc4_enhanced" or name == "wsg_ndx.wsg":
                continue
            mutable = name in MUTABLE or name.endswith(".joy")
            if not mutable and (row["status"] != "same" or row["gog_sha256"] != row["steam_sha256"]):
                raise SystemExit(f"兩個平台的檔案不同：{name}")
            if name.startswith("master_fmvs_source/"):  # same names as the upscaled set, which the staged copy has
                twin = spelling[name.replace("_source/", "_upscaled/", 1)]
                rows.append(("source", twin.replace("_Upscaled/", "_Source/", 1), row["gog_sha256"], row["steam_size"]))
                continue
            rows.append(("game", spelling[name], "-" if mutable else row["gog_sha256"], row["steam_size"]))
    rows += [("patch", name, digest(source), str(source.stat().st_size)) for name, source in patch.items()]
    for row in rows:
        if any(part in ("", ".", "..") for part in row[1].split("/")) or re.search(r'[\\:\t\n]', row[1]):
            raise SystemExit(f"不安全的檔名：{row[1]}")
    path.write_text("".join("\t".join(row) + "\n" for row in rows), "utf8", newline="\n")
    print(f"原版 {len(rows) - len(patch)} 個檔案，中文化 {len(patch)} 個檔案")


def compile_exe(target, sources, *options):
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework/v4.0.30319/csc.exe"
    subprocess.run([csc, "/nologo", "/codepage:65001", "/platform:x86", "/optimize+", "/warnaserror",
                    "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
                    f"/win32icon:{SRC / 'WC4-ZH.ico'}", f"/resource:{SRC / 'WC4-ZH.ico'},WC4-ZH.ico",
                    f"/resource:{OUT / 'files.tsv'},files.tsv", f"/out:{target}", *options, *sources], check=True)


def package(patch):
    version = re.search(r'Version = "([^"]+)"', (SRC / "Launcher.cs").read_text("utf8")).group(1)
    files = {"WC4-ZH.exe": (OUT / "WC4-ZH.exe").read_bytes()}
    for name, source in (("README.txt", "windows-readme.txt"), ("新增功能.txt", "windows-features.txt")):
        text = (ROOT / "reports" / source).read_text("utf8")
        if version not in re.split(r"[\s（]+", text.splitlines()[0]):
            raise SystemExit(f"{source} 的版本號和啟動器不同")
        # Old Notepad needs the BOM and CRLF.
        files[name] = text.replace("\n", "\r\n").encode("utf-8-sig")
    for path in build_docs.build():
        files[path.name] = path.read_bytes()
    files.update({f"Patch/{name}": source.read_bytes() for name, source in patch.items()})
    path = OUT / f"WC4-ZH-{version}-Windows.zip"
    with ZipFile(path, "w", ZIP_DEFLATED, compresslevel=9) as archive:
        for name, data in files.items():
            archive.writestr(name, data)
    with ZipFile(path) as archive:
        if archive.namelist() != list(files) or any(archive.read(n) != d for n, d in files.items()):
            raise SystemExit("ZIP 內容比對失敗")
    (OUT / "SHA256SUMS.txt").write_text(f"{digest(path)}  {path.name}\n", "ascii", newline="\n")
    print(f"{path}\n{len(files)} 個檔案，{path.stat().st_size:,} bytes，SHA-256 {digest(path)}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", type=Path, action="append", default=[])
    parser.add_argument("--check-online", action="store_true")
    parser.add_argument("--package", action="store_true")
    args = parser.parse_args()
    OUT.mkdir(parents=True, exist_ok=True)
    patch = patch_files()
    write_manifest(OUT / "files.tsv", patch)
    sources = sorted(SRC.glob("*.cs"))
    compile_exe(OUT / "WC4-ZH.exe", sources, "/target:winexe")
    if args.check or args.check_online:
        # The same Patch folder players get.
        for name, source in patch.items():
            target = OUT / "Patch" / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source.read_bytes())
        compile_exe(OUT / "check_launcher.exe", sources + [ROOT / "tools/CheckLauncher.cs"], "/main:CheckLauncher")
        for game in args.check:
            subprocess.run([OUT / "check_launcher.exe", game.resolve(), OUT / "Patch"], check=True)
        if args.check_online:
            subprocess.run([OUT / "check_launcher.exe", "online"], check=True)
    if args.package:
        package(patch)


if __name__ == "__main__":
    main()
