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

Names in `src/` are mostly generic (`engine_subroutine_XXXX`); they say where a routine is, not what it does.
