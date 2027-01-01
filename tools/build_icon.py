"""Rebuild the Windows and Mac icons from the SVG files. Needs Microsoft Edge and Pillow.

The normal launcher builds use the checked-in icons. --mac leaves the Windows one alone.
"""
from io import BytesIO
from pathlib import Path
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory
import time

from PIL import Image

SRC = Path(__file__).resolve().parents[1] / "src/launcher"
EDGE = Path("C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe")


def render(name, scale, folder):
    """Edge refuses very small windows, so draw large and reduce."""
    page, shot = Path(folder) / f"{name}.html", Path(folder) / f"{name}.png"
    svg = (SRC / f"{name}.svg").read_text("utf8")
    page.write_text(f"<style>*{{margin:0}}svg{{width:{scale}px;height:{scale}px;display:block}}</style>{svg}", "utf8")
    subprocess.run([EDGE, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--default-background-color=00000000",
                    f"--user-data-dir={Path(folder) / name}", f"--window-size={scale},{scale}", f"--screenshot={shot}",
                    page.as_uri()], check=True, capture_output=True)
    for _ in range(100):  # Edge may return before the picture is written
        if shot.exists() and shot.stat().st_size:
            break
        time.sleep(0.2)
    time.sleep(0.5)
    with Image.open(shot) as image:
        return image.convert("RGBA")


def write_mac(art):
    """An .icns is a list of PNG files. These types cover 16 to 512 points at both scales."""
    chunks = b""
    for kind, size in ((b"icp4", 16), (b"icp5", 32), (b"icp6", 64), (b"ic07", 128), (b"ic08", 256), (b"ic09", 512),
                       (b"ic10", 1024), (b"ic11", 32), (b"ic12", 64), (b"ic13", 256), (b"ic14", 512)):
        name = "WC4-ZH-16" if size == 16 else "WC4-ZH-small" if size < 48 else "WC4-ZH"
        out = BytesIO()
        art[name].resize((size, size), Image.LANCZOS).save(out, "PNG")
        chunks += kind + struct.pack(">I", len(out.getvalue()) + 8) + out.getvalue()
    (SRC.parent / "mac/WC4-ZH.icns").write_bytes(b"icns" + struct.pack(">I", len(chunks) + 8) + chunks)


def main():
    with TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        art = {name: render(name, 1024, folder) for name in ("WC4-ZH-16", "WC4-ZH-small", "WC4-ZH")}
    write_mac(art)
    if "--mac" in sys.argv:
        return
    sizes = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
    data = []
    for size in sizes:
        name = "WC4-ZH-16" if size == 16 else "WC4-ZH-small" if size < 48 else "WC4-ZH"
        image = art[name].resize((size, size), Image.LANCZOS)
        out = BytesIO()
        if size >= 96:
            image.save(out, "PNG")
        else:
            # Classic bitmap: header, bottom-up BGRA rows, then an unused AND mask.
            out.write(struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, size * size * 4, 0, 0, 0, 0))
            out.write(image.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA"))
            out.write(bytes((size + 31) // 32 * 4 * size))
        data.append(out.getvalue())
    offset = 6 + 16 * len(sizes)
    header = struct.pack("<HHH", 0, 1, len(sizes))
    for size, item in zip(sizes, data):
        header += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(item), offset)
        offset += len(item)
    (SRC / "WC4-ZH.ico").write_bytes(header + b"".join(data))


if __name__ == "__main__":
    main()
