"""SRT reading and writing. The stock files end lines with CR CR LF or lone CR."""
from collections import namedtuple
import re

Cue = namedtuple("Cue", "start end text")
STAMP = re.compile(r"(\d+):(\d\d):(\d\d)[,.](\d{3})")


def seconds(stamp):
    h, m, s, ms = map(int, STAMP.fullmatch(stamp.strip()).groups())
    return h * 3600 + m * 60 + s + ms / 1000


def stamp(value):
    ms = round(value * 1000)
    return f"{ms // 3600000:02}:{ms // 60000 % 60:02}:{ms // 1000 % 60:02},{ms % 1000:03}"


def parse(data):
    text = data.decode("utf-8-sig")
    lines = [s.strip() for s in re.split(r"\r*\n|\r+", text)]
    marks = [i for i, s in enumerate(lines) if "-->" in s]
    result = []
    for i, following in zip(marks, marks[1:] + [len(lines) + 1]):
        start, end = lines[i].split("-->")
        body = [s for s in lines[i + 1:following - 1] if s]
        result.append(Cue(seconds(start), seconds(end), "\n".join(body)))
    return result


def dump(cues):
    return "".join(f"{n}\n{stamp(c.start)} --> {stamp(c.end)}\n{c.text}\n\n" for n, c in enumerate(cues, 1))
