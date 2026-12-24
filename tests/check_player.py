"""Compare completed tracking logs to manual points in the supplied 60 fps clip."""
from bisect import bisect_right
from collections import Counter
import csv
from pathlib import Path
from statistics import median
import sys


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def check(path):
    points = rows(Path(__file__).with_name("player_points.csv"))
    samples = rows(path)
    frames = [int(s["frame"]) for s in samples]
    if len(frames) < 2 or frames != list(range(frames[0], 1172, frames[1] - frames[0])):
        raise ValueError("Expected a complete, regularly sampled 1172-frame clip")
    visible = {"Name", "Map", "Brief"}
    errors = []
    misses = []
    for point in points:
        frame = int(point["frame"])
        # The viewer sees the last analyzed frame until a new one is ready.
        index = bisect_right(frames, frame) - 1
        if index < 0 or samples[index]["source"] not in visible:
            misses.append(frame)
            continue
        hit = samples[index]
        x = int(point["bodyX"]) - int(hit["nameX"])
        y = int(point["bodyY"]) - (int(hit["nameY"]) - 56)
        errors.append((abs(x), abs(y)))
        if not (-43 <= x < 43 and -47 <= y < 47):
            misses.append(frame)
    print(path, dict(Counter(s["source"] for s in samples)))
    print("Inside default frame: {}/{}. Missed frames: {}".format(
        len(points) - len(misses), len(points), misses))
    if errors:
        print("Absolute pixel error (x, y), median / max:",
              tuple(map(median, zip(*errors))), tuple(map(max, zip(*errors))))
    return not misses


if __name__ == "__main__":
    paths = [Path(p) for p in sys.argv[1:]]
    if not paths:
        paths = [Path(__file__).resolve().parent.parent / "回放验证" / "角色定位逐次扫描.csv"]
    ok = [check(path) for path in paths]
    sys.exit(0 if all(ok) else 1)
