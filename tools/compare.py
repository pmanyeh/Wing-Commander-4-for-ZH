"""Compare the GOG and Steam installs file by file. Read-only.

python tools/compare.py --gog "<install>" --steam "<install>"
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import csv
import hashlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def scan(root):
    return {p.relative_to(root).as_posix().lower(): p for p in root.rglob("*") if p.is_file()}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--gog", type=Path, required=True)
    parser.add_argument("--steam", type=Path, required=True)
    args = parser.parse_args()
    sides = scan(args.gog), scan(args.steam)
    counts = {}
    with ThreadPoolExecutor(4) as pool, (ROOT / "reports/inventory.csv").open("w", encoding="utf-8-sig", newline="") as out:
        hashes = [dict(zip(s, pool.map(digest, s.values()))) for s in sides]
        writer = csv.writer(out)
        writer.writerow(["path", "status", "gog_size", "steam_size", "gog_sha256", "steam_sha256"])
        for key in sorted(set(sides[0]) | set(sides[1])):
            found = [s.get(key) for s in sides]
            sums = [h.get(key, "") for h in hashes]
            status = ("gog_only" if not found[1] else "steam_only" if not found[0]
                      else "same" if sums[0] == sums[1] else "different")
            counts[status] = counts.get(status, 0) + 1
            writer.writerow([key, status, *(f.stat().st_size if f else "" for f in found), *sums])
            if status == "different":
                print("different", key)
    print(counts)


if __name__ == "__main__":
    main()
