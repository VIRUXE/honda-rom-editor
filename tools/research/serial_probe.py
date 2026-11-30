"""What a ROM answers on its serial line, on the hondaecu-cli emulator.

    python tools/research/serial_probe.py <image> <hondaecu-cli> <step>...

A step of hex digits is sent to the ECU as bytes, back to back, and what comes back in the next
0.4 s is printed with the time of its first and last byte. A step with an "=" in it is a line for
the emulator's control channel ("rpm=3000 map=60 tps=20"); the probe then waits 3 s for the ECU
to settle. A step "wait" waits 3 s. The engine is started first: 5 s pass before the first step.

    python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli 10 20 "rpm=3000 map=60" 20 62 10 10 10
"""
import re
import socket
import subprocess
import sys
import threading
import time


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    image, emulator, steps = sys.argv[1], sys.argv[2], sys.argv[3:]
    ecu = subprocess.Popen([emulator, "serve", image, "--line", "0", "--control", "0", "--seconds", "600"],
                           stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
    said = []
    ports = {}
    while len(ports) < 2:
        line = ecu.stderr.readline()
        if not line:
            sys.exit("the emulator did not start:\n" + "".join(said))
        said.append(line)
        found = re.search(r"(serial line|control channel) .*on TCP 127\.0\.0\.1:(\d+)", line)
        if found:
            ports[found.group(1)] = int(found.group(2))
    # Keep reading what the emulator prints, or it stops when its pipe is full.
    threading.Thread(target=lambda: said.extend(ecu.stderr), daemon=True).start()
    try:
        line = socket.create_connection(("127.0.0.1", ports["serial line"]))
        control = socket.create_connection(("127.0.0.1", ports["control channel"]))
        answers = control.makefile("r")
        time.sleep(5.0)
        for step in steps:
            if step == "wait":
                time.sleep(3.0)
            elif "=" in step:
                control.sendall((step + "\n").encode())
                print(f"{step}: {answers.readline().strip()}")
                time.sleep(3.0)
            else:
                ask(line, bytes.fromhex(step))
            if ecu.poll() is not None:
                time.sleep(0.3)
                print("the emulator stopped: " + said[-1].strip())
                break
    finally:
        ecu.kill()


def ask(line, request):
    start = time.perf_counter()
    line.sendall(request)
    line.settimeout(0.02)
    reply, first, last = b"", 0.0, 0.0
    while time.perf_counter() - start < 0.4:
        try:
            part = line.recv(4096)
        except socket.timeout:
            continue
        except OSError:
            break
        if not part:
            break
        last = (time.perf_counter() - start) * 1000
        first = first or last
        reply += part
    if not reply:
        print(f"{request.hex(' ')} -> nothing")
        return
    total = sum(reply[:-1]) & 0xFF
    sums = ", the last is the sum of the others" if len(reply) > 2 and total == reply[-1] else ""
    print(f"{request.hex(' ')} -> {len(reply)} bytes, {first:.0f} to {last:.0f} ms{sums}\n    {reply.hex(' ')}")


if __name__ == "__main__":
    main()
