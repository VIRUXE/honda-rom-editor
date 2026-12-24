; friendly names for generated labels (NAME EQU tbl_xxxx)
; Bound by definitions.toml.

; Main maps: 20 rows (RPM) x 10 columns (MAP), one byte per cell, row-major.
fuel_low_cam            EQU tbl_7032            ; 200 cells, then 10 column multipliers at 70FA
fuel_high_cam           EQU tbl_7104            ; 200 cells, then 10 column multipliers at 71CC
ign_low_cam             EQU tbl_724e            ; 0.25 deg per count, -6 deg offset
ign_high_cam            EQU tbl_7316
fuel_low_cam_multipliers  EQU tbl_7032 + 200    ; one per column: the ECU uses cell x multiplier
fuel_high_cam_multipliers EQU tbl_7104 + 200

; The steps of the main maps, one byte each.
load_steps              EQU tbl_7000            ; 10 columns: MAP code, kPa = code x 0.36105 + 11.43
rpm_steps_low_cam       EQU tbl_700a            ; 20 rows: doubles every 64 steps from 500 rpm
rpm_steps_high_cam      EQU tbl_701e            ; 20 rows: rpm = code x 35.2126

; Not editable as words: little-endian period / log-rpm byte codes.
rev_limit_high_cam      EQU tbl_6385 + 2        ; fuel cut, crank period: rpm = 1875000 / period
vtec_window_low         EQU tbl_6432            ; disengage, engage (load-dependent window)
vtec_window_high        EQU tbl_6432 + 2        ; disengage, engage (any-load window)

; The datalog protocol the ROM is built with (project.toml, [[options]]): 0 factory, 1 HRE stream.
HRE_STREAM              EQU DATALOG_PROTOCOL == 1
                        ASSERT DATALOG_PROTOCOL <= 1, "DATALOG_PROTOCOL has no routine of that number"

; The board the ROM is built for (project.toml, [[ecus]]): 0 is the P28, 1 is the P07 / P1G board with the second processor, 2 is the P30 for Japan, 3 is the P72 of the 273 program.
ECU_P07                 EQU ECU == 1
ECU_P30                 EQU ECU == 2
ECU_P72                 EQU ECU == 3

; The two sets of enabled interrupts the factory program switches between. The HRE stream sends from the transmit interrupt, bit 2, which the factory never enables.
IE_NORMAL               EQU 02BABh + HRE_STREAM * 4
IE_FALLBACK             EQU 0A9A3h + HRE_STREAM * 4
