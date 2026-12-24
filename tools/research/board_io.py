"""The instructions of a rasm66k listing that touch the hardware, and how two listings differ in them.

    python tools/research/board_io.py <listing>                 every such instruction, with its address
    python tools/research/board_io.py <listing> <listing>       the instructions one has more often than the other
    python tools/research/board_io.py --bits <listing> [<listing>]   reads and writes of each port bit, side by side

A hardware instruction names a port (P0 to P4, their direction and function registers), the 82C55
(0F00h to 3F00h), the switch buffer (4700h), an A/D result, a timer, the PWM or serial registers, or the
interrupt enable register. Instructions are compared as text, so two programs of one type compare
whatever their addresses are; a jump target in the text makes a moved branch show as a difference.
Listings are made with `rasm66k dasm <rom> <listing>`.
"""
import collections
import re
import sys

HARDWARE = re.compile(
    r"\bP[0-4](IO|SF)?\b|#0[0-3]f00h|#04700h|\bADCR\d|\bADSEL|\bADSCAN|\bPWM|\bTM\d|\bTMR|\bSTTM|\bSRTM"
    r"|\bSTCON|\bSRCON|\bSBUF|\bTCON|\bEXION|\bIRQ|\bIE\b|\bWDT|\bSTPACP|\bSBYCON|\bTRNSIT", re.I)
PORT = re.compile(r"(?:off\()?\b(P[0-4](?:IO|SF)?)\b\)?(\.\d)?")
WRITES = re.compile(r"^(?:SB|RB) |^MB (?:off\()?P\d\w*\)?(?:\.\d)?, C|^(?:MOVB|ANDB|ORB|XORB|CLRB) (?:off\()?P\d|^STB A, (?:off\()?P\d")


def instructions(path):
    """address -> instruction text of a listing; data lines and EQU lines are left out."""
    found = {}
    with open(path, encoding="latin-1") as listing:
        for line in listing:
            comment = re.search(r";\s*([0-9A-Fa-f]{4})(?:\s|$)", line)
            if not comment:
                continue
            text = line[:comment.start()].rstrip()
            colon = text.find(":")
            if colon >= 0 and not re.search(r"\s", text[:colon]):
                text = text[colon + 1:]
            text = re.sub(r"\s+", " ", text.strip())
            if not text or re.match(r"^\S+ EQU\b", text) or re.match(r"^D[BWS]\b", text):
                continue
            found[int(comment.group(1), 16)] = text
    return found


def hardware(path):
    return [(address, text) for address, text in sorted(instructions(path).items()) if HARDWARE.search(text)]


def bits(path):
    """port or port bit -> the instructions that read (r) or write (W) it."""
    found = collections.defaultdict(list)
    for address, text in sorted(instructions(path).items()):
        for port in PORT.finditer(text):
            kind = "W" if WRITES.search(text) else "r"
            found[port.group(1) + (port.group(2) or "")].append(f"{address:04X}{kind} {text}")
    return found


def main(arguments):
    if arguments and arguments[0] == "--bits":
        tables = [bits(path) for path in arguments[1:3]]
        for key in sorted(set().union(*tables)):
            print(key)
            for path, table in zip(arguments[1:3], tables):
                print(f"  {path}: " + " | ".join(table.get(key, [])))
        return
    if len(arguments) == 1:
        for address, text in hardware(arguments[0]):
            print(f"{address:04X} {text}")
        return
    first, second = hardware(arguments[0]), hardware(arguments[1])
    print(f"{len(first)} hardware instructions in {arguments[0]}, {len(second)} in {arguments[1]}")
    counts = collections.Counter(text for _, text in first), collections.Counter(text for _, text in second)
    for text in sorted(set(counts[0]) | set(counts[1])):
        if counts[0][text] != counts[1][text]:
            where = ["  ".join(f"{address:04X}" for address, t in side if t == text) for side in (first, second)]
            print(f"{counts[0][text]:3d} {counts[1][text]:3d}  {text:42s} {where[0] or '-'} | {where[1] or '-'}")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    main(sys.argv[1:])
