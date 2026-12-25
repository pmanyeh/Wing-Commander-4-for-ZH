"""Check one translated movie and burn its subtitles into a standalone MP4.

python tools/movie_test.py "<WC4_Enhanced>" sc_0010a [--quality Source] [--check-only]
The game directory is only read. Results go to build/p1.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(1, str(ROOT / "references/pylib"))
from fontTools.ttLib import TTFont  # noqa: E402
import imageio_ffmpeg  # noqa: E402

import srt  # noqa: E402

OUT = ROOT / "build/p1"
MAX_CHARS, MAX_LINES, MAX_RATE = 24, 2, 8.0


def retimed(name):
    """Start times corrected by hand because the stock file is out of step with the voice."""
    rows = (ROOT / "translations/zh-TW/retimed.tsv").read_text("utf-8").splitlines()[1:]
    return {start for movie, start, _ in (row.split("\t") for row in rows) if movie == name.lower()}


def check(cues, original, font, corrected=()):
    """Return a list of problems. An empty list means the file is ready."""
    problems, previous = [], 0
    starts = [c.start for c in original]
    glyphs = font.getBestCmap()
    for n, cue in enumerate(cues, 1):
        lines = cue.text.split("\n")
        rate = sum(c.isalnum() for c in cue.text) / max(cue.end - cue.start, 0.001)
        missing = {c for c in cue.text if c != "\n" and ord(c) not in glyphs}
        for bad, note in (
            (not cue.text, "空白"),
            (cue.start < previous or cue.end <= cue.start, "時間重疊或顛倒"),
            (cue.start not in starts and srt.stamp(cue.start) not in corrected, "開始時間不在原檔"),
            (len(lines) > MAX_LINES or max(map(len, lines)) > MAX_CHARS, "行數或字數過多"),
            (rate > MAX_RATE, f"每秒 {rate:.1f} 字"),
            (missing, f"缺字 {''.join(sorted(missing))}"),
        ):
            if bad:
                problems.append(f"#{n} {srt.stamp(cue.start)} {note}: {cue.text!r}")
        previous = cue.end
    return problems


def ass(cues, config, font, height):
    """libass sizes fonts by line height, so convert the configured em size."""
    style = config["roles"]["subtitle"]
    metrics = font["OS/2"]
    line = (metrics.usWinAscent + metrics.usWinDescent) / font["head"].unitsPerEm
    red, green, blue = (style["color"][i:i + 2] for i in (0, 2, 4))
    scale = height / config["reference_height"]

    def clock(value):
        cs = round(value * 100)
        return f"{cs // 360000}:{cs // 6000 % 60:02}:{cs // 100 % 60:02}.{cs % 100:02}"

    head = f"""[Script Info]
ScriptType: v4.00+
PlayResX: {round(height * 16 / 9)}
PlayResY: {height}
WrapStyle: 2
ScaledBorderAndShadow: yes

[V4+ Styles]
Format: Name,Fontname,Fontsize,PrimaryColour,OutlineColour,BackColour,Bold,BorderStyle,Outline,Shadow,Alignment,MarginL,MarginR,MarginV,Encoding
Style: Default,{config["family"]},{style["size"] * line * scale:.2f},&H00{blue}{green}{red},&H00000000,&H00000000,0,1,{style["outline"] * scale:.2f},0,2,60,60,{round(style["bottom"] * scale)},1

[Events]
Format: Layer,Start,End,Style,Text
"""
    return head + "".join(f"Dialogue: 0,{clock(c.start)},{clock(c.end)},Default,{c.text.replace(chr(10), chr(92) + 'N')}\n"
                          for c in cues)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("scene")
    parser.add_argument("--quality", choices=("Upscaled", "Source"), default="Upscaled")
    parser.add_argument("--encoder", default="libx264")
    parser.add_argument("--check-only", action="store_true")
    args = parser.parse_args()
    config = json.loads((ROOT / "config/typography.json").read_text("utf-8"))
    source = Path(config["font"])
    if hashlib.sha256(source.read_bytes()).hexdigest() != config["sha256"]:
        raise SystemExit("字型雜湊不符")
    font = TTFont(source)
    folder = args.game / f"Master_FMVs_{args.quality}"
    original = srt.parse((folder / f"subtitles/{args.scene}.en.srt").read_bytes())
    cues = srt.parse((ROOT / f"translations/zh-TW/subtitles/{args.scene}.zh-TW.srt").read_bytes())
    problems = check(cues, original, font, retimed(args.scene))
    print(f"{len(cues)} 則字幕，{len(problems)} 個問題")
    print("\n".join(problems))
    if args.check_only or problems:
        raise SystemExit(bool(problems))

    # Run inside build/p1 so the filter needs no escaped Windows paths.
    fonts = OUT / "fonts"
    fonts.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, fonts / source.name)
    (OUT / f"{args.scene}.ass").write_text(ass(cues, config, font, 1080), encoding="utf-8")
    quality = ["-cq", "19", "-preset", "p5"] if "nvenc" in args.encoder else ["-crf", "17", "-preset", "veryfast"]
    target = OUT / f"{args.scene}.zh-TW.mp4"
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-hide_banner", "-v", "info", "-stats_period", "20", "-y",
                    "-i", str(folder / f"{args.scene.upper()}.mp4"),
                    "-vf", f"ass={args.scene}.ass:fontsdir=fonts", "-map", "0:v:0", "-map", "0:a:0",
                    "-c:v", args.encoder, *quality, "-pix_fmt", "yuv420p", "-c:a", "copy",
                    "-movflags", "+faststart", target.name], cwd=OUT, check=True)
    print(target)


if __name__ == "__main__":
    main()
