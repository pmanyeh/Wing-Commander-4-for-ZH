"""Print the controller presets of the enhancement patch, for the reference card.

python tools/controllers.py <WC4_Enhanced> [name filter]
"""
from pathlib import Path
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[1]
LAYERS = ["GUI", "NAV", "Space", "ReMap_1", "ReMap_2", "ReMap_3"]
HAT = ["Centre", "Up", "Up_Right", "Right", "Down_Right", "Down", "Down_Left", "Left", "Up_Left"]


def enum(name):
    text = (ROOT / "references/wc4enh/wc4w_en/input.h").read_text("latin-1")
    body = re.search(r"enum class " + name + r" \{(.*?)\};", text, re.S).group(1)
    return re.findall(r"^\s*(\w+),", re.sub(r"//.*", "", body), re.M)


def read(path):
    """Every binding as {layer: {control: action}}. Follows JOYSTICK::Profile_Load."""
    data = path.read_bytes()
    actions, axes = enum("WC4_ACTIONS"), enum("AXIS_TYPE")
    at = 0

    def take(count=1):
        nonlocal at
        values = struct.unpack_from(f"<{count}i", data, at)
        at += 4 * count
        return values if count > 1 else values[0]

    version = take()
    if version < 3:
        raise SystemExit(f"{path.name}: version {version}")
    take(2)  # game code, enabled
    found = {layer: {} for layer in LAYERS}
    for axis in range(take()):
        # Limits are 7 doubles, and the dead zone since version 4.
        at += 8 * (7 + (version >= 4))
        for layer in LAYERS:
            kind, reverse, low, high = take(4)
            if kind:
                found[layer][f"axis {axis}"] = axes[kind] + (" reversed" if reverse else "") + (
                    f" {actions[low]} / {actions[high]}" if low or high else "")
    buttons = take()
    for layer in LAYERS:
        for button in range(buttons):
            action = take()
            if action:
                found[layer][f"button {button}"] = actions[action]
    for switch in range(take()):
        positions = take()
        for layer in LAYERS:
            for position in range(positions):
                action = take()
                if action:
                    found[layer][f"hat {switch} {HAT[position] if positions == 9 else position}"] = actions[action]
    if at != len(data):
        raise SystemExit(f"{path.name}: {len(data) - at} bytes left")
    return version, buttons, found


if __name__ == "__main__":
    only = sys.argv[2] if len(sys.argv) > 2 else ""
    for path in sorted((Path(sys.argv[1]) / "controllers/presets").glob("*.joy")):
        if only.lower() in path.name.lower():
            version, buttons, found = read(path)
            print(f"\n{path.name}  v{version}, {buttons} buttons")
            for layer, items in found.items():
                if items:
                    print(f"  {layer}: " + ", ".join(f"{k}={v}" for k, v in items.items()))
