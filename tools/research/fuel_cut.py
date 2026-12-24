"""What the logged injector time says while the fuel is cut, on the hondaecu-cli emulator.

    python tools/research/fuel_cut.py <image> <hondaecu-cli> <address> [--ecu p28|p30]

<address> is the RAM address, in hex, of the two-byte injector time the ROM logs: 1C6 for the
P30 type of firmware, 3A6 for the P72 type, 19E for the eCtune base ROM.

A drive with a cruise, a throttle closed at 4000 rpm and a pull past the rev limiter is recorded.
For each leg after the first idle it prints how long the injectors stood still (no opening within
50 ms before or after) and, of that time, how long the logged value was zero; and the other way
round, how long the value was zero while the injectors opened.

The time the injectors stood still is a lower bound: it takes about 0.11 s without an opening for
a cut to be seen at all, and a longer cut comes out short by about as much.
"""
import csv
import os
import subprocess
import sys
import tempfile

DRIVE = """key on; 2; rpm=0 map=101
cranking; 1.5; rpm=300 map=95 starter
idle; 8; rpm=800 map=35
cruise; 6; rpm=3000 map=45 tps=15 speed=60 in_gear
lift off; 6; rpm=4000..1200 map=20 tps=0 speed=60 in_gear
idle again; 4; rpm=800 map=35
pull; 6; rpm=4000..9000 map=98 tps=100 speed=100 in_gear
"""


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    image, emulator, address = sys.argv[1], sys.argv[2], int(sys.argv[3], 16)
    board = ["--ecu", sys.argv[sys.argv.index("--ecu") + 1]] if "--ecu" in sys.argv else []
    with tempfile.TemporaryDirectory() as folder:
        drive, out = os.path.join(folder, "drive.txt"), os.path.join(folder, "out.csv")
        with open(drive, "w") as f:
            f.write(DRIVE)
        run = subprocess.run([emulator, "record", image, out, "--drive", drive, "--ram", f"{address:X},{address + 1:X}"] + board,
                             capture_output=True, text=True)
        if run.returncode:
            sys.exit(run.stdout + run.stderr)
        with open(out, newline="") as f:
            rows = list(csv.DictReader(f))
    # inj_opens counts all openings since the start, one row is 10 ms.
    opens = [int(r["inj_opens"]) for r in rows]
    value = [int(r[f"ram_{address:03X}"]) | int(r[f"ram_{address + 1:03X}"]) << 8 for r in rows]
    print(f"{'leg':12}{'still, s':>10}{'value 0':>10}{'opening, s':>12}{'value 0':>10}   first still at")
    for leg in dict.fromkeys(r["leg"] for r in rows):
        if leg in ("key on", "cranking", "idle"):
            continue
        at = [n for n, r in enumerate(rows) if r["leg"] == leg]
        still = [n for n in at if opens[max(0, n - 6)] == opens[min(len(rows) - 1, n + 5)]]
        moving = sorted(set(at) - set(still))
        first = f"{float(rows[still[0]]['rpm']):.0f} rpm, value {value[still[0]]}" if still else ""
        print(f"{leg:12}{len(still) / 100:10.2f}{sum(value[n] == 0 for n in still) / 100:10.2f}"
              f"{len(moving) / 100:12.2f}{sum(value[n] == 0 for n in moving) / 100:10.2f}   {first}")


if __name__ == "__main__":
    main()
