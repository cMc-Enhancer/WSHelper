"""Offline validation. Input must already be cropped to the game client at native resolution."""
import argparse
import csv
import pathlib
import subprocess
import cv2

def check_scenario(path):
    skills = ("2321006", "2321009", "2321005")
    states = ["waiting"]*3
    missed = [0]*3
    checks = 0
    with path.open(encoding="ascii", newline="") as f:
        for row in csv.DictReader(f):
            n = int(row["sample"])
            if row["valid"] != "1":
                raise ValueError(f"No game HUD at sample {n}")
            seen = dict(token.split(":") for token in row["cooldowns"].split())
            for i, skill in enumerate(skills):
                tick = (n-9*i) % 62
                expected = None
                if 5 <= tick <= 8:
                    expected = "2m"
                if 9 <= tick <= 53:
                    expected = str((56-tick)//3)
                if seen.get(skill) != expected:
                    raise ValueError(f"sample {n}, {skill}: expected {expected}, saw {seen}")
                if expected is None:
                    missed[i] += 1
                    if missed[i] >= 3:
                        states[i] = "ready"
                else:
                    missed[i] = 0
                    states[i] = "minutes" if expected == "2m" else expected
                warning = states[i] == "ready" or (states[i].isdigit() and int(states[i]) < 10)
                if row["states"].split()[i] != states[i] or row["warnings"][i] != str(int(warning)):
                    raise ValueError(f"sample {n}, {skill}: inconsistent warning or status {row}")
                checks += 1
    if checks < 3:
        raise ValueError("No scenario samples decoded")
    print(f"Simulated cooldown observations verified: {checks}")

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("exe")
    parser.add_argument("video")
    parser.add_argument("output")
    parser.add_argument("--step", type=int, default=10, help="sample every Nth source frame")
    parser.add_argument("--scenario", action="store_true", help="simulate cooldowns at 350 ms intervals on a clip with an empty second row")
    opts = parser.parse_args()
    video = cv2.VideoCapture(opts.video)
    width, height = (int(video.get(k)) for k in (cv2.CAP_PROP_FRAME_WIDTH, cv2.CAP_PROP_FRAME_HEIGHT))
    if width < 540 or height < 268 or opts.step < 1:
        raise ValueError("Invalid source size or frame interval")
    output = pathlib.Path(opts.output)
    if output.resolve() == pathlib.Path(opts.video).resolve():
        raise ValueError("Choose a different path for the CSV")
    fps = video.get(cv2.CAP_PROP_FPS)
    if opts.scenario and fps < 3:
        raise ValueError("Playback FPS missing or too low")
    args = [opts.exe, str(width), str(height)]
    if opts.scenario:
        args.append("--scenario")
    try:
        with output.open("wb") as out:
            with subprocess.Popen(args, stdin=subprocess.PIPE, stdout=out) as proc:
                count = sample = 0
                while video.grab():
                    wanted = round(sample * fps * .35) if opts.scenario else sample * opts.step
                    if count == wanted:
                        ok, frame = video.retrieve()
                        if not ok:
                            raise RuntimeError("Frame decode failed")
                        for crop in (frame[20:124, -515:], frame[-32:, :336]):
                            proc.stdin.write(cv2.cvtColor(crop, cv2.COLOR_BGR2BGRA).tobytes())
                        sample += 1
                    count += 1
                proc.stdin.close()
                if proc.wait():
                    raise RuntimeError("StatusReplay failed")
                if not sample:
                    raise ValueError("No frames decoded")
    finally:
        video.release()
    if opts.scenario:
        check_scenario(output)

if __name__ == "__main__":
    main()
