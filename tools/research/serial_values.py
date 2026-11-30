"""Which logged value follows which engine input, on the hondaecu-cli emulator.

    python tools/research/serial_values.py <image> <hondaecu-cli> <ectune|qd2|qd3|hre> [--ecu p28|p30]

The list of RAM addresses a ROM logs is read from the image. The engine is held at 2000 rpm,
50 kPa, 10 % throttle, 88 deg C coolant, 25 deg C intake air, 14.2 V, 0.45 V at the oxygen sensor
and standing still; then one input at a time is changed, and after 3 s every value that differs
from the base reading is printed as address:before>after.

    ectune  one request (20h), the list at 518Ch, bit 15 of an entry marking a two-byte value
    qd3     one request (46h), the list found from the routine at the transmit interrupt vector
    qd2     one request per value (10h and up), the list found from the routine at the receive
            interrupt vector
    hre     one request (D0h), the list behind the letters "HRES": the version, the number of
            two-byte and of one-byte values, and the address of each
"""
import re
import socket
import subprocess
import sys
import threading
import time

BASE = "rpm=2000 map=50 tps=10 ect=88 iat=25 vbatt=14.2 o2=0.45 speed=0"
CHANGES = ["rpm=4000", "rpm=6000", "map=80", "map=100", "tps=50", "tps=100", "ect=110", "ect=60", "iat=60", "iat=0",
           "vbatt=12", "o2=0.1", "o2=0.9", "speed=60", "speed=120"]


def word(image, address):
    return image[address] | image[address + 1] << 8


def ectune_list(image):
    """(address, size) of each value of the full frame."""
    out, at = [], 0x518C
    while word(image, at):
        out.append((word(image, at) & 0x7FFF, 2 if word(image, at) & 0x8000 else 1))
        at += 2
    return out


def qd3_list(image):
    """The transmit routine loads the list's address into er1 and the count into A: 45 98 lo hi 77 nn."""
    routine = word(image, 0x0C)
    found = re.search(rb"\x45\x98(..)\x77(.)", image[routine:routine + 64], re.S)
    if not found:
        sys.exit("no list found in the transmit routine")
    at, count = found.group(1)[0] | found.group(1)[1] << 8, found.group(2)[0]
    return [(word(image, at + 2 * n), 1) for n in range(count)]


def qd2_list(image):
    """The receive routine compares the request with its highest (C6 nn C8), takes 10h off (A6 10)
    and looks the rest up in a list of words (62 lo hi 92 81 92 A8). Entries of FFFFh are unused."""
    routine = word(image, 0x0A)
    code = image[routine:routine + 0xC0]
    found = re.search(rb"\xC6(.)\xC8.\xA6\x10.{0,12}?\x62(..)\x92\x81\x92\xA8", code, re.S)
    if not found:
        sys.exit("no list found in the receive routine")
    last, at = found.group(1)[0], found.group(2)[0] | found.group(2)[1] << 8
    entries = [word(image, at + 2 * n) for n in range(last - 0x10 + 1)]
    return [(e, 1) for e in entries if e != 0xFFFF]


def hre_list(image):
    """The HRE stream's list: "HRES", version 1, how many words, how many bytes, then the addresses."""
    at = image.find(b"HRES\x01")
    if at < 0:
        sys.exit("no HRE stream list in the image")
    words, count = image[at + 5], image[at + 5] + image[at + 6]
    return [(word(image, at + 7 + 2 * n), 2 if n < words else 1) for n in range(count)]


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    path, emulator, protocol = sys.argv[1:4]
    board = ["--ecu", sys.argv[sys.argv.index("--ecu") + 1]] if "--ecu" in sys.argv else []
    with open(path, "rb") as f:
        image = f.read()
    values = {"ectune": ectune_list, "qd2": qd2_list, "qd3": qd3_list, "hre": hre_list}[protocol](image)
    print(f"{len(values)} values, {sum(s for _, s in values)} bytes: " + " ".join(f"{a:03X}{'w' if s == 2 else ''}" for a, s in values))

    ecu = subprocess.Popen([emulator, "serve", path, "--line", "0", "--control", "0", "--seconds", "600"] + board,
                           stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
    said, ports = [], {}
    while len(ports) < 2:
        line = ecu.stderr.readline()
        if not line:
            sys.exit("the emulator did not start:\n" + "".join(said))
        said.append(line)
        found = re.search(r"(serial line|control channel) .*on TCP 127\.0\.0\.1:(\d+)", line)
        if found:
            ports[found.group(1)] = int(found.group(2))
    threading.Thread(target=lambda: said.extend(ecu.stderr), daemon=True).start()
    try:
        line = socket.create_connection(("127.0.0.1", ports["serial line"]))
        line.settimeout(1.0)
        control = socket.create_connection(("127.0.0.1", ports["control channel"]))
        answers = control.makefile("r")
        time.sleep(5.0)

        def exchange(request, length):
            line.sendall(request)
            reply = b""
            while len(reply) < length:
                reply += line.recv(4096)
            return reply

        def read():
            if protocol == "qd2":
                data = b"".join(exchange(bytes([0x10 + n]), 1) for n in range(len(values)))
            elif protocol == "hre":
                # Start A5 5A, type, length, sequence, two bytes of tick, the values, two bytes of check.
                size = sum(s for _, s in values)
                reply = exchange(b"\xD0", 9 + size)
                first = second = 0
                for b in reply[2:-2]:
                    first = (first + b) % 255
                    second = (second + first) % 255
                if reply[:4] != bytes([0xA5, 0x5A, 2, size]) or reply[-2:] != bytes([first, second]):
                    sys.exit("a frame with a wrong start or check: " + reply.hex(" "))
                data = reply[7:-2]
            else:
                size = sum(s for _, s in values)
                lead = 2 if protocol == "qd3" else 0
                reply = exchange(b"\x46" if protocol == "qd3" else b"\x20", lead + size + 1)
                if sum(reply[:-1]) & 0xFF != reply[-1]:
                    sys.exit("a frame with a wrong sum: " + reply.hex(" "))
                data = reply[lead:-1]
            out, at = [], 0
            for _, size in values:
                out.append(int.from_bytes(data[at:at + size], "little"))
                at += size
            return out

        def at(settings):
            control.sendall((BASE + " " + settings + "\n").encode())
            answer = answers.readline().strip()
            if answer != "ok":
                sys.exit(f"{settings}: {answer}")
            time.sleep(3.0)
            return read()

        base = at("")
        print("base       " + " ".join(f"{a:03X}={v:X}" for (a, _), v in zip(values, base)))
        for change in CHANGES:
            now = at(change)
            moved = " ".join(f"{a:03X}:{b:X}>{v:X}" for (a, _), b, v in zip(values, base, now) if b != v)
            print(f"{change:10} {moved}")
            at("")
        first, again = read(), read()
        print("steady     " + (" ".join(f"{a:03X}:{b:X}>{v:X}" for (a, _), b, v in zip(values, first, again) if b != v) or "two readings the same"))
    except (OSError, socket.timeout) as error:
        time.sleep(0.3)
        sys.exit(f"the line failed ({error}); the emulator last said: {said[-1].strip()}")
    finally:
        ecu.kill()


if __name__ == "__main__":
    main()
