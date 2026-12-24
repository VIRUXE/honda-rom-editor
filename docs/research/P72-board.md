# The P72 board and the P28-230 program

What differs between the P72 (Integra GS-R, B18C1) and the board the P28-230 program was written for, as far as Honda's own P72 programs show it, and what the P28-230 source project changes to build for the P72. The wiki page [Tunes, programs and ECUs](https://github.com/VIRUXE/honda-rom-editor/wiki/Tunes) says how a tune is built for an ECU.

**Nothing in this note was run on a real engine computer.** The build was checked by assembling it, comparing the images byte by byte, reading the instructions back from the image with the disassembler, and running it in the `hondaecu-cli` emulator. That emulator has no P72 board: the build ran on its model of a P28 board, which shows that the program starts and runs and when it switches its outputs, and nothing about a real P72 board. No P72 board was looked at: everything said about the board is what a factory program does with it.

## The images

All are 32768-byte images of the public archive `hondabase/files-archive`, folder `ecu-roms`. Listings were made with the `rasm66k` disassembler. The two bytes at `0039h` identify the program.

| Image | `0039h` | What it is |
|---|---|---|
| `37820-P28-L50.bin` | `D4 28` | The P28 program the base assembles to (ROM number 230). A P28 address is both a source address and an address in this image. |
| `273stock.bin` | `6E 65` | A factory program of the P72 type, ROM number 273, the reference here. CROME's template made from it is named "P72 USDM Integra B18C1-3 (273)". |
| `269stock.bin` | `63 62` | Another factory program of the P72 type with VTEC and the intake runner valve, ROM number 269. The archive does not say which box it is from. Its hardware instructions are the same 385 as in 273, at the same addresses; its option bytes differ (below). |
| `274stock.bin`, `332stock.bin`, `p75-q01-270.bin` | | Factory programs of the same type for engines without VTEC. Used only as cross-checks: `P4SF`, its self-test and the fixed wait at power-on are the same in all five. |

The P72 programs are of another program type than P28-230 ([OBD1 firmware types](OBD1-firmware-types.md)): the code is at other addresses and part of the RAM is laid out differently (the P28's `0C1h` and `0C0h` are `0D9h` and `0D8h`, the multiplexer arrays `3BEh` and `3C6h` are `3CAh` and `3D2h`; the flags at `210h` to `236h` are at the same addresses). A signal is therefore matched by the structure and use of the routine it sits in. `tools/research/board_io.py` lists the instructions of a listing that touch the hardware and counts what two listings have more or less of; each pairing quoted here was then read in both listings. **Not every routine of the two programs was compared line by line**, and the analog multiplexer inputs were compared by how often each is read, except for those named below.

## What is the same

| Thing | P28-230 | 273 |
|---|---|---|
| Start values of the ports: `P0 = EBh`, `P1 = 44h`, `P2 = 1Fh`, `P3 = EFh`, `P4 = F7h` | `2297h` to `22E5h` | `2433h` to `2481h` |
| `P3IO = B1h`, `P3SF = FFh`, `P4IO = 0Dh` | `22D4h`, `22D8h`, `22FCh` | `2470h`, `2474h`, `2498h` |
| The 82C55 at `0F00h`, `1F00h`, `2F00h`, `3F00h`; port A read and inverted with `38h` | `51E4h` to `51FAh`, `290Ah` | `4FF3h` to `5009h`, `2C26h` |
| The switch buffer at `4700h`, inverted with `1Ah`; the starter read from it at a restart | `2581h`, `2940h`, `220Eh` | `2728h`, `2C3Fh`, `23AAh` |
| The heater check on port A bit 6 | `2094h` | `231Ch` |
| The knock board: its signal on port A bit 2, the exchange on `P1.7` and `P1.3` on every crank tooth | `27FDh`, `4DFCh` to `4E28h` | `29ABh`, `4CA2h` to `4CCEh` |
| The crank phase output on `P4.0` | `06DBh` | `06EEh` |
| The writers of port B bits 0, 1, 2, 3, 4, 6 and 7 and of port C bits 0 to 5 | one for one, for example bit 1 at `5FC3h`, bit 2 at `443Bh` and `4462h` | bit 1 at `4393h`, bit 2 at `44A3h` and `44C0h` |

Both programs keep the inverted port A in `210h` and the inverted switch buffer in `211h`, and test the same bits of them. Counted in the listings, bits 3, 5 and 7 of `210h` and bits 0, 1 and 2 of `211h` are tested equally often in both (4, 2, 7, 6, 3 and 6 times). Bit 4 of `211h` is tested 7 times in P28-230 and 3 times in 273, bit 5 14 and 9 times, and bits 6 and 7, the two gear inputs of an automatic gearbox, 7 and 3 times in P28-230 and never in 273: the 273 program has no code for an automatic gearbox on these inputs.

The option bytes of 273 (`5465h` on) say the same about the board as those of P28-230 (`6000h` on) with one exception: knock control is on in 273 (`5467h = FFh`) and off in P28-230 (`6002h = 00h`). The barometric sensor is read, the check of the transition input is made, and the board markings are read the P28 way (`5475h = FFh`, as `600Bh`).

## What differs

### `P4.2` and `P4.3` are plain port pins

| | P28-230 | 273 (and the four other programs) |
|---|---|---|
| `P4SF` at start-up | `FCh` (`2300h`): `P4.2` and `P4.3` are the outputs of the two PWM units | `F0h` (`249Ch`): both are plain port pins, holding their start values (`P4.2` 1, `P4.3` 0) |
| The power-on check | `2316h` to `2349h`: waits for `P4.2` and then `P4.3` to go low, high and low again, with a timeout; stops with `BRK` when a pin does not move or the PWM interrupt request is not set | `24B2h` to `24E5h`: counts `DP` down from `2E8h`, then `NOP`s; clears the interrupt request without testing it |
| After the check | `RB off(P4SF).3` (`2351h`): `P4.3` becomes a port pin | three `NOP`s (`24EDh`) |
| The register self-test | `CMPB P4SF, #0F4h` (`386Eh`) | `CMPB P4SF, #0F0h` (`375Ch`) |
| The PWM interrupt | `031Eh` to `0379h`: writes `P4.3` from a counter and the duty at `0DFh` (`0338h`), or loads `PWMR0` when `354h.0` is set | `0339h` to `034Ah`: saves and restores the interrupt mask and does nothing else |

On a P28 `P4.3` is a software PWM for the second lock-up solenoid of an automatic gearbox. On a P72 the same pin is one of the two outputs the intake runner valve can be on (next section), so it must not be pulsed.

With the P28-230 program's `P4SF` and the pins of a P72 behaving as the factory program expects them, nothing would be lost. With `P4SF = F0h` and the P28's power-on check left in, the program resets for ever: the emulator showed that (563 resets in the first second, the last at `2349h`), which is how the fixed wait was found.

### The intake runner valve

273, `4396h` to `43B4h`, on every pass of the main program:

```
4396  LCB  A, 5489h            ; FFh in 273 and 269, 00h in the three programs without VTEC
439A  JEQ  43B7h               ; 00h: no intake runner valve, nothing is written
439C  LB   A, #0D7h
439E  JBR  off(2EEh).2, 43A3h
43A1  LB   A, #0DCh
43A3  CMPB off(236h), A
43A6  MB   off(2EEh).2, C      ; 1: the engine speed is below the threshold
43A9  JBS  off(2EEh).3, 43B1h
43AC  MB   P4.3, C             ; 2EEh.3 clear: P4.3 is 1 below the threshold
43AF  SJ   43B7h
43B1  XORB PSWH, #080h
43B4  MB   P0.5, C             ; 2EEh.3 set: port B bit 5 is 1 at and above the threshold
```

`236h` is the engine speed byte of the low-cam tables, written by the same instruction in both programs (`XCHGB A, off(236h)`, P28-230 `07FAh`, 273 `0816h`). `DCh` is 5750 rpm and `D7h` about 5440 rpm on that scale: the valve switches at 5750 rpm going up and at 5440 rpm going down. `2EEh.3` is bit 7 of the option byte `5475h` (`53BEh` to `53C3h`): set in 273, clear in 269. So **the 273 program switches port B bit 5, and the 269 program switches `P4.3`, with the opposite level.** These are the only writes of port B bit 5 in the P72 programs, and the only write of `P4.3` after its start value.

In P28-230 port B bit 5 is written at `448Eh` from a carry worked out at `4468h` to `448Dh`: always 0 with a manual gearbox, and from A/D channel 7 with an automatic one. A second writer at `47E8h` is behind `227h.3`, which is 0 while `600Ch` is `00h`.

### Smaller differences, left alone

| Thing | P28-230 | 273 |
|---|---|---|
| Port C bit 6 (`P1.6`) | written at `44F3h`; the value is 1, its start value, while `227h.1` is 0, and `227h.1` comes from `600Ah = 00h` | never written; stays at its start value 1 |
| A/D channel 3 | read at `29A1h` into a check whose limits are `FFh` | not read |
| A/D channel 7 | read at `4472h` (the automatic gearbox's port B bit 5) and `4812h` | read at `45DFh` only |
| Port A bit 4 | read at `3C98h` in the automatic gearbox's lock-up check | not read there |
| `4700h`, read a third time | at `3CBBh`, in the automatic gearbox's lock-up check | at `5158h`, and inverted |
| Timers 2 and 3 in the self-test | set up and tested at `37E9h` to `3801h` | `SB TCON3.3` at `3709h` only |
| Timer 2's register | loaded with the captured count at `03B0h` | the count is kept in RAM (`0380h`) |
| `P4.0` | set at `03C9h` and `39AFh` | also set at `06AEh` |
| Multiplexer 0 input 6 (`3C4h`) | read at `2196h` | its counterpart is not read at the paired place |

None of these makes the P28-230 program drive a pin in a way the P72 program does not, with the option bytes as they are.

## What the P72 build changes

`ECU` is 3 for the P72, tested as `ECU_P72` in the source. The P28 build stays the factory image, and the P07 / P1G build stays the image it was; tests hold both.

| Address | P28 build | P72 build | Read in |
|---|---|---|---|
| `2300h` | `MOVB off(P4SF), #0FCh` | `MOVB off(P4SF), #0F0h` | 273 `249Ch` |
| `2316h` to `2353h` | the power-on check of the PWM pins | the fixed wait, the same 62 bytes as 273 `24B2h` to `24EFh` | 273 |
| `386Eh` | `CMPB P4SF, #0F4h` | `CMPB P4SF, #0F0h` | 273 `375Ch` |
| `0338h` | `MB P4.3, C` | three `NOP`s | 273's PWM interrupt writes no pin |
| `4468h` | `JBR off(216h).3, 448Dh` | `J p72_intake_runner` | 273 `4396h` to `43B4h` |
| `789Ah` to `78ABh` | `FFh` | the routine below | the same |

```
789A  LB   A, #0DCh        ; closed so far: it opens from this speed up
789C  MB   C, P0.5
789F  JGE  78A3h
78A1  LB   A, #0D7h        ; open so far: it closes below this speed
78A3  CMPB off(236h), A
78A6  XORB PSWH, #080h
78A9  J    448Eh           ; MB P0.5, C
```

This routine is ours; the thresholds, the comparison, the inversion and the output are Honda's. The 273 program keeps the last state in `2EEh.2`, which after each pass is the opposite of the output; the P28-230 program has no such bit to spare without taking RAM, so the routine reads the output bit back instead. `P0` is a register of the processor that only this routine and the start-up write in bit 5 (`2297h` sets it; `2744h` toggles bit 6 only; `47E8h` never runs), so it holds what was last written. The start value of the bit is 1 in both programs, and the first pass sets it to 0 in both.

The rest of the interrupt at `031Eh` is left as it is: it still counts, and still raises the tick flag `09Eh.3`, which the rest of the P28-230 program uses. Only the pin write is gone, as in the P07 / P1G build.

The automatic gearbox's use of port B bit 5 (`446Bh` to `448Dh`) is no longer reached in the P72 build.

### Checked how

- A test builds the P28 and the P72 image and requires every differing byte to lie in the listed places, also with the HRE stream and with every feature off.
- For each place a test reads the instructions back from the image; the power-on wait is compared instruction by instruction, and a test requires that no instruction of the image writes `P4.2` or `P4.3`, and that port B bit 5 is written only at `448Eh` and `47E8h`.
- The P28 build is compared with the factory image, and the P07 / P1G build with its recorded hash.
- In the emulator (`hondaecu-cli check`, P28 box) the build starts without a reset, primes the pump, fires the four injectors and the coil through cranking, idle and a full-throttle sweep, and the check-engine light stays off with no code. `hondaecu-cli record` of the same drive, against the P28 build: port B bit 5 goes to 0 in the first 50 ms, to 1 at 5755 rpm in the full-throttle leg (`236h = DCh`) and back to 0 at 5427 rpm in the lift-off leg (`236h = D6h`); it is 0 throughout in the P28 build. The means of injection time, ignition angle and idle valve duty of every leg agree to within 0.2 %.

## What was left alone, and why

| Left as on a P28 | Why |
|---|---|
| Knock control | 273 has it on. Its thresholds and tables are in the P72 program type, at other places and partly in another form; the base holds the P28-230 code with knock control off and no calibration for a B18C1. The knock sensor is not listened to. |
| The 269 program's wiring | That program puts the intake runner valve on `P4.3`, reads the board markings the other way (`5475h = 00h`) and does not read a barometric sensor (`5469h = 00h`). On a box of that kind this build leaves `P4.3` low, so the valve never moves, and switches port B bit 5, which is something else there. |
| Port C bit 6 | Written with its start value; see above. |
| An automatic gearbox | The 273 program never tests the gear inputs of an automatic gearbox, and the automatic paths of the P28-230 program have no counterpart to compare with. The build takes away the two things the P28-230 program does for an automatic gearbox on these pins (the pulses on `P4.3` and its use of port B bit 5), so it is not for an automatic gearbox. |
| How the engine is run | Fuel, ignition, idle and VTEC logic are the P28-230 program's. A tune on this base is a tune on the P28-230 program. |

## Open questions

1. **Which boxes carry which wiring.** 273 and 269 differ in where the intake runner valve is. Which case labels go with each is not known from the images. Until it is, the build is for the box whose factory program is 273.
2. **What port B bit 5 drives on a box of the 269 kind**, and what `P4.2` and `P4.3` drive on a box of the 273 kind, if anything.
3. **Knock control for this base**: whether the P72 type's knock calibration can be carried over as a feature.
4. **The levels of the two board markings on a P72.** They decide the gearbox and whether an electrical load detector is taken as fitted.
5. **The routines not compared line by line**, the analog multiplexer inputs in particular.

Until the program has run on a bench engine computer, treat every item here as read, not as proven.
