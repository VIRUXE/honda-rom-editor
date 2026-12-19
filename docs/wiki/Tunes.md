# Tunes, bases and ECUs

This page describes how a tune is kept, apart from the engine computer (ECU) it will run in. The library side is in. **The window cannot open or save a tune yet**; that is the next piece of work. Nothing here was run on a real engine computer.

## Three words

| Word | What it is |
|---|---|
| Tune | Everything you decided about one engine: which features are on, which options are chosen, and the values you changed. It is one `.hre` file. It does not say which ECU it will go into. |
| Base | A program in source form that a tune is made on. Bases ship with the editor, one folder each in `bases/`, and hold text only: no ROM image is kept in this repository. `p28-230` is the first one. |
| ECU | One engine computer board, described by a file in `ecus/`. The ECU is chosen when the ROM is built, not stored in the tune. |

The aim: a tune belongs to no ECU and can be used with any of them, so a tune made on a P07 can later go into a P28, a P30 or another board. The tune itself never changes; the editor builds the ROM for the ECU. What works today: the library builds a tune for `p28`, and for `p07-lean` (the P07 / P1G two-processor board) with open points. That build has never been run on a real engine computer; how it differs and what is still open is in the [research note](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/P07-P1G-board.md). The other ECUs are described in files but cannot be built yet, and nothing can be picked in the window yet.

## The `.hre` file

Plain text in TOML, like the other files of the editor:

```toml
hre = 1
base = "p28-230"
base_version = 1
notes = """
Stage 1, 240 cc injectors.
"""

[features]
FEATURE_EVAP_PURGE = false

[options]
DATALOG_PROTOCOL = "hre-stream"

[[edit]]
symbol = "tbl_fuel_low"
offset = 12
value = 141
```

| Key | Meaning |
|---|---|
| `hre` | Format version of the file. A file with a higher number than the editor knows is refused. |
| `base` | The id of the base. The editor refuses a tune whose base it does not have. |
| `base_version` | The version of the base the tune was last built on. |
| `notes` | Your own words about the tune. Optional. |
| `[features]` | Features switched on or off, `true` or `false`. A feature not named has the base's default. |
| `[options]` | Options with more than two answers, by the name of the choice. A choice the base does not offer is refused when the ROM is built. |
| `[[edit]]` | One changed value: a `symbol` of the base, an `offset` from it, and the new `value`. Two edits of the same byte are refused. |

Edits are kept relative to symbols, not addresses, so they survive a rebuild for another ECU and a newer version of the base. The key `ecu` is not allowed in the file: the tune names no ECU. Any other unknown key is refused, and the reason is given in plain words.

A base raises its `version` whenever an unchanged tune would build a different ROM. A tune made on an older version can be told so, and a tune made on a newer version than the editor has is refused.

Saving writes a temporary file and moves it over the old one, so a failure never leaves half a tune.

## The ECU files

Each file in `ecus/` is named `<id>.ecu.toml` and says:

| Key | Meaning |
|---|---|
| `id`, `name` | What the editor and you call the board. |
| `doc` | In plain words, what the label on the case says and what is on the board. |
| `tested`, `tested_by` | Whether a build for it was run on real hardware, and by whom. If `tested` is true, `tested_by` is required. |
| `notices` | Statements about the board that a tuner must know. |
| `differs` | What is known to differ on the board from the one the base was written for. |

The ECU files that ship are `p28`, `p07-lean`, `p30` and `p72`. None is marked as run on a real engine computer.

A base lists in its `project.toml` which ECUs it builds for, one `[[ecus]]` entry each: the ECU's `id`, the `value` the source uses for it, and the points still `open`. The first entry is the ECU the base was written for. `p28-230` lists `p28` and `p07-lean`.

## Does a tune fit an ECU

For every pair of a base and an ECU the library gives one of three answers:

| State | Meaning |
|---|---|
| Fits | The base builds for this ECU and nothing is open. |
| Fits, with open points | The base builds for it, but some difference of the board is not covered yet. Each point is listed in plain words. Later this will also list a feature or option the tune has switched on that this ECU's build lacks; the library does not work that out yet. |
| Cannot be built yet | The base has no build for this ECU. What is known to differ on that board is listed from the ECU file. |

The editor does not guess. If it does not know how to fit a tune to an ECU, it says so instead of building something that looks right. Today `p28-230` fits `p28`, fits `p07-lean` with open points, and the others are "cannot be built yet".

## Building a tune for an ECU

The library can build a tune into a ROM image for a chosen ECU. It assembles the base with the tune's features and options (the base's defaults where the tune says nothing) and the number of the ECU, applies the edits, and fixes the checksum. A feature or option in the tune that the base does not have is left out and reported. Nothing is written into the base's own folder.

## Not in yet

- The window: opening, creating, editing, saving and exporting a tune, and the ECU selector.
- A run of the P07 / P1G build on a real engine computer. Until then its open points stay open.
- Importing an existing `.bin` into a tune.

## Credit

The differences between the P07 / P1G board and the P28 board were described in the documentation of [hts2p07](https://github.com/miro-builds/hts2p07). No code of it is used here.
