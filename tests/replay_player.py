"""Reproduce the player-marker test on the supplied Bandicam recording."""
from collections import Counter
import csv
from pathlib import Path
import subprocess as sp
import sys

root = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(root / ".replay" / "lib"))
import cv2
import imageio_ffmpeg


def replay(source, output, step=2, phase=0, render=True):
    output.mkdir(parents=True, exist_ok=True)
    log = output / "positions.csv"
    cap = cv2.VideoCapture(str(source))
    if not cap.isOpened() or (int(cap.get(3)), int(cap.get(4)), round(cap.get(5))) != (2264, 1372, 60):
        raise ValueError("Expected the calibrated 2264x1372 60 fps Bandicam recording")
    player = [str(root / ".replay" / "PlayerReplay.exe"), str(log), str(step), str(phase)]
    enc = None
    if render:
        player.append("render")
        enc = sp.Popen([imageio_ffmpeg.get_ffmpeg_exe(), "-loglevel", "error", "-y",
                        "-f", "rawvideo", "-pixel_format", "bgra", "-video_size", "1280x720",
                        "-framerate", "60", "-i", "-", "-an", "-c:v", "libx264", "-preset",
                        "veryfast", "-threads", "6", "-crf", "16", "-pix_fmt", "yuv420p",
                        "-movflags", "+faststart", str(output / "player.mp4")], stdin=sp.PIPE)
    try:
        with sp.Popen(player, stdin=sp.PIPE, stdout=enc.stdin if enc else sp.DEVNULL) as proc:
            if enc:
                enc.stdin.close()
            while True:
                ok, frame = cap.read()
                if not ok:
                    break
                # Restore client geometry only. No tracked coordinates or identity labels.
                game = cv2.resize(frame[220:1358, 230:2252], (1280, 720), interpolation=cv2.INTER_LANCZOS4)
                proc.stdin.write(cv2.cvtColor(game, cv2.COLOR_BGR2BGRA).tobytes())
            proc.stdin.close()
            if proc.wait():
                raise RuntimeError("Tracking failed")
    finally:
        cap.release()
        if enc:
            if not enc.stdin.closed:
                enc.stdin.close()
            if enc.wait():
                raise RuntimeError("Video encoding failed")
    with log.open(encoding="utf-8-sig") as f:
        counts = Counter(r["source"] for r in csv.DictReader(f))
    print(output, counts)


if __name__ == "__main__":
    replay(Path(sys.argv[1]), Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5] == "render")
