# Tunes, programs and ECUs

This page describes how a tune is kept, apart from the engine computer (ECU) it will run in, and how to work on one in the window. Nothing here was run on a real engine computer.

![A tune open in the window: under the menu the file name, the list of ECUs with the P07 / P1G picked and its state "Fits, with open points" in words with a warning symbol, and "Not run on a real engine computer yet"; below it the first page of the tune, with the open points listed](https://raw.githubusercontent.com/VIRUXE/honda-rom-editor/main/docs/assets/tune.png)

## Three words

| Word | What it is |
|---|---|
| Tune | Everything you decided about one engine: which features are on, which options are chosen, and the values you changed. It is one `.hre` file. It does not say which ECU it will go into. |
| Program | The program of the engine computer that a tune is made on, kept as its source text. Programs ship with the editor, one folder each in `bases/`, and hold text only: no ROM image is kept in this repository. `p28-230` is the first one. The files call a program a base. |
| ECU | One engine computer board, described by a file in `ecus/`. The ECU is chosen when the ROM is built, not stored in the tune. |

The aim: a tune belongs to no ECU and can be used with any of them, so a tune made on a P07 can later go into a P28, a P30 or another board. The tune itself never changes; the editor builds the ROM for the ECU. What works today: the editor builds a tune for `p28`, and with open points for `p07-lean` (the P07 / P1G two-processor board), `p30` (the P30 for Japan) and `p72` (the P72 whose factory program is number 273). None of the three has been run on a real engine computer. The P07 / P1G build runs on the virtual ECU's model of the P07 board, which was written from the same notes as the build, so that shows the build does what the notes say and not that they are right. How each board differs, what was checked and what is still open is in its research note: [P07 / P1G](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/P07-P1G-board.md), [P30](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/P30-board.md), [P72](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/P72-board.md).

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

Saving writes a temporary file and moves it over the old one, so a failure never leaves half a tune. The first time a file is replaced, the file as it was is kept beside it as `<name>.hre.bak`.

## The ECU files

Each file in `ecus/` is named `<id>.ecu.toml` and says:

| Key | Meaning |
|---|---|
| `id`, `name` | What the editor and you call the board. |
| `doc` | In plain words, what the label on the case says and what is on the board. |
| `tested`, `tested_by` | Whether a build for it was run on real hardware, and by whom. If `tested` is true, `tested_by` is required. |
| `notices` | Statements about the board that a tuner must know. |
| `differs` | What is known to differ on the board from the one the program was written for. |

The ECU files that ship are `p28`, `p07-lean`, `p30` and `p72`. None is marked as run on a real engine computer.

A program lists in the `project.toml` of its folder in `bases/` which ECUs its ROM can be built for, one `[[ecus]]` entry each: the ECU's `id`, the `value` the source uses for it, and the points still `open`. The first entry is the ECU the program was written for. `p28-230` lists `p28`, `p07-lean`, `p30` and `p72`.

A program also names there the kinds of ROM a tune can be made from, one `[[imports]]` entry each with the `pack`, the id of the description of that kind of ROM (see [[Definition packs]]). An entry says that a table of that name means the same in that kind of ROM as in the program; each is checked against ROM files before it is added. `p28-230` names `obd1-p30` and `obd1-p28`, the two factory programs. See [Making a tune from a ROM](#making-a-tune-from-a-rom).

## Does a tune fit an ECU

For every pair of a program and an ECU the library gives one of three answers:

| State | Meaning |
|---|---|
| Fits | The ROM can be built for this ECU and nothing is open. |
| Fits, with open points | The ROM can be built for it, but some difference of the board is not covered yet. Each point is listed in plain words. Later this will also list a feature or option the tune has switched on that this ECU's build lacks; the library does not work that out yet. |
| Cannot be built yet | The program has no build for this ECU. What is known to differ on that board is listed from the ECU file. |

The editor does not guess. If it does not know how to fit a tune to an ECU, it says so instead of building something that looks right. Today `p28-230` fits `p28`, and fits `p07-lean`, `p30` and `p72` with open points. An ECU file for which the program has no entry is "cannot be built yet".

## Building a tune for an ECU

The editor builds the ROM of a tune for a chosen ECU. It builds the ROM from the program's source with the tune's features and options (the program's defaults where the tune says nothing) and the number of the ECU, writes the changed values into it, and fixes the checksum. A feature or option in the tune that the program does not have is left out and reported. Nothing is written into the program's own folder. The building is done by the program `rasm66k`, which comes with Honda ROM Editor and stands beside it as `rasm66k.exe`.

## Working on a tune in the window

### Opening and starting one

- **File > Open...** (Ctrl+O) opens a `.hre` file as it opens a ROM. So does dropping the file anywhere on the window, choosing it under **File > Recent files**, or giving it on the command line.
- **File > New tune** (Ctrl+N), or the button **Start a new tune** on the start page, starts a tune on the program that comes with the editor. It has no file until it is saved.
- Opening a tune never changes it. Opening the tune that is already open asks first what to do with the changes not saved, like opening any other file.

### Making a tune from a ROM

A ROM file (`.bin`) that is open can be made into a tune: **File > Make a tune from this ROM** (Ctrl+Shift+T), or the button of that name on the ROM's first page. The command makes nothing yet. It adds **Tune from this ROM** to the list, and that page says what carries over to a tune and what does not, with the reason. The ROM file is never changed.

![The page "A tune from b16a.bin": 4 of 30 tables and settings carry over; two warnings, that 17 tables and settings more differ from the program and that 1,594 bytes of the ROM differ from the program outside its tables; the buttons Start the tune and Back to the ROM; then the tables carried over, each with how many of its values and steps differ from the program's, and the tables not in the program yet](https://raw.githubusercontent.com/VIRUXE/honda-rom-editor/main/docs/assets/tune-from-rom.png)

What is carried over:

- A table or setting that the ROM and the program both have under the same name, and that both keep in the same way: the same size, the same kind of number, the same steps kept in the same form. Its numbers are copied as the ROM holds them, and so are its steps. Nothing is converted, stretched to another size or rounded.
- The notes of the ROM.

What is not, and what the page says about it:

| Case | What the page says |
|---|---|
| The table has another size, another kind of number, or steps counted in another way | It is listed under **Not carried over** with the reason in a sentence, for instance "It has 20 rows by 10 columns in this ROM and 17 by 15 in the program. A table is not stretched to another size: its numbers would no longer be the ones in the ROM." |
| A value the program does not allow, or one it does not let be changed | The same, with both values |
| Two tables that share their steps in the program, with different steps in the ROM | Both are left, and each names the other |
| The program has no table or setting of that name yet | It is listed by group. In the tune it stays as the program has it |
| The program has a table this kind of ROM lacks | Listed under **Left as the program has them** |
| Add-ons that are on in the ROM, features, the ECU | Under **Also**: add-ons are not carried over; features start as the program comes; the ECU is picked once the tune is open |

The page also compares the ROM as a whole with the program:

- A ROM of the same kind as the program (today the earlier factory program, `obd1-p30`): when the tune would build that very ROM, byte for byte, the page says so. Of a file longer than the ROM, only the ROM it starts with is compared, and the page says what the rest of the file holds: the same ROM again, or bytes the tune does not hold. When not, it says how many more tables and settings differ from the program without being carried over, and how many bytes differ outside every table the editor knows. Those bytes are not carried over. They may be tables the editor does not know yet, or the program of that ROM differs. In the factory ROMs of other engines this is well over a thousand bytes: such a tune has the four maps of that ROM and everything else of the P28-230 program.
- A ROM of another kind (`obd1-p28`, the later factory program): the page says that the ROM runs another program, and that everything but the tables carried over is as the P28-230 program has it.

Today the P28-230 program has the two fuel maps and the two ignition maps, with their steps and the fuel multipliers of each column, so these four are what carries over. Read the page before going on: a tune made this way is a start for an engine, not a copy of the ROM.

**Start the tune** leaves the ROM as closing it does (changes to the ROM that are not saved are asked about first; they are in the tune all the same, because it is made from the ROM as it is on screen) and opens a new tune with the values carried over. It is not saved yet: the title says so, a notice above its first page says what it was made from, and **Save** offers the name of the ROM with `.hre`. **Back to the ROM** goes back to the ROM's first page; the entry stays in the list while the ROM is open.

When the command is not offered, the File menu and the ROM's first page say why: the kind of ROM is not one the program names yet (every ROM made by another tuning program, today); the file fits more than one kind of ROM equally well; or `rasm66k` was not found.

### The bar under the menu

While a tune is open, a bar under the menu shows the file name; **ECU** with the list of ECUs (reached with Alt+U); the state of the tune on the ECU picked, in words with a symbol and a colour; and, for an ECU that was never run on a real engine computer, "Not run on a real engine computer yet". In the open list each ECU has its state after its name, and that sentence on a second line. The keyboard moves to the list with Alt+U, and F6 goes round the list of the window, the page and the ECU list. With the list closed, the arrow keys, or the first letter of a name, go through the ECUs one by one, each read out as it is reached; the ROM is built for the one they stop on, once they rest a moment, or at once with Enter or when the keyboard leaves the list.

![The ECU list open under the menu, over the cells of a fuel table: P28 (Fits), then P07 / P1G, P30 and P72 (each Fits, with open points), each with "Not run on a real engine computer yet" under it](https://raw.githubusercontent.com/VIRUXE/honda-rom-editor/main/docs/assets/tune-ecu-list.png)

| State | Meaning for the ROM |
|---|---|
| Fits | The ROM is built for this ECU and nothing is left open. It can be exported. |
| Fits, with open points | The ROM is built, but some difference of the board is not covered yet. The first page of the tune lists each point. It can be exported; read the points first. |
| Cannot be built yet | The editor has no build for this ECU. Nothing is exported for it. The tune is shown as built for the ECU the program was written for, read only, until an ECU that fits is picked. |

Picking an ECU is not a change to the tune: the tune names no ECU, the title does not say "changes not saved", and nothing is added to the undo list. The ROM on screen is then the one built for that ECU, and like any ROM built again it starts with an empty undo list (see [Editing](#editing)). The ECU is remembered for each tune file, and the one picked last is used for a tune that has none remembered. The first time, a note on the first page asks "Which ECU will this tune go into?" and says which one it is built for for now.

### Editing

The tables and settings of a tune are the ones of a ROM (see [[Application]]); a change of a cell is a changed value of the tune. Under **Features** in the list are the features and options of the program, each with what it does, and **Notes** is the tune's own notes. Switching a feature or an option builds the ROM again, and is a change to the tune that is saved with it. While the ROM is being built, the tables stay as they were until it is ready; a value changed in them meanwhile is kept in the tune and built into the next ROM. When it is ready, the table on screen stays where it was scrolled to, with the same cells selected. A ROM that is built again, after a feature, an option or the ECU is changed, starts with an empty undo list: a change made before cannot be undone with **Edit > Undo** after it. It stays in the tune, and can be changed back by hand.

Until a ROM is built, the first page says "Fits" in neutral words, with a plain symbol instead of the green one of a ROM that really was built.

### Saving and exporting

- **File > Save** (Ctrl+S) writes the `.hre` file. A new tune asks for a name, as **Save as...** (Ctrl+Shift+S) does. The first time a file is replaced, the file as it was is kept beside it as `<name>.hre.bak`, and that copy is never overwritten. The tune takes the version of its program when it is saved.
- **File > Export ROM...** (Ctrl+Shift+E) writes the ROM built for the ECU picked, with its checksum corrected, to a `.bin` file. The name offered is the tune's name, a dash and the id of the ECU (`stage1-p07-lean.bin`). A file that is there is replaced and no copy is kept, because the file dialog asked. When it has been written, a notice at the top of the page says "ROM exported" and where.
- Nothing is exported for an ECU the tune cannot be built for, or before the ROM is ready; the page says why.

### When rasm66k is missing

`rasm66k.exe` is put beside the application when the editor is built. The editor looks for it first where the environment variable `HRE_RASM66K` says, then in the folder of Honda ROM Editor, then in each folder of the `PATH`. In the rare case that it is found in none of them, a tune opens, but its ROM cannot be built: the first page says so and where the editor looked (in the technical details), the tune is shown as it is written, and it cannot be changed or exported. **File > New tune** is not offered then, and its description says why. Put `rasm66k.exe` back in the folder of Honda ROM Editor and start the editor again: it looks for the file when it starts.


## Not in yet

- Making a tune from a ROM made by another tuning program, and carrying over a table of another size or with other steps. Nothing is converted today.
- More tables in the P28-230 program than its four maps, so that more of a ROM carries over.
- A run of the P07 / P1G, the P30 and the P72 build on a real engine computer. Until then their open points stay open.
- Knock control for the P30 and the P72, a P30 for Europe or the USA, and a P72 with the intake runner valve on its other output.
- Builds of more programs and for more ECUs than `p28-230` for these four.

## Credit

The differences between the P07 / P1G board and the P28 board were described in the documentation of [hts2p07](https://github.com/miro-builds/hts2p07). No code of it is used here.
