# The factory tables and what the packs cannot say yet

What the factory firmware holds besides the four main maps, counted from the research in [honda-obd1-rom-research](https://github.com/VIRUXE/honda-obd1-rom-research) at its revision `933d2b2` (2026-11-29), and compared with what a definition pack can express today. It is the basis of the tracking issue [#51](https://github.com/VIRUXE/honda-rom-editor/issues/51).

The research describes two reference ROMs: 304 (the P28 type) and 230 (the P30 type). Each item has an address, a shape, a conversion, the code that reads it, and a note on what changing it did in an emulated engine computer.

## How many, and of what kind

| Kind | P28 | P30 |
|---|---|---|
| Maps with stored axes | 11 | 9 |
| One-row maps | 6 | 6 |
| Grids with named rows and columns | 24 | 25 |
| Lists of named cells | 28 | 34 |
| Curves of (breakpoint, value) records | 179 | 159 |
| 16-bit values | 12 | 12 |
| Byte values | 0 | 2 |
| Switches (4 of them single bits in each type) | 37 | 33 |
| Unused filler | 5 | 5 |
| **Items** | **302** | **285** |

Axes are not counted as items: a map's axes are stored beside it, and each curve carries its own breakpoints. Of the curves' breakpoints, 73 / 65 are temperatures, 31 / 30 engine speeds on the one-byte scale, and 8 / 8 are 16-bit.

## By subject

| Subject | P28 | P30 |
|---|---|---|
| Main fuel and ignition maps | 10 | 8 |
| Cranking and start-up fuel | 8 | 6 |
| Fuel corrections by temperature, pressure and battery | 10 | 9 |
| Acceleration, tip-in, MAP-change and deceleration fuel | 32 | 33 |
| Open loop and full throttle | 12 | 11 |
| Closed loop and oxygen sensor | 14 | 11 |
| Idle speed target and feedback | 23 | 25 |
| Idle air valve | 37 | 33 |
| VTEC | 6 | 7 |
| Rev limit, speed limiter, deceleration fuel cut | 24 | 25 |
| Torque reduction and cylinder cut | 14 | 14 |
| Ignition corrections and dwell | 18 | 18 |
| Knock | 4 | 4 |
| EGR | 6 | 6 |
| Automatic transmission | 44 | 32 |
| A/C, fan, alternator | 2 | 5 |
| Fault detection and sensor substitutes | 13 | 13 |
| Firmware internals, options and test mode | 19 | 19 |
| Unused bytes | 6 | 6 |

## What a pack can express today

A pack has two kinds of parameter: `kind = "table"`, at least 2 x 2 with numeric axes in a contiguous run, and `kind = "word"`, 16 bits with `scale` and `bias`.

That fits the maps with stored axes: 7 more in the P28 type and 5 more in the P30 type can be added with no change to the program. It also fits the conversion of most cell values: 38 of the research's 43 value kinds are linear.

It does not fit:

| Missing | Items it holds back (P28 / P30) |
|---|---|
| Curves: breakpoint and value side by side in records, breakpoints stored falling from the highest to zero (154 / 145 curves; the other 25 / 14 repeat a breakpoint to make a step; none rises). The reader requires rising breakpoints | 179 / 159 |
| Tables whose sides are names, one-row tables, lists of named cells, a conversion per column | 58 / 65 |
| Switches and single bits (`mask`) | 37 / 33 |
| Conversions that are not linear: engine speed as a crank period (rpm = 1875000 / stored), the same from the high byte alone, engine speed on the one-byte doubling scale, the road speed limit as a ratio, temperature from the sensor reading | 29 / 31 by value, 108 / 99 curves by breakpoint |
| Single bytes as values (`cell = "u8"` is refused for a `word`) | the byte values, and most thresholds once they are split from their lists |
| Little-endian 16-bit breakpoints, a hexadecimal display | a few |
| A place for how sure an item is and for what the emulator showed; a guard on a single parameter; parameters shared between packs | all |

The research's own reader prints, for the two reference ROMs, the figures other programs show: a rev limit of 7411 rpm and VTEC at 5500 rpm for 304; 8296 rpm, 5875 rpm and a speed limit of 185 km/h for 230.

The descriptions cannot be taken over as they are: nearly all cite memory or code addresses, and a pack's `doc` is plain words for someone who tunes.

## Which packs can take the items over

Tried on the corpus with a first, rough test: for each item, the bytes of the instructions that refer to it are looked for at the same place in every image.

| Packs | Result |
|---|---|
| `obd1-p28` (34 images), `obd1-p30` (38 images) | The addresses hold across ROM numbers: for the median image, 100 % and 98 % of the references are intact |
| The boosted P30 packs (30 images) | Everything carries over except the maps the boost add-on moves and a few options it patches (the speed limiter switch, the full-throttle thresholds) |
| `crome-gold` | About 26 items differ, among them the VTEC points, the rev limits and cranking fuel |
| `obd1-p72`, `uberdata-p72`, `crome-p72-boost`, `ectune-273` | Nothing is at the same address. The P72 type needs its items located from its own listing |

Not checked: the test compares bytes and is not a reading of the code, so an item it passes may still be used differently; where the boost add-on puts the five secondary maps; any item of the P72 type.

## How to see it again

Clone the research repository; `make_xdf.py --read <rom>` prints every item of a reference ROM with its converted value. The counts above are the items of `obd1-p28.*.toml` and `obd1-p30.*.toml` grouped by their `shape` and `values` keys.
