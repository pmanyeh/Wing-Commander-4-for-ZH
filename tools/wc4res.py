"""Read-only parsers for Wing Commander IV resources (XTRE archives, IFF, LANG)."""
from collections import namedtuple
from pathlib import Path
import re
import struct

Entry = namedtuple("Entry", "index offset size flag hash name end")
FLAGS = {0: "raw", 0x80: "lzw", 0xC0: "refpack"}
LANGUAGES = ("ENGL", "GERM", "FREN")


def name_hash(name):
    """Archive v1 name hash, from wc4dvd.exe 0x48BD30. Names are upper case."""
    data = name.encode("latin1")
    if not data:
        return 0
    value = data[0] << 8
    for i, c in enumerate(data[1:]):
        value = (value + (value >> 4) * c + i) & 0xFFFFFFFF
    return value


def refpack(data, size):
    """EA RefPack body without the usual header."""
    out, i = bytearray(), 0
    while len(out) < size:
        a = data[i]
        if a < 0x80:
            b = data[i + 1]
            i += 2
            literal, count, back = a & 3, ((a & 0x1C) >> 2) + 3, ((a & 0x60) << 3) + b + 1
        elif a < 0xC0:
            b, c = data[i + 1:i + 3]
            i += 3
            literal, count, back = b >> 6, (a & 0x3F) + 4, ((b & 0x3F) << 8) + c + 1
        elif a < 0xE0:
            b, c, d = data[i + 1:i + 4]
            i += 4
            literal, count = a & 3, ((a & 0x0C) << 6) + d + 5
            back = ((a & 0x10) << 12) + (b << 8) + c + 1
        else:
            i += 1
            literal, count, back = (((a & 0x1F) + 1) * 4 if a < 0xFC else a & 3), 0, 0
        out += data[i:i + literal]
        i += literal
        if count:
            if back > len(out):
                raise ValueError("RefPack reference before start")
            for _ in range(count):
                out.append(out[-back])
        if a >= 0xFC:
            break
    return bytes(out)


def lzw(data):
    """LSB-first LZW, 9 to 12 bits. 256 clears the table, 257 ends."""
    bits = have = i = 0
    width, table, previous, out = 9, None, None, bytearray()
    while True:
        while have < width:
            if i >= len(data):
                raise ValueError("LZW stream has no end code")
            bits |= data[i] << have
            have += 8
            i += 1
        code = bits & ((1 << width) - 1)
        bits >>= width
        have -= width
        if code == 256:
            table = [bytes([n]) for n in range(256)] + [b"", b""]
            width, previous = 9, None
            continue
        if code == 257:
            return bytes(out)
        if previous is None:
            entry = table[code]
        else:
            if code > len(table):
                raise ValueError("Invalid LZW code")
            entry = table[code] if code < len(table) else previous + previous[:1]
            table.append(previous + entry[:1])
        out += entry
        previous = entry
        if len(table) >= 1 << width and width < 12:
            width += 1


class Archive:
    def __init__(self, path):
        self.path = Path(path)
        self.data = data = self.path.read_bytes()
        magic, version, hashes, names, table, end = struct.unpack_from("<4s5I", data)
        if magic != b"XTRE" or version != 1:
            raise ValueError(f"Not an XTRE v1 archive: {path}")
        # Colliding hashes point into the name list, everything else to the table.
        known, i = {}, names
        while i < table:
            n = data[i]
            known[struct.unpack_from("<I", data, i + 1 + n)[0]] = data[i + 1:i + 1 + n].rstrip(b"\0").decode("latin1")
            i += n + 5
        owner = {}
        for i in range(hashes, names, 8):
            value, target = struct.unpack_from("<2I", data, i)
            if target != 0xFFFFFFFF and target >= table:
                owner[target] = value
        rows = [(i, *struct.unpack_from("<2I", data, i)) for i in range(table, end, 8)]
        starts = sorted({r[1] for r in rows}) + [len(data)]
        following = dict(zip(starts, starts[1:]))
        self.entries = []
        for n, (at, offset, size) in enumerate(rows):
            name = known.get(at)
            value = owner.get(at, name_hash(name) if name else None)
            self.entries.append(Entry(n, offset, size & 0x3FFFFFFF, size >> 30 << 6, value, name, following[offset]))

    def read(self, entry):
        blob = self.data[entry.offset:entry.end]
        if entry.flag == 0:
            blob = blob[:entry.size]
        elif entry.flag == 0x80:
            blob = lzw(blob)
        elif entry.flag == 0xC0:
            blob = refpack(blob, entry.size)
        else:
            raise ValueError(f"Unknown compression {entry.flag:#x}")
        if len(blob) != entry.size:
            raise ValueError(f"{self.path.name} #{entry.index}: {len(blob)} bytes, expected {entry.size}")
        return blob


def shapes(data):
    """{number: VFX shape} of a cockpit's SHAP chunk."""
    result, at = {}, 0
    while at < len(data):
        number, size = struct.unpack_from("<2I", data, at)
        result[number] = data[at + 8:at + 8 + size]
        at += 8 + size
    return result


def frames(shape):
    """The pictures of a VFX shape, each as {(x, y): palette index}."""
    return [_frame(shape, i) for i in range(struct.unpack_from("<I", shape, 4)[0])]


def _frame(shape, index):
    """0 ends a row, 1 skips, odd numbers copy and even ones repeat a pixel."""
    offset, = struct.unpack_from("<I", shape, 8 + 8 * index)
    left, top, right, bottom = struct.unpack_from("<4i", shape, offset + 8)
    at, pixels = offset + 24, {}
    if right < left or bottom < top:
        return pixels
    for y in range(top, bottom + 1):
        x = left
        while code := shape[at]:
            at += 1
            if code == 1:
                x += shape[at]
                at += 1
                continue
            count = code >> 1
            row = shape[at:at + count] if code & 1 else shape[at:at + 1] * count
            at += len(row) if code & 1 else 1
            pixels.update(((x + i, y), value) for i, value in enumerate(row))
            x += count
        at += 1
    return pixels


def _chunk_at(data, at, end):
    """True when a tag with a fitting size starts here. Short tags are NUL-padded."""
    return (at + 8 <= end and re.fullmatch(rb"[ -~]{1,4}\0*", data[at:at + 4]) is not None
            and at + 8 + struct.unpack_from(">I", data, at + 4)[0] <= end)


def chunks(data, start=0, end=None, path=()):
    """Yield (path, tag, offset, payload) for each leaf of an IFF tree."""
    end = len(data) if end is None else end
    while start + 8 <= end:
        if not _chunk_at(data, start, end):
            raise ValueError(f"Bad IFF chunk {data[start:start + 4]!r} at {start:#x}")
        tag = data[start:start + 4].rstrip(b"\0").decode("latin1")
        size, = struct.unpack_from(">I", data, start + 4)
        if tag in ("FORM", "CAT ", "LIST"):
            kind = data[start + 8:start + 12].rstrip(b"\0").decode("latin1")
            yield from chunks(data, start + 12, start + 8 + size, path + (kind,))
        else:
            yield path, tag, start + 8, data[start + 8:start + 8 + size]
        start += 8 + size
        # Most odd chunks are padded, but Origin's packer left some unpadded.
        if size & 1 and not (_chunk_at(data, start, end) and data[start:start + 1] != b"\0"):
            start += 1


def cues(payload):
    """LANG body: little-endian u32 time, u8 length including NUL, CP437 text."""
    result, i = [], 0
    while i < len(payload):
        time, size = struct.unpack_from("<IB", payload, i)
        raw = payload[i + 5:i + 5 + size]
        if len(raw) != size or not raw.endswith(b"\0"):
            raise ValueError(f"Bad cue at {i:#x}")
        result.append((time, raw[:-1].decode("cp437")))
        i += 5 + size
    return result


def packets(data):
    """Yield (slot, payload) from a packet file such as the choices in Gameflow.tre #3."""
    size, = struct.unpack_from("<I", data)
    first = struct.unpack_from("<I", data, 4)[0] & 0xFFFFFF
    table = []
    for i in range(4, first, 4):
        if data[i:i + 4] == b"PAKT":
            break
        table.append(struct.unpack_from("<I", data, i)[0])
    offsets = [n & 0xFFFFFF for n in table] + [size]
    for slot, value in enumerate(table):
        body = data[offsets[slot]:offsets[slot + 1]]
        if value >> 24 == 0x40 and body:
            yield slot, refpack(body[4:], struct.unpack_from("<I", body)[0])
