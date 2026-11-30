"""The serial receive routines of the corpus: which images share one.

    python tools/research/serial_routines.py [--list]

The receive interrupt vector is the word at 000Ah. Images are grouped by that address and the
160 bytes found there; each group is printed with its size, the baud rate reload byte when the
image sets one the way the factory code does, and a few of its images. With --list, every image
of every group.
"""
import hashlib
import sys

import workspace

LENGTH = 160


def main():
    groups = {}
    for relative, image in workspace.images():
        vector = image[0x0A] | image[0x0B] << 8
        if vector + LENGTH > len(image):
            continue
        routine = image[vector:vector + LENGTH]
        key = (vector, hashlib.sha256(routine).hexdigest()[:8])
        groups.setdefault(key, (routine, []))[1].append(relative)
    everything = "--list" in sys.argv
    for (vector, digest), (routine, names) in sorted(groups.items(), key=lambda g: -len(g[1][1])):
        print(f"{len(names):4}  at {vector:04X}  {digest}  {routine[:16].hex(' ')}")
        for name in names if everything else names[:4]:
            print(f"        {name}")


if __name__ == "__main__":
    main()
