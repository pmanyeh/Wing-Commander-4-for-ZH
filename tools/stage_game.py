"""Make an isolated game copy in build/game for testing Chinese subtitles.

python tools/stage_game.py "<WC4_Enhanced>"     first run copies about 7 GB
python tools/stage_game.py                      later runs only sync subtitles
The original install is only read. Saves and settings stay inside the copy.
"""
import argparse
from pathlib import Path
import re
import shutil

ROOT = Path(__file__).resolve().parents[1]
COPY = ROOT / "build/game/WC4_Enhanced"
SKIP = {"master_fmvs_source"}


def setting(path, key, value):
    data = path.read_bytes()
    changed, count = re.subn(rb"(?m)^" + key.encode() + rb"=[^\r\n]*", f"{key}={value}".encode(), data)
    if count != 1:
        raise SystemExit(f"{path.name}: {key} 出現 {count} 次")
    path.write_bytes(changed)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, nargs="?")
    args = parser.parse_args()
    if not COPY.exists():
        if not args.game or not (args.game / "wc4dvd.exe").is_file():
            raise SystemExit("第一次執行請指定原版的 WC4_Enhanced 目錄")
        partial = COPY.with_name("partial")
        shutil.copytree(args.game, partial, ignore=lambda _, names: [n for n in names if n.lower() in SKIP])
        setting(partial / "wc4w_en.ini", "UAC_AWARE", 0)
        setting(partial / "wc4w_en_ingame.ini", "WINDOWED", 1)
        # wc4dvd.exe 0x42DE94: language at 0x72, subtitle switch at 0x76.
        config = bytearray((partial / "WC4.CFG").read_bytes())
        config[0x72:0x7A] = (0).to_bytes(4, "little") + (1).to_bytes(4, "little")
        (partial / "WC4.CFG").write_bytes(config)
        partial.rename(COPY)
    count = 0
    for source in sorted((ROOT / "translations/zh-TW/subtitles").glob("*.zh-TW.srt")):
        name = source.name.replace(".zh-TW.srt", ".en.srt")
        for folder in ("Master_FMVs_Upscaled", "vob"):
            target = COPY / folder / "subtitles" / name
            # The release has no subtitle file for some movies with speech.
            if target.is_file() or (COPY / folder / f"{name.split('.')[0]}.mp4").is_file():
                shutil.copyfile(source, target)
                count += 1
    print(f"{COPY}\n已同步 {count} 個字幕檔")


if __name__ == "__main__":
    main()
