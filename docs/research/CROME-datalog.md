# The CROME datalog protocols

What a ROM with CROME's logging routine answers on its serial line, read from the ROM images of the [corpus](Corpus.md) and tried on the emulator, for the CROME-compatible datalog drivers ([#16](https://github.com/VIRUXE/honda-rom-editor/issues/16)). CROME's settings name two protocols, QD2 and QD3; the corpus holds ROMs for both.

## What was found

- **Two routines, told apart by the handshake.** Both take `AB` as the handshake. The single-byte routine answers `CD` and then one byte for each request; the framed routine answers `BC` and sends a whole frame for the request `46`. Here the first is called QD2 and the second QD3.
- **Which images.** 45 of the 262 images of the corpus hold the single-byte routine at their receive interrupt vector: 40 of the P30 type at `01FD`, 5 of the P72 type at `0218`. One image holds the framed routine, `hondabase/ecu-roms/crome gold.bin`. One more, `hondabase/xenocron/crome/d/11psi-FooK.bin`, has a longer single-byte routine at `78AE` that answers `AB` with `CD` and values from `10` up; its list is not read by the driver, and it was not looked at further.
- **The line.** In the images made from a factory ROM the baud rate reload is `F8` (at `2565` in the P30 type, `270C` in the P72 type; the Gold images set it elsewhere): 39062 baud, for a PC port at 38400, 8 data bits, no parity, one stop bit, two wires. A frame of 41 bytes was on the line for 12 ms, which is that speed.
- **The list is in the ROM, and differs between versions of the routine.** The routine holds the RAM addresses it reports as a list of words. Seven different lists are in the corpus:

| Images | Type | Requests | Values |
|---|---|---|---|
| 27 | P30 | `10` to `24` | `3C8 3C0 3BE 3C1 0A3 392 0AC 0AD 11F 1D8 1D9 1D2 112 113 114 115 0B4 3D4 3D5 244 243` |
| 8 | P30 | `10` to `25` | `0C1 0C0 0C2 0A4 0A3 392 0AC 0AD 11F 1D8 1D9 1D2 112 113 114 115 0B4 3D4 3D5 244 243 13A` |
| 4 | P30 | `10` to `28` | `0AC 0AD 1D8 1D9 0A3 0B9 1D2 1C6 1C7 35C 243 3C0 0B4 3C8 3C1 0C3 0C2 020 022 210 211 112 113 114 115` |
| 1 | P30 | `10` to `23` | The first list as far as `3D5`, then one damaged entry |
| 2 | P72 | `10` to `28` | `0C4 0C5 1E7 1E8 0BB 3A4 1DF 3A6 3A7 35B 244 0CC 0D8 0D9 0BC 0DB 0DA 020 022 210 211 11A 11B 11C 11D` |
| 2 | P72 | `10` to `25` | `0D9 0D8 0DA 0BC 0BB 3A4 0C4 0C5 21F 1E7 1E8 1DF 11A 11B 11C 11D 0CC 3A6 3A7 246 244 000` |
| 1 | P72 | `10` to `25` | The same with `11C` in place of `21F` |

  The third list is that of the template CROME installs as its Gold base, v0.94. So a driver cannot know what request `13` brings without the ROM: it reads the list from the image.

### The single-byte routine (QD2)

Addresses are of `hondabase/ecu-roms/P30USDMCivicD16Y8203.BIN`.

- A request from `10` up to the highest (`021E`: `25` here) is looked up in the list at `0297` and answered with the byte at that address, from inside the receive interrupt. A request above the highest is answered `55`.
- **The byte after it is kept.** The routine reads two bytes at the address (`0235`) and sends the first; request `08` sends the second (`024D`). With the engine at 2000 rpm, `16` then `08` gave `A9 03`, and so did `16` then `17`, the request for the address after it. So the two halves of the engine speed can be had from the same moment, by `08`.
- **There is no check**: a damaged answer cannot be told from a good one. A lost answer can: it does not come.
- **A request below `10` starts a command.** `01` got nothing, and neither did the `AB` after it; the second `AB` got `46` and the third `CD`. After `05` three handshakes were swallowed, the third answered `55`, and the fourth `CD`. The listing shows what they are: the byte is kept as a command (`021D`, `0226`) and the next two as an address (`025E`, `0267`), and commands 1 to 4 then read or write a byte there, 2 and 4 after a fourth byte (`0288`, `028C`). The driver sends none of them. Nothing in the listing ends the wait for a command's bytes but the bytes themselves.
- **The answers must be waited for.** All 21 requests written at once came back short in 19 of 121 tries, where one request at a time gave 591 whole frames of 591. So a frame costs as many exchanges as it has bytes: 59 frames a second on the emulator, where an exchange takes a millisecond. Through a USB adapter that hands bytes over every few milliseconds it will be far less.

### The framed routine (QD3)

Addresses are of `hondabase/ecu-roms/crome gold.bin`.

- `46` is answered with `46`, the number of values (`26`, 38), the values, and the sum of all bytes before it, carries dropped: 41 bytes. The list of addresses is at `0290`, loaded with its length at `0256`.
- The values are read one by one as their turn comes (`026C` to `0272`), over the 12 ms of the frame.
- **Nothing is kept between requests.** `46 AB` back to back got `46 BC`: the handshake ended the frame and was answered. `46 46` got `46` and then a whole frame. `46 10` got `46 3F`. Anything that is not `AB`, `46` or `43` is answered `3F`. No byte tried left the routine waiting, and none stopped the emulator. `43` was not sent: the listing shows it ending in a break instruction (`0237`).
- 827 frames asked for back to back all arrived whole with the right sum, 83 a second, at 2000 rpm and at 7000.

### What the values are

Found by changing one input of the emulator's engine at a time and seeing which values moved (`tools/research/serial_values.py`), on the three images named above and on `hondabase/ecu-roms/p2p_p75-rom.bin` for the P72 type.

| Name in the driver | P30 type | P72 type | What moved it |
|---|---|---|---|
| `rpm_period` | `0AC`, `0AD` | `0C4`, `0C5` | Engine speed: 1,875,000 / value is rpm (`03A9` at 2000) |
| `row_low_cam` | `1D8` | `1E7` | Engine speed |
| `row_high_cam` | `1D9` | `1E8` | Engine speed |
| `column` | `1D2` | `1DF` | Manifold pressure: 2, 3, 4 at 50, 80, 100 kPa |
| `map` | `0A3` | `0BB` | Manifold pressure: `3B`, `55`, `66` |
| `tps` | `0B9`; `392` or `06F` where a list has no `0B9` | `3A4` | Throttle: `2D`, `7F`, `E6` at 10, 50, 100 % (`0B9` reads one higher) |
| `ect` | `3C8` | `0D9` | Coolant: `44` at 60 deg C, `21` at 88, `10` at 110 (P30 type) |
| `iat` | `3C0` | `0D8` | Intake air: `CB` at 0 deg C, `7D` at 25, `39` at 60 (P30 type) |
| `o2` | `0C2`; `3BE` where a list has no `0C2` | `0DA` | Oxygen sensor: `05`, `17`, `2E` at 0.1, 0.45, 0.9 V |
| `battery` | `0C3`; `3C5` where a list has no `0C3` | `0DB` | Battery: `93` at 14.2 V, `7C` at 12 V |
| `speed` | `0B4` | `0CC` | Road speed in km/h |
| `injector` | `1C6`, `1C7` | `3A6`, `3A7` | Engine speed, pressure, throttle, the temperatures, battery and oxygen sensor, and it drifts by itself. Its unit was not worked out |
| `ignition` | `35C` | `35B` | Engine speed, pressure and, in the P30 type, throttle |
| `ignition_table` | `244` | | Engine speed and pressure only |

- `3D4`, `3D5` of the older P30 lists also move with every input, as an injector time would; how they stand to `1C6` was not worked out, so they keep their addresses as names.
- `112` to `115` (P30) and `11A` to `11D` (P72) read zero throughout; in the eCtune firmware `11A` to `11D` are the stored fault codes ([the eCtune page](eCtune-datalog.md)).
- `148`, `149` of the framed list are the correction by the oxygen sensor ([how that was found](Datalog-feed.md#the-correction-by-the-oxygen-sensor)).
- The rest are handed on under their address.

## How it was measured

On the [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli) emulator.

```
python tools/research/serial_routines.py          # the corpus by receive routine
python tools/research/serial_probe.py P30USDMCivicD16Y8203.BIN hondaecu-cli AB 10 11 16 08 17 26 01 AB AB AB 05 AB AB AB AB
python tools/research/serial_probe.py "crome gold.bin" hondaecu-cli AB 46 46AB AB 4646 10 4610 46
python tools/research/serial_values.py P30USDMCivicD16Y8203.BIN hondaecu-cli qd2
python tools/research/serial_values.py "crome gold.bin" hondaecu-cli qd3
rasm66k dasm "crome gold.bin" gold.asm            # then look at 01FD and 023C
```

## What was not done

- Nothing was tried on an ECU ([#39](https://github.com/VIRUXE/honda-rom-editor/issues/39)). The rate of the single-byte protocol through a USB adapter is the open question there.
- The packs do not say yet which of the two a ROM speaks ([#45](https://github.com/VIRUXE/honda-rom-editor/issues/45)); the lists are read from the image by the driver's own code.
- The commands of the single-byte routine that read and write memory, which CROME uses for changing a ROM while the engine runs, were not tried.
