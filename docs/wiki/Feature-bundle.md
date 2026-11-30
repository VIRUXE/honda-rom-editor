# Feature bundle

Everything eCtune and CROME (Free, Pro, Dealer and the Gold base) offer, merged and de-duplicated, plus everything the factory ROMs hold. Where the two tools model the same feature differently, one model is chosen.

Firmware features are tied to the ROM that implements them, so each is written **once, as a build-time toggle** in a source project. For existing `.bin` files, definition packs expose what that ROM already has.

Each row is a tracking issue; its features are its sub-issues, and the [project board](https://github.com/users/VIRUXE/projects/4) groups them by the field **Track**.

## Factory tables

| Tracking issue | What it covers |
|---|---|
| [#51](https://github.com/VIRUXE/honda-rom-editor/issues/51) Factory tables | The about 300 tables, curves, values and switches of each factory program (302 in the later program, 285 in the early one): what the pack format must learn first (single bytes, conversions that are not linear, switches, curves, small tables with named rows), then the items subject by subject, then the packs that can take them over and the program with 15 high-cam rows, which needs research of its own. See [the research page](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Factory-tables.md) |

## Editor

| Tracking issue | Features |
|---|---|
| [#29](https://github.com/VIRUXE/honda-rom-editor/issues/29) E1 core editing | Set / add / percent and stepping, interpolate, smooth, raw / duration / duty-cycle fuel views, ROM notes, snapshots, units, shortcut list, **ROM-to-ROM compare**, validated ranges, editing in the graph, undo history by name, table display, workspace and layouts, file handling |
| [#30](https://github.com/VIRUXE/honda-rom-editor/issues/30) E2 tables and setup | Rebuild axes, insert / delete rows and columns, boost-table fill, whole-table ignition offset, settings pages with small tables, new-ROM wizard, injector / wideband / gearbox / MAP sensor presets, two sets of maps, target lambda table, input and output selectors with a conflict check |
| [#31](https://github.com/VIRUXE/honda-rom-editor/issues/31) E3 logging and tuning | Sensor definitions, sensor grid with limits, gauges, log graphs, overlays, playback, recording, auto-adjust, smart fill, live auto-adjust, trace modes, live plots, error codes, log files, analog inputs, wideband controllers on their own serial port, communication errors |
| [#32](https://github.com/VIRUXE/honda-rom-editor/issues/32) E4 hardware and import | Chip programmers, emulator session, older emulators and loggers, connection settings, live tools (TPS calibration, gear learn, timing sync, live commands, **injector test**), import of eCtune and CROME files, recipes that add features to a stock ROM file, command box and scripts |

## Firmware

| Tracking issue | Features | Model |
|---|---|---|
| [#33](https://github.com/VIRUXE/honda-rom-editor/issues/33) F1 foundation | Selectable datalog protocol, rev limit, VTEC control, injector size / dead time / battery offset, MAP sensor type and boost columns, closed-loop limits, labelled sensor-check and DTC switches, throttle sensor scaling, reassignable inputs and outputs, one base for the OBD1 boards, fuel pump and purge valve options | |
| [#34](https://github.com/VIRUXE/honda-rom-editor/issues/34) F2 tuning | Cranking / post-start / throttle trims, coolant and intake-air corrections, overall trim, deceleration fuel cut, idle target, wideband closed loop, barometric and overheat corrections, ignition retard on tip-in, base timing, ignition lock and dwell | Target-lambda table |
| [#35](https://github.com/VIRUXE/honda-rom-editor/issues/35) F3 motorsport | Launch limit, full-throttle shift, anti-lag, cut type, per-gear limits, shift light, boost cut, gear table and trims, burnout limit, rising-rate rev limit | Launch modes plus clutch input; five gears |
| [#36](https://github.com/VIRUXE/honda-rom-editor/issues/36) F4 outputs | General-purpose outputs, fan control, A/C cut, VTEC and intake runners on alternate pins, staged boost outputs, check-engine light flashes at key-on | Outputs with condition windows and fuel / ignition adjustment |
| [#37](https://github.com/VIRUXE/honda-rom-editor/issues/37) F5 advanced | Electronic boost control, secondary maps, cylinder trims, Alpha-N, extended RPM axis, spare analog inputs in the log, commands over the serial link, firing or cutting a single injector | Closed-loop boost control with gear / RPM targets |
| [#38](https://github.com/VIRUXE/honda-rom-editor/issues/38) F6 protection | Overheat limit, lean protection, lower boost limit while a fault is stored, anti-start | |

## Left out

- Licensing, registration, editions and password protection of ROM files.
- Logging protocols of other makes that the tools list but do not use.
- Defaults that silently switch off factory checks: every check is a labelled switch, on unless the user turns it off.
- Plugin screens hosted in a browser. What the plugins did is covered by firmware features and by recipes for stock ROM files.
