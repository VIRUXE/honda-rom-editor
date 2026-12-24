"""How fast a ROM with the HRE stream routine sends frames, on the hondaecu-cli emulator.

    python tools/research/stream_rate.py <image> <hondaecu-cli> ["rpm=3000 map=60 tps=20"]

Asks for 500 frames one by one (request D0), then lets the ECU stream for three seconds at each
of a few settings (request C0 + n), and prints frames a second, the spacing of the frames on the
ECU's own clock, and how many frames had a wrong check or a gap in their sequence numbers. The
engine idles, or runs as the third argument says.
"""
import re
import socket
import subprocess
import sys
import threading
import time

TICK = 3.2e-6


def fletcher(data):
    first = second = 0
    for b in data:
        first = (first + b) % 255
        second = (second + first) % 255
    return second << 8 | first


def frames(buffer):
    """Takes the whole frames out of the buffer: (type, sequence, tick, payload, check right)."""
    out = []
    while True:
        at = buffer.find(b"\xA5\x5A")
        if at < 0:
            del buffer[:max(0, len(buffer) - 1)]
            return out
        del buffer[:at]
        if len(buffer) < 4 or len(buffer) < 9 + buffer[3]:
            return out
        whole = 9 + buffer[3]
        good = fletcher(buffer[2:whole - 2]) == buffer[whole - 2] | buffer[whole - 1] << 8
        out.append((buffer[2], buffer[4], buffer[5] | buffer[6] << 8, bytes(buffer[7:whole - 2]), good))
        del buffer[:whole if good else 1]


def main():
    if len(sys.argv) not in (3, 4):
        sys.exit(__doc__)
    ecu = subprocess.Popen([sys.argv[2], "serve", sys.argv[1], "--line", "0", "--control", "0", "--seconds", "120"],
                           stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
    said = []
    port = control = None
    while port is None or control is None:
        line = ecu.stderr.readline()
        if not line:
            sys.exit("the emulator did not start:\n" + "".join(said))
        said.append(line)
        found = re.search(r"serial line .*on TCP 127\.0\.0\.1:(\d+)", line)
        if found:
            port = int(found.group(1))
        found = re.search(r"control channel .*on TCP 127\.0\.0\.1:(\d+)", line)
        if found:
            control = int(found.group(1))
    # Keep reading what the emulator prints, or it stops when its pipe is full.
    threading.Thread(target=lambda: said.extend(ecu.stderr), daemon=True).start()
    try:
        line = socket.create_connection(("127.0.0.1", port))
        line.settimeout(0.5)
        time.sleep(6.0)
        if len(sys.argv) == 4:
            engine = socket.create_connection(("127.0.0.1", control))
            engine.sendall(sys.argv[3].encode() + b"\n")
            time.sleep(1.5)
        buffer = bytearray()

        start = time.perf_counter()
        got = bad = 0
        for _ in range(500):
            line.sendall(b"\xD0")
            while True:
                buffer += line.recv(256)
                taken = frames(buffer)
                if taken:
                    got += sum(1 for f in taken if f[4])
                    bad += sum(1 for f in taken if not f[4])
                    break
        took = time.perf_counter() - start
        print(f"one by one: {got} frames in {took:.2f} s, {got / took:.0f} a second, {bad} with a wrong check")

        for n in (0, 1, 2, 3, 6, 15):
            line.sendall(bytes([0xC0 | n]))
            taken = []
            end = time.perf_counter() + 3.0
            while time.perf_counter() < end:
                try:
                    buffer += line.recv(4096)
                except socket.timeout:
                    pass
                taken += frames(buffer)
            line.sendall(b"\xF0")
            time.sleep(0.2)
            try:
                buffer += line.recv(4096)
            except socket.timeout:
                pass
            taken += frames(buffer)
            good = [f for f in taken if f[4]]
            gaps = sum((b[1] - a[1] - 1) & 0xFF for a, b in zip(good, good[1:]))
            steps = sorted(((b[2] - a[2]) & 0xFFFF) * TICK * 1000 for a, b in zip(good, good[1:]))
            print(f"stream {n:2d}: {len(good) / 3.0:5.1f} a second, {steps[0]:.2f} to {steps[-1]:.2f} ms apart on the ECU's clock "
                  f"(middle {steps[len(steps) // 2]:.2f}, mean {sum(steps) / len(steps):.2f}), {len(taken) - len(good)} with a wrong check, {gaps} lost")
    finally:
        ecu.kill()


if __name__ == "__main__":
    main()
