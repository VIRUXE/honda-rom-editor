"""Which images of the corpus hold the 5/4 scaling of the injector time, by factory program.

The factory programs scale every injector time by 5/4 just before it goes to the timer:
MOV er0, #5 / MUL / SRL er1 / ROR A / SRL er1 / ROR A. Prints, for each of the three programs
(told by the bytes of their fuel lookup, as the packs' fingerprints are), how many images hold
those instructions and where. See docs/research/Injector-time.md.
"""
import workspace

SCALER = bytes.fromhex("449805009035" "45E743" "45E743")
PROGRAMS = {
    "p30": (0x126E, bytes([0xA3, 0x1D, 0x32, 0x10, 0x50])),
    "p28": (0x133E, bytes([0xA3, 0x1D, 0x32, 0xE4, 0x59])),
    "p72": (0x128D, bytes([0xA3, 0x1D, 0x32, 0xA6, 0x4E])),
}


def main():
    seen = {kind: [0, 0, set()] for kind in PROGRAMS}
    for path, data in workspace.images():
        kind = next((k for k, (at, value) in PROGRAMS.items() if data[at:at + len(value)] == value), None)
        if kind is None:
            continue
        found = data.find(SCALER)
        seen[kind][0] += 1
        if found >= 0:
            seen[kind][1] += 1
            seen[kind][2].add(f"0x{found:04X}")
        else:
            print("no scaling:", kind, path)
    for kind, (images, holding, where) in seen.items():
        print(f"{kind}: {holding} of {images} images, at {', '.join(sorted(where))}")


if __name__ == "__main__":
    main()
