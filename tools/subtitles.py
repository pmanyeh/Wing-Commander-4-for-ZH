"""Check every translated movie against the stock English subtitles.

python tools/subtitles.py "<WC4_Enhanced>"
Without a path it uses the staged copy, whose subtitles may already be Chinese,
so pass the original install.
"""
import argparse
import json
from pathlib import Path

import srt
from movie_test import ROOT, TTFont, check, retimed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    args = parser.parse_args()
    font = TTFont(json.loads((ROOT / "config/typography.json").read_text("utf-8"))["font"])
    done = total = bad = lines = 0
    for path in sorted((args.game / "Master_FMVs_Upscaled/subtitles").glob("*.en.srt")):
        original = [c for c in srt.parse(path.read_bytes()) if c.text]
        if not original:
            continue
        total += 1
        name = path.name.removesuffix(".en.srt")
        target = ROOT / f"translations/zh-TW/subtitles/{name}.zh-TW.srt"
        if not target.is_file():
            print(f"{name}：未翻譯")
            continue
        cues = srt.parse(target.read_bytes())
        problems = check(cues, original, font, retimed(name))
        for problem in problems:
            print(name, problem)
        done, bad, lines = done + 1, bad + len(problems), lines + len(cues)
    # Movies with speech for which the release has no subtitle file at all.
    for target in sorted((ROOT / "translations/zh-TW/subtitles").glob("*.zh-TW.srt")):
        name = target.name.removesuffix(".zh-TW.srt")
        if (args.game / f"Master_FMVs_Upscaled/subtitles/{name}.en.srt").is_file():
            continue
        cues = srt.parse(target.read_bytes())
        problems = check(cues, cues, font)
        for problem in problems:
            print(name, problem)
        total, done, bad, lines = total + 1, done + 1, bad + len(problems), lines + len(cues)
    print(f"{done}/{total} 段影片，{lines} 則字幕，{bad} 個問題")
    raise SystemExit(bool(bad) or done < total)


if __name__ == "__main__":
    main()
