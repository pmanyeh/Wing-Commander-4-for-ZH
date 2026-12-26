"""Translate the Alt+J controller dialogs in the build copy of the patch.

python tools/controller_ui.py    checks the text inside the DLL built last
"""
import csv
import ctypes
from ctypes import wintypes as w
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parent.parent
TABLE = ROOT / "translations/zh-TW/controllers.tsv"
SOURCE = ROOT / "references/wc4enh/wc4w_en"
RESOURCE = "joystick_config.rc"
FIELD = re.compile(r'^(\s*(IDS_\w+|(?:DEF)?PUSHBUTTON|GROUPBOX|CONTROL|[CLR]TEXT|CAPTION)\s+)"((?:[^"\r\n]|"")*)"', re.M)
MOUSE_BUTTONS = {"B1", "B2", "B3", "X1", "X2"}
# Upstream copies strings to a 64 character buffer, and these three to 12 with a number after them.
NUMBERED = {"IDS_BUTTON", "IDS_AXIS", "IDS_SWITCH"}


def translations():
    with TABLE.open(encoding="utf-8-sig") as f:
        rows = csv.reader(f, delimiter="\t")
        next(rows)
        table = {}
        for key, text in rows:
            if key in table or not text.strip() or '"' in text or len(text) >= (8 if key in NUMBERED else 64):
                raise SystemExit(f"controllers.tsv：請檢查 {key}")
            table[key] = text
        return table


def localize(src):
    table, used = translations(), set()

    def swap(m):
        key = m[2] if m[2].startswith("IDS_") else m[3]
        if key in MOUSE_BUTTONS or not re.search("[A-Za-z]", key):
            return m[0]
        if key not in table:
            raise SystemExit(f"controllers.tsv：缺少 {key}")
        used.add(key)
        return f'{m[1]}"{table[key]}"'

    text = FIELD.sub(swap, (SOURCE / RESOURCE).read_text("utf-16"))
    if unused := table.keys() - used:
        raise SystemExit(f"controllers.tsv：上游沒有 {unused}")
    old = 'FONT 8, "MS Shell Dlg", 400, 0, 0x1'
    if old not in text:
        raise SystemExit(f"{RESOURCE}：字型設定與預期不符")
    text = text.replace(old, 'FONT 9, "Microsoft JhengHei UI", 400, 0, 0x88')
    # "As:" has room for one Chinese character only.
    old = f'"{table["As:"]}",IDC_STATIC,15,34,12,8'
    if text.count(old) != 1:
        raise SystemExit(f"{RESOURCE}：用途欄位與預期不符")
    text = text.replace(old, old.replace("15,34,12,8", "9,34,19,8"))
    (src / RESOURCE).write_text(text, "utf-16")


def verify(dll):
    """Read the resources back without running any code in the DLL."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    user = ctypes.WinDLL("user32")
    kernel.LoadLibraryExW.argtypes, kernel.LoadLibraryExW.restype = [w.LPCWSTR, w.HANDLE, w.DWORD], w.HMODULE
    kernel.FreeLibrary.argtypes = [w.HMODULE]
    user.LoadStringW.argtypes = [w.HMODULE, w.UINT, w.LPWSTR, ctypes.c_int]
    module = kernel.LoadLibraryExW(str(dll.resolve()), None, 0x22)  # as a data file
    if not module:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        ids = dict(re.findall(r"#define\s+(IDS_\w+)\s+(\d+)", (SOURCE / "resource.h").read_text("cp1252")))
        data, buf, table = dll.read_bytes(), ctypes.create_unicode_buffer(64), translations()
        for key, text in table.items():
            if key.startswith("IDS_"):
                good = user.LoadStringW(module, int(ids[key]), buf, 64) and buf.value == text
            else:
                good = (text + "\0").encode("utf-16-le") in data
            if not good:
                raise SystemExit(f"{dll.name}：控制器設定的文字不符：{key}")
        print(f"控制器設定視窗：{len(table)} 項文字正確")
    finally:
        kernel.FreeLibrary(module)


if __name__ == "__main__":
    verify(ROOT / "build/patch/src/dwrap.dll")
