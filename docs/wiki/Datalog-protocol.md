# Datalog protocol

The protocol is a **per-ROM choice**. Dashes, Bluetooth loggers, display boxes and other tuning software each expect a specific protocol, so a source project selects which datalog routine is assembled into the ROM:

| Choice | Notes |
|---|---|
| `stock` | The factory serial routine is left alone |
| `hre-stream` | Frames with a sequence number, the ECU's clock and a check, one for each request or by themselves at a set rate; described below |
| `ectune` | eCtune-compatible: one request returns a whole checksummed frame |
| `crome-qd2` | CROME QD2-compatible: one byte per request, one byte back |
| `crome-qd3` | CROME QD3-compatible: one request returns a frame with a header and a checksum |

The choice is the [option](ROM-approach#options) `DATALOG_PROTOCOL` of the project. A project offers the protocols its source has a routine for, under the names of this table, and the ROM it builds is logged with the driver of that name.

For an existing `.bin`, the definition pack says which protocol the ROM already speaks. On the PC side there is one driver per protocol.

## Which protocol is logged with

Settled in this order when a datalog is opened:

1. **What the user chose**, when they chose one. Nothing else is tried: an ECU that does not answer it is not logged with another, and the message says which protocol it does speak.
2. **What the ROM says.** The protocol its definition pack or source project names; when that names none with a driver, the logging routine found in the image itself (the HRE stream and both CROME routines are found that way).
3. **What the ECU answers.** When the ROM does not say, or the ECU does not answer what it says, the ECU is asked, with no knowledge of its ROM needed.

The result says which of the three it was. When there is no datalog it says why, in a sentence for the user: the ECU answers nothing, it speaks another protocol than the one chosen, or it speaks a protocol whose list of values the open ROM does not hold, which means the ROM in the ECU is not the one on the screen.

### Asking the ECU

The handshakes of the protocols are not safe to try one after the other: the handshake of the CROME routines is, to the eCtune routine, a command that waits for more bytes for ever. So the ECU is asked with two bytes that none of the routines waits after. What each answered on the virtual ECU is on the [research page](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Protocol-detection.md).

| Sent | HRE stream | eCtune-compatible | CROME QD2-compatible | CROME QD3-compatible |
|---|---|---|---|---|
| `E0` | The ID frame | One byte | One byte | One byte |
| `40` | | `EE` | `55` | `3F` |
| Then, to confirm | | `10`, answered `CD` | `AB`, answered `CD` | `AB`, answered `BC` |

- `E0` goes first. It ends a stream, and the ID frame is looked for anywhere in what comes back.
- `40` is repeated up to seven times: an ECU that took an earlier byte for the start of a command swallows the first of them.
- A protocol is named only once its own handshake was answered. A line that hands every byte back, as the one wire of a factory ROM does, is not taken for an ECU.
- An ECU that is off, not connected, or runs the factory routine answers none of it: after 1.6 s the answer is "none".
- The ECU is left in step, so the driver's first request is answered.

## What the existing protocols get right and wrong

- A frame-per-request protocol with a checksum, where each 16-bit value is read in one step inside the ECU, is the best of the existing designs.
- One byte per request is slow (a USB round trip per byte) and has no checksum. The two halves of a 16-bit value are of the same moment only when the second is asked for with the request made for it.
- Only a framed protocol with a header can resynchronise after a dropped byte.
- In all three the values of one frame are read as their turn comes, over the time the frame takes, not in one step.
- None of them timestamps samples in the ECU, so sample timing is only as good as USB latency.
- Two of them have requests that take more bytes after the first, and wait for those for ever. A byte damaged on the way then leaves the ECU out of step until the driver works it back in.

## The eCtune-compatible protocol

What ROMs made with eCtune speak, and what the `ectune` driver does. It was read from eCtune's base ROM and tried on the virtual ECU; the [research page](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/eCtune-datalog.md) has the addresses, the measurements and how to repeat them.

- **The line**: 38400 baud on the PC (the ECU's own is 39062), eight data bits, no parity, one stop bit, receive and transmit on two wires.
- **A request is one byte**, and nothing is sent to the ECU while it answers.

| Request | Answer |
|---|---|
| `10` | `CD`: the handshake, which is how the ECU is found |
| `20` | The full frame: 51 bytes and their sum |
| `30` | The short frame, for a higher rate: 23 bytes and their sum |
| `50` | `50`, and the stored fault codes are cleared |

- **The check** is the last byte: the sum of the bytes before it, carries dropped. Two-byte values come low byte first.
- **Speed**: a full frame takes 14 ms, so about 70 frames a second.
- **Named so far** in the full frame: coolant and intake air temperature, oxygen sensor, manifold pressure, throttle, engine speed, road speed, injector time, ignition advance (final, and from the map), battery, and the row and column of the maps the engine is at. The other values are handed on under the address the ECU keeps them at, until each is identified.

### When a reply goes wrong

The ECU's serial routine has two weaknesses, and the driver is built around both:

- A byte that reaches the ECU while it is answering stops the answer and can crash its program. So after a reply that came short the driver waits until the line has been silent for 50 ms before it sends anything.
- A command the ECU takes for unfinished is never given up: it swallows the next bytes, up to five, as that command's. Asking for a frame again would get no answer. So after any bad reply the driver repeats the handshake, up to seven times, letting pass whatever each one sets off, and asks for a frame only once a handshake has been answered with `CD` and nothing else.

A bad frame costs one frame and a handshake; the frames after it are good.

## The CROME-compatible protocols

What ROMs with CROME's logging routine speak, and what the `crome-qd2` and `crome-qd3` drivers do. Both were read from ROM images and tried on the virtual ECU; the [research page](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/CROME-datalog.md) has the addresses, the measurements and how to repeat them.

- **The line** is the same for both: 38400 baud on the PC, eight data bits, no parity, one stop bit, two wires.
- **The handshake tells them apart**: both take `AB`; the single-byte routine answers `CD`, the framed one `BC`.
- **What a ROM logs is read from the ROM.** The routine holds the list of what it reports, and the list is not the same in every version of the routine: seven different ones were found. So the driver is given the ROM image, takes the list from it, and names the values it knows; without the image a request cannot be given a meaning.
- **Named so far**: engine speed, the row and column of the maps, manifold pressure, throttle, coolant and intake air temperature, oxygen sensor, battery, road speed, injector time and ignition advance, for the P30 and the P72 type of firmware. The other values are handed on under the address the ECU keeps them at.

### QD2: one byte for one byte

| Request | Answer |
|---|---|
| `AB` | `CD`: the handshake |
| `10` and up | One value each, in the order of the ROM's list |
| `08` | The byte after the value asked for last, kept from the same moment: the high half of a two-byte value |
| Above the list | `55` |

- **No check**: a frame is good when every answer came. A damaged answer cannot be told from a good one.
- **One request at a time.** All requests written at once lose answers, about one frame in six on the virtual ECU. So a frame of 21 values is 21 exchanges: 59 frames a second on the virtual ECU, and much less through a USB adapter.
- **When an answer does not come**, the frame is dropped and the handshake is repeated, up to five times, until it is answered `CD`: a request below `10` is the start of a command that swallows up to three more bytes.

### QD3: a frame for one byte

| Request | Answer |
|---|---|
| `AB` | `BC`: the handshake |
| `46` | `46`, the number of values, the values, and the sum of all bytes before it |

- **A frame of 38 values takes 12 ms**: 83 frames a second on the virtual ECU.
- **The ECU keeps nothing between requests.** A byte that reaches it during a frame ends the frame and is answered by itself; nothing is left waiting and nothing crashes. After a bad frame the driver lets the line go quiet, empties it, and repeats the handshake once.
- A frame is refused when it does not start with the request, holds another number of values than the ROM's list, or has a wrong sum.

## HRE stream v1

What a ROM built with the `hre-stream` choice speaks, and what the `hre-stream` driver does. The routine is written for the P28-230 source project and was tried on the virtual ECU; the [research page](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/HRE-stream.md) has where it sits in the factory program, the measurements and how to repeat them.

- **The line**: 38400 baud on the PC (the ECU's own is 39062), eight data bits, no parity, one stop bit, receive and transmit on two wires.
- **A request is one byte, and the ECU never waits for a second.** So there is no state a damaged byte could leave it in.

| Request | What the ECU does |
|---|---|
| `C0` to `CF` | Streams: a frame of values by itself, every n times 6.55 ms at the least, n being the low four bits. `C3` is 50 a second, `CF` ten, `C0` as fast as they go |
| `D0` | Sends one frame of values |
| `E0` | Sends the ID frame |
| `F0` | Stops |
| Any other byte | Nothing. The requests of the other protocols are not answered, which is how the protocols are told apart |

- `D0`, `E0` and `F0` end a stream. A request that arrives while a frame is going out does not cut the frame; it is acted on when the frame is done.

### A frame

| Field | Size | Notes |
|---|---|---|
| Start | 2 | `A5 5A`; the receiver finds its place again by looking for it |
| Type | 1 | `01` the ID, `02` values |
| Length | 1 | Payload bytes |
| Sequence | 1 | Counts every frame the ECU sends, round at 256; a gap is a lost frame |
| Tick | 2 | The ECU's free-running timer when the values were copied: 3.2 microseconds a count, round every 0.21 s |
| Payload | Length | |
| Check | 2 | Fletcher-16, two sums modulo 255, over everything from the type to the end of the payload; the first sum is sent first |

Two-byte values come low byte first.

- **A frame of values** holds the values of a list that is stored in the ROM, in the list's order, the two-byte values first. The ECU copies them into a buffer one after the other at one point of its main loop, each two-byte value in one step, and then sends the buffer: so the values of a frame belong together, where the other protocols read each value as its turn to be sent comes.
- **The ID frame** has five bytes: the version of the protocol (1), how many two-byte values and how many one-byte values a frame holds, and the Fletcher-16 of the list. The driver compares them with the list of the image that is open and refuses an ECU that answers otherwise: the ROM in the ECU is then not the one on the screen, and its frames would be read wrongly.
- **The list in the ROM** follows the letters `HRES`: the version, the two counts, then the RAM address of each value, two bytes with the low one first. The driver reads it from the image and names the addresses it knows, as it does for the CROME-compatible protocols.
- **In the P28-230 project** a frame has 14 values in 16 bytes: time between ignition pulses and injector time (two bytes each), manifold pressure, throttle, coolant and intake air temperature, oxygen sensor, battery, road speed, ignition advance (final, and from the map), and the rows and the column of the maps the engine is at.
- **Speed**: such a frame is 25 bytes, 6.4 ms on the line. On the virtual ECU frames asked for one by one came at 126 a second, and a stream at `C0` at 133. At `C3`, 50 a second, the engine is run as without the stream; back to back, the main loop is loaded enough to move the moment a deceleration fuel cut starts.

### When a frame goes wrong

- A damaged frame, or one with a byte missing, costs that frame and no other: the driver looks for the next `A5 5A` whose type, length and check fit. Nothing has to be said to the ECU.
- The sequence numbers tell how many frames were lost, and the ticks how far apart two frames were taken, whatever the USB adapter did with them on the way.
- An ECU that stops answering is asked for its ID again before anything else, and a stream is started again: the ECU may have been switched off and on.
- Should a frame not leave the ECU within 52 ms, the ECU gives it up and starts the next.

## Tuning math on the PC

- Each sample is spread over the four surrounding cells by bilinear weight: the weights the ECU reads the table with at that position. A quarter of the way from one row to the next and halfway between two columns, the two cells of the nearer row get 0.375 of the reading each and the two of the farther row 0.125. An engine beyond the table counts on its edge cells, as it does for the ECU.
- Averages are kept in the lambda domain, with hit count and variance per cell. A sensor reading is turned into lambda before it is averaged. Each cell keeps how many samples touched it, the sum of their weights, the weighted average of lambda and the weighted variance around it; no sample is stored. This is `CellAccumulator` of `HRE.Datalog`.
- A cell that is off alone reads as less off than it is, because its neighbours had a part in every reading: four ninths of its error with samples spread evenly, more the nearer the samples are to it. Corrections therefore close in over several passes. The arithmetic is in [`docs/research/Cell-accumulator.md`](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Cell-accumulator.md).
- Each lambda reading is counted where the engine was when its mixture was made, not where it is when the sensor reads it. The exhaust takes a while to reach the sensor: a fixed time and a number of turns of the engine, so longer at idle than at speed. The place is worked out between the two frames around that moment, with the ECU's tick as the clock where the protocol sends one and the PC's clock where it does not. A hole of up to a quarter of a second is bridged, which at the slowest HRE stream is one lost frame; across a longer one, or from the low-cam table to the high-cam one, nothing is paired. The delay the program starts with is a judgement; the real one has to be measured on the car.
- Readings that say nothing about the table are left out, each with its reason, and the reasons are counted: the sensor was at an end of its scale or not measuring, it gave no reading, the engine is cold, the place is not known, the fuel is cut or was until just before, the throttle moved at any time between the mixture and its reading, the ECU was in closed loop where open loop was asked for, or the other way round, or the reading is richer or leaner than is believed (0.7 and 1.3 to start with). Two more start switched off: a coolant temperature that is too high, and a throttle that is not open far enough. The filters for the coolant, the fuel cut, the throttle, the closed loop and the reading itself have settings of their own and can be switched off. A fuel cut and a throttle that moved are remembered through lost frames and a change of cams.
- What a ROM does not send is not held against its readings. No protocol says yet whether the ECU is in closed loop, so that filter starts switched off. The framed CROME Gold ROM sends how much fuel the ECU adds or takes off because of the oxygen sensor; the program reads it and does not use it yet. A fuel cut is known by an injector time of zero; the three ROMs of the P30 type that were tried, the P28-230 program among them, go on sending a normal injector time while the rev limiter cuts the fuel, and some CROME-compatible ROMs send none the program knows.
- Which fuel table was in use comes from the frame: the full frame of eCtune, the older single-byte lists of CROME and the CROME Gold ROMs tell the cam. The HRE stream, the short frame of eCtune and the 23-value lists of CROME on other programs do not; their readings are counted only when the user says which table it is, or, with those lists, has the program go by the valve that changes the cams. The table follows that valve by a tenth of a second or more, so nothing is counted for half a second after it has moved. Each cam has cells of its own.
- No protocol sends lambda. All send the voltage at the ECU's oxygen sensor input, which is a lambda only where the user knows that a wideband is wired there and which. The program has the curves of twenty-one sensors and outputs, each from its maker's document or, where none could be had, from another tuning program, and reads others from a file of the same kind; the list and the format are in [`docs/research/Wideband-sensors.md`](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Wideband-sensors.md). Without a sensor nothing is counted. The window does not offer the choice yet.
- `FrameReader` and `DatalogFeed` of `HRE.Datalog` turn the frames into samples; how, and what each protocol cannot tell, is in [`docs/research/Datalog-feed.md`](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Datalog-feed.md).
- The pairing, the filters and what is not held against a reading are `SamplePipeline` of `HRE.Datalog`. The delay, each filter with its default, and what each protocol tells are in [`docs/research/Sample-pipeline.md`](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Sample-pipeline.md).
