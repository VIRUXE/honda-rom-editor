# OBD1 firmware types

How the factory OBD1 firmware for the OKI MSM66207 keeps its main maps, worked out from the ROM images of the [corpus](Corpus.md). The packs `obd1-p30`, `obd1-p28` and `obd1-p72` are built on this page.

## Three kinds of code

Sorted by their code (see [Corpus](Corpus.md)), the factory images with two cam profiles fall into three types. Within a type the code is 98 % or more identical; the calibration differs. On this page the types are named after the ECU each is best known from. The program does not show these names, because they would call a P28 that runs the earlier firmware a P30: it shows "early program" (P30 type), "later program" (P28 type) and "program with 15 high-cam rows" (P72 type).

| Type | ROM numbers seen | Notes |
|---|---|---|
| P30 | 202, 203, 205, 209, 215, 219, 224, 230, 231, 232, 233, 235, 237, 240 | The earlier firmware. Includes the P28 with ROM number 230 |
| P28 | 243, 244, 245, 248, 249, 251, 259, 301, 303, 304, 305, 311, 314, 315, 317, 318, 321, 327, 368 | The later firmware |
| P72 | 269, 270, 273, 274, 332 | 15 rows on the high cam. Images for engines without VTEC leave the high-cam maps and their axis empty |

The part number on the ECU does not tell the type: a P28 is of the P30 type with ROM number 230 and of the P28 type with 304, and P08 and P29 images appear under both.

## How a main map is read

All three types read every main map through the same two routines.

**Set-up.** The caller loads the column count into `r0`, the row count into `r1`, the column index and fraction, the row index and fraction, and the address of the map into `X1`. In bytes: `98 cc 99 rr`, four index loads, `60 lo hi`. The fuel code loads the high-cam map first and replaces it by the low-cam one when the low cam is in use. The ignition code of the P30 type does the same; that of the P28 and P72 types loads the low-cam map first.

**The 2-D lookup.** Cell (row, column) is at `map + columns x row + column`, one byte, row by row. The routine interpolates the four cells around the operating point. With the flag `PSWL.5` set it first multiplies each cell by the byte at `map + columns x rows + column`: one multiplier per column, in the row after the last. Fuel lookups set the flag (`A3 1D` before the call), ignition lookups clear it (`A3 0D`). So a fuel map occupies `columns x rows + columns` bytes and an ignition map `columns x rows`.

**The breakpoint search.** An axis is a list of increasing bytes. The search starts from the index found last time, limited by a count the caller gives, and walks until the next byte is larger than the input or is zero: after the first entry a zero ends the list and counts as 256. It returns the index and a 16-bit fraction towards the next breakpoint, so the ECU interpolates between breakpoints in stored units.

Where these are in each type:

| | P30 type | P28 type | P72 type |
|---|---|---|---|
| 2-D lookup | `0x5010` | `0x59E4` | `0x4EA6` |
| Breakpoint search | `0x4FDE` | `0x59B2` | `0x4E74` |
| Fuel set-up | `0x1234` | `0x12FC` | `0x1266` |
| Fuel map, high cam (operand at) | `0x7104` (`0x1245`) | `0x7122` (`0x130D`) | `0x7D6C` (`0x1277`), 15 rows |
| Fuel map, low cam (operand at) | `0x7032` (`0x1257`) | `0x7050` (`0x1324`) | `0x7C9A` (`0x128B`), 20 rows |
| Ignition set-up | `0x0B39` | `0x0B67` | `0x0B85`, continued at `0x64DA` |
| Ignition map, high cam (operand at) | `0x7316` (`0x0B4A`) | `0x73AC` (`0x0B92`) | `0x7ED4` (`0x64E9`), 15 rows |
| Ignition map, low cam (operand at) | `0x724E` (`0x0B56`) | `0x72E4` (`0x0B7B`) | `0x7E0C` (`0x64DF`), 20 rows |
| Low-cam rpm axis, 20 bytes (operand at) | `0x700A` (`0x09DC`) | `0x7014` (`0x0A0D`) | `0x7C68` (`0x0A50`) |
| High-cam rpm axis (operand at) | `0x701E`, 20 bytes (`0x09F4`) | `0x7028`, 20 bytes (`0x0A25`) | `0x7C7C`, 15 bytes (`0x0A68`) |
| MAP axis for ignition, 10 bytes (operand at) | `0x7000` (`0x0A17`) | `0x7000` (`0x0A51`) | `0x7C54` (`0x0AA3`) |
| MAP axis for fuel, 10 bytes (operand at) | `0x7000` (`0x0A2C`) | `0x7000` (`0x0A66`) | `0x7C4A` (`0x0AB8`) |

Maps are 20 rows by 10 columns, except the high-cam maps of the P72 type, which have 15 rows.

Not in the packs, and not analysed further:

- Each type has shorter alternative tables that the same set-up switches to under some conditions, with 11 rows: fuel at `0x71D6` and ignition at `0x73DE` in the P30 type; fuel at `0x71F4` and `0x726C`, ignition at `0x7474` and `0x74E2` in the P28 type. The P72 type has alternative ignition maps at `0x7AEC` and `0x7BB4`.
- Each type sets up a third pair of maps of the same shape: at `0x1676` (maps `0x7514` and `0x744C`) in the P30 type, at `0x1793` (`0x7618`, `0x7550`) in the P28 type, at `0x16EE` (`0x7F6A`, 15 x 10) in the P72 type.
- The P28 type has a second MAP axis at `0x700A` and a third rpm axis at `0x703C`; the P72 type a third MAP axis at `0x7C5E` and a third rpm axis at `0x7C8B`.

## What the axis bytes stand for

| Axis | The byte is | In engineering units | Code |
|---|---|---|---|
| Low-cam rpm | a code that doubles every 64 steps | rpm = 500 x 2^(b div 64) x (1 + (b mod 64) / 64) | P30 type `0x07AA`, P28 type `0x07D3`, P72 type `0x07C7` |
| High-cam rpm | 53248 / crank period | rpm = b x 1875000 / 53248 = b x 35.21 | `MOV er0, #0D000h` then `DIV`: P30 type `0x0808`, P28 type `0x0830`, P72 type `0x0824` |
| MAP | twice the 8-bit sensor reading above 24 | kPa = (b / 2 + 24) x 0.7221 - 5.9 = b x 0.36105 + 11.43 | P30 type `0x4F21`, P28 type `0x58F8`, P72 type `0x4DCB` |

**Low-cam rpm.** The crank period is 1875000 / rpm. The code divides 480000 by the period and halves it, after halving the dividend once for each octave above 500 rpm and adding 64 per octave: within an octave the code is linear in rpm, and each octave starts at a multiple of 64. The octave limits are periods 1875, 937, 468 and 234 (1000, 2000, 4000 and 8000 rpm): a table at `0x6D08` in the P30 type, immediates in the other two. The factory axes confirm it: every one has breakpoints at `40h`, `80h` and `C0h`, the 1000, 2000 and 4000 rpm marks.

**MAP.** The routine subtracts 24 from the reading and doubles it, with a ninth bit of the reading shifted in, and saturates at 255. The sensor scale, 0.7221 kPa per count with -5.9 kPa at zero, is the one tuning programs for these ECUs use for the factory sensor; it puts 101 kPa at 2.9 V. It is the one number on this page that does not come out of the ROM.

Checked two ways: the P28 with ROM number 230, read with these conversions, gives the axes its source project derived independently (500 to 8000 rpm, 0 to 9014 rpm, 11 to 104 kPa); and the P28 with ROM number 304 gives the axes CROME shows for the template it ships, apart from the last breakpoint, which CROME reads as 255 where the search counts 256 (7936 and 8979 rpm against 8000 and 9014).

Every image has its own axes. Among the P30-type images of the corpus that keep the factory layout there are 11 different low-cam rpm axes and 9 high-cam ones, most of them in factory images. That is why the packs read the axes from the ROM.

## What the cells stand for

- **Ignition**: degrees before top dead centre = byte x 0.25 - 6. The idle cells of the factory maps are `5Ah`, 16.5 degrees.
- **Fuel**: the ECU uses cell x column multiplier, then scales the result further. CROME and eCtune both show a quarter of that product (4 to 600 for the low-cam map of the 304 ROM), and so do the packs. Factory multipliers run from 1 in the first column to about 10 in the last. One unit of the product is 4 microseconds of injector time while every correction stands at 1, and the dead time is added to it: see [Injector time](Injector-time.md).

## The other maps with axes of their own

Besides the four main maps, the P28 type has seven more maps with engine speed down one side and load across the other, and the P30 type five. Their addresses come from [honda-obd1-rom-research](https://github.com/VIRUXE/honda-obd1-rom-research). Each is loaded by one instruction; the address of that instruction's operand is in the second column.

| Map | P28 type: operand, map | P30 type: operand, map | Rows x columns |
|---|---|---|---|
| Full-load enrichment, low cam | `17B8`, `7550` | `169B`, `744C` | 20 x 10 |
| Full-load enrichment, high cam | `17A4`, `7618` | `1687`, `7514` | 20 x 10 |
| EGR fuel map, low cam | `1327`, `71F4` | `126C`, `71D6` | 11 x 10, then a row of column multipliers |
| EGR fuel map, high cam | `1316`, `726C` | none | 11 x 10, then a row of column multipliers |
| EGR ignition map, low cam | `0B84`, `7474` | `0B74`, `73DE` | 11 x 10 |
| EGR ignition map, high cam | `0B95`, `74E2` | none | 11 x 10 |
| EGR valve lift target | `248F`, `76E0` | `215F`, `75DC` | 20 x 10 (P28), 11 x 10 (P30) |

On every image of the corpus that the two packs describe (34 and 38), the operand holds the map's address, so the maps are where the packs say on all of them and not only on the two reference ROMs.

The full-load enrichment maps hold a multiplier in 1/128: between 0.88 and 1.28 over all 72 images. The EGR maps share the rows and columns of the main maps and hold their first 11 rows; the EGR lift map of the P28 type has axes of its own at `703C` and `700A`. The EGR lift map is all zero in 33 of the 34 P28-type images and in 34 of the 38 P30-type images: few of these engines have an EGR valve. The one P28-type image that uses it (ROM 303, D15Z1) has steps in those axes that differ from the main maps, which is how they show as its own; two images that leave the map at zero hold no rising steps there (one is filled with `FF`).

To see it again: the test `TheOtherMapsOfTheFactoryTypesAreWhereTheCodeLoadsThemOnEveryImage`.

## Curves

A curve of the factory firmware is a list of records, each a breakpoint byte followed by a value of one or two bytes (low byte first). The stored breakpoint falls from the first record to the last, and the last is 0. Their addresses, and what the breakpoints and values stand for, come from [honda-obd1-rom-research](https://github.com/VIRUXE/honda-obd1-rom-research).

The first eight in the packs, with the address of the first record and where the instruction that loads the curve (opcode `60`, then the address) keeps that address:

| Curve | Points | P28 type: curve, loaded at | P30 type: curve, loaded at |
|---|---|---|---|
| VTEC load threshold, copy 1 | 7 | `654A`, `1248` | `643A`, `117F` |
| VTEC load threshold, copy 2 | 7 | `6558`, `1251` | `6448`, `1188` |
| Idle speed by coolant temperature | 7 | `68CB`, `2FD5` and `3077` | `66E5`, `2B4F` and `2BBF` |
| Idle speed after starting | 7 | `68E0`, `30A3` | `66FA`, `59C2` |
| Cranking fuel | 9 (P28), 8 (P30) | `641C`, `14D1` | `62FF`, `13D3` |
| After-start fuel | 8 (P28), 7 (P30) | `619F`, `15AC` | `60A7`, `14A0` |
| Intake air temperature fuel correction | 7 | `6172`, `4942` | `607A`, `405E` |
| Injector dead time by battery voltage | 7 | `62E3`, `4A50` | `61D6`, `414F` |

Checked on every image of the corpus the two packs describe (34 and 38):

- On every image, for every curve, the stored breakpoints fall or stay and the last is 0.
- The loading instruction holds the curve's address on every image, with one exception: in `Crome-Stock-TypeR-P73-240cc.bin` the three bytes at `414E` are `6D FF FF` and not `60 D6 61`, so that tune does not read its injector dead time from `61D6`. The pack leaves the curve out for that image.
- The values are what an engine uses: idle speeds between 550 and 1700 rpm, cranking injector times between 6.7 and 96 ms, intake temperature corrections between 0.94 and 1.27, dead times between 0.25 and 2.6 ms.

On 304 the idle speed curve reads 1500 rpm at the coldest point and 620 rpm at the hottest, and the dead time 2.56 ms at 8.1 V and below and 0.40 ms at the top of the scale.

Units used: breakpoints of engine speed are on the doubling scale of the low-cam axis; temperatures are the sensor reading through the curve the research publishes, which is the one conversion that is fitted and not read from the ROM; battery voltage is the reading / 10.4; the dead time is in counts of 4 microseconds, because the firmware scales it by 5/4 together with the fuel before it reaches the timer of 3.2 microseconds ([Injector time](Injector-time.md)); the cranking fuel is still read in counts of 3.2 microseconds, which was not checked the same way.

To see it again: the tests `TheCurvesOfTheFactoryTypesReadSensiblyOnEveryImage` and `EveryParameterResolvesOnEveryImage`.

## Rev limits and option switches

Where they are comes from [honda-obd1-rom-research](https://github.com/VIRUXE/honda-obd1-rom-research), which found them on the reference ROMs 304 (P28 type) and 230 (P30 type). Checked here on every image of the corpus that the packs `obd1-p28` (34 images) and `obd1-p30` (38 images) describe.

**Rev limits.** Each limit is a crank period in a 16-bit word, low byte first: rpm = 1875000 / word. There are four: the speed above which fuel is cut and the speed below which it comes back, for the low and for the high cam.

| | Cut, low cam | Resume, low cam | Cut, high cam | Resume, high cam |
|---|---|---|---|---|
| P28 type | `649B` | `6495` | `64A7` | `64A1` |
| P30 type | `637B` | `6375` | `6387` | `6381` |

On all 72 images the four words read as speeds between 5699 and 9236 rpm, and the resume speed is at or below its cut. The values are the known ones: 7411 / 7296 rpm on 304, 8296 / 8224 rpm on 203. Most images hold the same pair for both cams; a few do not (`P61-USDM-215` holds 7500 for the low and 8188 for the high cam). A period moves in whole counts, so the limit moves in steps: about 29 rpm near 7400 rpm.

**Option switches.** The start-up code turns a run of bytes into flags: 0 is off, anything else is on.

| Switch | P28 type | P30 type |
|---|---|---|
| VTEC enabled | `60E6` | `6001` |
| Knock sensor enabled | `60E7` | `6002` |
| Oxygen sensor heater enabled | `60E8` | `6003` |
| Barometric sensor enabled | `60E9` | `6004` |
| Oxygen sensor enabled | `60EB` | `6005` |
| Injector test disabled | `60EC` | `6006` |
| EGR enabled | `60F0` | `6009` |
| Speed limiter disabled | `60F2` | `600B` |
| VTEC speed check disabled | `60FA` | `6010` |

On all 72 images each of these bytes is 0 or `FF`, and they differ between ROMs the way the engines do: the knock sensor is on in 17 images, the P30, P61 and PR3 ROMs among them, and VTEC is off in the ROMs of engines without it (P05, P06, PR4). That is the check that the bytes are the switches on every image and not only on the two reference ROMs.

Not checked: that each switch does on every image what it does on the reference ROM. The research read each of them in an emulated engine computer on the reference ROMs only. Two of them (oxygen sensor heater, barometric sensor) can be overridden by a link on the board.

To see it again: the test `LimitsAndSwitchesOfTheFactoryTypesReadSensiblyOnEveryImage`.

## Checksum

The firmware sums all 32768 bytes, 64 at a time in the background, and expects zero.

| | P30 type | P28 type | P72 type |
|---|---|---|---|
| On a mismatch it reads the option byte at | `0x6011` (code at `0x285A`) | `0x60FB` (`0x2BA9`) | `0x547E` (`0x2A1D`) |

If that byte is zero, as in the factory images, the ECU stores a fault code and resets; otherwise the mismatch is ignored. Tuning programs disable the check either by setting the byte or by replacing the read with a jump over the reset (`03 2A 2A` at `0x2A1D` in the P72 type).

Which byte can absorb a correction:

- `0x7FFF` is unused (`FF`) in the P30 and P28 types, and it is the byte CROME corrects.
- In the P72 type the tables run to `0x7FFF`. The four bytes after the vector table, `0x0038` to `0x003B`, hold an identifier that the firmware only copies to RAM at start-up (code at `0x258F`, `0x289C` and `0x2736` in the three types). Tools that edit P72-type ROMs correct the sum in `0x003B`, and so does the pack.

The factory images balance their sum somewhere in those identifier bytes: `0x0039` to `0x003B` differ from one ROM number to the next while `0x7FFF` stays `FF`.

## How to repeat this

```
python tools/research/survey.py          # the clusters
python tools/research/layout.py          # rows, columns and addresses, read from each image's code
python tools/research/layout.py --axes   # the axis bytes and multipliers per layout
rasm66k dasm 203stock.bin p30.asm
python tools/research/loads.py p30.asm 7000 77ff 4
```
