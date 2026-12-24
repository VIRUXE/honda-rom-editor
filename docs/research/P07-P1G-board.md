# The P07 / P1G board and the P28-230 program

What differs between the two-processor P07 / P1G board (board 02D01560, lean burn) and the board the P28-230 program was written for, how that was found out, and what the P28-230 source project changes to build for the P07 board. The wiki page [Tunes, programs and ECUs](https://github.com/VIRUXE/honda-rom-editor/wiki/Tunes) says how a tune is built for an ECU.

**Nothing in this note was run on a real engine computer.** The build was checked by assembling it, comparing the two images byte by byte, and reading the instructions back from the image with the disassembler, and it was run on a model of the P07 board in the virtual ECU (see [Run on the virtual P07 board](#run-on-the-virtual-p07-board)). That model was written from this note and from Honda's P07 program, so the run shows that the build reads and drives the pins this note names, not that the note is right about the board. Where the code does not show what a pin drives on the board, this note says so and the question is listed as open.

## Credit

The list of differences between this board and a P28 in the documentation of the [hts2p07](https://github.com/miro-builds/hts2p07) project was the lead for this work. Every difference in that list was then read in Honda's own P07 program, several more were found there, and none of that project's code is used. The two bench observations it reports are marked below as not checked.

## The images

All are 32768-byte images of the public archive `hondabase/files-archive`, folder `ecu-roms`. Listings were made with the `rasm66k` disassembler.

| Image | What it is |
|---|---|
| `37820-P28-L50.bin` | The P28 program the base assembles to. The base's `base_sha256` equals the hash of this file. A P28 address is therefore both a source address and an address in this image. |
| `p07-g01-252.bin` | Honda's P07 program, used as the reference. A 66207 program for the main processor of the two-processor board: same code base as the P28-230, with the same break and restart handler and register self-tests except at the places listed below (the starter read, the two port start values, the `P4` start value, `P4IO` and its self-test compare). It never addresses `4700h`. It sets `P4IO` to `0Ch` and uses the 82C55 at the same four addresses as the P28 (`0F00h`, `1F00h`, `2F00h`, `3F00h`). |
| `P07-225--.bin` | Another revision of the same main program. 682 bytes differ from `p07-g01-252.bin`. Every input and output instruction used below sits at the same address with the same bytes. Used only as a cross-check. |
| `p07-g01-218.bin` | Only `0000h` to `0F10h` holds code. It uses neither the 82C55 nor `4700h`, reads the A/D converter heavily and uses the serial port. This fits the second processor's program, not a main-processor program. That the chip is an M66201 cannot be confirmed from the image, and `rasm66k` decodes it with the 66207 register names, which may be wrong for that chip. Not used. |
| `P07-900-262MCU.bin` | A 66207 program wired like `p07-g01-252.bin` for every row below, but with other start values for `P0` and `P4`, and it does read `4700h` (at `27C2h`, `2B47h` and `4188h`). So it is for a board variant with something at `4700h`. Which board was not established. Not used. |
| `303stock-P07-D15Z1.bin` | A single-processor program wired like a P28 (`P4IO = 0Dh`, crank phase on `P4.0`, `4700h` read, knock-board exchange on `P1.7`). Not the two-processor board. Not used. |

RAM addresses differ between the P28-230 and the P07 program (the P07 RAM map is shifted: the P28 restart code `0EBh` is `0F6h` on the P07, the multiplexer arrays `3BEh` and `3C6h` are `3EBh` and `3F3h`). A signal is therefore matched by the structure and use of the routine it sits in, not by RAM address. Where an automatic alignment of the two listings was used, each pairing quoted here was then read by hand in both listings.

## The board as the two programs use it

| Item | P28-230 | P07, `p07-g01-252.bin` |
|---|---|---|
| 82C55 control word | `3F00h`, `90h` written at `51E4h` to `51E9h` | `3F00h`, `90h` at `4512h` to `4517h` |
| Port B (out, shadow `P0`) | `1F00h` | `1F00h` |
| Port C (out, shadow `P1`) | `2F00h` | `2F00h` |
| Port A (in) | `0F00h`, read at `51F6h`, `290Ah`, `2094h`, `27FDh`, `3C98h`, `4DFCh` | `0F00h`, read at `4524h` and `2578h` only |
| Port A image | `210h` = port A XOR `38h`, copy at `110h` | `22Fh` = port A XOR `37h`, copy at `133h` |
| Switch buffer | `4700h`, read at `220Eh`, `2581h`, `2940h`, `3CBBh` | never read |
| Switch image | `211h` = `4700h` XOR `1Ah`, copy at `111h` | none: the bits live in `22Fh` and on pin `P4.0` |
| `P4IO` | `0Dh` (`22FCh`); self-test at `3868h` | `0Ch` (`2028h`); self-test at `3125h` |
| `P4` at start | `F7h` | `FEh` |
| `P0` / `P1` at start | `EBh` / `44h` | `FBh` / `C8h` |
| A/D scan set-up | `CLRB ADSEL`, `ADSCAN = 10h` | the same |
| Multiplexer scan (`P2.5` to `P2.7` select) | `52DEh` to `52F7h`: `ADCR1H` to `3C6h[X1]`, `ADCR0H` to `3BEh[X1]` | `460Ch` to `4625h`: `ADCR1H` to `3F3h[X1]`, `ADCR0H` to `3EBh[X1]` |
| Once a revolution | `072Ch` to `073Fh` forces the multiplexer to input 0; `0B0Bh` to `0B18h` stores `ADCR0H` to `3BEh` and `0C2h`, `ADCR1H` to `3C6h` | no forcing, no such capture; `ADCR5H` to `0D9h` at `096Eh` |

The 82C55 start-up routine is the same in both programs line for line (`51E4h` to `5200h` against `4512h` to `452Eh`). Only the XOR mask after the port A read differs, and the RAM it lands in.

## One section per signal

"Inverted" means the RAM bit is the opposite of the pin as read. Names such as "VTEC pressure switch" are those of the P28 board documentation; this note establishes only that the same signal is on the same pin and has the same use.

### Starter

| | P28-230 | P07 |
|---|---|---|
| Where | `4700h` bit 0, read at `220Eh` (restart), `2581h` and `2940h` (image `211h`) | pin `P4.0`, read at each use, never stored in a switch byte |
| Polarity | not inverted | not inverted |
| Readers | `211h.0` at `3A0Ch`, `3A21h`, `3BDCh`, `4278h`, `42A0h`, `483Ch`; `111h.0` at `12E3h` | `MB C,P4.0` at `1F3Ch`, `0D8Eh`, `34A2h`, `3CD7h`, and four more at `32D9h`, `32F0h`, `3880h`, `38A3h` |

The restart handlers are identical around `220Eh` and `1F3Ch`. `P4.0` is an input on the P07 (`P4IO` bit 0 clear) and an output on the P28 (set). The four further P07 reads were counted, but each pairing with a P28 reader was not checked line by line.

Verdict: confirmed. Pin `P4.0`, bit 0, not inverted.

### VTEC pressure switch

| | P28-230 | P07 |
|---|---|---|
| Where | `4700h` bit 1 | port A bit 4 |
| Polarity | inverted (`1Ah` has bit 1 set) | inverted (`37h` has bit 4 set) |
| Readers | `211h.1` at `3D34h`, `5EABh`; `111h.1` at `120Ch`, `1226h`; `0AB8h` (no P07 counterpart found) | `22Fh.4` at `357Fh`, `5BC6h`; `133h.4` at `1DA2h`, `1DBCh` |

The routines pair up: `3D09h` to `3D40h` against `3557h` to `358Bh`, and the solenoid routines around `1206h` and `1DA2h`. The bit before it is the VTEC solenoid feedback in both. On the P28, port A bit 4 is also the automatic gearbox lock-up A feedback, read at `3C98h` only behind the automatic flag `216h.3`.

Verdict: confirmed. Port A bit 4, inverted.

### A/C request

| | P28-230 | P07 |
|---|---|---|
| Where | `4700h` bit 2 | port A bit 3 |
| Polarity | not inverted | not inverted (`37h` has bit 3 clear) |
| Readers | `4306h`, `4431h`, `4838h`, `2A93h`, `2C47h`, `5D1Eh`; `111h.2` at `155Ah` | `390Bh`, `3A3Ah`, `3CD3h`, `26FBh` to `2703h`; `133h.3` at `1045h` |

The clutch relay routines have the same frame (`42F9h` to `432Fh` against `38FEh` to `3941h`). The pairing of `2A93h` with `26FBh` was misaligned by the automatic alignment and was read by hand.

Verdict: confirmed. Port A bit 3, not inverted.

### The input ending in `211h.4`

| | P28-230 | P07 |
|---|---|---|
| Where | `4700h` bit 4 | port A bit 1 |
| Polarity | inverted | inverted (`37h` has bit 1 set) |
| Readers | `2946h` and `295Ch` (a debounce in the main loop), `4830h`, `47DEh`; also `43F6h`, `4479h`, `0D61h` | `257Eh` and `25B9h` (the same debounce), `3CCBh`, `3C88h` |

The three P28 readers without a P07 counterpart are on automatic-gearbox paths or absent on the P07.

Verdict: confirmed. Port A bit 1, inverted.

### The input ending in `210h.3` (power steering pressure switch)

| | P28-230 | P07 |
|---|---|---|
| Where | port A bit 3, inverted (`38h` has bit 3 set) | port A bit 2, inverted (`37h` has bit 2 set) |
| Readers | `2A8Fh`, `2D60h`, `2D73h`, `5EB4h` | `26FFh`, `2978h`, `298Bh`, `5BCFh` |

P28-230 tests only bits 3, 5 and 7 of `210h`. The P07 also reads `22Fh.2` at `59C3h`; no P28 counterpart was traced.

Verdict: confirmed. Port A bit 2, inverted.

### Service check

Port A bit 7, not inverted, in both programs. All seven pairs of readers align as identical code: `0952h` and `087Fh`, `0B98h` and `0A0Eh`, `25E3h` and `22D3h`, `36B1h` and `2F80h`, `3B89h` and `3456h`, `4281h` and `388Fh`, `4850h` and `3CE5h`.

Verdict: confirmed, the same on both.

### Crank phase output

The P28-230 puts the crank phase on pin `P4.0` (output). Honda's P07 program puts it on 82C55 port C bit 7, through the shadow `P1.7`, at the same program points:

| P28-230 | P07 | Place |
|---|---|---|
| `03C9h` `SB P4.0` | `03ADh` `SB P1.7`, then `LB A,P1`, `MOV DP,#02F00h`, `STB A,[DP]` | INT1 handler |
| `06DBh` `MB P4.0,C` | `0657h` `MB P1.7,C` and the same three instructions | tooth interrupt path |
| `0F54h` `MB C,P4.0` | `0C5Ah` `MB C,P1.7` | read-back, `JLT` follows |
| `1809h` `MB C,P4.0` | `113Bh` `MB C,P1.7` | read-back, `JLT` follows |
| `39AFh` `SB P4.0` | `328Ah` jumps to `5D0Eh` `SB P1.7` | start-up block; shadow only |
| `P4 = F7h` | `P1 = C8h` | both start the line high |

The P07 has one more `SB P1.7`, at `5D48h` with an immediate port C write, reached from `5D30h` in a path that has no P28 counterpart. It is not reproduced.

Verdict: confirmed as "the P07 puts on port C bit 7 what the P28 puts on `P4.0`, at the same points, with the same level at reset". What the line drives on the board is not shown by the code. "Crank phase" is hts2p07's name for it.

### Port B and port C start values

P28-230 `P0 = EBh` (`2297h`) and `P1 = 44h` (`229Dh`). P07 `P0 = FBh` (`1FC3h`) and `P1 = C8h` (`1FC9h`), in the same place of the identical restart handler.

| Bit | P28 | P07 | What the P28 does with it |
|---|---|---|---|
| port B bit 4 | 0 | 1 | automatic gearbox lock-up A, written at `3387h` |
| port C bit 7 | 0 | 1 | the crank phase of the P07 |
| port C bit 3 | 0 | 1 | knock-board data out, `4E23h`; the P07 never writes it |
| port C bit 2 | 1 | 0 | oxygen sensor heater, written at `102Ah`, `20A1h`, `44CAh`; the P07 writes `P1.2` only at `3221h` |

Verdict: confirmed. Port B `FBh`, port C `C8h`.

### D10, the electrical load detector

On the P28-230 it is multiplexer 1, input 0, in RAM `3C6h`. It is stored once a revolution at `0B13h` to `0B18h` and by the scan at `52E6h` to `52E8h`, and read by the routine at `3CF1h` (range `0Eh` to `DCh`, fault flag `99h.7`), at `3C17h`, `5390h`, `53BBh` and `5694h`.

On the P07 it comes from A/D channel 5. The routine at `3531h` to `354Fh` is the same routine (same default `25h`, same window `0Eh` to `DCh`, same fault bit), fed from RAM `0D9h`, which is written from `ADCR5H` at `096Eh` and `3552h` and set to `25h` at start-up (`21B8h` to `21BCh`). The P07's multiplexer 1 input 0 (`3F3h`) is written by the scan and read nowhere.

The other multiplexer cells map one to one (P07 address = P28 address + `2Dh`): `3C4h`/`3F1h`, `3C5h`/`3F2h`, `3C8h`/`3F5h`, `3C9h`/`3F6h`, `3C0h`/`3EDh`, `3C1h`/`3EEh`, `3C2h`/`3EFh`, `3CAh`/`3F7h`, `3CBh`/`3F8h`, `3CCh`/`3F9h`, `3CDh`/`3FAh`.

Verdict: confirmed. The electrical load is on A/D channel 5 (`ADCR5H`) in Honda's P07 program, and multiplexer 1 input 0 is unused there. The P28-230 already converts channel 5 (it reads `ADCR5H` at `1052h`, `3D64h`, `53CAh`) with the same scan set-up as the P07.

### Other differences found

**Knock-board exchange.** On every crank tooth P28-230 shifts a word out on port C bits 7 and 3 and writes port C (`4DFCh` to `4E2Dh`); nothing between `4DFAh` and `4E2Eh` tests a flag. The block is absent from the P07 program (the P28's `4DFAh` and `4E2Eh` pair with the P07's `41F7h` and `41F9h`). On the P07 board port C bit 7 is the crank phase, so a P07 build must leave the block out.

**`P4` start value and `P4.3`.** P28 `P4 = F7h`, P07 `FEh`: `P4.3` is 0 on the P28 and 1 on the P07. After the power-on check both clear `P4SF.3`. The P28-230 then writes `P4.3` from its PWM interrupt (`0338h`, duty kept 0, so it stays low). The P07 never writes `P4.3` after reset. What `P4.3` drives on the P07 board: not confirmed.

**`PWM0` (`P4.2`).** The P07 PWM interrupt (`0325h` to `0357h`) alternates `PWMR0` between `0001h` and `FFFFh` on a 49-step count. The P28-230 writes `PWMR0 = FFFFh` once (`234Dh`) and never again. What `P4.2` drives on the P07 board: not confirmed.

**The oxygen sensor heater check.** P28-230 compares port A bit 6 with its heater command (`2094h` to `20CBh`) and sets `9Bh.2` on a mismatch. The P07 has no such read. On the P07, port A bit 6 is a different input, so the check would compare the heater command with an unrelated switch.

**Automatic-gearbox reads.** `3C98h` (port A bit 4, the P07's VTEC pressure switch) and `3CBBh` (raw `4700h` bit 3) run only with `216h.3` set. `216h.3` comes from multiplexer 1 input 1, bit 7 (read at `76E0h`, copied at `55C5h` to `55CFh`), because ROM byte `6011h` is `00h`. On the P07, multiplexer 1 input 1 (`3F4h`) is read at `466Eh` and its bit 7 goes to `39Eh.1`, the bit the serial receive interrupt tests at `0211h`: the P07 uses that input for the job the P28 gives to multiplexer 0 input 5. Its level on a P07 board is not known. If it reads `80h` or more, the P28-230 program runs as an automatic on that board.

**Multiplexer inputs used differently.** P07 multiplexer 0 input 1 (`3ECh`) becomes a five-way selector into `214h.0` to `214h.4` (`4674h` to `4697h`), unless ROM byte `48E5h` is non-zero (it is `00h` in `p07-g01-252.bin`). The P28-230 reads its multiplexer 0 input 1 (`3BFh`) at `55B6h` and `5943h` for its own configuration. The P07 reads multiplexer 0 input 0 (`3EBh`) only at `3866h` and multiplexer 0 input 5 (`3F0h`) at `3859h`. The documentation of hts2p07 reports that multiplexer 0 input 0 reads a constant `FFh` on a bench P07; this was not checked here.

**Port A bit 6 is a switch on the P07.** `22Fh.6` is read at `3A6Fh`, `3C53h` and `3CEAh`, where the P28-230 reads `211h.5` (`45CEh`, `47ABh`, `4858h`). Eighteen places in the P28-230 read `211h.5`. Every one is behind the automatic gearbox flag, behind `227h.3` (which is 0 with this calibration: ROM byte `600Ch` is `00h`), or masked. Port A bit 0 (inverted into `22Fh.0`) is not tested by the P07.

**The factory datalog's serial set-up.** P28-230 sets `354h.1` at `56A9h` to `56B5h` when multiplexer 0 input 5 (`3C3h`, because ROM byte `6011h` is `00h`) reads `80h` or more. The stock serial receive tests it at `0209h`, and it picks which serial set-up is used. On the P07 that input (`3F0h`) is an analog value the factory program filters at `3859h` and `46BCh`, so with the factory datalog protocol this build may set the port up at the other speed, or not answer, on a P07 board. The HRE stream does not use `354h.1`.

**Reads of `P4.6`.** P28-230 reads `P4.6` at six places; Honda's P07 program never reads it. `P4.6` is an input on both boards (`P4IO` bit 6 clear in both). The places and their gates with the stock calibration: `3DA5h` and `3DACh` behind `216h.5`, which is 0; `108Bh` behind `115h.1` and `116h.5`; `450Fh` behind `21Ah.6` and a comparison on `0ADh`; `4550h` behind `21Ah.6`, `217h.5` and `215h.1` or `9Bh.1`, a gate that was not traced to the end; `5EBDh`, a bit of the tester status byte. What `P4.6` carries on the P07 board is not known.

**Outputs the P07 never drives.** Port B bit 4 (`P0.4`, P28 `3387h`), port B bit 6 (`P0.6`, P28 `2744h`, `274Ah`, `2752h`) and port C bit 6 (`P1.6`, P28 `44F3h`). The P07 sets port B bits 4 and 6 to 1 at reset and never writes them; port C bit 6 is 1 at reset in both programs and the P07 never writes it. Where these lines go on the P07 board: not confirmed. The documentation of hts2p07 removes the port B bit 6 toggle in its own patch.

**The exchange with the second processor.** Besides the 82C55 at `0F00h`, `1F00h`, `2F00h` and `3F00h`, `p07-g01-252.bin` reads two more external addresses. The routine at `46D8h`, called from `0CFCh` and `0D1Bh`, masks interrupts and reads `4B00h` into `r1` (`46EDh`) and `4D00h` into `r0` (`46EFh`), then keeps the word with its low six bits cleared in `168h`, `r0` bit 5 in `123h.0` and `r0 & 0Fh` in `1D2h`; `168h` is compared with `A800h` at `5C84h` and read at `16E3h`. The P28-230 has no such routine. This was found while building the board model in the virtual ECU (an earlier version of this note said no such access existed). That it is the second processor answering, and that the word is the wideband reading, is inferred: with nothing answering at those addresses Honda's P07 program sets code 48, the wideband sensor, and with a fixed byte there it does not. This build reads neither address and reads no wideband. Its restart path differs from the P28-230 only at `1F3Ch` (starter), `1FC3h` and `1FC9h` (`P0`, `P1`), `2011h` (`P4`), `2028h` (`P4IO`), the RAM initialisation and the shifted RAM map. How the main processor gets the wideband value is not shown by any external-bus access. The board documentation of hts2p07 reports the wideband input on pin `D12`, on A/D channel 3; the P07 reads `ADCR3H` at `2605h`, aligned with the P28's `29A1h`. Neither `D12` nor `D14` was checked here, and this build reads no wideband.

## What the P07 build changes

The source is `bases/p28-230/`. The assembler is given `ECU = 1` for the P07 board and `ECU = 0` for the P28, and the source tests `ECU_P07`. Every changed place has the form `IF ECU_P07`, the P07 instructions, `ELSE`, the stock instructions verbatim, `ENDIF`, and an assertion on the address after it, so no code moves. The P28 build is byte for byte the factory image. Bytes below are as read back from the built images.

### Inputs

| Address | Stock instruction | P07 build | Bytes |
|---|---|---|---|
| `220Eh` to `2212h` (starter at restart) | `MOV DP,#04700h` / `LB A,[DP]` / `SRLB A` | `MB C,P4.0` / `NOP` / `NOP` | `62 00 47 F2 63` to `C5 2C 28 00 00` |
| `22FCh` to `22FFh` (`P4IO`) | `MOVB P4IO,#00Dh` | `MOVB P4IO,#00Ch` | last byte `0D` to `0C` |
| `3868h` to `386Bh` (`P4IO` self-test) | `CMPB P4IO,#00Dh` | `CMPB P4IO,#00Ch` | last byte `0D` to `0C` |
| `2581h` to `2584h`, `2940h` to `2943h` (switch byte) | `MOV DP,#04700h` / `LB A,[DP]` | `CAL p07_switch_byte` / `NOP` | `62 00 47 F2` to `32 9A 78 00` |
| `290Ah` to `290Dh`, `51F6h` to `51F9h` (port A) | `MOV DP,#00F00h` / `LB A,[DP]` | `CAL p07_port_a` / `NOP` | `62 00 0F F2` to `32 B0 78 00` |

The two routines sit in free ROM at `789Ah` (see below).

`p07_switch_byte` (22 bytes) builds the byte the stock code would have read from `4700h`, so that the `XORB A,#01Ah` that follows and every reader of `211h` and `111h` stay as they are. It reads port A and the pin `P4.0`:

| Bit returned | Taken from | Reaches `211h` as |
|---|---|---|
| 0 | pin `P4.0` | `P4.0`, raw |
| 1 | port A bit 4 | not port A bit 4 (VTEC pressure switch) |
| 2 | port A bit 3 | port A bit 3 (A/C request) |
| 3 | 0 | 1 (`211h.3` is tested nowhere) |
| 4 | port A bit 1 | not port A bit 1 |
| 5 | port A bit 6 | port A bit 6 |
| 6, 7 | 0 | 0 (no automatic gearbox position switch, which is what a manual P28 reads at rest) |

`p07_port_a` (14 bytes) reads port A and copies bit 2 into bit 3, so that after the `XORB A,#038h` the power steering switch sits in `210h.3` as the P28 expects. Bits 5 and 7 pass through. Port A is read once.

Both routines use no RAM of their own. Each adds two bytes of return address to the stack at its call depth. The main program's stack use at the call sites was counted from the listing: 6 bytes in both builds, so the deepest use does not grow. The deepest stack use including interrupts was not measured against the limit. The call sites were checked for what is live in A, DP, the carry and the zero flag at each: none is read before it is loaded again.

### Outputs

| Address | Stock instruction | P07 build |
|---|---|---|
| `2297h` to `229Ah` (port B start) | `MOVB P0,#0EBh` | `MOVB P0,#0FBh` |
| `229Dh` to `22A0h` (port C start) | `MOVB P1,#044h` | `MOVB P1,#0C8h` |
| `22E5h` to `22E8h` (`P4` start) | `MOVB P4,#0F7h` | `MOVB P4,#0FEh` |
| `0F54h`, `1809h` (read-back) | `MB C,P4.0` | `MB C,P1.7` |
| `39AFh` (start-up) | `SB P4.0` | `SB P1.7` |
| `03C9h` to `03CEh` (INT1) | `SB P4.0` / `J 5F74h` | `J p07_crank_phase_int1` / `NOP` x 3 |
| `06DBh` to `06DFh` (tooth interrupt path) | `MB P4.0,C` / `SJ 067Ah` | `J p07_crank_phase_tooth` / `NOP` x 2 |
| `4DFCh` to `4E2Dh` (knock-board exchange, 50 bytes) | read port A, shift out `1CEh`, write port C | `SJ 4E2Eh` and 48 `NOP` bytes |
| `0338h` to `033Ah` | `MB P4.3,C` | `NOP` x 3 |
| `2744h` to `2747h`, `274Ah` to `274Ch`, `2752h` to `2754h` | `XORB P0,#040h`, `SB P0.6`, `RB P0.6` | `NOP` |

The two pieces at `78BEh` (`p07_crank_phase_int1`) and `78CAh` (`p07_crank_phase_tooth`) are 24 bytes together. Each does the instructions Honda's P07 program uses at the same point (set or move the bit in `P1`, `LB A,P1`, `MOV DP,#02F00h`, `STB A,[DP]`) and then jumps to where the stock code went. They are not called, so they use no stack.

The registers at the two sites: A and DP are dead at both (every path from there was traced to a load before a read), carry and the interrupt state are untouched, and the stored port C value is the image of that moment. The INT1 handler runs with interrupts enabled; `IE = 00A0h` lets in only timer 0 and timer 1, and neither of their handlers writes `P1` or port C. Register pointer set 2, whose DP the pieces change, has three users: the INT1 handler, the handler at vector `000Eh` and the serial receive handler. The serial receive handler cannot be interrupted by INT1 or the `000Eh` handler, so the pieces cannot catch it between two instructions. The pieces add no protection of their own against a stale port C write, as Honda's code adds none. Every other writer of port C in the main program has interrupts masked around the load and the store; the start-up call of `51E4h` from `4B13h` also runs with interrupts masked.

The knock-board skip: `4D81h` is entered only from `766Eh`, and every path of its caller `4CE5h` runs the exchange, so the P07 build now returns from `4E2Eh` right after `4DFAh`, the shape of Honda's P07 program. What the callers get back in A, DP, carry and zero was traced; none uses it before loading it again, and A is now a word where it was a byte (data-width flag 1 instead of 0), which every caller reloads before it matters. The skipped side effects (the port A read into `1D0h`, the frame into `0F0h`, the loads of `1CEh`) are used nowhere else, and `0F0h` is read only behind `233h.6`, which with ROM byte `6002h` equal to `00h` is never set.

The three NOPs at `0338h` remove only the write to `P4.3`: the PWM interrupt still computes the carry. The removed port B bit 6 instructions changed only the zero flag, which is rewritten before it is read.

### The electrical load and the heater check

| Address | Stock instruction | P07 build |
|---|---|---|
| `0B16h` to `0B17h` (once a revolution) | `LB A,ADCR1H` | `LB A,ADCR5H` |
| `52E6h` to `52EAh` (scan) | `LB A,ADCR1H` / `STB A,003C6h[X1]` | `J p07_load_scan` / `NOP` x 2 |
| `209Fh` to `20A0h` | `JNE label_20ca` | `NOP` x 2 |
| `20B9h` to `20BAh` | `JEQ label_20ca` | `NOP` x 2 |

`p07_load_scan` (15 bytes, `78D6h` to `78E4h`) stores `ADCR5H` into `3C6h` for scan index 0 and `ADCR1H` into `3C6h[X1]` for every other index, then jumps back to `52EBh`. For index 1 to 7 the state afterwards is exactly the stock state. The load detector therefore stays in the P28's cell `3C6h`, and its five readers are unchanged.

The multiplexer forcing at `072Ch` to `073Fh` is left alone: it is still needed for the `ADCR0H` capture at `0B0Bh` to `0B11h`.

The stock program's three other readers of A/D channel 5 now see the load detector's voltage on this board, and none can act on it with the stock calibration. `1052h` is behind `116h.5`, a copy of `216h.5`, which is 0 (ROM `600Bh` is `FFh` and bit 7 of `6016h` is 0). `3D64h` stores it to `0BFh`, whose readers are behind `216h.5` or compare it with `FFh` or `00h`, which can never branch. `53CAh` is a bit in the stored record of a fault code. A calibration that sets `216h.5` would change this.

The heater check keeps everything but its two branches to the fault. Nothing branches to `20CAh` any more, so every pass writes `9Bh.2 = 0`. With the comparison skipped, the two cases that used to raise the heater fault now take the normal path: the output write and its timer run, so the heater output follows the P28 cycle in every case. The other writers of `9Bh.2` (`44ADh`, `3A33h`, `261Dh`, `499Ch`, the RAM clear) only clear it or keep its value, so nothing in the P07 build can set it.

### Where the P07 code is

`bases/p28-230/src/788f_serial_comm_subroutine_788f.asm` has a run of `FFh` bytes after its routine, `789Ah` to `7A3Dh`. No label or immediate in the P28-230 source points into it. The P07 build puts its code there, from `789Ah` to `78E4h` (75 bytes); the label `p07_code_end` is `78E5h`, and the rest stays `FFh`. The P28 build leaves the whole run `FFh`. `7A4Dh` is a ROM option byte read at `7A41h` and must not be used.

The other long runs of `FFh` in the image were not used: `584Dh` to `58BEh`, `656Eh` to `6636h` and `69A8h` to `69E6h` are inside tables that are read, and `6D32h` to `6FFFh` lies in the calibration area.

### Checked how

- The P28 build has the SHA-256 recorded as `base_sha256` in `project.toml`; a test builds it and compares.
- A test builds both images and requires that every differing byte lies in a listed place, that each listed place really differs, and that the places do not overlap and do not contain the checksum byte.
- For each changed place a test reads the instructions back from the image with the disassembler and compares them with what is meant, including the exact instructions of the two input routines.
- The built P07 routines were run on the virtual ECU's P07 board model only (next section).

## Run on the virtual P07 board

The virtual ECU, [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli), has a model of this board, `--ecu p07`, described in its `docs/P07_BOARD.md` (on its `p07-board` branch, not yet published). The model was written from the facts of this note and from Honda's P07 program `p07-g01-252.bin`, not from this build: no switch buffer at `4700h` (a read there gets the open bus, `FFh`), the starter on `P4.0` as an input, port A with the P07 layout and the `37h` rest levels, the electrical load detector on A/D channel 5, no knock board. The second processor gives the heartbeat on `TRNSIT.3` as on a P28 and does not answer at `4B00h` and `4D00h`. The model's own check is Honda's P07 program: it boots, idles, engages the A/C clutch on the request at port A bit 3, switches VTEC on and sets one code, 48, which goes away when a byte answers at those two addresses; and Honda's P28 program on the model holds the fuel pump on through the whole priming (the starter read as engaged from the open bus at `4700h`) and sets codes 22 and 41, as the sections above predict.

The tests in `tests/HRE.Tests/P07VirtualEcuTests.cs` build an unchanged tune with the HRE stream for `p28` and for `p07-lean` and run each on that model. They are skipped when the virtual ECU found has no P07 board.

| Checked | P07 build on the P07 board |
|---|---|
| It starts and runs its main loop | Answers the HRE stream's ID request and sends frames |
| Engine speed, load and throttle from the control channel | 3000 and 1500 rpm come back as set; manifold pressure, throttle and injector time fall with them |
| Starter on `P4.0` | `211h.0` follows it |
| VTEC pressure switch on port A bit 4 | `211h.1` follows it |
| A/C request on port A bit 3 | `211h.2` follows it |
| The input on port A bit 1 | `211h.4` follows it |
| Electrical load on A/D channel 5 | `3C6h` follows the voltage: `33h` at 1 V, `80h` at 2.5 V, `CCh` at 4 V |
| Crank phase on port C bit 7 | The line moves at the points where the P28 build moves `P4.0` (twice between power-on and idle in the same run); `P4.0` is never driven |
| Fault flags `99h` to `9Dh` and stored codes `212h` to `215h` | Watched for a second at idle and again after the switch and load steps, of which the VTEC pressure switch is held for 3 s because the program takes 1.15 s of its own time to store code 22 for it: the same flags raised, the same flags standing and the same codes stored as the P28 build on the P28 board. At idle no code, no standing flag, and `9Ch.0` coming and going (below) |

`9Ch.0` is up in about 8 % of the readings at idle on both builds, and on Honda's own P28 program, so two single readings of the flags differ in about one comparison in seven. It is not a fault. The TDC edge falls between two crank teeth and waits for the next one (`0403h`); when the main loop finds it still waiting (`37C2h`) it takes the edge, leaves it for the tooth in `9Eh.7` and raises `9Ch.0`, and the next pass clears `9Ch` and `9Dh` (`49DDh`). Every such pass takes one from the counter `1A9h`, and every crank tooth sets that back to 45 (`03F9h`), so code 4, the crank sensor, needs 45 of them without a tooth: at idle the counter was never seen below 44. The teeth of the model's distributor are half a tooth from its TDC edge, which is a choice of the model, so how often the flag is up on a real engine is not known from this.

The emulator's `check` command, which drives key on, cranking, idles cold and warm, A/C, full throttle and the code read-out, gives the same picture: the P07 build on the P07 board runs without touching an address the board does not have, primes the pump for 2.1 s, idles, engages the A/C clutch, switches VTEC on at about 4880 rpm (the P28 build on the P28 board: 4875 rpm), stops fuel at 7420 rpm and stores no code. Its verdict is "could not tell" only because the model reports itself as not the whole board.

The negative controls, in the same tests: the P28 build on the P07 board does not follow the starter, the VTEC pressure switch, the A/C request, the brake input or the electrical load, reads the starter as engaged, and drives `P4.0`, the starter's pin on that board; under `check` it keeps the fuel pump on through the whole priming and sets codes 22 and 41. The P07 build on the P28 board follows none of those inputs either; under `check` its lamp never goes out, it sets code 22 and VTEC never switches on.

What this run cannot show:

- That the note is right about the board. The model and the build come from the same reading of Honda's P07 program, so a wrong reading would be wrong in both and pass.
- Electrical levels: thresholds, pull-ups, filtering, what a pin floats to.
- The second processor beyond its heartbeat: what it answers at `4B00h` and `4D00h`, whether it needs anything from port C bit 7, `P4.2`, `P4.3` or `PWM0`, and the lean-burn control it runs.
- Everything the model keeps as on a P28 because nothing says otherwise: the multiplexer inputs (questions 2 and 3), A/D channels 2 and 3, `P4.6`, what port C bit 2 drives.
- An engine that answers: fuel, spark and idle are not judged.

## What was left alone, and why

| Left as on a P28 | Why |
|---|---|
| The third `SB P1.7` at `5D48h` of the P07 program | Its purpose is not known and the P28-230 has no such path. |
| The `PWM0` routine of the P07 | A whole routine of unknown purpose. Listed as open. |
| The output of port B bit 4 at `3387h` | Honda's P07 program never writes it. Reached only behind the automatic flag `216h.3` (through `26B8h`, `31DBh`, `579Fh`, `3205h`, `57A9h`, `3225h`). On a manual board it does not run, and the start value is already `1` as on the P07. If the board's multiplexer 1 input 1 reads `80h` or more, it does run. |
| The output of port B bit 5 at `448Eh` and `47E8h` | `448Eh` (`MB P0.5, C`) is reached from `5FCEh` because `227h.3` is 0, and its first test, `216h.3` clear on a manual, leads to `RC`: after its start value of 1, this build writes port B bit 5 as 0 on every pass. The only other writer, `47E8h`, is skipped by `JBR 227h.3` at `45C5h`. Honda's P07 program has neither gate: from `3A6Bh` it runs the same routine every pass, reading port A bit 6 (`22Fh.6` at `3A6Fh` and `3C53h`), and writes port B bit 5 at `3C92h`, mostly as 1, and as 0 while `29Ch` is non-zero or under the routine's conditions. The name "IAB / shift light" for this line on a P28 comes from board notes; what it drives on the P07 board is not verified. Porting the routine was not done. |
| The output of port C bit 6 at `44F3h` | Honda's P07 program never writes it. It runs on every pass but always writes `1` with this calibration (`227h.1` comes from bit 7 of ROM byte `600Ah`; it writes `0` only if that bit is set), which is the reset level of both programs. A calibration with that bit set would drive it. |
| The reads of `P4.6` (`108Bh`, `3DA5h`, `3DACh`, `450Fh`, `4550h`, `5EBDh`) | Honda's P07 program never reads `P4.6`. Each read is behind a gate (see above); the gate of `4550h` was not traced to the end. |
| The factory datalog's choice of serial set-up from `354h.1` | It is read from multiplexer 0 input 5, which the P07 uses for something else (see above). The HRE stream does not use it. |
| The oxygen sensor heater output on port C bit 2 | The whole P28 heater control stays: `102Ah`, `20A1h` and `44CAh` with its timed cycle and its off conditions. Honda's P07 program writes `P1.2` only at `3221h`, from a level comparison on RAM `0D7h`, with no timed cycle and no feedback check. Whether port C bit 2 is the heater on the P07 board, and with which polarity, is not confirmed. |
| The other readers of `ADCR5H` (`1052h`, `3D64h` into `0BFh`, `53CAh` in the display of fault codes) | They now see the electrical load. With this calibration none of them can act on it (see the electrical load section). |
| The once-a-revolution capture of `ADCR0H` (multiplexer 0 input 0, where the P28 reads its oxygen sensor) | Honda's P07 program has no such capture and reads that input only at `3866h`. What it carries on a P07 board is open, so the oxygen sensor value this build uses for closed loop is not known to be right. |
| The heater check's two branches to the fault | They are skipped (see the electrical load section). The two cases that used to raise the fault now run the output write and its timer, so the heater output follows the P28 cycle in every case. |
| Readers of `211h.5` | Eighteen readers, all behind the automatic flag, `227h.3`, or masked (see above). |
| The knock decode | It runs only if a tune switches knock control on (`227h.6`, from bit 7 of ROM byte `6002h`). Then the read of port A bit 2 at `2800h` would read the power steering switch as the knock board's signal. |

## Open questions

1. **What `P4.2`, `P4.3` and port C bit 7 drive on the board, and what the second processor needs from the main processor.** The code shows that port C bit 7 carries what the P28 puts on `P4.0`, but not where it goes. If the second processor depends on it or on the `PWM0` output, the P07 build must reproduce them exactly; the build reproduces the first and not the second. A schematic trace of 82C55 pin `PC7` and of main processor pins `P4.2` and `P4.3` on a 02D01560 board, or a scope on `PC7` with the factory program running, would settle it.
2. **The level of multiplexer 1 input 1 on the P07 board.** It decides whether the program runs as a manual or as an automatic gearbox there (and so whether the reads at `3C98h` and `3CBBh` and the write at `3387h` run). It could be settled by measuring the input, or by choosing the ROM option path (`6011h` non-zero), which was not checked bit by bit.
3. **What is on multiplexer 1 input 0 and multiplexer 0 input 0 on the board.** The build no longer reads the electrical load on multiplexer 1 input 0. Multiplexer 0 input 0 is where the P28 program reads its oxygen sensor, once a revolution (`0B0Bh` to `0B11h`, into `3BEh` and `0C2h`). Honda's P07 program has no such capture and reads that input only at `3866h`. What it carries on a P07 board is open, so the oxygen sensor value this build uses for closed loop is not known to be right. The documentation of hts2p07 reports the input reading a constant `FFh` on a bench; this was not checked here.
4. **Port A bits 0 and 6 on the P07**: which connector pins, and whether the heater check, were it still active, would set a fault.
5. **What the heater output on port C bit 2 does on the P07 board**, and whether the P28 timed cycle is right for it.
6. **What the P07-only paths do** (`5D1Dh` to `5D51h` with the third `SB P1.7`, `59C3h` on `22Fh.2`, the `PWM0` routine).
7. **Which board `P07-900-262MCU.bin` is for** (it reads `4700h` with `XOR C0h`), and whether a P07 build should cover it.
8. **The exchange with the second processor at `4B00h` and `4D00h`.** What the two bytes are, whether reading them matters to the second processor, and whether a P07 build should read them (for the wideband value or for code 48) is open. This build does not read them.
9. **The stack.** Each new call adds two bytes at its depth. The main program's stack use at the call sites is 6 bytes in both builds, but the deepest stack use including interrupts was not measured against the limit.

Everything in the build waits for question 1 above all: until the program has run on a bench engine computer, treat every item here as read, not as proven.
