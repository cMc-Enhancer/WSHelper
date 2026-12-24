"""Check the recorded status scans at every initial 1 ms offset of a 350 ms polling loop."""
import argparse
import csv
from itertools import groupby
from pathlib import Path

FOLDER = Path(__file__).resolve().parents[1] / "回放验证" / "状态栏"
INTERVAL = 350


def runs(samples, skill):
    for found, group in groupby(samples, key=lambda pair: skill in pair[1]):
        if not found:
            yield [index for index, icons in group]


def check(clip, path, fps, n, expected):
    with path.open(encoding="utf-8-sig", newline="") as file:
        rows = list(csv.DictReader(file))
    if len(rows) != n:
        raise AssertionError(f"{clip}: expected {n} source frames, got {len(rows)}")
    tiles = []
    for i, row in enumerate(rows):
        if int(row["sample"]) != i or row["valid"] != "1" or row["cooldowns"].strip():
            raise AssertionError(f"{clip}: invalid sample or false cooldown at frame {i}")
        tiles.append(set(s.split(":")[0] for s in row["buffs"].split()))
    for skill, events in expected.items():
        gaps = list(runs(enumerate(tiles), skill))
        errors = []
        for phase in range(INTERVAL):
            indices = (round(t * fps / 1000) for t in range(phase, int(n * 1000 / fps), INTERVAL))
            sample = ((i, tiles[i]) for i in indices if i < n)
            detected = [group[2] / fps for group in runs(sample, skill) if len(group) >= 3]
            if len(detected) != len(events) or any(abs(t-base)>1.25 for t,base in zip(detected, events)):
                errors.append(phase)
        print(f"{clip}, {skill}: present on {n-sum(map(len, gaps))}/{n} frames, "
              f"{len(errors)}/{INTERVAL} phase errors")
        if errors:
            raise AssertionError(f"first unexpected phases: {errors[:10]}")
    print(f"{clip}: valid HUD on {n} frames, zero recognized cooldowns")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--lion", type=Path, default=FOLDER/"实录-狮子王.csv")
    parser.add_argument("--dragon", type=Path, default=FOLDER/"实录-黑龙.csv")
    opts = parser.parse_args()
    dispels = (620/30, 2239/30)
    check("Lion", opts.lion, 30, 2340, {
        "0001005": (), "4211005": (), "4101004": dispels, "4201002": dispels, "2321000": dispels,
    })
    check("Dragon", opts.dragon, 60, 1172, {s: () for s in (
        "3121002", "1301004", "1121002", "1301007", "4101004", "2321000", "0001005", "1320006",
    )})


if __name__ == "__main__":
    main()
