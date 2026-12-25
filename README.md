<p align="center">
  <img src="docs/assets/banner.svg" alt="Honda ROM Editor" width="100%">
</p>

<p align="center">
  <a href="https://dotnet.microsoft.com/download/dotnet/11.0"><img alt=".NET 11" src="https://img.shields.io/badge/.NET-11-512BD4?style=for-the-badge&logo=dotnet&logoColor=white"></a>
  <img alt="C#" src="https://img.shields.io/badge/C%23-latest-239120?style=for-the-badge&logo=csharp&logoColor=white">
  <img alt="Windows" src="https://img.shields.io/badge/Windows-WinForms-0078D4?style=for-the-badge&logo=windows11&logoColor=white">
  <img alt="Theme: black" src="https://img.shields.io/badge/theme-black%20only-000000?style=for-the-badge">
  <a href="LICENSE"><img alt="Licence: Unlicense" src="https://img.shields.io/badge/licence-Unlicense-eb3c2d?style=for-the-badge"></a>
  <a href="https://ko-fi.com/viruxe"><img alt="Support on Ko-fi" src="https://img.shields.io/badge/Ko--fi-support-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white"></a>
</p>

<p align="center">
  <a href="https://github.com/VIRUXE/honda-rom-editor/milestones"><img alt="Milestones" src="https://img.shields.io/github/milestones/closed/VIRUXE/honda-rom-editor?style=flat-square&label=milestones%20done&color=3cbe50"></a>
  <a href="https://github.com/VIRUXE/honda-rom-editor/issues"><img alt="Open issues" src="https://img.shields.io/github/issues/VIRUXE/honda-rom-editor?style=flat-square&color=f0c828"></a>
  <img alt="Last commit" src="https://img.shields.io/github/last-commit/VIRUXE/honda-rom-editor?style=flat-square&color=0096aa">
  <a href="https://github.com/VIRUXE/honda-rom-editor/wiki"><img alt="Wiki" src="https://img.shields.io/badge/docs-wiki-9aa0a6?style=flat-square"></a>
</p>

<p align="center">
  <b>A ROM editor and datalogger for Honda OBD0 and OBD1 engine computers.</b><br>
  Build ROMs from source, open existing ones safely, log with the protocol your hardware speaks.
</p>

> [!WARNING]
> **Early development.** The core, the file formats, the build pipeline and the definition packs
> work, and the application opens ROMs, edits their tables with undo and redo, and saves them with
> the checksum corrected. Nothing it saves has run in a car yet: do not flash anything produced by
> this code into one.

<p align="center">
  <img src="docs/assets/shell.png" alt="The main window: the list of tables on the left; on the right the selected fuel map, its cells first in colours from blue for the smallest value to red for the largest, the table as a surface and as a graph beside them, and what the table is under them" width="90%">
</p>

---

## Highlights

<table>
<tr>
<td width="50%" valign="top">

### ROMs built from source
The ROM is assembled, not patched. Features are build-time switches, tables are bound to
**symbols** instead of addresses, and your tuning lives in a separate overlay that is re-applied
on every build.

</td>
<td width="50%" valign="top">

### Existing `.bin` files, safely
Definition packs identify a ROM by fingerprint and describe its tables as data, reading from the
ROM itself where a tuning program has enlarged or moved them. Patch recipes state the bytes they
expect to replace — and refuse to run when they don't match.

</td>
</tr>
<tr>
<td width="50%" valign="top">

### Pick your datalog protocol
Dashes, Bluetooth loggers and tuning tools each expect a specific protocol, so you choose which
one the ROM speaks — including a new framed, timestamped stream built for accurate tuning.

</td>
<td width="50%" valign="top">

### Tuning math done properly
Bilinear cell weighting, lambda-domain averaging and exhaust transport-delay compensation, so a
reading lands on the cell that actually produced it.

</td>
</tr>
<tr>
<td width="50%" valign="top">

### Made for first-time users
Plain words first, the bytes one key away. Every table says what it is, every problem says what
to do next, and the next step is always a button on the screen.

</td>
<td width="50%" valign="top">

### Accessible
Everything works from the keyboard and reads in a screen reader. Text enlarges to twice its
size, contrast is held by a test, and Windows contrast themes are respected.

</td>
</tr>
<tr>
<td width="50%" valign="top">

### Live tuning hardware
Moates Ostrich, One ROM and CobraRTP emulators, recognised by how they answer rather than by COM
port number. The Ostrich driver is in; the others are to come.

</td>
<td width="50%" valign="top">

### No ECU required
Everything is tested against a virtual ECU that runs the real ROM and serves its serial port —
no engine, bench harness or emulator needed.

</td>
</tr>
</table>

## Roadmap

| | Milestone | What it delivers |
|:-:|---|---|
| <img alt="Done" src="https://img.shields.io/badge/-done-3cbe50?style=flat-square"> | **M1** Core and formats | ROM image, checksum, parameter model, undo/redo, project file formats |
| <img alt="Done" src="https://img.shields.io/badge/-done-3cbe50?style=flat-square"> | **M2** Build | Source project → ROM image through the assembler, overlay applied, checksum fixed |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **M3** Definition packs | Open existing `.bin` files; verified patch recipes. The pack format, patch recipes and packs for the factory P28, P30 and P72 firmware, ROMs with CROME's boost add-ons, Uberdata's boost bases, the CROME Gold base and eCtune's base are in; pressure units on the MAP axis of the last two are next |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **M4** App shell | Black-themed window, table grid, 3D surface, undo/redo, save. The window is in, built to the design principles: plain-language pages, keyboard and screen reader use, text size, recent files, drag and drop. So is the table grid: heat colours, typing into one cell or many, raising and lowering by a step or by a larger one (a degree of ignition, two percent of fuel), setting, adding to or changing by a percentage every selected cell at once, filling the cells between two ends in a straight line, smoothing cells that stand out from their neighbours, copy and paste, every cell read out by a screen reader. And editing end to end: undo and redo named after the step, single values changed in a field, saving with the checksum corrected through a temporary file, the file as it first was kept as a copy, a question before changes are lost, and notes kept with the ROM, after it in the same file or in a file beside it. And two pictures of a table beside its cells: a surface that turns, and a graph whose points are dragged to change cells. Left: the checks that need a person at the machine |
| <img alt="Done" src="https://img.shields.io/badge/-done-3cbe50?style=flat-square"> | **M5** Virtual ECU serial port | Emulated ECU serving its real serial routines over TCP: `hondaecu-cli serve` runs a ROM in real time with its serial line on one socket, engine speed, load and throttle set over another, and an Ostrich in its ROM socket on a third |
| <img alt="Done" src="https://img.shields.io/badge/-done-3cbe50?style=flat-square"> | **M6** Legacy datalog drivers | eCtune-compatible, CROME QD2 / QD3-compatible, over a serial port or a TCP socket. Each finds the ECU by handshake, hands on only whole frames, and finds the ECU again after any bad reply. The CROME drivers read from the ROM image what that ROM logs. All three log real ROMs on the virtual ECU |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **M7** Selectable ROM protocols | A source project chooses the datalog routine that is assembled into its ROM; the HRE stream protocol, with its routine for the P28-230 program and its driver. The logger uses the protocol the ROM names, asks the ECU when the ROM does not say, and takes the user's choice over both. Next: the eCtune-compatible and CROME-compatible routines for source projects |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **M8** Tuning pipeline | Cell tracing, lambda accumulation, live display, playback. The cell accumulator is in: each lambda reading shared among the four cells the ECU read the table between, with hits, weight, average and variance per cell. So is the sample pipeline before it: each lambda reading is counted where the engine was when its mixture was made, and readings that say nothing about the table (fuel cut, a cold engine, a moving throttle, no reading, a reading too far out to be believed) are left out, each with its reason ([research note](docs/research/Sample-pipeline.md)). The drivers are connected to it: a frame becomes a place in the fuel map of the cam in use, by the ECU's clock where the protocol has one, and each cam has its own cells. No ROM sends lambda, and the HRE stream does not say which cam is in use yet; both are said by the user until then, lambda by the wideband that is wired in, one of twenty-one whose curves ship with the program or one from a file of the user's (research notes: [frames](docs/research/Datalog-feed.md), [sensors](docs/research/Wideband-sensors.md)). None of it is in the window. Next: live display, cell trace and playback |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **Tunes and ECUs** | One `.hre` file holds a tune, apart from the ECU. In: the file, bases shipped as source, ECU files, whether a base fits an ECU, building a tune for an ECU. The builds of the base for the P07 / P1G, the P30 for Japan and the P72 are in too, each with open points and never run on a real engine computer; the P07 / P1G build runs on the virtual ECU's model of that board (research notes: [P07 / P1G](docs/research/P07-P1G-board.md), [P30](docs/research/P30-board.md), [P72](docs/research/P72-board.md)). The window is in too: open, new, edit, save, export, and the ECU list with the state of each. Making a tune from a ROM is in for the two factory programs: the four maps are carried over as the ROM holds them, nothing is converted, and a page says what does not carry over and why. Next: more tables in the program and more kinds of ROM to make a tune from; builds for more ECUs |
| <img alt="In progress" src="https://img.shields.io/badge/-in%20progress-d29922?style=flat-square"> | **M9** Emulator drivers | Ostrich 1.0 / 2.0, One ROM, CobraRTP. The Ostrich driver is in: the device is found, read, written, compared and changed live, over a serial port or TCP, tried on the virtual ECU and never on a real unit ([research note](docs/research/Ostrich.md)). Next: One ROM and CobraRTP, and the window |
| <img alt="Planned" src="https://img.shields.io/badge/-planned-30363d?style=flat-square"> | **M10** OBD0 | P04 and the dual-point ECUs first, then PR3 / PW0 and the 8051 family |
| <img alt="Planned" src="https://img.shields.io/badge/-planned-30363d?style=flat-square"> | **M11** Feature bundle | Editor and firmware features, tier by tier |
| <img alt="Planned" src="https://img.shields.io/badge/-planned-30363d?style=flat-square"> | **M12** Hardware verification | The emulator checks repeated on real devices |
| <img alt="Planned" src="https://img.shields.io/badge/-planned-30363d?style=flat-square"> | **M13** Factory tables | Every table, curve, value and switch of the factory ROMs in the packs |

Progress lives on the [project board](https://github.com/users/VIRUXE/projects/4).

## Getting started

```powershell
git clone https://github.com/VIRUXE/honda-rom-editor
cd honda-rom-editor
dotnet build HondaRomEditor.slnx
dotnet test HondaRomEditor.slnx
dotnet run --project src/HRE.App
```

Requires the **.NET 11 SDK**. Building a tune into a ROM needs the
[`rasm66k`](https://github.com/VIRUXE/rasm66k) assembler. The build fetches its release, checks it and
puts it next to the application ([`build/Rasm66k.targets`](build/Rasm66k.targets)); `HRE_RASM66K`
points at another copy. Tests that need it, the
virtual ECU (`HRE_HONDAECU` points at `hondaecu-cli`), or files outside this repository, are
skipped when those are missing.

## What's inside

| Project | Contents |
|---|---|
| [`HRE.Core`](src/HRE.Core) | Immutable ROM image, checksum, parameter model, table math, undo/redo document |
| [`HRE.Definitions`](src/HRE.Definitions) | Project manifest, parameter definitions, feature flags, calibration overlay, symbol map; definition packs and patch recipes |
| [`HRE.Build`](src/HRE.Build) | Runs the assembler and turns a source project into a ROM image |
| [`HRE.Comms`](src/HRE.Comms) | The links to an ECU or a device (serial port, TCP socket, a script for tests) and the datalog drivers that run on them |
| [`HRE.App`](src/HRE.App) | The application: main window, pages in plain words built from standard controls, settings, black theme |
| [`packs`](packs) | Definition packs for the common OBD1 ROMs |
| [`sensors`](sensors) | What the voltage of common wideband controllers means in lambda, one file each, from their makers' documents or, where there is none, from other tuning programs |
| [`HRE.Tests`](tests/HRE.Tests) | Unit, build and workspace tests |
| [`tools`](tools) | Corpus survey scripts; a tool that takes the pictures of the window |

## Documentation

| | |
|---|---|
| [Application](https://github.com/VIRUXE/honda-rom-editor/wiki/Application) | The window, and how to use it |
| [Design principles](https://github.com/VIRUXE/honda-rom-editor/wiki/Design-principles) | The rules every part of the interface is held to |
| [Architecture](https://github.com/VIRUXE/honda-rom-editor/wiki/Architecture) | Projects and conventions |
| [ROM approach](https://github.com/VIRUXE/honda-rom-editor/wiki/ROM-approach) | Source projects and definition packs |
| [Definition packs](https://github.com/VIRUXE/honda-rom-editor/wiki/Definition-packs) | The pack file format: fingerprints, checksum, parameters, patches |
| [Supported ROMs](https://github.com/VIRUXE/honda-rom-editor/wiki/Supported-ROMs) | Which existing ROMs open, how they are recognised and how that is checked |
| [Datalog protocol](https://github.com/VIRUXE/honda-rom-editor/wiki/Datalog-protocol) | Selectable protocols and the HRE stream |
| [Hardware](https://github.com/VIRUXE/honda-rom-editor/wiki/Hardware) | Supported ROM emulators |
| [OBD0](https://github.com/VIRUXE/honda-rom-editor/wiki/OBD0) | Which OBD0 ECUs, and how |
| [Feature bundle](https://github.com/VIRUXE/honda-rom-editor/wiki/Feature-bundle) | Every planned editor and firmware feature |
| [Testing without hardware](https://github.com/VIRUXE/honda-rom-editor/wiki/Testing-without-hardware) | How each area is verified |
| [Research notes](docs/research/README.md) | How we know: the ROM corpus, the firmware types, what tuning programs leave in a ROM, what the black theme takes, what the platform offers |

## Free to use

Honda ROM Editor is free, and it stays free: no paid version, no locked features, no licence keys.
If it saves you time and you want to say thanks, you can leave a tip on
[Ko-fi](https://ko-fi.com/viruxe). A tip buys nothing extra; everyone gets the same program.

## Licence

Public domain, under [The Unlicense](LICENSE).
