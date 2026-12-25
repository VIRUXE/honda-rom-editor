# Research notes

What was found out while building the editor, written down so that it can be checked and repeated. The wiki says what the editor does; these pages say how we know.

| Page | Subject |
|---|---|
| [Corpus](Corpus.md) | The ROM images everything is checked against: where they come from, what they are, what the odd files taught |
| [OBD1 firmware types](OBD1-firmware-types.md) | The three kinds of factory firmware, how the main maps are looked up, how the axes are encoded, where the checksum is |
| [ROMs changed by tuning programs](Tuning-program-ROMs.md) | What CROME, Uberdata and eCtune leave in a ROM, and how each is recognised |
| [The black theme](Dark-theme.md) | What the dark colour mode of WinForms gives on .NET 11, what it does not, and what the editor does itself |
| [What .NET 11, WinForms and C# 15 offer](Platform-features.md) | Which platform features were checked on the installed SDK, and which the editor uses or leaves alone, and why |
| [Saving a ROM file](Saving.md) | How the file is written so that a crash cannot leave half a ROM, what Windows reports for a file that is held or read-only, why the first state of a file is kept as a copy, when the editor asks before changes are lost |
| [The surface and the graph](Table-views.md) | How the two pictures of a table are drawn and tied to its cells, what a painted control must be for a screen reader to be given its name, how dragging a point becomes one step |
| [The table grid](Table-grid.md) | Why the cells of a table are a standard grid drawn by the editor, what had to be changed in it, how the colours and the engine position were chosen, what a screen reader is given |
| [The factory tables](Factory-tables.md) | How many tables, curves, values and switches the factory ROMs hold, by kind and by subject; what a pack cannot express yet; which packs can take the items over |
| [Injector time](Injector-time.md) | How the factory programs turn a fuel cell and the dead time into the time the injectors are open, measured on the emulator; why the dead time is in counts of 4 microseconds |
| [The eCtune datalog protocol](eCtune-datalog.md) | What a ROM made with eCtune answers on its serial line: the requests, the two frames and what they hold, and the two ways its serial routine can be thrown off, tried on the emulator |
| [The CROME datalog protocols](CROME-datalog.md) | What ROMs with CROME's logging routine answer: the single-byte and the framed routine, the seven lists of values in the corpus and what the values are, why requests cannot be sent all at once |
| [The HRE stream routine](HRE-stream.md) | What had to be found in the P28-230 program to assemble a datalog routine of our own into it: where the factory serial routine sits, the interrupt it never enables, RAM nothing uses, a clock; what the routine does on the emulator, frame rates and the effect on the engine |
| [Telling the datalog protocols apart](Protocol-detection.md) | What each logging routine answers to bytes that are not its requests, the one byte all three request-and-reply routines answer differently, and the order of asking that leaves none of them waiting |
| [The Moates Ostrich](Ostrich.md) | The commands of the ROM emulator byte by byte, where a 32 KB ROM lies in its memory, banks and speed, and why a cell changed in a running factory ROM can restart the ECU even when the checksum is mended; tried on the virtual ECU, not on a real unit |
| [The cell accumulator](Cell-accumulator.md) | Why a lambda reading is shared among the four cells the ECU read the table between, what is kept for each cell, and how much of a cell's own error its average shows |
| [The sample pipeline](Sample-pipeline.md) | Where in the table a lambda reading belongs, given that the sensor reads a mixture late; which readings are left out and why; what the frames of each protocol say about fuel cut and closed loop, and where the logged injector time hides a cut |
| [From the frames to the pipeline](Datalog-feed.md) | How the reading of the pressure sensor becomes a column of the fuel map in each kind of ROM, checked against the column the firmware worked out; which value of a frame says which cam's table is in use, and which protocols do not say; why no ROM sends lambda; which clock times a frame |
| [Wideband sensors](Wideband-sensors.md) | Where the curve of each sensor that ships comes from: the maker's document, or another tuning program where there is none, the output and the setting it is for, what the output says while the sensor does not measure; the format of the sensor files; which sensors no maker's data was found for |
| [The P07 / P1G board](P07-P1G-board.md) | How the two-processor P07 board differs from the board the P28-230 program was written for, read in Honda's P07 program; what the P07 build of the P28-230 source changes at each address; what was left alone; what is still open. Nothing was run on an engine computer |
| [The P30 board](P30-board.md) | Honda's P30 programs are the P28-230 program at the same addresses, with every hardware instruction the same; what differs is in the option bytes: no barometric sensor, no injector check input, another board marking for the electrical load detector, knock control. What the P30 build changes and what it leaves out. Nothing was run on an engine computer |
| [The P72 board](P72-board.md) | What Honda's P72 programs do differently with the board than the P28-230 program: `P4.2` and `P4.3` are plain port pins, the power-on check does not watch them, and the intake runner valve is switched at 5750 rpm, on one of two outputs depending on the program. What the P72 build changes and what it leaves out, knock control first. Nothing was run on an engine computer |
| [Windows on ARM](Windows-on-ARM.md) | Whether the editor, the serial port, the assembler and the device drivers can be native ARM64 on Windows: what was built, what could not be, what was not tried |

## Rules for these pages

- A page states what was observed, on which images, and how to see it again. A conclusion that was not checked on an image says so.
- Addresses are ROM addresses in hex. "The corpus" is the set of images described in [Corpus](Corpus.md); it is not part of the repository.
- Findings come from the ROM images themselves, from running the programs that made them, and from published documentation.

## Tools

The scripts in [`tools/research`](../../tools/research) read the corpus (see `workspace.py` for where it is looked for) and need only Python 3.11 or later.

| Script | Prints |
|---|---|
| `survey.py` | Images that are the same ROM, and the two images each one is closest to in its first 24 KiB |
| `layout.py` | Images grouped by what their code says about the main maps: rows x columns, map and axis addresses. With `--axes`, the distinct axis bytes and fuel column multipliers per layout |
| `loads.py <listing> <lo> <hi>` | The instructions of a disassembly listing that load a table address in a range |
| `dump.py <image> <address> <rows> <cols>` | Byte grids |
| `expected_packs.py` | Rewrites the list of which pack each corpus image is (`tests/fixtures/corpus/expected-packs.tsv`); `--near` also lists near misses |
| `fetch_hondabase.py`, `list_archives.py` | Fetch files of the hondabase archive with their checksums verified; list what archives hold |
| `wiki_hunks.py` | The text replacements that bring a wiki page up to date |
| `injector_scaler.py` | How many images of each factory program hold the 5/4 scaling of the injector time, and where |
| `injector_time.py <image> <hondaecu-cli> <p28\|p30> <rpm> <cell> <multiplier>` | The injector pulse widths the hondaecu-cli emulator measures with every fuel map filled with one cell value and one multiplier |
| `serial_probe.py <image> <hondaecu-cli> <step>...` | What a ROM answers on its serial line on the hondaecu-cli emulator: each step is bytes to send, or engine settings |
| `serial_routines.py` | The corpus images grouped by the serial receive routine they hold |
| `serial_values.py <image> <hondaecu-cli> <ectune\|qd2\|qd3\|hre>` | Which logged value follows which engine input: the list is read from the image, one input is changed at a time on the emulator |
| `stream_rate.py <image> <hondaecu-cli> [engine]` | How fast a ROM with the HRE stream routine sends frames on the emulator: one by one and streaming, the spacing on the ECU's clock, frames lost |
| `board_io.py <listing> [<listing>]` | The instructions of a listing that touch the hardware (ports, the 82C55, the switch buffer, the A/D converter, timers, PWM, serial, interrupts), or what two listings have more or less of; with `--bits`, the reads and writes of each port bit |
| `fuel_cut.py <image> <hondaecu-cli> <address>` | Whether the injector time a ROM logs goes to zero while the injectors stand still, with the throttle closed and at the rev limiter, on the emulator |
| `ram_gaps.py <listing> [<image> <list address> <entries>]` | The RAM no instruction of a listing names, with the nearest named address on either side |

[`tools/HRE.Shots`](../../tools/HRE.Shots) saves a picture of the editor's main window without bringing it to the front: `dotnet run --project tools/HRE.Shots -- [--technical] [--zoom=2] [--cell=row,col] [--trace=row,col] [--show=graph|surface] [--turn=turn,tilt] [--size=WxH] [--hold=seconds] [--ask] [--ecu=id] [--switch=id] [--page=name] [--export=path] [--no-assembler] [--make-tune] [--open-ecu-list] out.png [rom.bin|tune.hre [parameter name]]`. `--ask` takes the picture of the question about changes that are not saved. `--cell` moves to a cell of the table, `--trace` shows the engine at a position between cells, `--show` scrolls the graph or the surface of the table into view, `--turn` turns the surface to the given angles, `--hold` keeps the window up so that another process can read what it gives a screen reader, `--fuel=stored|time|duty` shows a fuel table as stored value, injector time or duty cycle. A `.hre` file gives the picture of a tune, built with the programs, the ECUs and the assembler the editor itself finds: `--ecu=id` starts it on that ECU, as if it had been picked last, without the first-time question; `--switch=id` picks another ECU once the first build has ended; `--page=name` selects an entry of the list, `Features` for example; `--export=path` exports the ROM there and prints what came of it; `--no-assembler` opens it as if the assembler were missing; `--open-ecu-list` drops the list of ECUs down for the picture. With a `.bin`, `--make-tune` runs **File > Make a tune from this ROM** and waits for its page. `make_icon.py` draws the application icon (needs Pillow).

Listings are made with the `rasm66k` disassembler: `rasm66k dasm <rom> <listing>`.
