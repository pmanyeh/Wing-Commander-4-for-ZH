"""Check the dialogue choice translations and generate their C++ table.

python tools/choices.py "<WC4_Enhanced>"    check, and list what is still English
"""
import argparse
import csv
import json
from pathlib import Path
import sys

from wc4res import Archive, chunks, packets

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(1, str(ROOT / "references/pylib"))
from fontTools.ttLib import TTFont  # noqa: E402


def originals(game):
    archive = Archive(game / "Gameflow.tre")
    return {(slot, path[0]): body.rstrip(b"\0").decode("cp437")
            for slot, packet in packets(archive.read(archive.entries[3]))
            for path, tag, _, body in chunks(packet) if tag == "ENGL"}


def choices(game, config):
    """Return {English: Chinese}. The game matches by text, so one text needs one translation."""
    source, result, done = originals(game), {}, set()
    cmap = TTFont(config["font"]).getBestCmap()
    with (ROOT / "translations/zh-TW/choices.tsv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            key, en, zh = (int(row["編號"]), row["分支"]), row["原文"], row["譯文"].strip()
            if source.get(key) != en or key in done:
                raise SystemExit(f"choices.tsv {key}：原文與遊戲不符或重複")
            if not zh or any(ord(c) not in cmap for c in zh):
                raise SystemExit(f"choices.tsv {key}：缺譯文或字型缺字")
            if result.setdefault(en, zh) != zh:
                raise SystemExit(f"choices.tsv：同一句原文有兩種譯文：{en}")
            done.add(key)
    return result, {k: v for k, v in source.items() if k not in done}


def header(game, config, font_file):
    quote = json.dumps  # ASCII only: Chinese becomes \uXXXX
    style, colors = config["roles"]["choice"], config["choiceColors"]
    rows = "".join(f"    {{{quote(en)}, L{quote(zh)}}},\n" for en, zh in choices(game, config)[0].items())
    return f"""#pragma once
constexpr wchar_t choiceFont[] = L{quote(font_file)};
constexpr wchar_t choiceFamily[] = L{quote(config["family"])};
constexpr float referenceHeight = {float(config["reference_height"])}f;
constexpr float choiceSize = {float(style["size"])}f, choiceOutline = {float(style["outline"])}f;
constexpr unsigned choiceAvailable = 0x{colors["available"]}, choiceSelected = 0x{colors["selected"]};
constexpr unsigned choiceUnavailable = 0x{colors["unavailable"]};
constexpr struct {{ const char* en; const wchar_t* zh; }} movieChoices[] = {{
{rows}}};
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    done, left = choices(parser.parse_args().game, json.loads((ROOT / "config/typography.json").read_text("utf-8")))
    print(f"已譯 {len(done)} 句，未譯 {len(left)} 句")
    for (slot, side), text in left.items():
        print(slot, side, text, sep="\t")


if __name__ == "__main__":
    main()
