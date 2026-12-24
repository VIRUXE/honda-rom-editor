# Tune projects and the ECU a ROM is built for

Design for one-file tune projects (`.hre`), the ECU as a choice made when a tune is used, and
the first ECU that needs it: the P07 / P1G lean-burn board.

## Intent

A tuner has a tune and an engine computer. The two are separate: a good tune made on a P07 may
later have to run in a P28, a P30 or any other ECU, for whatever reason. The editor should hold
the tune as one thing that belongs to no ECU. Any tune can be picked up and used with any ECU:
the tuner says which one is in front of them, and the editor makes the ROM fit it and deals
with the rest.

The request started as "support the P07 and P1G", after
[hts2p07](https://github.com/miro-builds/hts2p07) showed why a P28-type program misbehaves in
those boxes. The P07 / P1G is the first case, not the whole feature.

## Goals

- One file, `.hre`, holds a whole tune project. It can be copied, mailed and kept one per car.
- A tune is not tied to an ECU. The ECU is picked in the window, is always shown there, and any
  tune works with any ECU the base builds for.
- Picking another ECU rebuilds the ROM for it. The tune itself does not change.
- A tune can be built for the P07 / P1G board with the second processor.
- The editor says plainly what does not carry over when the ECU changes, and what was never
  tested on hardware.

## Non-goals

- Changing a ROM made by another program so that it runs in another ECU. That is what hts2p07
  does for one firmware; this editor builds its own program for the ECU instead.
- Importing an existing `.bin` into a tune. It is the next piece and gets its own design: [Importing a ROM into a tune](Importing-a-ROM-into-a-tune.md).
- Lean-burn control. It needs the second processor and its sensor, and is not part of the base
  program.
- Moving wires between pins by choice (issues 140 and 103).
- A P07 board in the virtual ECU. A project of its own in `hondaecu-cli`; a first model, `--ecu p07`
  on its `p07-board` branch, runs the P07 build (see the research note).
- Opening `.bin` files changes in no way.

## Anti-goals

- The editor never guesses the ECU from a ROM. A ROM tells which program it is, never which box
  it will be put in.
- No byte goes into a ROM that was not checked against Honda's own code for that board.
- Nothing is called tested that nobody ran on the hardware.
- No code from hts2p07 is copied. It is under the GPL version 3 and this editor is under the
  Unlicense. Wiring facts are taken from its documentation, checked against the factory ROMs,
  and credited.

## Constraints

- .NET 11, WinForms, black theme, forms that look in the designer as they run, plain words for
  first-time users, keyboard and screen reader use.
- The assembler is `rasm66k`, run as a separate program.
- The only base program today is P28-230. Its source lives outside this repository, in a
  repository that was never published. It moves into this one.
- No ROM image is kept in this repository, only assembly source. Where a stock ROM is needed
  (to check that a base still assembles to it), it is the one published in
  `hondabase/files-archive` on GitHub (`ecu-roms/37820-P28-L50.bin` for P28-230), found in the
  workspace corpus or fetched, and checked by its SHA-256.
- The virtual ECU's P07 board was written from the same notes as the P07 build, so running the
  build on it shows the build reads and drives the pins the notes name, not that the notes are
  right. P07 wiring is not proven before someone has a board on a bench.

## Approaches

**A. Rewire the program in place.** The ROM stays the same program; only the code that reads
switches and drives pins is changed, as hts2p07 does. The tune is untouched byte for byte, and
each change is small. But every pair of program and ECU needs its own verified set of changes,
and for most pairs nobody has made one, so "any ECU" would mostly end in a warning.

**B. Rebuild for the ECU and carry the tune across.** The tune is the maps and settings; the
editor assembles its own program for the chosen ECU. One description per ECU makes every tune
fit it. The ROM that comes out is the editor's program, not the one the tune was first made on,
so what that program did beyond its maps comes along only when the base has it.

**C. One definition pack per pair of program and ECU.** Dropped: it ties the program to the box,
the two things that must stay apart.

Chosen: **B**, by the user. It is the only one that reaches any ECU, and it matches the
editor's rule that source projects come first.

## The design

### Base and tune

Two things that are one folder today become two:

- **A base** is a program in source: `project.toml`, the assembly source, `definitions.toml`.
  It is what a source project is now, without the tuner's part (`config.inc`, `overlay.toml`).
  Bases ship with the editor in a `bases/` folder next to the packs, one folder per base, and a
  tuner never opens one. A base folder holds text only (`.asm`, `.inc`, `.toml`, its README):
  no `.bin`, and its `build/` output is never committed. A test fails when an image-sized
  binary file appears under `bases/`.
- **A tune** is one `.hre` file that names a base and holds everything the tuner decided
  about the engine. It does not name an ECU.

### The `.hre` file

Plain text in TOML, like every other file of the editor:

```toml
hre = 1                      # format version
base = "p28-230"             # id of the base
base_version = 1             # the version of the base the tune was last built on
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

- `features`, `options` and `edit` are what `config.inc` and `overlay.toml` hold now, with the
  same rules. A feature or option the file does not name has the base's default.
- Edits stay relative to symbols, so they survive a rebuild for another ECU and a newer version
  of the base.
- A base states its `version` in `project.toml` and raises it whenever an unchanged tune would
  build a different ROM. A tune made on an older version opens with a notice saying so, and
  takes the new number when it is saved. A tune made on a newer version than the editor has is
  refused.
- A file with a higher `hre` number than the editor knows, or an unknown base, is refused with the reason in plain words; nothing is guessed.
- Saving goes through a temporary file, and the file as it first was is kept as a copy, as for
  a `.bin`.

### What the editor does with it

- **Open.** The editor finds the base, assembles it for the ECU picked in the window, with the tune's features and options,
  into a folder of its own under the user's local application data, applies the edits, fixes
  the checksum and shows the result exactly as it shows a `.bin`: same list, same pages, same
  table grid. No folder appears beside the `.hre`.
- **Edit.** A change to a cell or a value becomes an edit (symbol, offset, value) against the
  image as assembled. Changing a feature, an option or the ECU assembles again and applies the
  edits again. Picking another ECU is not a change to the tune and does not make it unsaved.
- **Save** writes the `.hre`.
- **Export ROM** writes the `.bin` for a chip programmer. An emulator, when that part exists,
  is sent the built image directly.
- **New tune** creates a tune on the base with nothing changed.
- When the assembler is not found, the editor says so and where it looks; the tune still opens
  read-only as text of what it holds. (Builder's call how much of the page is shown.)

### The ECU

- An ECU is a data file in `ecus/`, one per board: `id`, `name`, `doc` in plain words (what
  the label on the case says, what is on the board), `tested` (whether a build for it was
  run on real hardware, and by whom), and `notices`: plain-words statements about the board
  that a tuner must know ("The wideband goes on pin D12. Pin D14 belongs to the second
  processor." "The factory lean-burn mode is not part of this program.").
- There is one ECU per code on the case label, as issue 141 has the tuner pick it, and two
  where one code was sold with two different boards (the P07). ECUs that need no different
  code build the same ROM. The builds for `p30` and `p72` came with issue 141
  ([plan](plans/2026-12-23-p30-p72-builds.md)); other ECUs follow in the same way.
- A base says which ECUs it builds for in its `project.toml`, one `[[ecus]]` entry each: the
  ECU's `id`, the `value` that stands for it in the source, and the points still `open`. The
  first entry is the ECU the base was written for. The source tests `IF ECU == n`.
- The ECU is not written into the `.hre`. The window has an ECU selector, always visible next
  to the file name, listing the ECUs the base builds for. The editor remembers in its own
  settings which ECU each tune file was last used with, and starts a tune it has not seen with
  the ECU used last. The first time ever, it asks.
- Picking another ECU rebuilds at once, with nothing to confirm. The ECU's `notices` and any
  feature or option of the tune that the base does not offer for that ECU (a feature may name
  the ECUs it is built for in `project.toml`; none does yet) are shown on the tune's first
  page for as long as that ECU is picked. Such a setting stays in the tune unused, so the tune
  is the same file for every ECU.
- Export ROM names the ECU in the file name it proposes (`mytune-p07-lean.bin`), so a ROM on
  disk says which box it was built for.
- **Incompatibilities are flagged, for every ECU.** The editor may not know how to fit a tune
  to an ECU yet, or only partly. So the selector lists every ECU the editor has a file for,
  not only those the base builds for, and the tune's first page has a section "This tune on
  this ECU" that says one of three things:
  - *Fits.* The base builds for this ECU and nothing is open.
  - *Fits, with open points.* The base builds for it, but something is not handled yet. Each
    point is listed in plain words: a difference of the board the build does not cover (the
    `open` points of the base's entry for that ECU), or a feature or option the tune has
    switched on that this ECU's build lacks.
  - *Cannot be built yet.* The base has no build for this ECU. The page says so, lists what is
    known to differ on that board (the ECU file's `differs`, plain words), and shows the tune
    read-only as built for the ECU the base was written for. Export ROM is refused for this
    ECU with the same words, so a ROM that does not fit never leaves the editor under that
    ECU's name.
- The selector marks the three states, by words as well as colour.
- An ECU whose `tested` is false is marked wherever it is named: "Not run on a real engine
  computer yet."

First ECU files: `p28` (the board the base was written for), `p07-lean`, and, so that the
third state exists from the start, `p30` and `p72` with their known differences and no build
until issue 141.

### The P07 / P1G build

`p07-lean` is the P07 / P1G board with the second processor (board 02D01560, an M66201 next to
the 66207). P07 boxes without the second processor run P28-type code as they are, and are
`p28` for this purpose; the ECU's `doc` says how to tell them apart.

The base gets `IF ECU == p07-lean` blocks at the places where the two boards differ. The
differences, as documented by hts2p07 from Honda's P28-230 and P07-G01 (ROM 252) code:

| Signal | P28 | P07 / P1G with second processor |
|---|---|---|
| Starter | buffer at 4700h, bit 0 | pin P4.0 (P4IO = 0Ch) |
| VTEC pressure switch | 4700h bit 1, inverted | 82C55 port A bit 4, inverted |
| A/C request | 4700h bit 2 | 82C55 port A bit 3 |
| Two further inputs | 4700h bit 4; port A bit 3 | port A bit 1; port A bit 2 |
| Crank phase output | P4.0 | 82C55 port C bit 7 |
| Port B and C initial values | EBh, 44h | FBh, C8h |
| D10 (electrical load) | analog multiplexer 1, input 0 | ADC channel 5 |
| External wideband | D14 | D12 only; D14 belongs to the second processor |

How each place is found and checked:

1. In the P28-230 source, by the instruction (a read of 4700h, a write of P4IO, a use of P4.0),
   never by an address taken from another firmware.
2. Against the disassembly of the factory P07 ROM in the corpus (`p07-g01-252.bin`): the
   replacement is the instruction Honda's own P07 code uses for the same signal.
3. Written up in `docs/research/` with each place, both instructions, and where in the factory
   ROM the P07 form was read.

What "checked against Honda's own code" means here: each fact (which port, which bit, which
polarity, which direction value) is read in the factory P07 ROM. The P28-230 program reads
4700h as a whole byte and keeps a copy in RAM, so the P07 build needs a few instructions of
our own that put the same byte together from the P07's pins. Those instructions are ours; the
facts they rest on are Honda's. They sit in free ROM space behind a call, as the existing
features do, and that space counts as one of the listed places.

The wideband row asks for no code: the base has no wideband input yet, so it is a notice of
the ECU. The two further inputs are known only by the RAM bits they end up in; stage 4 traces
what the program does with them, and leaves them as the P28 build has them, listed as open,
if the factory ROM does not settle them.

A place that cannot be confirmed in the factory ROM is left out and listed as open in the
research note, and the ECU stays marked untested either way until a bench report exists.

### Tests

- A tune file round-trips: read, write, read gives the same tune.
- A tune on P28-230 for `p28` with nothing changed builds the stock ROM, byte for byte (the
  check the source project has today).
- The same tune for `p07-lean` differs from it only inside the listed places.
- Picking another ECU and picking the first again gives the first image again, edits included,
  and leaves the `.hre` byte for byte as it was.
- An edit made in the window lands in the `.hre` and in the exported ROM.
- The three states: an ECU that fits, one with open points (each point shown), and one the
  base has no build for (shown, and its export refused).
- Refusals: unknown base, newer format, an edit on a symbol the base lacks.
- Window tests in the existing style for open, new tune, the ECU selector and export.

Tests that need the base or the assembler are skipped when those are absent, as now.

## Stages

1. The `.hre` format, the base and tune split in `HRE.Definitions`, and building a tune.
2. The window: open, new, edit, save, export.
3. The ECU: files, the option, the selector, the notices.
4. The P07 / P1G build of P28-230, with its research note.

Each stage is committed and tested on its own.

## Left to the builder

- Names of types and where the build folder lives exactly.
- How edits made on the image are turned into overlay edits (the build result already keeps
  the image as assembled to measure against).
- The layout of the new pages, inside the design principles in the wiki.
- Whether the old folder form of a project stays readable by the library for the existing
  tests, or the tests move to tunes.
