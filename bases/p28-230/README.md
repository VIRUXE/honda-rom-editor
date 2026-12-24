# P28-230 base

The stock Honda P28-230 program (OBD1, OKI MSM66207) as assembly source. Assembled with the defaults in
`config.inc` and `ECU` set to 0 (the P28 board it was written for), it gives back the factory image byte
for byte: the first 32 KiB hash to the `base_sha256` in `project.toml`.

The factory image itself is not part of this repository.

- `main.asm` is the entry point; `src/` holds one file per routine, `tables/` the calibration data.
- `features/` holds the routines that can be switched: the DTC freeze frame, the EVAP purge and the datalog
  serial routine (the factory one, or the HRE stream).
- `config.inc` holds the defaults of the switches; the editor passes the chosen values to the assembler.
- `definitions.toml` describes the maps and values the editor shows.

The base also builds for the P07 / P1G two-processor board (`ECU` set to 1, tested as `ECU_P07` in the source). Every changed place has the form `IF ECU_P07`, the P07 instructions, `ELSE`, the stock instructions, `ENDIF`, so the `ECU` 0 build is unchanged. The code the P07 build adds sits in the free run of `FFh` bytes at 789Ah in `src/788f_serial_comm_subroutine_788f.asm`. It has never been run on a real engine computer; see `docs/research/P07-P1G-board.md` and the open points of the `p07-lean` entry in `project.toml`.

It builds for the P30 for Japan (`ECU` 2, `ECU_P30`) and for the P72 whose factory program is number 273 (`ECU` 3, `ECU_P72`) in the same way. The P30 build changes two option bytes and how one board marking is read; the P72 build makes `P4.2` and `P4.3` plain port pins and switches the intake runner valve, with a short routine of its own at 789Ah. Neither has run on a real engine computer; see `docs/research/P30-board.md`, `docs/research/P72-board.md` and the open points of the two entries in `project.toml`.

Names in `src/` are mostly generic (`engine_subroutine_XXXX`); they say where a routine is, not what it does.

## Technical notes on the features

The editor shows the features of `project.toml` in plain words. What the source says about each, with the addresses, instruction and pin names, is here, under its key.

### `FEATURE_DTC_FREEZE_FRAME`

Stock: on the first stored DTC the ECU snapshots sensor values into RAM 0x340–0x34F. Off: the routine is replaced by RT (the snapshot is never taken; the DTC itself is still stored).

### `FEATURE_EVAP_PURGE`

Stock: the ECU drives the purge-cut solenoid (believed to be output P0.1) once warm. Off: a 3-byte jump patch keeps it on the cold/cranking path. The output pin and polarity are inferred from the code, not verified on hardware.

### `DATALOG_PROTOCOL`

Which serial routine is assembled into the ROM, and so which logger can read it.

- `stock`: The routine the ROM came with: the dealer tester's protocol, 9470 baud on one wire.
- `hre-stream`: Frames with a sequence number, the ECU's time and a check, 38400 baud on two wires. All values of a frame are copied in one go.
