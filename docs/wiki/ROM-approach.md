# ROM approach

Older editors treat a ROM as one mutable byte array, find tables through addresses hardcoded per base ROM, and add features by writing pre-assembled bytes at fixed offsets. That breaks as soon as two additions want the same space, and nothing checks that the bytes being replaced are the ones expected.

This editor works two ways.

## Source projects (the main path)

The ROM is assembled from source.

- `project.toml` names the entry file, the output, the ROM size and the available options.
- Features are build-time toggles (`config.inc`); turning one off assembles different code rather than patching bytes.
- Options are build-time settings with more than two answers, kept in the same file; see below.
- Parameters are bound to assembler **symbols**, not addresses (`definitions.toml`), so tables can move when code changes.
- Tuning edits are kept apart from the source as symbol-relative edits (`overlay.toml`) and re-applied on every build.
- The checksum is fixed after each build.

The tuner's part (features, options and edits) now lives in a single `.hre` file that names a base and no ECU; see [[Tunes]].

### Options

A feature is on or off. An option picks one of several routines, such as the datalog protocol the ROM speaks ([[Datalog protocol]]). `project.toml` declares it with the choices this project's source has a routine for:

```toml
[[options]]
key = "DATALOG_PROTOCOL"
label = "Datalog protocol"
default = "stock"
doc = "Which serial routine is assembled into the ROM."

[[options.choices]]
name = "stock"
value = 0
label = "Factory"
doc = "The routine the ROM came with."

[[options.choices]]
name = "ectune"
value = 1
label = "eCtune-compatible"
```

- `key` is the symbol the source tests: `IF DATALOG_PROTOCOL == 1`. `value` is the number that stands for a choice there, 0 to 65535.
- `name` is what the editor knows the choice by, and `default` is the name of a choice.
- An option has at least two choices, each with its own name and value, and shares its key with no feature or other option.
- `config.inc` keeps the choice as its number, with the name as a comment: `DATALOG_PROTOCOL EQU 1 ; ectune`. A number that is none of the choices is refused when the project is opened, since no routine stands for it. When the line is absent the default applies.

## Definition packs (for existing `.bin` files)

A data file ([[Definition packs]] documents the format, [[Supported ROMs]] lists the ones that ship) that:

- identifies a ROM by fingerprint (size, hash, or masked byte ranges);
- describes its parameters by absolute address, with units and conversions;
- states the checksum location and the range it covers;
- names the datalog protocol the ROM speaks;
- lists **patch recipes**: each step is an address, the bytes expected there, and the new bytes. A recipe whose expected bytes do not match is refused, and applying then reverting a recipe is byte-identical.

Nothing is patched into an existing image beyond verified recipes.
