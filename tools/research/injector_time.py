"""Injector time of the factory programs, measured on the hondaecu-cli emulator.

    injector_time.py <rom> <hondaecu-cli> <type> <rpm> <cell> <mult> [seconds]

Fills every fuel map of the image (main and EGR, both cams) with one cell value and one column
multiplier, sets the full-load enrichment maps to 1.00 (128) so that they change nothing, runs
the emulator warm at the given engine speed and prints the injector opening counts and pulse
widths it measured. <type> is p28 or p30, the factory program the image carries. Run it for two
cell values: the slope is the injector time of one unit of cell x multiplier, the intercept the
dead time. See docs/research/Injector-time.md.
"""
import os
import subprocess
import sys
import tempfile

# Main fuel maps (20 rows), EGR fuel maps (11 rows), full-load enrichment maps (20 rows): 10 columns each.
MAPS = {
    "p30": ([0x7032, 0x7104], [0x71D6], [0x744C, 0x7514]),
    "p28": ([0x7050, 0x7122], [0x71F4, 0x726C], [0x7550, 0x7618]),
}


def main():
    rom, cli, kind, rpm, cell, mult = sys.argv[1:7]
    seconds = sys.argv[7] if len(sys.argv) > 7 else "3"
    cell, mult = int(cell), int(mult)
    data = bytearray(open(rom, "rb").read())

    def fill(at, rows, value, multiplier):
        data[at:at + rows * 10] = bytes([value]) * (rows * 10)
        if multiplier is not None:
            data[at + rows * 10:at + rows * 10 + 10] = bytes([multiplier]) * 10

    main_maps, egr_maps, enrichment = MAPS[kind]
    for at in main_maps:
        fill(at, 20, cell, mult)
    for at in egr_maps:
        fill(at, 11, cell, mult)
    for at in enrichment:
        fill(at, 20, 128, None)
    # The whole ROM sums to zero; the last byte makes it so.
    data[0x7FFF] = 0
    data[0x7FFF] = -sum(data) & 0xFF
    handle, path = tempfile.mkstemp(suffix=".bin")
    with os.fdopen(handle, "wb") as out:
        out.write(data)
    try:
        run = subprocess.run([cli, "trace", path, "injcount", rpm, seconds], capture_output=True, text=True, check=True)
    finally:
        os.remove(path)
    print(f"cell {cell} x multiplier {mult} = {cell * mult} at {rpm} rpm:", " | ".join(l for l in run.stdout.splitlines() if l.startswith("INJ")))


if __name__ == "__main__":
    main()
