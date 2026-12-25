# Architecture

| Project | Contents |
|---|---|
| `HRE.Core` | Immutable ROM image, checksum, parameter and axis model, table math, undo/redo document |
| `HRE.Definitions` | Project manifest, parameter definitions, feature flags, calibration overlay, symbol map; definition packs and patch recipes |
| `HRE.Build` | Runs the assembler as an external tool and turns a source project into a ROM image |
| `HRE.Comms` | Raw-byte links (serial, TCP, scripted), the eCtune-compatible, CROME-compatible and HRE stream datalog drivers, and the Moates Ostrich driver, which are in; the drivers for the other ROM emulators, which are to come |
| `HRE.Datalog` | The sample pipeline, which pairs each lambda reading with where the engine was when its mixture was made and leaves out what says nothing about the table, the cell accumulator it feeds, and the feed, which reads the drivers' frames and hands them to the pipeline, which are in; log files, which are to come |
| `HRE.App` | WinForms application: main window, the list, pages built from standard controls, the table grid with its surface and graph, settings, the black theme |
| `HRE.Tests` | xUnit tests |
| `tools/HRE.Shots` | Saves a picture of the main window, for the documentation and for checking the theme |
| `tools/research` | Scripts that survey the ROM corpus |

## Conventions

- Stateless logic lives in static classes (`Checksum`, `TableMath`, `OverlayOps`, `ConfigInc`, frame codecs). Instances exist only for things with state or a lifetime: the ROM document, links, drivers, devices, forms.
- No mutable static state. A ROM image is immutable; every edit produces a new image and an undo step.
- Interfaces only where there are several real implementations (links, datalog drivers).
- Opening braces stay on the line that opens the block (see `.editorconfig`).
- The interface follows the [[Design principles]]. One black theme, no setting; colours come from `DarkTheme` only, which hands out the user's contrast theme when Windows has one on.
- The window holds no logic and no wording of its own: `RomSession.Open` says what came of opening a file, `Details` builds every page and so holds every sentence, `PageView` shows a page as standard controls. All three are tested without showing a window.
- Warnings are errors, and the recommended analyzers run in every build (`Directory.Build.props`).
- The assembler and the virtual ECU are separate command-line tools, called as processes.

## Links

A link carries bytes to an ECU or a device and back, and knows nothing of what they mean. The datalog drivers and the ROM emulator drivers are written against one interface, `IEcuLink`, and so run unchanged on each kind:

| Link | What it is |
|---|---|
| `SerialLink` | A serial port at a given speed: eight data bits, no parity, one stop bit, no flow control |
| `TcpLink` | A TCP connection that carries the bytes of a serial line: the virtual ECU's serial socket, or a serial port shared over a network |
| `ScriptedLink` | A script for tests: the bytes a driver is expected to write, each followed by the bytes that then arrive |

The interface is four things: write bytes, read what has arrived, throw away what has arrived, and a name for messages.

- **No read waits for ever.** Each read takes the time it may wait for the first byte and returns zero when none came. A timeout is an answer, not an error, and the link is as good after it as before. `ReadExact` gathers a reply of known length that comes in parts, within one time limit for all of it.
- **Throwing away what has arrived** is what a driver does after a bad frame, so that the next request is not answered by the tail of the last reply.
- **A lost link is the one error.** A port that cannot be opened, nothing listening on the socket, a cable pulled, the other end closing: each is a `LinkException` whose message names the port or the address and says what happened.
- **One thread at a time.** The loop that drives a link looks between reads whether it has been told to stop.

In a script time does not pass: a read with nothing to give returns at once, as a real read does when its time is up, so a test of a timeout takes no time. A driver that writes a byte the script does not expect fails its test with the step and the byte named.

## Datalog drivers

A driver speaks one protocol over a link. It hands on frames, not readings: a frame is the bytes the ECU sent, and a `DatalogLayout` says which value is where, each under a short name (`map`, `rpm_period`) that is the same in every protocol. Turning a stored value into degrees, percent or a place in the fuel table is done later, by `FrameReader` (below).

The drivers share one interface, `IDatalogDriver`: the layout of a frame, `Connect`, which finds the ECU by the protocol's handshake, and `Read`, which asks for one frame.

| Driver | Protocol | Where its layout comes from |
|---|---|---|
| `EctuneDriver` | eCtune-compatible | Two fixed layouts, the full frame and the short one |
| `CromeQd2Driver` | CROME QD2-compatible | The list in the ROM image, read by `CromeLogging.Qd2` |
| `CromeQd3Driver` | CROME QD3-compatible | The list in the ROM image, read by `CromeLogging.Qd3` |
| `HreStreamDriver` | HRE stream | The list in the ROM image, read by `HreLogging.Plan` |

`DatalogProtocols` knows the drivers by the names packs and projects use. `Open` settles which one a datalog uses (the user's choice, else what the ROM says, else what the ECU answers) and returns the driver in step with the ECU, or the reason there is none; `Detect` asks an ECU which protocol it speaks with no ROM at hand. See [[Datalog protocol]].

- **Every request has one of four outcomes**: a good frame, no reply, a reply cut short, a reply whose check is wrong. None is an exception; only a lost link is.
- **A bad frame is never handed on**, in whole or in part.
- **After a bad reply the driver waits for the line to go quiet, empties it, and finds the ECU again** before it asks for anything. How it finds it is the protocol's business; see [[Datalog protocol]] for each.

## From a driver to the cells

`HRE.Datalog` holds what lies between a driver and the cells of a fuel table. It refers to `HRE.Comms` for the frames, to `HRE.Core` for the tables and to `HRE.Definitions` for reading its sensor files, and to nothing of the window. The drivers do not know of it, and `HRE.Comms` still needs no other project.

| Type | What it does |
|---|---|
| `FuelTables` | Finds the fuel tables among the parameters of a ROM: one for each cam, and the second set of eCtune |
| `FrameReader` | Says what a frame means: the fuel table in use, the place in it, engine speed, throttle, coolant, fuel cut, and the correction by the oxygen sensor where a frame has it. What the frame does not tell is null, and why it has no place is said |
| `SensorCurve` | What the voltage of a wideband means in lambda, by the points of its table, and at which voltages it does not measure |
| `Sensors` | Reads the sensor files (`sensors/*.sensor.toml`), each a named sensor with its curve and whose curve that is: the maker's, another program's or the user's own |
| `DatalogFeed` | Owns the driver, the pipeline and an accumulator for each fuel table. Each call of `Read` asks for one frame and returns what became of it; it counts the outcomes |

- **The feed has no thread and no timer.** Its `Read` waits as long as the driver's does. Whoever calls it from a thread reads its counts and cells from the same thread.
- **What is known of the ROM comes from its definitions.** Which column belongs to a reading of the pressure sensor is `from_map` in the pack (see [[Definition packs]]). Where no frame can be placed in a table, `FrameReader.ProblemOf` says why in words, and so does each frame that is of that table (`FrameReading.Problem`). `FrameReader.Problem` is the reason when it is so for every fuel table of the ROM; without one, the table in use can still be one that cannot be placed. `FrameReader.TellsTable` says whether the frames tell the cam.
- **Two things only the user can say**: what the voltage at the oxygen sensor input means in lambda (`FrameReader.Sensor`, a `SensorCurve`), and which table is in use where the frames do not tell (`FrameReader.WhenNotTold`). Without the first no reading is counted.
- **One thing the user can allow**: `FrameReader.ValveTellsTable` takes the VTEC valve for the table in the lists that have the valve and no flag of the table. It is wrong where the oil pressure does not follow the valve, so it is off. The reader has no clock; the feed leaves out the table for half a second after the valve has moved.
- **The PC's clock is given to the feed** as a `TimeProvider`, so a test moves it by hand.

What each protocol tells and how that was found is in [`docs/research/Datalog-feed.md`](https://github.com/VIRUXE/honda-rom-editor/blob/main/docs/research/Datalog-feed.md).

## ROM emulator drivers

`OstrichDriver` speaks the Moates Ostrich protocol over a link. It is one class and not an interface with implementations: One ROM is made to speak the same protocol, and what differs is what a device can do, which it is asked (`SelectedBank` is null when it has no banks). Whether the CobraRTP takes the plain commands this driver sends is not known; see [[Hardware]]. An interface comes when a device needs another driver.

- **Finding it.** `Open` takes a link that is open, or a function that opens a serial port at a given speed. The change of speed is done with the second; a link has no speed of its own, and a TCP connection never gets the command. It returns the driver, or the reason there is none.
- **Addresses are those of the ROM file.** Where the ROM lies in the emulator's memory is the driver's business.
- **One `Write`** for the upload of a ROM and for a cell changed while the engine runs. Fewer than 256 bytes always go in one command.
- **Every result says how far it came**, what went wrong and a sentence for the user. As with the datalog drivers, only a lost link is an exception; a transfer that is told to stop ends between two blocks with the usual one.
- **After a bad answer** the driver lets the line go silent until the device has dropped what it was waiting for, finds it by its version again, asks which bank the ECU runs from and selects the bank it was working in, all before the next command. It repeats no other command by itself.
- **It claims no more than the device said.** `RunningBank` is what the device last answered, and null while a change of it has no answer. `SelectedBank`, where reads and writes go, can differ from it after a restart of the device: who writes to a running engine compares the two.
- **A port that does not open again** for a change of speed is a problem like any other. When the port cannot be opened in the first place, that is the `LinkException` of the link.
