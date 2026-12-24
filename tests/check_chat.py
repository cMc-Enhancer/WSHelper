"""Replay two user-provided recordings with every possible scan offset."""
import csv
import subprocess
import sys
import tempfile
from pathlib import Path

from replay_bandicam import cv2, grid, np

base = Path(__file__).resolve().parents[1]


def crops(path, lion):
    capture = cv2.VideoCapture(str(path))
    actual = tuple(round(capture.get(n)) for n in (3, 4, 5))
    expected = (1280, 720, 30) if lion else (2264, 1372, 60)
    if actual != expected:
        raise ValueError(f'{path}: expected {expected}, got {actual}')
    frames = []
    try:
        while True:
            ok, frame = capture.read()
            if not ok:
                break
            if lion:
                region = frame[547:651, 3:195].copy()
            else:
                region = cv2.remap(frame[1076:1256, 230:550], *grid, cv2.INTER_LANCZOS4)
            frames.append(region)
    finally:
        capture.release()
    if len(frames) != (2340 if lion else 1172):
        raise ValueError('Use the original untrimmed recording')
    return frames


def check(path, lion, report):
    fps, step = (30, 11) if lion else (60, 21)
    # Visual onsets in the two source clips. Existing rows at frame 0
    # are combined once and are not counted as new applications.
    truth = [(1802, '123')] if lion else [
        (0, '122 120 121'), (201, '120'), (434, '128'), (978, '121'), (1058, '122')]
    frames = crops(path, lion)
    with tempfile.TemporaryDirectory(dir=base/'.replay') as folder:
        for phase in range(step):
            command = [str(base/'.replay/ChatReplay.exe'), folder, str(fps), 'all']
            with subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE) as process:
                for n in range(phase, len(frames)):
                    if (n-phase) % step == 0:
                        buffer = cv2.cvtColor(frames[n], cv2.COLOR_BGR2BGRA).tobytes()
                    process.stdin.write(buffer)
                process.stdin.close()
                status = process.stdout.read().decode('utf-8', errors='replace').strip()
                if process.wait():
                    raise RuntimeError(status)
            with (Path(folder)/'rows.csv').open(encoding='utf-8-sig') as f:
                events = [(phase+int(r['frame']), r['new']) for r in csv.DictReader(f) if r['new']]
            if len(events) != len(truth):
                raise AssertionError(f'{path}, phase {phase}: {events}')
            for (start, expected), (detected, actual) in zip(truth, events):
                if expected != actual or not (0 <= detected-start < step):
                    raise AssertionError(f'{path}, phase {phase}: {events}')
                report.writerow(['狮子王' if lion else '黑龙', phase, fps, start, detected, actual,
                                 round((detected-start)*1000/fps, 1)])
    print(path.name, step, 'scan offsets passed')


if __name__ == '__main__':
    if len(sys.argv) != 4:
        raise SystemExit('check_chat.py <Bandicam MP4> <unmarked lion MP4> <output CSV>')
    with Path(sys.argv[3]).open('w', newline='', encoding='utf-8-sig') as file:
        writer = csv.writer(file)
        writer.writerow(['素材','扫描偏移帧','帧率','首次可见帧','触发帧','状态编号','等待毫秒'])
        check(Path(sys.argv[1]), False, writer)
        check(Path(sys.argv[2]), True, writer)
