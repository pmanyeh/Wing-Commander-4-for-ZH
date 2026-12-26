"""Check the in-flight radio and menu translations and generate their C++ table.

python tools/flight.py "<WC4_Enhanced>"            check, and show progress
python tools/flight.py "<WC4_Enhanced>" --left     list untranslated radio lines
"""
import argparse
from collections import Counter
import csv
import json
from pathlib import Path
import re
import struct
import sys

from wc4res import Archive, chunks, cues, frames, shapes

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
TIPS = range(1675, 1723)  # Pliers on ships and weapons: no voice files, never shown
# Text between the missions: categories of gui.tsv that must match these records.
# Ship guns come from Gameflow.tre 45, ship and missile names from the program.
L, M = "Language.tre", "Wc4misc.tre"
GUI = {"簡報": [(L, 1744), (L, 1745)], "任務": [(L, 1744)], "星系": [(L, 1746)], "擊墜榜": [(L, 1751)],
       "武裝": [(L, 1752)], "名冊": [(L, 1753)], "飛行員": [(L, 1753)], "存檔": [(L, 1754)],
       "提示": [(L, 1755)], "廣播": [(M, 1)]}
# In flight: nav map, places, mission notes, instruments and the weapons in the cockpit.
FLIGHT = "導航", "地點", "訊息", "儀表", "座艙武器", "目標"
# What a target or a speaker is called: ships, stations, pilots. The missions are in these archives.
OBJECTS = [f"SPECIAL{n}.TRE" for n in range(1, 7)]
# Names in the program itself, from the loadout screen and the score of the virtual fight with Maniac.
PROGRAM = re.compile(rb"LOADOUT\.CPP\0(.*?)loadout1\0", re.S), {"BEK", "Captel", "Ungelenkt", "Torpille", "Sangsue"}  # German, French
CODE = re.compile(r"mis[sk]\w+|sc_\d+")  # movies and missions that follow, among the notes
# Unused missions, a developer's joke, and the login screen, which is typed letter by letter.
UNUSED = re.compile(r"Mission \d+|HEY LOOK MA! NO PANTS!")
SKIP = {"CDCD", "CALL"}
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
    radio, tips, menu, notice = {}, {}, set(), set()
    for entry in archive.entries:
        blob = archive.read(entry)
        if blob[:4] != b"FORM":
            continue
        for path, tag, _, body in chunks(blob):
            if tag != "ENGL":
                continue
            if entry.index in MENUS:  # a command letter, then the text
                # The two formulas, "F[n,m]+G[n,m]", are the answers to the starbase at Axius. Either one will do.
                menu |= {s[1:].decode("cp437") for s in body.split(b"\0") if len(s) > 2}
            elif path == ("LANG",) and (entry.index in RADIO or entry.index in TIPS):
                try:
                    lines = [text.strip() for _, text in cues(body) if text.strip()]
                except ValueError:
                    continue
                (tips if entry.index in TIPS else radio).update({(entry.index, i): text for i, text in enumerate(lines)})
    # The DVD version reads its notices from here, not from Language.tre 1743.
    archive = Archive(game / "Wc4misc.tre")
    for path, tag, _, body in chunks(archive.read(archive.entries[2])):
        if path == ("PLAQ", "TEXT") and tag == "ENGL":  # 51-byte records
            notice |= {body[i + 1:i + 51].split(b"\0")[0].decode("cp437") for i in range(0, len(body), 51)}
    return radio, tips, menu, notice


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


def gui(game):
    """{record: English strings}, normalized, for every record of GUI."""
    result = {}
    for name, index in {key for keys in GUI.values() for key in keys}:
        archive = Archive(game / name)
        found = result[name, index] = set()
        for path, tag, _, body in chunks(archive.read(archive.entries[index])):
            if (tag != "ENGL" and "ENGL" not in path) or SKIP & {tag, *path}:
                continue
            for text in body.split(b"\0"):
                # An id or a count can stand right before the text.
                match = re.search(rb"[A-Z<][ -~]*[A-Za-z][ -~]*$|bytes [ -~]+$", text)
                if match and len(match[0]) > 1 and not UNUSED.fullmatch(match[0].decode("cp437").strip()):
                    found.add(normalize(match[0].decode("cp437")))
    return result


def in_flight(game):
    """{category of FLIGHT: English texts}, without the values that the game fills in."""
    result = {name: set() for name in FLIGHT}

    def add(name, raw):
        text = re.sub(r"[ :]*%.*", "", raw.split(b"\0")[0].decode("cp437")).strip()
        if re.search(r"[A-Za-z]{2}|[A-Z]\.[A-Z]", text) and not CODE.fullmatch(text):
            result[name].add(text)

    def leaves(archive, entry):
        try:  # some entries only look like a FORM
            return list(chunks(archive.read(entry)))
        except ValueError:
            return []

    archive = Archive(game / "Language.tre")
    for path, tag, _, body in leaves(archive, archive.entries[1845]):
        if tag == "ENGL":
            for text in re.findall(rb"[ -~]{2,}", body):
                add("導航", text)
    for index in range(1763, 1845):
        for path, tag, _, body in leaves(archive, archive.entries[index]):
            if path == ("MISS", "MSGS") and tag == "ENGL":
                for text in body.split(b"\0"):
                    add("訊息", text)
    archive = Archive(game / "Missions.tre")
    for entry in archive.entries:
        for path, tag, _, body in leaves(archive, entry):
            if path == ("MISN",) and tag == "NAME":  # the name of a file can come first
                add("地點", re.sub(rb"(?s)^.*navdat-.", b"", body))
            elif path[:2] == ("MISN", "NAV") and tag in ("TEXT", "OBJT"):  # the simulator's own map
                for text in re.findall(rb"[ -~]{2,}", body):
                    add("導航", text)
            elif path == ("MISN",) and tag == "AREA":  # 49-byte records
                for i in range(0, len(body), 49):
                    add("地點", re.sub(rb"^\.", b"", body[i + 1:i + 49]))
            elif path[:3] == ("COCK", "SVGA", "HUD") and tag == "TEXT":
                # Part of the ship: an id and a name. Other lines: English, German, French and a place.
                size, start = (16, 1) if path[-1] == "DAMG" else (104, 6)
                for i in range(0, len(body), size):
                    add("儀表", body[i + start:i + size])
    archive = Archive(game / "Objects.tre")
    for entry in archive.entries:
        for path, tag, _, body in leaves(archive, entry):
            if path in (("REAL", "OBJT", "GUNS"), ("REAL", "OBJT", "MISL")) and tag == "DATA":
                add("座艙武器", body)
    for name in OBJECTS:
        archive = Archive(game / name)
        for entry in archive.entries:
            for path, tag, _, body in leaves(archive, entry):
                if path[-2:] == ("PROF", "RADI") and tag == "INFO":  # a working title and the name shown, 15 bytes each
                    add("目標", body[15:])
    return result


def power(game):
    """Where the letters E, W, S and D stand in the pictures of the power display.

    {(width, height): (background, ink, [(x, y, width, height)])}. Frame 0 is the
    panel. Each system then has two frames: selected, and locked with a box around
    the letter. The letter stays in its place, so the inside of the box is ours.
    """
    result = {}
    archive = Archive(game / "Missions.tre")
    for entry in archive.entries[1:8]:  # the seven cockpits
        parts = {(path, tag): body for path, tag, _, body in chunks(archive.read(entry))}
        records = parts[("COCK", "SVGA", "HUD"), "INST"]
        number = next(struct.unpack_from("<i", records, i + 38)[0] for i in range(0, len(records), 42)
                      if records[i] == 10)
        images = frames(shapes(parts[("COCK",), "SHAP"])[number])
        panel, boxes = images[0], []
        for system in range(4):
            locked = images[2 * system + 2]
            back = Counter(locked.values()).most_common(1)[0][0]
            top = min(y for _, y in locked)
            ink = Counter(v for (x, y), v in locked.items() if v != back and y < top + 13).most_common(1)[0][0]
            box = [p for p, v in locked.items() if v == ink]
            (left, right), (up, down) = ((min(a), max(a)) for a in zip(*box))
            inside = [(x, y) for x in range(left + 1, right) for y in range(up + 1, down)]
            edge = [(x, y) for x in range(left, right + 1) for y in range(up, down + 1) if (x, y) not in inside]
            if (len(images) != 9 or right - left not in (9, 10) or down - up != 10
                    or any(locked[p] != ink for p in edge) or any(panel[p] != back for p in edge)
                    or not {p for p in inside if locked[p] != back}
                    == {p for p in inside if panel[p] != back}
                    == {p for p in inside if images[2 * system + 1].get(p, back) != back}):
                raise SystemExit(f"座艙 {entry.index}：動力顯示幕的字母位置與預期不符")
            boxes.append((left + 1, up + 1, right - left - 1, down - up - 1))
        size = tuple(max(a) - min(a) + 1 for a in zip(*panel))
        if result.setdefault(size, (back, ink, boxes)) != (back, ink, boxes):
            raise SystemExit(f"座艙 {entry.index}：同尺寸的動力顯示幕有兩種圖")
    return result


def entries(game, config):
    radio, tips, menu, notice = originals(game)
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
    for row in table("pliers.tsv"):
        if tips.pop((int(row["編號"]), int(row["句"])), None) != row["原文"]:
            raise SystemExit(f"pliers.tsv {row['原文']!r}：原文與遊戲不符或重複")
        add("Gui", row["原文"], row["譯文"])
    if tips:
        raise SystemExit(f"pliers.tsv 缺少：{tips}")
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
    known, flight = gui(game), in_flight(game)
    left = {(name, normalize(text)) for name, texts in flight.items() for text in texts}
    targets = {normalize(row["原文"]) for row in table("gui.tsv") if row["類別"] == "目標"}
    pattern, foreign = PROGRAM
    code = (game / "wc4dvd.exe").read_bytes()
    program = {t.decode("cp850") for t in re.findall(rb"[ -~]{3,}", pattern.search(code)[1])} - foreign | {"Blair"}
    for row in table("gui.tsv"):
        if row["類別"] == "動力":  # drawn into a picture; see power()
            continue
        if row["類別"] in ("戰機", "飛彈", "計分") and row["原文"].encode() + b"\0" not in code:
            raise SystemExit(f"gui.tsv {row['原文']!r}：程式中沒有")
        program.discard(row["原文"])
        records = GUI.get(row["類別"])
        if records and not any(k.endswith(normalize(row["原文"])) for key in records for k in known[key]):
            raise SystemExit(f"gui.tsv {row['原文']!r}：遊戲中沒有")
        if row["類別"] in FLIGHT:
            if (row["類別"], normalize(row["原文"])) not in left:
                raise SystemExit(f"gui.tsv {row['原文']!r}：遊戲中沒有或重複")
            left.remove((row["類別"], normalize(row["原文"])))
        add("Gui", row["原文"], row["譯文"])
    # Most pilots and some ships are listed elsewhere.
    left = {(name, text) for name, text in left if name != "目標" or ("Gui", text) not in result}
    if left:
        raise SystemExit(f"gui.tsv 缺少：{sorted(left)}")
    if program:
        raise SystemExit(f"gui.tsv 缺少程式裡的名稱：{sorted(program)}")
    everything = tuple(key for group, key in result if group == "Gui" and key not in targets)
    for key, texts in known.items():
        left = {t for t in texts if not t.endswith(everything)}
        if left:
            raise SystemExit(f"gui.tsv 缺少 {key}：{left}")
    for row in table("radio_names.tsv"):
        add("Name", row["原文"], row["譯文"])
    for text in flight["目標"]:  # a speaker without an own translation
        zh = result.setdefault(("Name", normalize(text)), result["Gui", normalize(text)])
        for group in "Gui", "Name":  # the best enemy pilots; the game cuts the name to 10 letters first
            result.setdefault((group, normalize(text[:10] + " ACE")), zh + "王牌")
    return result, radio


def header(game, config, font_file):
    quote = json.dumps  # ASCII only: Chinese becomes \uXXXX
    radio, menu, panel = config["roles"]["radio"], config["roles"]["comm_menu"], config["radioPanel"]
    rows = "".join(f"    {{wc::flight::Group::{group}, {quote(en)}, L{quote(zh)}}},\n"
                   for (group, en), zh in sorted(entries(game, config)[0].items()))
    words = {row["原文"]: row["譯文"] for row in table("gui.tsv") if row["類別"] == "動力"}
    cmap = TTFont(config["font"]).getBestCmap()
    if list(words) != list("EWSD") or any(len(zh) != 1 or ord(zh) not in cmap for zh in words.values()):
        raise SystemExit("gui.tsv：「動力」要有 E、W、S、D 四項，各譯成一個字")
    art = "".join(f"    {{{w}, {h}, {back}, {ink}, {{{', '.join('{%d, %d, %d, %d}' % b for b in boxes)}}}}},\n"
                  for (w, h), (back, ink, boxes) in sorted(power(game).items()))
    return f"""#pragma once
#include "FlightText.h"
constexpr wchar_t flightFont[] = L{quote(font_file)};
constexpr wchar_t flightFamily[] = L{quote(config["family"])};
// Sizes are in units of the game's 640x480 cockpit.
constexpr float radioSize = {float(radio["size"])}f, radioOutline = {float(radio["outline"])}f;
constexpr float powerSize = {float(config["roles"]["power"]["size"])}f; // fits the box around a locked system
constexpr float menuSize = {float(menu["size"])}f, menuOutline = {float(menu["outline"])}f;
// Settings screens follow the height of the game's own font, up to screenMax.
constexpr float screenMax = {float(config["roles"]["screen"]["max"])}f, screenOutline = {float(config["roles"]["screen"]["outline"])}f;
constexpr float guiMin = {float(config["roles"]["screen"]["min"])}f; // Chinese is not readable below this
constexpr unsigned radioColor = 0x{radio["color"]}, menuFallback = 0x{menu["color"]};
constexpr unsigned radioPanel = 0x{panel["color"]};
constexpr float radioPanelOpacity = {float(panel["opacity"])}f;
constexpr wchar_t powerWords[] = L{quote("".join(words.values()))};
constexpr PowerArt powerArt[] = {{
{art}}};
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
