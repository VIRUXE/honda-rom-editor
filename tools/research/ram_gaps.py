"""RAM that a factory program never names, from its disassembly listing.

    python tools/research/ram_gaps.py <listing.asm> [<image> <list address> <entries>]

Prints the runs of six bytes and more, between 0C0h and 47Fh, that no operand of the listing
names. Every hex number of an operand counts as a use, whatever the addressing mode, so a run
printed here is named nowhere; a loop that walks a pointer over it is not seen, so each run is
printed with the nearest named address on either side and where that one is used.

With an image, a list address and a number of entries, the words of a list of RAM addresses in
the ROM count as uses too: the tester's list of the P28-230 is at 6B5Ch, 128 entries.

The listing is one that `rasm66k dasm` writes: each code line ends in "; ADDR ..." .
"""
import re
import sys

LOW, HIGH = 0xC0, 0x47F


def main():
    if len(sys.argv) not in (2, 5):
        sys.exit(__doc__)
    used = {}
    number = re.compile(r"\b0([0-9a-f]{2,4})h\b")
    with open(sys.argv[1], encoding="utf-8", errors="replace") as listing:
        for line in listing:
            code, _, tail = line.partition(";")
            where = re.match(r"\s*([0-9A-F]{4})\b", tail)
            if not where or " DB " in code or " DW " in code:
                continue
            for digits in number.findall(code):
                value = int(digits, 16)
                if LOW <= value <= HIGH:
                    used.setdefault(value, where.group(1))
    if len(sys.argv) == 5:
        with open(sys.argv[2], "rb") as f:
            image = f.read()
        at = int(sys.argv[3], 16)
        for n in range(int(sys.argv[4])):
            value = image[at + 2 * n] | image[at + 2 * n + 1] << 8
            if LOW <= value <= HIGH:
                used.setdefault(value, "list")

    address = LOW
    while address <= HIGH:
        if address in used:
            address += 1
            continue
        end = address
        while end <= HIGH and end not in used:
            end += 1
        if end - address >= 6:
            before = max((u for u in used if u < address), default=None)
            after = min((u for u in used if u >= end), default=None)
            print(f"{address:03X}-{end - 1:03X} {end - address:3d} bytes; "
                  + (f"before it {before:03X} (used at {used[before]})" if before is not None else "nothing before it")
                  + (f", after it {after:03X} (used at {used[after]})" if after is not None else ", nothing after it"))
        address = end


if __name__ == "__main__":
    main()
