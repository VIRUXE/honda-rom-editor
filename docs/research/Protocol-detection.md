# Telling the datalog protocols apart

What each logging routine answers to bytes that are not its own requests, tried on the emulator, to find which protocol an ECU speaks without knowing its ROM ([#19](https://github.com/VIRUXE/honda-rom-editor/issues/19)). The protocols themselves are on [the eCtune page](eCtune-datalog.md), [the CROME page](CROME-datalog.md) and [the HRE stream page](HRE-stream.md).

## What was asked

A detection has to name the protocol with a few bytes, and must not do harm on the way. Two of the routines make that harder than sending each handshake in turn:

- The eCtune routine takes the high four bits of a byte as a command and the low four as the number of bytes to wait for, and waits for ever. `AB`, the handshake of both CROME routines, is to it a command with bytes to come.
- The single-byte CROME routine answers `10`, the eCtune handshake, with the first value of its list, which can be any byte, `CD` included.

So the handshakes of one protocol are not safe to send to another, and the order of trying them would matter. A byte was looked for that every routine answers at once, each in its own way.

## What was found

| Byte sent | eCtune routine | Single-byte CROME routine (QD2) | Framed CROME routine (QD3) | HRE stream routine | Factory routine |
|---|---|---|---|---|---|
| `E0` | One value of its list (`80` here) | `55` | `3F` | The ID frame, 14 bytes | Nothing |
| `40` | `EE` | `55` | `3F` | Nothing | Nothing |
| `10` | `CD` | The first value of its list (`21` here) | `3F` | Nothing | Nothing |
| `AB` | Not sent | `CD` | `BC` | Nothing | Nothing |

- **`40` is answered by each of the three request-and-reply routines with its own byte for "not a request"**: `EE`, `55`, `3F`. In the eCtune routine it is a command with no bytes to come, and not one of the table; in the single-byte routine it is a request above the highest of every list in the corpus (the longest ends at `28`); the framed routine answers `3F` to all it does not know. None of them is left waiting by it.
- **`E0` is the HRE stream's request for its ID**, and ends a stream. The others answer it with one byte and are not left waiting either.
- **The single-byte routine answered the same way in all its versions tried**: the P30 type, the P72 type, the Gold base v0.94, and the longer routine of `hondabase/xenocron/crome/d/11psi-FooK.bin`, whose list the driver does not read.
- **The factory routine answered nothing** to any of them, on two wires. On one wire, as the factory ROMs are connected, every byte written comes back, which is why a detection must not take one byte coming back for an answer: it names a protocol only after that protocol's own handshake was answered.
- **Out of step.** After `62`, to the eCtune routine a command with two bytes to come, `E0` got nothing, the first `40` got `00`, and the second `EE`. After `05`, to the single-byte routine a command with three bytes to come, `E0` and the first `40` got nothing and the second `40` got `55`. The longest wait is the eCtune routine's, five bytes, the last of which can set off a whole frame: `E0` and seven `40` cover it with one to spare.

## The order that follows

1. `E0`, then read until the line is quiet. A whole ID frame with a right check among what came: the HRE stream. It is looked for anywhere in what came, since the last frame of a stream may lie before it.
2. `40`, up to seven times, letting pass whatever each sets off. The first answer of one byte that is `EE`, `55` or `3F` picks the handshake to confirm with: `10` for `CD`, `AB` for `CD`, `AB` for `BC`.
3. The protocol is named when its handshake was answered with its reply and nothing else. Otherwise none is.

`AB` is sent only to a routine that has just answered `55` or `3F`, so never to the eCtune routine.

On the emulator each of the four ROMs was named this way, in step and out of it, and logged right after with the driver of that name. The factory ROM on one wire was named as none. With nothing on the line the detection takes eight waits of 200 ms.

## How it was measured

On the [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli) emulator, with `tools/research/serial_probe.py`.

```
python tools/research/serial_probe.py eCt-273-v0.0.65.bin hondaecu-cli E0 40 10 40 40 62 E0 40 40 40 40 40 40 10 20
python tools/research/serial_probe.py P30USDMCivicD16Y8203.BIN hondaecu-cli E0 40 AB 10 05 E0 40 40 40 40 AB
python tools/research/serial_probe.py "crome gold.bin" hondaecu-cli E0 40 AB 10 46E0 40 AB
python tools/research/serial_probe.py P28-230.bin hondaecu-cli E0 40 40 40 40 40 40 40 10 AB
python tools/research/serial_probe.py p2p_p75-rom.bin hondaecu-cli E0 40 AB        # and the Gold base, and 11psi-FooK.bin
```

The detection itself is run in the tests of each driver against the emulator (`DatalogProtocols.Detect`).

## What was not done

- Nothing was tried on an ECU ([#39](https://github.com/VIRUXE/honda-rom-editor/issues/39)). A USB adapter hands bytes over in lumps, which the waits allow for, but was not measured.
- The factory routine is not recognised, only not mistaken for another. Its tester protocol runs at another speed and on one wire; what each firmware type answers there is part of [#45](https://github.com/VIRUXE/honda-rom-editor/issues/45).
- A single-byte routine with a list of more than 48 values would answer `40` with a value. None is in the corpus.
- What `40` does in ROMs made with other tuning programs (Uberdata, HTS, Hondata) was not looked at; they have no driver here.
