# Datalog protocol

The protocol is a **per-ROM choice**. Dashes, Bluetooth loggers, display boxes and other tuning software each expect a specific protocol, so a source project selects which datalog routine is assembled into the ROM:

| Choice | Notes |
|---|---|
| `stock` | The factory serial routine is left alone |
| `hre-stream` | Default for new projects; described below |
| `ectune` | eCtune-compatible: one request returns a whole checksummed frame |
| `crome-qd2` | CROME QD2-compatible: one byte per request |
| `crome-qd3` | CROME QD3-compatible: framed, with header and checksum |

For an existing `.bin`, the definition pack says which protocol the ROM already speaks. On the PC side there is one driver per protocol; the logger defaults to the ROM's protocol, can detect it by handshake, and can be overridden.

## What the existing protocols get right and wrong

- A frame-per-request protocol with a checksum, where 16-bit values are read in one step inside the ECU, is the best of the existing designs.
- One byte per request is slow (a USB round trip per byte), has no checksum, and lets the two halves of a 16-bit value come from different moments.
- Only a framed protocol with a header can resynchronise after a dropped byte.
- None of them timestamps samples in the ECU, so sample timing is only as good as USB latency.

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

## HRE stream v1

| Field | Size | Notes |
|---|---|---|
| Sync | 2 | `A5 5A`; the receiver resynchronises by scanning for it |
| Length | 1 | Payload bytes |
| Sequence | 1 | Wraps; gaps reveal dropped frames |
| Tick | 2 | Free-running ECU timer: the sample's time base |
| Payload | Length | Channels, in the order of a table stored in the ROM |
| Check | 2 | Fletcher-16 |

- The ECU copies all channels into a buffer in one step, then streams the buffer, so every value in a frame belongs to the same moment.
- Commands: `ID` (protocol version and channel-table hash, so mismatched definitions are refused), `STREAM n` (continuous), `ONCE` (one frame), `STOP`.
- At 38400 baud a 32-byte frame takes 8.3 ms; the default rate is 50 Hz.

## Tuning math on the PC

- Each sample is spread over the four surrounding cells by bilinear weight.
- Averages are kept in the lambda domain, with hit count and variance per cell.
- Each lambda reading is paired with the operating point from one exhaust transport delay earlier, using the ECU tick as the clock.
- Samples are filtered on throttle rate of change, coolant temperature, fuel cut and closed-loop state.
