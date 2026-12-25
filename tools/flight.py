"""Check the in-flight radio and menu translations and generate their C++ table.

python tools/flight.py "<WC4_Enhanced>"            check, and show progress
python tools/flight.py "<WC4_Enhanced>" --left     list untranslated radio lines
"""
import argparse
import csv
import json
from pathlib import Path
import re
import sys

from wc4res import Archive, chunks, cues

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(1, str(ROOT / "references/pylib"))
from fontTools.ttLib import TTFont  # noqa: E402

DIR = ROOT / "translations/zh-TW"
MENUS = 1741, 1742  # Language.tre entries
# Text records behind the settings screens (Alt+O and main menu) and the defeat screen.
SCREENS = {"主選單": ("Language.tre", 1757), "設定": ("Language.tre", 1761), "戰敗": ("Wc4misc.tre", 3)}
# The other spoken entries are dialogue choices, the mechanic's hangar tips,
# and an older transcript of the movies. None of them is shown in flight.
RADIO = {*range(1605), *range(1723, 1741)}
KEY = re.compile(r"BKSP|TAB|SPACE|ENTER|CapsLock|F\d|(ALT|CTRL)-.")


def normalize(text):
    """Same rule as normalize() in src/text/FlightText.h."""
    return " ".join(re.sub(r"[A-Z]", lambda m: m[0].lower(), text).split())


def table(name):
    with (DIR / name).open(encoding="utf-8-sig", newline="") as stream:
        yield from csv.DictReader(stream, delimiter="\t", quoting=csv.QUOTE_NONE)


def spoken(text):
    """A leading "*Speaker:" replaces the profile's own name. The caption is what follows."""
    return re.sub(r"^\*[^:]*:", "", text).strip()


def originals(game):
    archive = Archive(game / "Language.tre")
    radio, menu, notice = {}, set(), set()
    for entry in archive.entries:
        blob = archive.read(entry)
        if blob[:4] != b"FORM":
            continue
        for path, tag, _, body in chunks(blob):
            if tag != "ENGL":
                continue
            if entry.index in MENUS:  # a command letter, then the text
                # 1742 also holds two formulas, "F[n,m]+G[n,m]". They are placeholders.
                menu |= {s[1:].decode("cp437") for s in body.split(b"\0") if len(s) > 2 and b"[" not in s}
            elif path == ("LANG",) and entry.index in RADIO:
                try:
                    lines = [text.strip() for _, text in cues(body) if text.strip()]
                except ValueError:
                    continue
                radio.update({(entry.index, i): text for i, text in enumerate(lines)})
    # The DVD version reads its notices from here, not from Language.tre 1743.
    archive = Archive(game / "Wc4misc.tre")
    for path, tag, _, body in chunks(archive.read(archive.entries[2])):
        if path == ("PLAQ", "TEXT") and tag == "ENGL":  # 51-byte records
            notice |= {body[i + 1:i + 51].split(b"\0")[0].decode("cp437") for i in range(0, len(body), 51)}
    return radio, menu, notice


def screens(game):
    """{(screen, text)}. Key names, numbers and formats stay as they are."""
    result = set()
    for screen, (name, index) in SCREENS.items():
        archive = Archive(game / name)
        size = body = None
        for path, tag, _, data in chunks(archive.read(archive.entries[index])):
            if path == ("LANG",) and tag == "INFO":
                size = data[0] + 1  # an id, then the text
            elif path == ("LANG",) and tag == "ENGL":
                body = data
        for i in range(0, len(body), size):
            text = body[i + 1:i + size].split(b"\0")[0].decode("cp437")
            if re.search(r"[A-Za-z]{2}", text) and not KEY.fullmatch(text):
                result.add((screen, text))
    return result


def entries(game, config):
    radio, menu, notice = originals(game)
    cmap = TTFont(config["font"]).getBestCmap()
    result = {}

    def add(group, en, zh):
        zh = zh.strip()
        if not zh or any(ord(c) not in cmap for c in zh):
            raise SystemExit(f"{group} {en!r}：缺譯文或字型缺字")
        if result.setdefault((group, normalize(en)), zh) != zh:
            raise SystemExit(f"{group} {en!r}：同一句原文有兩種譯文")

    for row in table("radio.tsv"):
        key = int(row["編號"]), int(row["句"])
        if radio.get(key) != row["原文"]:
            raise SystemExit(f"radio.tsv {key}：原文與遊戲不符")
        add("Radio", spoken(row["原文"]), row["譯文"])
    missing = {"選單": set(menu), "提示": set(notice)}
    for row in table("flight_ui.tsv"):
        if row["原文"] not in missing[row["類別"]]:
            raise SystemExit(f"flight_ui.tsv {row['原文']!r}：遊戲中沒有或重複")
        missing[row["類別"]].remove(row["原文"])
        add({"選單": "Menu", "提示": "Notice"}[row["類別"]], row["原文"], row["譯文"])
    if any(missing.values()):
        raise SystemExit(f"flight_ui.tsv 缺少：{missing}")
    wanted = screens(game)
    for row in table("screens.tsv"):
        if (row["類別"], row["原文"]) not in wanted:
            raise SystemExit(f"screens.tsv {row['原文']!r}：遊戲中沒有或重複")
        wanted.remove((row["類別"], row["原文"]))
        add("Screen", row["原文"], row["譯文"])
    if wanted:
        raise SystemExit(f"screens.tsv 缺少：{wanted}")
    for row in table("radio_names.tsv"):
        add("Name", row["原文"], row["譯文"])
    return result, radio


def header(game, config, font_file):
    quote = json.dumps  # ASCII only: Chinese becomes \uXXXX
    radio, menu, panel = config["roles"]["radio"], config["roles"]["comm_menu"], config["radioPanel"]
    rows = "".join(f"    {{wc::flight::Group::{group}, {quote(en)}, L{quote(zh)}}},\n"
                   for (group, en), zh in sorted(entries(game, config)[0].items()))
    return f"""#pragma once
#include "FlightText.h"
constexpr wchar_t flightFont[] = L{quote(font_file)};
constexpr wchar_t flightFamily[] = L{quote(config["family"])};
// Sizes are in units of the game's 640x480 cockpit.
constexpr float radioSize = {float(radio["size"])}f, radioOutline = {float(radio["outline"])}f;
constexpr float menuSize = {float(menu["size"])}f, menuOutline = {float(menu["outline"])}f;
// Settings screens follow the height of the game's own font, up to screenMax.
constexpr float screenMax = {float(config["roles"]["screen"]["max"])}f, screenOutline = {float(config["roles"]["screen"]["outline"])}f;
constexpr unsigned radioColor = 0x{radio["color"]}, menuFallback = 0x{menu["color"]};
constexpr unsigned radioPanel = 0x{panel["color"]};
constexpr float radioPanelOpacity = {float(panel["opacity"])}f;
constexpr wc::flight::Entry flightEntries[] = {{
{rows}}};
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("--left", action="store_true")
    args = parser.parse_args()
    done, radio = entries(args.game, json.loads((ROOT / "config/typography.json").read_text("utf-8")))
    unique = {}
    for (entry, _), text in radio.items():
        unique.setdefault(normalize(spoken(text)), (entry, text))
    count = sum(("Radio", k) in done for k in unique)
    print(f"通訊 {count}/{len(unique)} 句，選單與提示已全部翻譯")
    if args.left:
        for key, (entry, text) in unique.items():
            if ("Radio", key) not in done:
                print(entry, text, sep="\t")


if __name__ == "__main__":
    main()
