# Testing without hardware

Everything is testable with no ECU, engine simulator or emulator attached.

| Area | How it is tested |
|---|---|
| ROM model and file formats | Unit tests; round trips of real project files |
| Build | The P28-230 source project must build to an image with the SHA-256 recorded in its manifest. The P07 / P1G, P30 and P72 builds may each differ from the P28 build only at listed places, every place must really differ, each is read back with the disassembler, and each build still keeps to its places with every option and with every feature off. The P07 / P1G build is also run on the virtual ECU's P07 board against the P28 build on the P28 board (below) |
| Definition packs | Fingerprints and table reads checked against a corpus of ROM images; every patch recipe applied then reverted byte-identically |
| Application window | Every page and every sentence is built by code that needs no window and is unit-tested, including the rule that plain sections hold no addresses and that every problem offers a way on; the window and its pages are created in tests without being shown, and checked for names, roles, tab order, overlap and growth at twice the text size; the palette is checked for contrast |
| Links | The scripted link by its own tests; the TCP link against a socket on the same computer (bytes both ways, a reply that comes in parts, a timeout, the other end closing) and against the virtual ECU, where the factory ROM answers its tester; the serial link only as far as opening a port that is not there, until a port is at hand |
| Datalog drivers | Scripted byte transcripts, including bad checksums and resynchronisation. The eCtune-compatible driver also logs eCtune's base ROM on the virtual ECU: engine speed, pressure, throttle and road speed follow the control channel, a stray byte that leaves the ECU waiting is recovered from, and 200 frames in a row arrive whole. The CROME-compatible drivers are run the same way on three ROMs of the corpus, one of the P30 type and one of the P72 type for the single-byte protocol and one for the framed protocol, with the list of values read from each image. The HRE stream driver logs the ROM the P28-230 project builds with the stream routine: the ID is answered, the values follow the engine, the other protocols' requests get no answer, and 150 frames of a stream arrive whole, in order and on the ECU's clock. Protocol detection is run in each of these on the same ECU: every ROM is named for what it speaks, in step, out of step and while streaming, and logged right after; the factory ROM on one wire is named as none |
| End-to-end logging | A virtual ECU runs the real ROM and serves its serial port over TCP; RPM, load and throttle are set through a control channel |
| Tuning math | Synthetic logs with a known transport delay and lambda error that the pipeline must recover. The cell accumulator is checked against sums worked out sample by sample, and on a table with one cell off by a known amount |
| ROM emulators | The Ostrich driver against scripted device streams (identify, banks, the change of speed, every damaged, refused or cut-short answer) and against the Ostrich of the virtual ECU: the ROM read, written and verified, a command cut short recovered from, a bank kept after a lost command and after a restart nobody noticed, an Ostrich with a vendor that answers plain commands, and a fuel cell raised live lengthening the injector time. No real unit has been tried |

Tests that need files outside the repository (ROM source projects, ROM images) look for them in the folder next to the repository, or in `HRE_WORKSPACE`, and are skipped when the files are absent. Tests that talk to the virtual ECU start it themselves on a free port; they look for `hondaecu-cli` in `HRE_HONDAECU`, then as its release build in that folder, and are skipped when it is not found.

## The virtual ECU

The virtual ECU is [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli), a separate program that emulates the ECU's processor and board and runs a ROM image as the ECU would. Its `serve` command is one running ECU with what a tuner plugs into it, each on a socket, and is what the logging and emulator tests talk to:

```
hondaecu-cli serve <rom.bin> --line <port> [--one-wire] --control <port> --ostrich-tcp <port>
```

- **The serial socket** (`--line`) is the ECU's serial line. Bytes written to it reach the ROM's own serial routines at the baud rate the ROM set, one byte time each, and the bytes the ROM sends come back. No protocol is built in: a ROM answers a request because its code does.
- **The control socket** (`--control`) takes lines of text that set what the engine and the car give the ECU: `rpm=3000 map=60 tps=20`. A value a line does not name stays as it is. Each line is answered with `ok` or `error:` and the reason.
- **`--one-wire`** joins receive and transmit, as on the single-wire tester connection of the factory ROMs: the ECU hears what it sends, and so does the program on the socket. Without it they are two wires.
- **The Ostrich socket** (`--ostrich-tcp`, or `--ostrich` with a serial port) is an Ostrich 2.0 in the ECU's ROM socket. A ROM byte written through it reaches the processor at the next instruction.

- **Questions on the control socket**: `ram 211,99-9D` is answered with those RAM bytes, and `outputs` with what the processor drives on the port chip's ports B and C and on `P4`, and how often each line has changed. They change nothing.
- **`--ecu p07`** runs the ROM on a model of the P07 / P1G two-processor board instead of the P28: no switch buffer at `4700h`, the starter on `P4.0`, the other switches on the port chip's port A in the P07 layout, the electrical load on A/D channel 5. The second processor gives its heartbeat and answers nothing else. The model and its limits are described in the emulator's `docs/P07_BOARD.md`.

The ECU runs in real time, so a driver's timeouts mean what they would on a car. That holds while the computer has time for it: the tests start it with a priority above that of ordinary programs, because on a computer with every core taken it would stand still for longer than a driver waits, which no real ECU does. On the factory P28 image a tester request written to the socket is answered from the ROM's RAM list in 23 ms, and the reply changes when the control socket changes the engine speed. All of it is one ECU: a fuel cell raised through the Ostrich lengthens the injector pulse within the second and changes what the serial socket then reports. The command, the model of the serial port and that run are described in the emulator's [serial port page](https://github.com/VIRUXE/hondaecu-cli/blob/main/docs/SERIAL.md).

## The P07 / P1G build on the virtual P07 board

`P07VirtualEcuTests` builds an unchanged tune with the HRE stream for `p28` and for `p07-lean` and runs each on the virtual ECU. The P07 build on the P07 board answers the stream, takes engine speed, load and throttle from the control socket, reads the starter, the VTEC pressure switch, the A/C request, the brake input and the electrical load from where that board has them (each one toggled, and the program's switch byte or load cell read back), moves port C bit 7 and never `P4.0`, and raises the same fault flags and stores the same codes as the P28 build on the P28 board through the same steps. The flags are watched for a second and not read once: the program clears them on every pass of its main loop, and one of them, `9Ch.0`, comes and goes at a healthy idle. As negative controls, the P28 build on the P07 board and the P07 build on the P28 board follow none of those inputs. The tests need a `hondaecu-cli` that has the P07 board (today on its `p07-board` branch) and are skipped otherwise.

This is not a bench run. The board model was written from the same research note and the same reading of Honda's P07 program as the build, so it shows that the build does what the note says, not that the note is right; electrical levels are not modelled, and the second processor only gives its heartbeat. The P07 / P1G ECU stays marked "Not run on a real engine computer yet". What was checked and what is open is in the [research note](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/P07-P1G-board.md).

The last milestone repeats the emulator checks on real hardware.
