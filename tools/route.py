"""Join translated scenes into one MP4, following one path through the choices.

python tools/route.py "<WC4_Enhanced>" bar-help sc_0010b sc_0010d sc_0010f:123.34
A scene may carry an end time in seconds. The game directory is only read.
"""
import argparse
import json
from pathlib import Path
import shutil
import subprocess

import movie_test as mt
import srt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("name")
    parser.add_argument("scenes", nargs="+")
    args = parser.parse_args()
    config = json.loads((mt.ROOT / "config/typography.json").read_text("utf-8"))
    source = Path(config["font"])
    font = mt.TTFont(source)
    (mt.OUT / "fonts").mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, mt.OUT / "fonts" / source.name)
    folder = args.game / "Master_FMVs_Upscaled"
    inputs, filters, joined, last = [], [], "", len(args.scenes) - 1
    for i, item in enumerate(args.scenes):
        scene, _, end = item.partition(":")
        cues = srt.parse((mt.ROOT / f"translations/zh-TW/subtitles/{scene}.zh-TW.srt").read_bytes())
        problems = mt.check(cues, srt.parse((folder / f"subtitles/{scene}.en.srt").read_bytes()), font, mt.retimed(scene))
        if problems:
            raise SystemExit("\n".join(problems))
        (mt.OUT / f"{scene}.ass").write_text(mt.ass(cues, config, font, 1080), encoding="utf-8")
        inputs += (["-t", end] if end else []) + ["-i", str(folder / f"{scene.upper()}.mp4")]
        fade = f",fade=t=out:st={float(end) - 1}:d=1" if end and i == last else ""
        quiet = f",afade=t=out:st={float(end) - 1}:d=1" if end and i == last else ""
        filters.append(f"[{i}:v:0]ass={scene}.ass:fontsdir=fonts{fade}[v{i}];[{i}:a:0]anull{quiet}[a{i}]")
        joined += f"[v{i}][a{i}]"
    filters.append(f"{joined}concat=n={last + 1}:v=1:a=1[v][a]")
    target = mt.OUT / f"{args.name}.zh-TW.mp4"
    subprocess.run([mt.imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-hide_banner", "-v", "error", "-y", *inputs,
                    "-filter_complex", ";".join(filters), "-map", "[v]", "-map", "[a]",
                    "-c:v", "libx264", "-crf", "17", "-preset", "veryfast", "-pix_fmt", "yuv420p",
                    "-c:a", "aac", "-b:a", "224k", "-movflags", "+faststart", target.name], cwd=mt.OUT, check=True)
    print(target)


if __name__ == "__main__":
    main()
