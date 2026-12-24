# Importing a ROM into a tune

Design for making a tune (`.hre`) from a ROM file (`.bin`) that is open in the window: which
ROMs it works for, which of their tables are carried over, and what the tuner is told about the
rest. It is the piece that [Tune projects and the ECU a ROM is built for](Tune-projects-and-ECUs.md)
left for a design of its own.

## Intent

A tuner has a `.bin`: a factory ROM, or one tuned with another program. The work in it is its
tables. The tuner wants that work in a tune, so that from then on it can be changed in the
editor, built for any ECU the program builds for, and exported.

A tune is made on a program the editor builds itself, so the ROM's own program does not come
along: only what the editor can read out of the ROM and knows the meaning of. The tuner must be
able to trust what was taken, and must be told plainly what was not.

## Goals

- A ROM that is open in the window can be made into a new tune with one command.
- Every table and setting that is carried over holds, in the tune, exactly the numbers the ROM
  holds. No number is converted, stretched to another size or rounded.
- Before anything is made, a page lists what carries over, what does not and why, in words a
  first-time user knows.
- The ROM file is never changed, and nothing is written to disk until the tuner saves the tune.
- Where the ROM is the very program the tune is made on, the editor checks and says whether the
  tune builds that ROM again, byte for byte. Of a file longer than the ROM it says only what is
  true: which bytes were compared, and what the file holds after them.

## Non-goals

- Changing the ROM's own program so that it runs in another ECU (as in the tunes design).
- Carrying over what another tuning program added to the program of a ROM: its add-ons, its
  larger maps, its own datalog routine. The page says they are not carried over.
- Converting a table to another size, to other steps or to another unit. Wanted by tuners who
  come from boosted ROMs with more load columns; it needs a design of its own, with the tuner
  choosing how, and it is not guessed here.
- Importing a ROM the editor cannot open, or importing several files at once.
- Choosing among several programs to make the tune on. Only `p28-230` ships.
- Curves. No shipped program has one, and the changed values of a tune do not handle them yet.

## Anti-goals

- The editor never guesses. Nothing goes into a tune that was not read from the ROM with
  certainty and that does not mean the same in the program the tune is made on.
- No number is changed on the way. A table that would need converting is not carried over.
- Nothing is left out silently. Every table and setting of the ROM that the editor knows is in
  one of the lists of the page.
- A table is never read from a place the ROM's own instructions do not read it from: only the
  tables its definition pack finds are looked at (see [[Definition packs]]).
- Public text never names the source code of another tuning program as a source of knowledge.

## Constraints

- .NET 11, WinForms, black theme, forms that look in the designer as they run, plain words,
  keyboard and screen reader use, as in `docs/wiki/Design-principles.md`.
- A ROM is recognised by a definition pack, which finds its tables by the instructions that read
  them. A program (base) describes its tables in `definitions.toml`, by symbol.
- A changed value of a tune is a symbol of the program, an offset and a byte.
- The assembler is needed to build the program the tables are compared with.
- No ROM image is kept in the repository. Tests that need one find it in the workspace corpus
  and are skipped without it.
- Opening and editing a `.bin` stays as it is; `RomSession` is not changed.

## Approaches

**A. Compare bytes with the program's own ROM.** Build the program with nothing changed, compare
it with the ROM byte by byte, and turn every difference inside a table into a changed value.
Exact, but only for a ROM that is that very program: one of the 259 images of the corpus.
Everything else differs everywhere.

**B. Match tables by what they are.** Read the ROM's tables through its definition pack, the
program's through its definitions, pair them, and copy the numbers of each pair that are kept
the same way on both sides. Works for every kind of ROM whose tables mean the same as the
program's. What "means the same" is must not be worked out by the editor: it must be stated by
a person who checked it.

**C. Convert.** Pair the tables as in B and convert between sizes, steps and units
(interpolating a 16-column boost map onto 10 columns, say). It reaches the most ROMs and changes
the most numbers. Every conversion is a decision about the engine that the editor would be
making for the tuner.

Chosen: **B**, with the certainty of A kept as a check. B is the only one that reaches ROMs of
another program without changing a number. Where the ROM is the same kind of ROM as the
program's own, the editor also compares the bytes, as in A, and says what it found. C is left
for a later design.

## The design

### Which ROMs

A ROM can be made into a tune when all of these hold:

1. It is open in the window. Then one definition pack has recognised it by its instructions.
   The ROM is taken as it is on screen, changes not yet saved included, and only its first
   32 KiB: notes or a second copy after the ROM are not part of it.
2. No other pack fits it equally well. A ROM that could be two kinds is not imported: which one
   it is would be a guess.
3. A program names that kind of ROM as one it takes tables from.

The third point is new. A program lists, in its `project.toml`, the kinds of ROM whose tables
mean the same as its own:

```toml
[[imports]]
pack = "obd1-p30"
```

One entry per kind, by the id of its definition pack. It is a statement by the person who
maintains the program, made after checking on the ROMs and on the emulator: in a ROM of that
kind, a table of the same name as one of the program's holds numbers that mean the same to the
engine. Equal names, units and scales in two files do not show that. A fuel figure has no unit,
and two programs can turn the same figure into different injector times; only a measurement
tells.

`p28-230` names two kinds:

- `obd1-p30`, the early factory program. P28-230 is one of its ROMs.
- `obd1-p28`, the later factory program. Its fingerprint holds the same engine speed and load
  codes, its ignition cells are the same quarter degrees, and its fuel figure gives the same
  injector time, measured on the emulator ([Injector time](../research/Injector-time.md)).

Together these are 72 of the 259 images of the corpus, among them every CROME tune that changed
tables only. The other kinds (the program with 15 high-cam rows, the ROMs with CROME's boost
add-ons, the Gold base, eCt-273, the Uberdata boost bases) are not named: their maps have
another size, their load steps are counted in another way, or what their fuel figure means was
not measured. For them the window says that a tune cannot be made from this kind of ROM yet. A
kind is added by naming it, once someone has checked it.

### How tables are paired

By name. The ROM's tables and settings are the ones its pack resolves on the image; the
program's are the ones its definitions resolve on the program built with nothing changed, for
the ECU it was written for. A table of the ROM and a table of the program are a pair when they
have the same name, and that name occurs once on each side.

A name is the meaning: the window uses one word per thing, the names are the ones tutorials and
forums use, and both files ship with the editor. A test holds every pair of a shipped program
and a kind of ROM it names to that: where both have a name, both say the same about it (kind,
size, unit, scale). An address is never used to pair anything.

### When a pair is carried over

Only when both sides keep it the same way, so that copying the stored numbers is the whole job.
For a table:

- the same rows and columns;
- cells of the same width, shown with the same scale, bias, conversion and unit, and for the
  same cam;
- column multipliers on both sides, of the same kind, or on neither; where the program gives
  its multipliers no symbol, a tune cannot change them, so they must hold the same bytes;
- rows and columns whose steps are kept in the ROM on both sides, in the same encoding with the
  same scale and bias;
- no curve on either side.

For a single value: the same width and byte order, scale, bias, conversion and unit, and the
ROM's value inside the range the program allows. For a switch: the same bits.

Then the stored bytes of the ROM's table are compared with those of the program's, cell by
cell. Each byte that differs becomes a changed value of the tune, under the program's symbol.
A table whose bytes are all the same is carried over too, with nothing to change, and is listed
as the same as the program's.

Anything else is not carried over, and the reason is kept for the page. There is no conversion,
no tolerance and no second try.

### Steps

The steps of a table (its engine speeds, its loads) are part of what its cells mean. Two
factory ROMs of the same program rarely share them. So the steps are compared in their stored
form, and steps that differ are carried over with the table, as changed values under the symbol
of the program's steps.

In the program several tables read the same steps: the two low-cam maps share their engine
speeds, all four share the loads. Changing those steps changes what every table that reads them
means. So a table whose steps differ from the program's is carried over only when every table
of the program that reads those bytes is carried over as well and has the same steps in the
ROM. Otherwise it is not carried over, and the page names the table it shares its steps with.
The same rule covers any other bytes two tables share.

For this the program must describe its steps as the ROM keeps them. `p28-230` does not today:
its four maps list their steps as fixed, rounded numbers, and its fuel maps leave out the column
multipliers and are shown as raw bytes. That becomes the first stage: the four maps are
described as `obd1-p30` describes the same ROM (steps at their symbols, in their encodings; fuel
as cell x multiplier / 4), so that a table of a tune looks as the same table of a `.bin` does,
and its steps can be compared and changed. No byte of the built ROM changes, so the program's
version stays 1.

### What is not carried over

Each of these is said on the page:

| What | Why |
|---|---|
| A table or setting the program has no counterpart for | The program does not have it yet. It stays as the program has it |
| A table of another size | Stretching it would change the numbers |
| A table or value kept in another form (width, scale, unit, multipliers) | It would need converting |
| A table whose steps are counted in another way, or are not kept where they can be compared | The cells would stand for other engine speeds or loads |
| A table whose column multipliers differ, where the program gives them no symbol | A tune changes a place only by its symbol |
| A table that shares its steps, in the program, with one that is not carried over or has other steps | Changing the steps would change the other table |
| A value outside what the program allows, or one the program does not let be changed | The program would not take it |
| A name that occurs twice | Which one is meant would be a guess |
| Add-ons that are on in the ROM | They are changes to the ROM's program, not table values |
| Everything else in the ROM: its program, its checksum, the datalog routine | A tune is built on the editor's program |

Features and options of the tune start as the program has them. The tune names no ECU, as
always. The notes kept with the ROM are the tuner's own words and are carried over.

### The same kind of ROM: a check on the whole

When the pack that recognised the ROM also recognises the program's own build, the two are the
same kind of ROM, and their bytes can be compared one to one. The editor then builds the
answer to "is anything else different":

- It applies the changed values to the program's build and compares the result with the ROM.
- Nothing differs: the page says that the tune, built for the ECU the program was written for,
  is this ROM byte for byte (or: with only its checksum put right).
- A file longer than the ROM (the ROM written twice to fill a larger chip, or bytes after it) is
  compared only as far as the ROM it starts with. The page then does not say "byte for byte" of
  the file: it says that the ROM the file starts with is the same, how many bytes that is, and
  what the rest holds: the same ROM again, which the tune builds once, or so many more bytes,
  which the tune does not hold.
- Something differs inside tables the pack knows but the program does not have: the page lists
  those by name, as different in this ROM. The ones that are equal are only counted.
- Something differs elsewhere: the page gives the number of bytes, and says that they are not
  tables or settings the editor knows, so the ROM may be another version of the program or have
  a changed program. Their addresses are in the technical details.

When the ROM is another kind (the later factory program), no such comparison means anything.
The page says that the ROM runs another program than tunes are made on, that only the tables
listed are carried over, and that what else that program does differently is not.

### What the tuner sees

**The command.** While a ROM is open: **File > Make a tune from this ROM** (Ctrl+Shift+T), and
a button of the same name on the ROM's first page, under a heading "A tune from this ROM" with
a sentence on what a tune is. When it cannot be done, the same place says why instead of
offering the button: this kind of ROM cannot be made into a tune yet; the ROM fits more than
one kind; the program `rasm66k` was not found. The menu item is then disabled and its
description says the same.

**The report.** The command changes nothing. It adds an entry to the list, "Tune from this
ROM", and shows its page. While the program is being built for the comparison (about a second,
once per run of the editor) the page says so. When the program could not be built, the page
says so, with **Try again**, which builds it again. Then, top to bottom:

1. A notice with the count: how many of the ROM's tables and settings carry over.
2. The check on the whole, or the notice that the ROM runs another program.
3. The buttons **Start the tune** (the main button, with the keyboard on it) and **Back to the
   ROM**. When nothing carries over, **Start a new tune** takes the place of Start the tune.
4. **Carried over**: each table, with how many of its values and steps differ from the
   program's, or "The same as in the program".
5. **Not carried over**: each table, with its reason in a sentence.
6. **Not in the program yet**: the ROM's other tables and settings, by group.
7. **Left as the program has them**: tables of the program this kind of ROM has no counterpart
   for.
8. **Also**: notes, add-ons that are on.
9. Technical details: the ids, the number of changed values, the addresses of other
   differences.

The page is made of the standard blocks of the window: notices with a symbol and words,
sections of rows, buttons. So it is read by a screen reader like every other page, takes the
text size, and needs no new control. It is worked out again from the ROM on screen each time it
is shown, so it is never out of date after a change to a table.

**Starting the tune.** Start the tune leaves the ROM as closing it does (changes to the ROM
that are not saved are asked about first), and opens a new tune that holds the changed values
and the notes. It has no file yet: the title says so, Save asks for a name and offers the ROM's
name with `.hre`, and closing it asks first. A notice above the tune's first page says what it
was made from and that it is not saved yet. From there on it is a tune like any other: the ECU
is picked at the top, and the first-time question applies.

### Where the code lives

- `HRE.Definitions`: the `[[imports]]` of a manifest; `TuneImports.Plan`, which takes the ROM's
  image and tables and the program's image and tables and gives the changed values and one
  result per table. It reads and compares; it needs no assembler and no window.
- `HRE.App`, without a window: `RomImports`, which finds the program for a ROM, builds the
  program once, runs the plan and the check on the whole; `Details.Import` and its sentences.
- `HRE.App`, the window: the menu item, the list entry, the two buttons.

## Tests

- A manifest reads its `[[imports]]`; a repeated or empty one is refused. Every kind a shipped
  program names is a shipped pack.
- The plan, on images made in the test: a table with changed cells gives exactly those changed
  values; one that is the same gives none and is listed as the same; changed steps are carried
  over under the symbol of the steps; a table of another size, another scale, another encoding
  of its steps, a curve, a value out of range and a fixed value are each refused with their
  reason; two tables that share steps and disagree are both refused; a table that shares steps
  with one that is not carried over is refused; a name that occurs twice is refused; what the
  program lacks and what the ROM lacks are listed.
- Applying the plan to the program's image and reading every carried table back gives the
  numbers and steps the ROM shows.
- Names: for every shipped program and every kind it names, a name both have is the same kind
  of thing on both sides.
- On the corpus (skipped without it, and without the assembler): the factory ROM of the
  program imports with nothing to change and the check says it is the same ROM; every image of
  the kinds the program names imports its four maps, and the tune built from the import shows
  the same cells and steps as the image; an image of the same kind with one cell changed gives
  one changed value and the byte-for-byte check; an image of a kind the program does not name
  is refused.
- The page: every reason is a sentence without "error", "invalid", "failed", addresses or the
  words kept for technical sections; the counts; the buttons; no Start the tune when nothing
  carries over.
- The window: the command is in the File menu and on the first page; it is off, with the reason,
  for a kind that is not named and without the assembler; the report is a list entry; Start the
  tune opens an unsaved tune with the changed values and the notes, asks about unsaved changes
  of the ROM first, and Save offers the ROM's name; the ROM file is byte for byte as it was; a
  `.bin` without tunes available shows its first page as before.

## Stages

1. The program describes its maps as the ROM keeps them, and names the kinds of ROM it takes
   tables from.
2. The plan in the library, and the check on the whole.
3. The pages and sentences.
4. The window: the command, the report, starting the tune.
5. Wiki, README.

Each stage is committed and tested on its own, and the work can stop after any of them.

## Left to the builder

- Names of types, and whether the build of the program is kept for the run or made each time.
- The exact wording, inside the wording rules of the design principles.
- The layout of the report within the blocks the page view has.
- Whether a picture of the report is added to `docs/assets`.
