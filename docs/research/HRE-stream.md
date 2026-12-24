# The HRE stream routine in the P28-230 program

What had to be found in a factory program before a datalog routine of our own could be assembled into it, what was built, and what it does on the emulator, for the HRE stream protocol ([#18](https://github.com/VIRUXE/honda-rom-editor/issues/18)). The protocol itself is on the wiki page [Datalog protocol](https://github.com/VIRUXE/honda-rom-editor/wiki/Datalog-protocol).

One image: `ecu-roms/P28-230.bin` of the [corpus](Corpus.md), which the P28-230 source project rebuilds byte for byte. Addresses are of that image. The routine is a choice of that project's `DATALOG_PROTOCOL` option; nothing was tried on another program.

## What was found in the factory program

- **The serial routine is in two parts.** The receive interrupt (`01FD`, 224 bytes up to `02DC`) takes a tester's request byte by byte and sends the reply. The main loop's part (`25A1` to `2685`, 229 bytes) carries the request out and sends the reply's first byte. That part is the start of `VCAL 4`, which the main loop calls from 29 places, so it runs many times in one pass of the loop.
- **It sends from the receive interrupt.** The tester's line is one wire: the ECU hears each byte it sends, and that is what makes it send the next. On two wires nothing would follow the first byte. A routine for two wires has to send from the transmit interrupt.
- **The transmit interrupt is never enabled.** The program keeps two sets of enabled interrupts, `2BAB` with the crank sensor working and `A9A3` without it, loaded at `3750`, `3759`, `37DA`, `3809` and `4B1F` and compared with what the interrupt register holds at `375F` to `376D`: a mismatch restarts the ECU. Neither has bit 2, the transmit interrupt. So the five constants have to change together.
- **Inside an interrupt only the timing interrupts stay enabled.** Every handler first loads the set kept at RAM `F4` (`02A0`: the injector, ignition and crank timers) and puts the full set back when it leaves. A serial routine that does the same never delays an injector or a spark by more than the factory receive routine does, and is never entered while another handler runs.
- **The port.** It is set up at `2560` to `257F`: 9470 baud, eight data bits, no parity, one stop bit. Bit 1 of RAM `354`, read from an input of the board at start, chooses a second setup with another speed and mode. The setup is checked against the same constants at `38B5` to `38D6`, again with a restart on a mismatch. The reload value `F8` in place of `DF` gives 39062 baud, which a PC port at 38400 reads.
- **Free RAM.** `tools/research/ram_gaps.py` lists the RAM no instruction names: `198` to `19E`, `1EF` to `1FF`, `3D7` to `3F9` and `401` to `47D`. The last is the stack, which starts at `47E` and reached down to `45E` in a drive of 28 seconds (key on, cranking, idle, cruise, a pull to 7500 rpm, a deceleration, a hot idle). `3D7` to `3F9`, 35 bytes, stayed zero through that whole drive. The seven bytes the factory receive routine keeps its state in, `378` to `37E`, are free once that routine is gone; `37F` is not, the main loop counts it down.
- **A clock.** Timer 0 runs free at 3.2 microseconds a count and is 16 bits, so it comes round every 0.21 s. The program reads it in several places and writes it only at start.
- **The values.** The RAM addresses of engine speed, manifold pressure and the rest are the ones found for this type of program on the [CROME protocols page](CROME-datalog.md). `serial_values.py` with the built ROM confirms each: with one engine input changed at a time, each of the eleven sensor and position values moved with its own input and no other.

| Value | RAM | Moved by |
|---|---|---|
| `rpm_period` (two bytes) | `0AC` | Engine speed: `03A9` at 2000 rpm, `01D4` at 4000, `0138` at 6000 |
| `injector` (two bytes) | `1C6` | Every input |
| `map` | `0A3` | Manifold pressure: `3B` at 50 kPa, `55` at 80, `66` at 100 |
| `tps` | `0B9` | Throttle: `2D` at 10 %, `7F` at 50 %, `E6` at 100 % |
| `ect` | `3C8` | Coolant temperature: `21` at 88 deg C, `10` at 110, `44` at 60 |
| `iat` | `3C0` | Intake air temperature: `7D` at 25 deg C, `39` at 60, `CB` at 0 |
| `o2` | `0C2` | Oxygen sensor: `17` at 0.45 V, `05` at 0.1 V, `2E` at 0.9 V |
| `battery` | `0C3` | Battery: `93` at 14.2 V, `7C` at 12 V |
| `speed` | `0B4` | Road speed in km/h |
| `ignition`, `ignition_table` | `35C`, `244` | Engine speed and manifold pressure |
| `row_low_cam`, `row_high_cam` | `1D8`, `1D9` | Engine speed |
| `column` | `1D2` | Manifold pressure |

## What was built

- **Receive interrupt** (in place of the factory one): one byte is one request. It sets what is asked for in one RAM byte and leaves. No request takes a second byte, so the routine can never be left waiting for one.
- **Main loop part** (in place of the factory one, at `VCAL 4`): when a frame is asked for, or a stream's time has come, and no frame is going out, it copies the values of the list into a buffer one after the other, a two-byte value in one instruction, adds the header and the check, and hands the first byte to the port. With nothing asked for it costs four instructions.
- **Transmit interrupt** (new): sends the next byte of the buffer each time the port has taken one.
- **Same-size changes elsewhere**: the transmit vector, bit 2 in the five interrupt constants, the baud rate and its check, and the two places that read bit 1 of `354`, so that the port is set up the same way whatever that input says.
- **Size**: 155 bytes in the receive routine's place and 208 in the main loop part's place, both smaller than what they replace. No free ROM is used and no table moves. The build differs from the stock ROM at `000C`, `01FD` to `02DC`, `2565`, `256B`, `25A1` to `2685`, `3751`, `375A`, `37DB`, `380A`, `38BA`, `38BB`, `38D5`, `4B20` and the checksum byte, and nowhere else.
- **RAM**: `378` to `37E` for state, `3D8` to `3F0` for the frame, `3F2` to `3F5` for two words of scratch.
- **A frame that does not leave is given up.** The main loop part counts the transmit interrupts it expects. Should one never come, the frame would stay "going out" for ever; after 52 ms it is given up and the next frame can start.

## What it does on the emulator

On [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli), which runs the image as the ECU would, two wires, at a warm idle unless said otherwise.

- **Requests.** `E0` was answered with the 14 bytes of the ID frame within 10 ms, `D0` with the 25 bytes of a values frame, the first byte 1 to 3 ms after the request and the last 6 to 9 ms. `10`, `AB`, `20`, `46` and `08`, the requests of the other protocols, were answered with nothing.
- **Rates** (`stream_rate.py`): 500 frames asked for one by one came at 126 a second. Streams, three seconds each:

| Request | Frames a second | Apart on the ECU's clock, ms: least, middle, most |
|---|---|---|
| `C0` | 133 | 5.5, 6.9, 13.3 |
| `C1` | 134 | 6.6, 6.9, 13.6 |
| `C2` | 75 | 12.4, 13.2, 18.9 |
| `C3` | 50 | 18.9, 19.7, 23.8 |
| `C6` | 26 | 38.7, 39.3, 44.8 |
| `CF` | 11 | 97.6, 98.3, 102.4 |

  No frame had a wrong check and no sequence number was skipped. A frame is 6.4 ms on the line, so at `C0` and `C1` the line is never idle. The spread is the main loop: a frame starts at the next call of `VCAL 4` after its time has come. With the engine at speed the loop comes by less often: `C0` gave 100 frames a second at 3000 rpm, 104 at 6200 and 121 at 7500 ([figures](Datalog-feed.md#the-clock)).
- **The engine.** The same 28-second drive was recorded with the stock ROM and with the stream build, not streaming, streaming at `C3`, at `C2`, at `C1` and at `C0`. Not streaming, at `C3` and at `C2` the injectors opened as often as with the stock ROM in every part of the drive, within one opening. The mean injector time of each part was within 1 microsecond of the stock ROM's, except in the deceleration, where it was 16 microseconds, 1 %, shorter not streaming and at `C3`.
- **Back to back, the deceleration fuel cut came earlier.** At `C0` and `C1` the fuel cut of the deceleration started 30 ms after the throttle closed instead of 230 ms, so 23 injections fewer in that part. It is not the stream's doing as such: a build that sends nothing and builds no frame, and only waits in a loop at the same place for as long as a frame costs, moved the cut the same way at one length of the wait (600 loop turns) and not at two others (300, 1200). When the cut starts depends on where in its pass the main loop is when the throttle closes, and a loaded main loop shifts that. At 50 frames a second nothing of the kind showed.

## How it was measured

```
python tools/research/ram_gaps.py p28.asm P28-230.bin 6B5C 128        # RAM no instruction names
hondaecu-cli record P28-230.bin out.csv --drive drive.txt --ram-summary ram.csv   # RAM that stays zero, how deep the stack goes
python tools/research/serial_probe.py p28-stream.bin hondaecu-cli E0 D0 10 AB 20 "rpm=3000 map=60 tps=20" D0 C3 F0 E0
python tools/research/serial_values.py p28-stream.bin hondaecu-cli hre   # which value follows which input
python tools/research/stream_rate.py p28-stream.bin hondaecu-cli         # frames a second, spacing, losses
hondaecu-cli record p28-stream.bin stream.csv --drive drive-c3.txt       # the engine with the stream running
```

`p28.asm` is the listing `rasm66k dasm` writes for the image. `p28-stream.bin` is the P28-230 project built with `DATALOG_PROTOCOL` set to `hre-stream`. A drive file starts a stream with `serial=C3` in one of its legs. The driver's own test builds the project, runs it on the emulator and logs it: the values follow the engine, 100 frames one by one and 150 frames of a stream arrive whole and in order, and three seconds of stream are three seconds on the ECU's clock.

## What was not done

- Nothing was tried on an ECU. The timings are the emulator's, which has no USB adapter in between. That is for [#39](https://github.com/VIRUXE/honda-rom-editor/issues/39).
- That `3D7` to `3F9` is free rests on the listing and on one drive on the emulator. A part of the program that did not run in that drive and reaches the range through a pointer would not have shown.
- The values of a frame are copied one after the other in the main loop, with the interrupts on; how long the copy takes was not measured. A value an interrupt writes, engine speed for one, can be newer than the others by that much. Holding the interrupts off for the copy was not tried: the program holds them off only for a few instructions at a time.
- The clock comes round every 0.21 s. A logger that gets frames less often than that cannot tell how many rounds went by.
- Only the P28-230 program has the routine. The other programs keep their serial routine and their RAM elsewhere.
- No conversion to degrees, kilopascals or milliseconds is given beyond engine speed; that belongs to the sensor definitions ([#104](https://github.com/VIRUXE/honda-rom-editor/issues/104)).
