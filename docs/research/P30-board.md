# The P30 board and the P28-230 program

What differs between the P30 and the board the P28-230 program was written for, as far as Honda's own P30 programs show it, and what the P28-230 source project changes to build for the P30. The wiki page [Tunes, programs and ECUs](https://github.com/VIRUXE/honda-rom-editor/wiki/Tunes) says how a tune is built for an ECU.

**Nothing in this note was run on a real engine computer.** The build was checked by assembling it, comparing the images byte by byte, reading the instructions back from the image with the disassembler, and running it in the `hondaecu-cli` emulator. That emulator's P30 box is a model of a P28 board with a knock board added, so a run there shows that the program starts and runs, and nothing about a real P30 board. No P30 board was looked at: everything said about the board is what a factory program does with it.

## The images

All are 32768-byte images of the public archive `hondabase/files-archive`, folder `ecu-roms`. Listings were made with the `rasm66k` disassembler. The three bytes at `0039h` identify the program.

| Image | `0039h` | What it is |
|---|---|---|
| `37820-P28-L50.bin` | `D4 28 02` | The P28 program the base assembles to (ROM number 230). A P28 address is both a source address and an address in this image. |
| `203stock.bin` | `7F 31 00` | A factory P30 program, ROM number 203, the reference here. CROME's template made from it is named "P30 JDM Civic B16A (203)". |
| `p30-900JDM-AT.bin` | `C6 32 00` | A factory P30 program for an automatic gearbox, by its file name for Japan. 14 bytes below `6000h` differ from 203, all of them numbers inside instructions. |
| `p30-j00-240.bin` | `98 4B 00` | A later factory P30 program for Japan, ROM number 240. 59 bytes below `6000h` differ from 203: numbers, and twelve places that jump to code added from `7A4Eh` on. |
| `P30_G00_209_EDM.bin` | `47 2D 00` | The factory program of the P30 for Europe (`37820-P30-G00`), ROM number 209; CROME's template made from it is named "P30G EDM Civic B16A2 (209)". 38 bytes below `6000h` differ from 203, all numbers and tables. |
| `P30USDMCivicD16Y8203.BIN` | `7F 31 00` | The 203 program changed by a tuning program (its serial routine at `0209h` is replaced and a jump is patched in at `285Ah`). Not a factory image. Not used. |

No factory program of a P30 sold in the USA is in the corpus.

## The finding: the same program, at the same addresses

The four factory P30 programs are of the same program type as P28-230 ([OBD1 firmware types](OBD1-firmware-types.md)), and more than that: the code sits at the same addresses. Between `37820-P28-L50.bin` and `203stock.bin`, 433 bytes differ below `6000h`, in 221 runs. Read instruction by instruction in the two listings:

- **Every instruction that touches the hardware is the same.** `tools/research/board_io.py` lists the instructions of a listing that name a port (`P0` to `P4`, their direction and function registers), the 82C55 (`0F00h` to `3F00h`), the switch buffer (`4700h`), an A/D result, a timer, the PWM or the serial registers, the transition detector, or the interrupt enable register. P28-230 and each of the four P30 programs hold the same 415 such instructions. For 203, 209 and the automatic program they are also at the same addresses; in 240 some have moved with the added code.
- **About 190 instructions differ only in a number**: a threshold, a count, a step. None of them is a port value, a bit mask of a port or an address. They are calibration that lives in the code and not in a table.
- **Three pieces of engine logic differ:**

| Address | P28-230 | P30, 203 |
|---|---|---|
| `0C95h` | `CMPB (1CAh)[USP], #003h` / `JNE 0C9Dh` / `LB A, #0FFh`, the value that goes to `23Bh` | `J 789Ah`: a routine at `789Ah` to `78ADh`, in the run that is free in P28-230, which adds a comparison of `0C1h` with `28h` |
| `181Dh` to `1827h` | three `NOP`s, then `J 7A3Eh`: a routine at `7A3Eh` that tests `116h.2` and the ROM byte `7A4Dh` | `MB off(11Ch).5, C`, then `JBR off(116h).2, 184Ah` in place; `7A3Eh` to `7A4Ch` is `FFh` |
| `3539h`, `3543h` | `LB A, off(2A0h)`, `LB A, off(2A2h)` | `LB A, off(29Fh)`, `LB A, off(2A1h)` |

- **Tables that are empty in P28-230 are filled in the P30 programs**: `584Dh` to `58C0h` (read from `584Dh` at `10DCh` and from `5869h` at `5815h`), `656Fh` to `65C5h` (read at `0C8Fh`) and `65CDh` to `663Ah` (read at `4592h`). What they hold was not traced.

So Honda's P30 program drives a P30 board through the same pins, in the same way, as the P28-230 program drives a P28. The boards differ in what is fitted to them, and the programs say so in the option bytes.

## The option bytes

At start-up the program turns the bytes from `6001h` on into flags (`5560h` to `567Eh`, continued at `76C9h` and `5EE4h`): 0 is off, anything else is on. With `6011h` equal to `00h`, as in every image here, the rest of the board's description is read from two analog board markings: multiplexer 0 input 1 (RAM `3BFh`, kept in `r1`) and multiplexer 1 input 1 (`3C7h`, `r2`).

| Byte | Flag | P28-230 | 203 | 900 (automatic) | 240 | 209 (Europe) |
|---|---|---|---|---|---|---|
| `6001h` | `216h.4` | `FF` | `FF` | `FF` | `FF` | `FF` |
| `6002h` | `227h.6`, knock control | `00` | `FF` | `FF` | `FF` | `00` |
| `6003h` | `216h.6` | `FF` | `FF` | `FF` | `FF` | `FF` |
| `6004h` | `227h.4`, barometric sensor | `FF` | `00` | `00` | `00` | `00` |
| `6005h` | `219h.1` | `FF` | `FF` | `FF` | `FF` | `FF` |
| `6006h` | `217h.3`, injector check off | `00` | `FF` | `FF` | `FF` | `FF` |
| `6007h` to `600Ah` | | as P28-230 in all four | | | | |
| `600Bh` | how the board markings are read | `FF` | `00` | `00` | `00` | `FF` |
| `600Ch`, `600Dh`, `600Fh` to `6011h` | | `00` in all five | | | | |
| `600Eh` | part of an identity byte | `00` | `FF` | `FF` | `FF` | `FF` |

`6012h` to `601Ah` are read only when `6011h` is not zero. The names "knock control", "barometric sensor" and "injector check" are those of [OBD1 firmware types](OBD1-firmware-types.md); what each flag does was read here in the code, as follows.

### `6004h`: the barometric sensor

`227h.4` is tested at `3C2Ah`. Clear, the program stores the fixed value `F9h` into `0A4h` (`3C30h`) and never looks at multiplexer 0 input 3 (`3C1h`). Set, it checks that input against the limits at `3C37h` and `3C41h` (`E6h` and `51h` in P28-230; `FFh` and `00h`, no limit at all, in 203) and converts it. All four factory P30 programs hold `00h`: none reads a barometric sensor. The P28-230 program on a P30 board would read whatever that board has on multiplexer 0 input 3 and, outside `51h` to `E6h`, set the fault `99h.2` (`5FAEh`).

### `6006h`: the check of the transition input

`217h.3` (copy `117h.3`) is tested at `062Ch` and `147Bh`. Clear, the program looks after each scheduled injection whether transition input 2 of the main processor has fired (`RB TRNSIT.2`) and sets the fault `9Ch.6` if it has not. Set, both checks are jumped over. All four factory P30 programs hold `FFh`: none uses that input. The flag is also tested at `5F3Bh` and `785Dh`, in two pieces of code that 203 holds at the same addresses and that were not traced further; with the flag set both are jumped over there too.

### `600Bh`: how the board markings are read

| Flag | With `600Bh` not zero (P28-230, 209) | With `600Bh` zero (203, 900, 240) |
|---|---|---|
| `216h.0` (`5601h`) | bit 6 of `r2`, inverted | the same |
| `216h.3`, automatic gearbox (`55D0h`) | bit 7 of `r2` | the same |
| `216h.2` (`55ECh`) | 0 | bit 6 of `r2`, inverted |
| `217h.6` (`561Ch`) | bit 7 of `r1`, inverted | `216h.2` |
| `216h.5` (`5634h`) | 0 | bit 7 of `r1` |

`217h.6` is "an electrical load detector is fitted": set, the routine at `3CE5h` checks multiplexer 1 input 0 (`3C6h`) against `0Eh` to `DCh` and sets the fault `99h.7` outside it; clear, that check is skipped. It is tested at twelve more places, the routine that writes port B bit 3 (`439Ah`) among them, and its copy `117h.6` at two. So the programs for Japan take that fact from another marking than P28-230 does: from bit 6 of multiplexer 1 input 1, where P28-230 takes bit 7 of multiplexer 0 input 1. On their boards that second marking says something else, namely `216h.5`.

`216h.2` is read at `0C27h`, `1A4Bh`, `3AB2h`, `44D3h`, `4A5Ah` and `7A3Eh`. At `4A5Ah` it lets the flag `0A0h.0` be set, which is read at `3AB5h`, in the injector routine, and at `1A4Eh`, in the idle valve routine. Another research names the option the road speed limiter; this note did not establish more than the above.

`216h.5` switches on a whole feature: an analog input on A/D channel 5 (`1052h`, `3D64h`, into `0BFh`), checked against the pin `P4.6` (`108Bh`, `3DA5h`, `450Fh`), a correction chosen from the table at `584Dh`, and an output on port B bit 6 that is toggled at `2744h`. In P28-230 every threshold of that feature is `FFh` and its table is empty; in 203 they are filled in. What the sensor and the output are was not established.

### `6002h`: knock control

`227h.6` is tested at `0A95h`, `0CD5h`, `15AEh`, `16A9h`, `27F7h` and `3D44h`. The three programs for Japan have it on, the program for Europe and P28-230 off. The exchange with the knock board on every crank tooth (`4DFCh` to `4E2Dh`) is not behind the flag and is the same in all five programs.

## What the P30 build changes

`ECU` is 2 for the P30, tested as `ECU_P30` in the source. The P28 build stays the factory image, and the P07 / P1G build stays the image it was; tests hold both.

| Address | P28 build | P30 build | Read in |
|---|---|---|---|
| `6004h` | `FFh` | `00h`: the barometric sensor is not read | all four P30 programs |
| `6006h` | `00h` | `FFh`: the transition input is not checked | all four P30 programs |
| `5EE4h` | `MB C, off(00216h).2` | `MB C, off(00216h).0` | 203, 900, 240: `217h.6` is bit 6 of `r2`, inverted |
| `5615h` | `JEQ 561Ch` | `SJ 561Ch` | the same |

The last two rows are instructions of our own that rest on Honda's fact. In the programs for Japan `600Bh` is zero, so `216h.2` holds bit 6 of `r2` inverted and `217h.6` is copied from it. The build leaves `600Bh` as it is, because zero would also switch on `216h.2` and `216h.5`, whose code the P28-230 program holds without its calibration. With `600Bh` not zero `216h.2` is 0, so the build takes the carry from `216h.0`, which holds the same bit (`55FBh` to `5601h`), and the `SJ` keeps it where the `JEQ` would have replaced it by bit 7 of `r1`. Nothing after `561Ch` uses what the skipped instructions would have left in A: the next load of A is at `5624h` or `562Ch`.

### Checked how

- A test builds the P28 and the P30 image and requires every differing byte to lie in the four listed places, also with the HRE stream and with every feature off.
- For each place a test reads the instructions back from the image.
- The P28 build is compared with the factory image, and the P07 / P1G build with its recorded hash.
- In the emulator (`hondaecu-cli check`, P30 box, its stock P30 car) the build starts without a reset, primes the pump, fires the four injectors and the coil through cranking, idle and a full-throttle sweep, and the check-engine light stays off with no code. `hondaecu-cli record` of the same drive, against the P28 build on the same box: `217h` differs in bit 3 and `227h` in bit 4 from start-up on, `0A4h` holds `F9h` where the P28 build holds `D2h`, the ports take the same values, and the injection time is 2 to 3 % shorter in every leg with the engine running (2564 µs for 2632 µs at warm idle, 7403 µs for 7574 µs at full throttle) and 8 % longer while cranking (7741 µs for 7179 µs). That is the fixed pressure: `F9h` stands for more than the pressure the emulator's sensor reports at sea level. Honda's P30 fuel tables are made for that fixed value; a tune made on a P28 gets that much less fuel on this build.

## What was left alone, and why

| Left as on a P28 | Why |
|---|---|
| Knock control (`6002h`) | The programs for Japan have it on, with thresholds in instructions and tables the base does not hold. Switching it on with the P28-230 numbers would be a guess. The knock sensor is not listened to. |
| `216h.2` and `216h.5` (`600Bh`) | See above: the first is left off on purpose, the second has no calibration in the base. On a board whose marking says the feature of `216h.5` is fitted, this build does not run it, and port B bit 6 is held at 1 (`274Ah`). |
| `600Eh` | It only enters the identity byte the program keeps at `397h` (`48E6h` to `4921h`), which no instruction reads back. |
| The three pieces of engine logic and the numbers inside instructions | They are how the P28-230 program runs an engine, not how it reaches the board. A tune on this base is a tune on the P28-230 program. |
| The 240 program's added code | Twelve hooks into code from `7A4Eh` on. Its hardware instructions are the same 415. |

## Open questions

1. **Which P30 this is.** The build follows the three programs for Japan. The program for Europe (209) agrees with them on the barometric sensor and the transition input, but reads the load detector's marking the P28 way and has no knock control. A P30 for the USA was not studied at all.
2. **What the feature behind `216h.5` is**: the sensor on A/D channel 5, the switch on `P4.6`, the output on port B bit 6.
3. **Whether `216h.2` is the road speed limiter**, and nothing else.
4. **The levels of the two board markings on a P30.** They decide the gearbox, the load detector and, in the factory program, the two flags above. They could be measured on a board.
5. **The unused tables** at `656Fh` and `65CDh`, and whether a knock calibration could be carried over as a feature of the base.
6. **The two pieces of code behind `217h.3`** at `5F3Bh` and `785Dh`.

Until the program has run on a bench engine computer, treat every item here as read, not as proven.
