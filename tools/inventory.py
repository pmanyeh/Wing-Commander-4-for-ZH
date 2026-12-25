"""List every translatable English text in the game. Read-only.

python tools/inventory.py "<WC4_Enhanced>"
Full text goes to build/p0/texts.jsonl (local only), counts to reports/texts.csv.
"""
import argparse
from collections import defaultdict
import csv
import json
from pathlib import Path
import re

import srt
from wc4res import Archive, chunks, cues, packets

ROOT = Path(__file__).resolve().parents[1]


def strings(payload):
    """Printable CP437 runs in a chunk made of NUL-terminated or fixed-width fields."""
    for m in re.finditer(rb"[\x20-\x7e\x80-\xa8]{2,}", payload):
        text = m.group().decode("cp437").strip()
        if re.search(r"[A-Za-z]{2}", text):
            yield m.start(), text


def kind(path, tag, body):
    """Name the group a chunk belongs to, or None when it holds no English text."""
    if path == ("LANG",) and tag == "ENGL":
        try:
            cues(body)
            return "通訊與劇情字幕"
        except ValueError:
            return "選單與設定"
    if path[0] == "LANG" and tag == "ENGL":
        return "系統與終端機"
    if path[0] == "ASKS" and tag == "ENGL":
        return "通訊選單"
    if path[0] == "PLAQ" and tag == "ENGL":
        return "飛行提示"
    if path[0] == "MISS" and tag == "ENGL":
        return "任務目標"
    if path[0] == "STRT" and tag == "ENGL" or "ENGL" in path and tag in ("MISN", "TITL"):
        return "任務簡報"
    if path[0] == "PILT" and ("ENGL" in path or tag in ("ENGL", "NAME", "CALL")):
        return "飛行員檔案"
    if tag == "ENGL" and re.fullmatch(r"\d{4}", path[0]):
        return "艦內提示"
    if "ENGL" in path:
        return "場景提示"
    if path[0] == "LOAD" and tag == "ENGL":
        return "武裝配置"
    if path[0] == "CRED" and tag in ("CRED", "TEXT"):
        return "製作名單"
    if path[0] == "MISN" and tag in ("TEXT", "OBJT") and "NAV" in "".join(path):
        return "導航圖"
    if path[0] == "MISN" and tag in ("AREA", "NAME"):
        return "任務地點名稱"
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    args = parser.parse_args()
    rows, bad = [], []
    for path in sorted(p for p in args.game.iterdir() if p.suffix.lower() == ".tre"):
        if path.name.upper().startswith(("MOVIES", "MUSIC")):
            continue
        archive = Archive(path)
        for entry in archive.entries:
            blob = archive.read(entry)
            if blob[:4] != b"FORM":
                continue
            try:
                leaves = list(chunks(blob))
            except ValueError as error:
                bad.append(f"{path.name}#{entry.index}: {error}")
                continue
            for number, (where, tag, _, body) in enumerate(leaves):
                group = kind(where, tag, body)
                if not group:
                    continue
                found = cues(body) if group == "通訊與劇情字幕" else strings(body)
                for position, text in found:
                    if text.strip():
                        rows.append(dict(group=group, archive=path.name.upper(), entry=entry.index,
                                         hash=f"{entry.hash or 0:08x}", chunk=number,
                                         path="/".join(where + (tag,)), at=position, text=text.strip()))
    gameflow = Archive(next(p for p in args.game.iterdir() if p.name.lower() == "gameflow.tre"))
    for slot, body in packets(gameflow.read(gameflow.entries[3])):
        for number, (where, tag, _, text) in enumerate(chunks(body)):
            if tag == "ENGL":
                rows.append(dict(group="對話選項", archive="GAMEFLOW.TRE", entry=3, hash="", chunk=number,
                                 path="/".join(where + (tag,)), at=slot, text=text.rstrip(b"\0").decode("cp437")))
    folder = args.game / "Master_FMVs_Upscaled/subtitles"
    for path in sorted(folder.glob("*.en.srt")):
        for n, cue in enumerate(srt.parse(path.read_bytes())):
            if cue.text:
                rows.append(dict(group="影片字幕", archive="SRT", entry=path.name, hash="", chunk=n,
                                 path="", at=round(cue.start * 1000), text=cue.text.replace("\n", " ")))
    out = ROOT / "build/p0"
    out.mkdir(parents=True, exist_ok=True)
    with (out / "texts.jsonl").open("w", encoding="utf-8", newline="\n") as stream:
        for row in rows:
            stream.write(json.dumps(row, ensure_ascii=False) + "\n")
    norm = lambda t: re.sub(r"\W+", " ", t).lower().strip()  # noqa: E731
    movie = {norm(r["text"]) for r in rows if r["group"] == "影片字幕"}
    groups = defaultdict(list)
    for row in rows:
        groups[row["group"]].append(row["text"])
    with (ROOT / "reports/texts.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["類別", "筆數", "不重複", "不重複字數", "其中與影片字幕相同"])
        for name, texts in sorted(groups.items(), key=lambda g: -len(g[1])):
            unique = {norm(t): t for t in texts}
            line = [name, len(texts), len(unique), sum(len(t.split()) for t in unique.values()),
                    len(set(unique) & movie) if name != "影片字幕" else ""]
            writer.writerow(line)
            print(*line, sep="\t")
    print(len(bad), "unparsed", bad[:12])


if __name__ == "__main__":
    main()
