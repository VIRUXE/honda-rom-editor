# The eCtune datalog protocol

What a ROM made with eCtune answers on its serial line, read from the ROM image and tried on the emulator, for the eCtune-compatible datalog driver ([#15](https://github.com/VIRUXE/honda-rom-editor/issues/15)).

One image: `editors/ectune/eCt-273-v0.0.65.bin` of the [corpus](Corpus.md), the base eCtune 1.3 starts every calibration from. Addresses are of that image. Another version of the firmware may send frames of another length; none was at hand.

## What was found

- **The line.** The port is set up at `25A2` to `25C1`: the baud rate generator reloads with `F8h` on half the clock, 5 MHz / 8 / 16 = 39062 baud, 8 data bits, no parity, one stop bit. A PC port at 38400 baud is 1.7 % off, which a serial port tolerates. Receive and transmit are two wires: the ROM sends its replies from the transmit interrupt (`4F97`) and does not need to hear itself, unlike the factory ROMs.
- **A request is one byte.** The receive routine (`5001`) takes the high four bits as the command and the low four as the number of bytes that follow, at most five. A command with no bytes to follow is carried out at once.

| Request | Answer |
|---|---|
| `10` | `CD`: the handshake |
| `20` | The full frame: 51 bytes and their sum |
| `30` | The short frame: 23 bytes and their sum |
| `50` | `50`, and the stored fault codes are cleared |
| `40` | `EE`: not a command |
| `B0` | `DD` |
| `C0` and above | One value by its place in the full frame's list: `C0` gave `23`, the first; `C6` gave the two bytes of the seventh |

- **The sum** is the last byte of a frame: the sum of the bytes before it, carries dropped.
- **Two-byte values** are sent low byte first. The ROM reads both bytes in one step and keeps the high byte until it is sent (`5091` to `5094`), so the two halves are of the same moment. The values of one frame are not: each is read as its turn comes, over the 14 ms a full frame takes.
- **Timing.** A full frame is on the line from 1 ms to 14 ms after the request, the short one to 7 ms. 1,078 full frames asked for back to back all arrived whole with the right sum, 72 a second, the longest taking 21 ms.
- **Clearing the codes.** Bytes 12 to 15 of the full frame read `00 00 80 00` before `50` was sent, `00 00 00 00` straight after, and `00 00 80 00` again three seconds later: the fault that was still there was stored again.

### What a frame holds

The ROM holds the list of what each frame sends as RAM addresses, two bytes each, bit 15 set for a two-byte value, ended by zero: the full frame's at `518C`, the short frame's at `5162`. A third list of 16 bytes at `5144` was not seen sent by any request tried.

Which address is which sensor was found by changing one input of the emulator's engine at a time and seeing which values of the full frame moved:

| Offset | Size | RAM | Name in the driver | What moved it |
|---|---|---|---|---|
| 0 | 1 | `0D9` | `ect` | Coolant temperature: `23` at 88 deg C, `12` at 110. It follows slowly, and did not follow a drop to 40 deg C in six seconds |
| 1 | 1 | `3CC` | `iat` | Intake air temperature: `CB` at 0 deg C, `7D` at 25, `39` at 60 |
| 2 | 1 | `3CA` | `o2` | Oxygen sensor voltage: `05` at 0.1 V, `17` at 0.45 V, `2E` at 0.9 V |
| 4 | 1 | `0BB` | `map` | Manifold pressure: `3B` at 50 kPa, `55` at 80, `66` at 100 |
| 5 | 1 | `3A4` | `tps` | Throttle: `2D` at 10 %, `7F` at 50 %, `E6` at 100 % |
| 6 | 2 | `0C4` | `rpm_period` | Engine speed: 1,875,000 / value is rpm (`03A9` at 2000, `01D4` at 4000, `0138` at 6000) |
| 9 | 1 | `1E7` | `row_low_cam` | Engine speed: the row of the low-cam maps (8, 13, 17 at 2000, 4000, 6000 rpm) |
| 10 | 1 | `1E8` | `row_high_cam` | Engine speed: the row of the high-cam maps (0, 2, 8) |
| 11 | 1 | `1DF` | `column` | Manifold pressure: the column of the maps (2, 3, 4 at 50, 80, 100 kPa) |
| 16 | 1 | `0CC` | `speed` | Road speed in km/h: `3C` at 60, `78` at 120 |
| 17 | 2 | `19E` | `injector` | Engine speed, pressure, throttle, the temperatures, battery, oxygen sensor: the injector time. Its unit was not worked out |
| 19 | 1 | `35B` | `ignition` | Engine speed, pressure, coolant and intake air temperature: the ignition advance with its corrections. Its unit was not worked out |
| 20 | 1 | `246` | `ignition_table` | Engine speed and pressure only: the advance from the map |
| 25 | 1 | `3D1` | `battery` | Battery voltage: `93` at 14.2 V, `7C` at 12 V |

The other 31 values are named after their RAM address in the driver (`ram_3B1`), until what they are is shown the same way. Some of them moved too, without that saying what they are: `158` (two bytes) with nearly every input, `15C` (two bytes) with pressure and intake air, `162` with the throttle, `252` with coolant at 110 deg C, `412` with intake air at 60 deg C, `1EC` with engine speed, `1E2` at 100 kPa, `382` (two bytes) drifting all the time, and `067`, which reads as the battery does on the emulator's board. Bytes 12 to 15 (`11A` to `11D`) are the stored fault codes, by what `50` does to them. The short frame holds values of the same addresses, with `0C6`, `0C8` and `0CD` that the full frame does not have.

### Two things a driver has to know

- **A command that waits for bytes waits for ever.** `62` alone was answered by nothing, and so was the `10` after it, three seconds later as well; the second `10` got one byte (`C8`) and the third `CD`. After `25` four handshakes got nothing, the fifth set off a whole frame, and the sixth was answered. So a byte damaged on the way to the ECU can leave it waiting for up to five more, and a driver that just asks again never gets an answer. Repeating the handshake does: seven at most, letting whatever each sets off pass.
- **A byte that arrives during a reply stops the reply, and can send the program astray.** `20 20` back to back got two bytes of the frame and no more. `20 10` and `20 50` each got one or two bytes, and on two of three tries the emulator then stopped on an undefined opcode at `02CB`. The listing says why: the receive routine tests `r0` for a command in waiting (`5010`), and the sender keeps the address it continues at in `er0` (`50B1`, `5096`), of which `r0` is the low byte. A byte received during a reply is taken for one of a command's and counts `r1` down (`505A`), which is the high byte of that address. So a driver must not write while a reply can still be on its way: after a reply that came short it waits until the line has been silent before it sends anything.

## How it was measured

On the [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli) emulator, which runs the image as the ECU would and serves its serial line on a socket. `tools/research/serial_probe.py` starts it, sends the bytes given and prints what comes back and when; a step with an `=` sets the engine.

```
python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli 10 20 30 50 40 B0 C0 C6
python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli "rpm=2000 map=50 tps=10" 20 "rpm=2000 map=80 tps=10" 20
python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli 62 10 10 10 25 10 10 10 10 10 10
python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli 2020 10 2050
python tools/research/serial_values.py eCt-273-v0.0.65.bin hondaecu-cli ectune   # which value follows which input
rasm66k dasm eCt-273-v0.0.65.bin ect.asm     # then look at 5001, 4F97, 511E and 518C
```

The engine inputs the emulator takes are `rpm`, `map`, `tps`, `ect`, `iat`, `vbatt`, `o2` and `speed`.

## What was not done

- Nothing was tried on an ECU: the timings are the emulator's, which sends each byte for the time the ROM's baud rate gives it, and has no USB adapter in between. That is for [#39](https://github.com/VIRUXE/honda-rom-editor/issues/39).
- The commands that take bytes after them (`6x` to `Ax` in the table at `511E`) were not worked out, and the driver sends none of them.
- No conversion to degrees, kilopascals or milliseconds is given beyond engine speed; that belongs to the sensor definitions ([#104](https://github.com/VIRUXE/honda-rom-editor/issues/104)).
