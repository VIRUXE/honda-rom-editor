# From the frames to the pipeline

What stands between a datalog driver and the [sample pipeline](Sample-pipeline.md) ([#22](https://github.com/VIRUXE/honda-rom-editor/issues/22)): how a frame becomes a place in a fuel table, which fuel table, by which clock, and what the frames of each protocol cannot say. The code is `FrameReader`, `FuelTables`, `SensorCurve`, `Sensors` and `DatalogFeed` of `HRE.Datalog`, and `from_map` in the definition packs.

Four kinds of statement are kept apart here:

- **Arithmetic**, checked by `FrameReaderTests`, `DatalogFeedTests`, `SensorCurveTests`, `SensorsTests`, `MapStepTests` and `SamplePlaceTests` against figures worked out by hand.
- **Seen on the emulator**: a ROM ran on the virtual ECU, and what the frame or the ECU's RAM said was compared. `DatalogFeedEcuTests` does it again for thirteen images: eight through the driver, and five, one for each pack that has none among the eight, with the engine speed and the pressure taken from the ECU's RAM.
- **Read in the listing**: the instructions say so, and nobody has seen it happen.
- **Judgement**: a choice.

## What each protocol gives

| | HRE stream | eCtune, full frame | eCtune, short frame | CROME QD2, older lists | CROME QD2, 23 values | CROME QD3, the one image |
|---|---|---|---|---|---|---|
| Time | The ECU's clock | The PC's | The PC's | The PC's | The PC's | The PC's |
| Row, from the engine speed | yes | yes | yes | yes | yes | yes |
| Column, from the pressure sensor | yes | yes | yes | yes | yes | yes |
| Which cam's table | **no** | yes | **no** | yes | On the CROME Gold base; on others only the valve, [if asked for](#the-valve-for-the-table) | yes |
| Which of two sets of maps | One set | yes | **no** | One set | One set | One set |
| Throttle | yes | yes | yes | yes | yes | yes |
| Coolant | yes | yes | yes | Not in 8 of 36 images | yes | yes |
| Fuel cut | At zero injector time | yes | At zero injector time | At zero injector time, or both halves of it | At zero injector time | At zero injector time |
| Lambda | **no** | **no** | **no** | **no** | **no** | **no** |
| Closed loop | **no** | **no** | **no** | **no** | **no** | **no** |
| Correction by the oxygen sensor | **no** | **no** | **no** | **no** | **no** | yes |

The older lists are those with `ram_11F` or `ram_21F`: 36 images of the P30 type and 2 of the P72 type. The lists of 23 values are in 4 images of the P30 type and 2 of the P72 type. What is not told is null in `FrameReading`, and nothing is put in its place.

## Lambda

**No ROM sends lambda.** What every protocol sends, as `o2`, is the voltage at the ECU's oxygen sensor input: `05`, `17` and `2E` at 0.1, 0.45 and 0.9 V on the emulator, about 51 counts to the volt. That input is made for the factory sensor, which says rich or lean and close to lambda 1 no number worth averaging. Some people wire the output of a wideband controller there, and then the count does mean a lambda, but neither the ROM nor the frame says that they did, nor on what scale.

So `FrameReader` gives no lambda, every sample ends as `NoReading`, and nothing is counted, until the caller sets `FrameReader.Sensor`, the curve of the sensor. That is for a user who knows what is wired to the input. A wideband read by the PC on a cable of its own would come in by another road, which is not built.

`SensorCurve` makes lambda of the voltage by the points of the table a maker gives with a controller.

- **The line** (arithmetic, in `SensorCurveTests`). Straight from each point to the next. The voltages have to rise from point to point, and lambda has to be above zero; other points are refused with the reason.
- **The ends are no reading.** At the first and the last point and beyond them the sensor is at its end stop, unplugged, or says that something is wrong. The lambda of that point is then not the mixture's, and on several controllers it is one that could be true: 1.23 at the lean end of the AEM X-Series. Such a frame is `NotMeasuring`: it has no lambda, its sample is counted once under that reason, and the place, the throttle and the fuel cut in it count for the readings around it as those of a `NoReading` frame do.
- **So are the voltages a controller gives instead of a mixture** (`SensorCurve.NotMeasuring`), while it warms up for one, where they lie between the ends.
- **The byte is cut off and not rounded.** A sensor that stands at 4.5 V, its last point, is 229.5 counts and comes as 229, which is 4.49 V. A count is therefore at the end when the voltages it stands for reach beyond it. That costs one count at the lean end.
- **What this does not catch**: an end stop that the ground of the wiring shifts by more than a count, and a sensor on its way to the end stop or back. `MinLambda` and `MaxLambda` of the pipeline are there for those.
- **A narrowband is treated alike**, by judgement. Its curve is meant to run into its ends, and there it says rich or lean and no number: a reading of an engine at full load, which is all the way at the rich end, would put the lambda of the last point on the cell, whatever the mixture was. What is left are the readings between its ends, around lambda 1.
- **An offset that makes zero or less of a reading** leaves no lambda, and the sample is `NoReading`.
- **Volts are the count x 5 / 255.** The value is one byte in every protocol. Seen on the emulator, on an image each of the P30 type, the P72 type, the HRE stream's program and eCtune: `00`, `05`, `17`, `2E`, `33`, `66`, `7F`, `99`, `CC` and `FF` at 0, 0.1, 0.45, 0.9, 1, 2, 2.5, 3, 4 and 5 V. The emulator's converter has 5 V as its full scale; that a real ECU's has is taken from there and was not measured. A converter that ends at 5.1 V would read 2 % low in volts.
- **The byte is the upper eight bits of ten**, so a reading is low by up to one count, 0.02 V. On a sensor that gives 0.2 of lambda a volt that is 0.004. Nothing is rounded besides.
- **`Offset`**, in lambda, is added to every reading, for a controller that is known to be off. It is 0 unless set.
- **A curve that hardly changes around lambda 1 carries a warning.** That is the shape of a narrowband sensor: the voltage goes from one end to the other while lambda stays near 1, so it says rich or lean and not how much. The curve is used all the same if the user wants it. The limit is a judgement: more than a fifth of the curve's voltages within 0.02 of lambda 1. The two narrowband curves that ship, the output of an AEM gauge that imitates such a sensor and the one CROME has for the factory sensor, have 44 % of them there; a wideband has 3 to 6 %.

**The curves of twenty-one sensors and outputs ship with the program**, one file each in `sensors/`, read by `Sensors`. Each is from the maker's document or, for four where none could be had, from another tuning program, which the file says. A user can add a file for another. The format, the sources and what no source was found for are in [Wideband sensors](Wideband-sensors.md).

## The column

A frame has the reading of the manifold pressure sensor, the upper eight bits of ten, and not the step the ECU looks the table up at. How the one becomes the other differs between programs, and the scale an axis is shown with does not say it. The packs and the shipped base now do, with `from_map` on the column axis of the fuel maps:

| Pack | Step for a reading | Holds when |
|---|---|---|
| `obd1-p30`, `obd1-p72`, `obd1-p28`, the P28-230 base | 2 x (reading - 24), for readings `0B` to `A1` | The two comparisons with the limits are where they are in the factory program; the limits are read from them |
| `uberdata-p72` | reading - 24, from `0B` up | |
| `crome-p30-boost`, `-boost1`, `-boost-rev`, `crome-p72-boost` | The reading | |
| `crome-gold` | The reading | The byte at `796A` is 0. With another the load comes from the throttle as well |
| `ectune-273` | The reading | Bits 0 and 1 of the byte at `5FAE` are clear for the first set of maps, bits 2 and 3 for the second. With others the columns are of something else |

Where the condition does not hold, the frames of that table have no place, `NotPossible`, and `FrameReading.Problem` says that the definitions do not tell the column. It is asked for each table by itself: an eCtune ROM can have one set of maps whose columns go by the sensor and one whose do not.

All 136 images of the corpus that one of these packs describes have a `from_map` that holds (`PackCorpusTests`).

**Seen on the emulator.** On twelve images, one or two for each pack and the eCtune ROM with either set of maps, the engine was held at six steady points between 850 and 6200 rpm and 35 and 130 kPa. The place worked out from the reading and the engine speed was compared with the one the firmware had worked out and kept in its RAM:

- **Column**: within 0.06 of a cell. The factory programs use the ninth bit of the reading, which the frame does not have, so theirs is up to one step further on.
- **Row**, on the axis of the cam in use: within 0.1 of a cell. The programs keep the engine speed in a coarser code than the frame has it. On the axis of the cam that is not in use the ECU's row was up to 0.23 away on eCtune, at 2200 rpm. The high cam was not reached on the `uberdata` and `boost-rev` images. The high-cam rows of `boost-rev` agree all the same, on the low cam. Those of `uberdata` could not be compared: in all seven of its images the engine speeds of the high-cam rows are zero.
- **A reading beyond the limits.** At 200 kPa the sensor reads `BB`. The factory programs do not take it and go on with the column they had: 8.00, where the straight line gives 8.94. Such a frame has no place, `PressureNotTaken`.
- **The conditions.** With 1 or 2 written at `5FAE` in a copy of the eCtune ROM, or 1 at `796A` in one of the Gold ROM, the column of the ECU was not the one of the reading: 7 and 18 cells away at 4100 rpm and 95 kPa with the 1. With the second set in use, 1 at `5FAE` leaves its columns to the sensor and 4 does not: 11.55 where the sensor says 4.38. That bit 3 does the same as bit 2 was read in the listing.

**Read in the listing.** While the load rises, the factory programs look the fuel table up a little further to the right than the pressure says, for a moment. The place given here is the one of the pressure alone. The throttle filter leaves out most of those moments; what it lets through is counted slightly too far to the left. The factory programs also have a small fuel table of 11 rows for engines with exhaust gas recirculation (`EGR Fuel Map (Low Cam)` of `obd1-p30`). No frame says that it is in use, and on an engine that uses it the readings go to the low-cam map meanwhile.

## Which fuel table

A ROM with VTEC has a fuel table for each cam, and a reading on the wrong one is worse than none. The flag below is the one the fuel routine itself chooses the table by, or a copy of it:

| Frames with | Flag of the high-cam table | On |
|---|---|---|
| `ram_3B1` | Bit 3, a copy of bit 1 of `127` | eCtune, full frame |
| `ram_11F` | Bit 1, the flag itself | CROME QD2, P30 type, older lists |
| `ram_21F` | Bit 1, a copy of bit 1 of `127` | CROME QD2, P72 type, one of its lists |
| `ram_022`, in a ROM with the Gold instructions | Bit 0, the valve that changes the cams | CROME QD3, and QD2 on the Gold base |
| `ram_409` | Bit 5: the second set of maps | eCtune, full frame |

**Seen on the emulator**, by recording which addresses of the ROM were read while the engine went from the low cam to the high one and back:

- **The flag and the table agree** on the eCtune, Gold, P30-type and P72-type images.
- **eCtune's copy comes 10 to 30 ms after the flag.** No reading goes to the wrong table for it. A frame in that time is taken for one of the table before; its reading was made one delay earlier, more than 0.1 s with the delay the program starts with, when that was true, and once the frames say the other table, the places before are forgotten.
- **The valve is not the table in the factory programs.** `ram_022` goes up 0.1 s before the table changes, because the program waits for the oil pressure and then a tenth of a second more. In the Gold program both are switched by two instructions side by side. `FrameReader` takes the valve for the table only in an image that has those instructions, both to switch on and to switch off: of the corpus, the two Gold images and no other.
- **eCtune's flag of the second set blinks.** The firmware clears it and sets it again each time round its main loop, and one to two frames in three hundred are sent in between. Such a frame looks as if it were of the first set. With a delay longer than the blink, one frame in what was seen, no reading is counted wrongly for it: the frame has no place before it in the first set, and nothing is paired across a change of table. That is so with the delay the program starts with, which is always more than 0.1 s. With a delay of zero the reading of that frame is counted at once, on the first set's table. Either way the pairing starts again, which costs one delay of readings each time. It happens only on a tune that uses the second set.

**Read in the listing.** Each of these programs can also take the high-cam table with the flag clear: when bit 5 of `114` (P30 type) or `11C` (P72 type, eCtune) is set and the engine turns fast enough. The Gold program has that road too. The lists of the corpus have that byte. With its bit 5 set and the flag clear the table is not known, nor is it with the flag clear in a list that has not got the byte.

**Where the frame does not tell**, the place is `TableNotKnown` and nothing is counted. That is the HRE stream on the P28-230 program, the short frame of eCtune, and the 23-value lists of CROME on a program that is not Gold. It is a judgement: guessing the low cam below some engine speed would be right most of the time, and wrong without a word when it is not. There are three ways out:

- **The user says it.** `FrameReader.WhenNotTold` takes a table the user names: an engine whose VTEC valve is unplugged, or that has none, only ever uses the low-cam one. If what they say is wrong, the readings go to the wrong table.
- **The valve**, for the 23-value lists: below.
- **The HRE stream could send it.** The list of the routine in `features/datalog_serial.asm` is ours. With `11F` and `114` in it, `FrameReader` would know the cam with no other change. That was not done here.

### The valve for the table

The 23-value lists have the valve (`ram_022`, bit 0) on programs that change the table later. `FrameReader.ValveTellsTable`, off unless the user asks for it, takes the valve for the table all the same, and `DatalogFeed` gives no table for 0.5 s after the valve has moved. It goes by the valve only where the frames have neither the flag of the table nor a program that switches both at once. The rule about bit 5 of `114` and `11C` holds here too.

**Seen on the emulator**, on five images with such a list, two of the P72 type and three of the P30 type (`valve.txt` below, one line of the record every 10 ms):

| | Valve to table, opening | Valve to table, shutting |
|---|---|---|
| P72 type: `p2p_p75-rom.bin`, `edsohc450cc.bin` | 0.09 to 0.12 s | 0.11 s |
| P30 type: `cheoh.bin`, `RuebenDynoTune.bin`, `LastDyno.bin` | 0.09 to 0.10 s | 0.12 s |

On one image of each type, no frame of the feed said another table than the program's own flag did before and after that frame. In the first tenth of a second the valve was ahead of the table in five or six frames each time, and none of them was given a table.

- **What the tenth of a second is** (read in the listing). Once the pressure switch has followed the valve, the program counts down from ten (`1A4` and `1A5` on the P30 type, `1CD` and `1CE` on the P72 type) and then changes the table. The emulator's switch follows the valve at once, so the tenth of a second seen there is that count and nothing else. The oil of an engine takes its own time, and that comes on top.
- **0.5 s is a judgement**: 0.1 s for the program and 0.4 s for the oil, which nobody has measured here. If the oil takes longer, the readings in between are counted on the high-cam table while the ECU still uses the other one. Each change of the cams costs half a second of readings and one delay.
- **Where the pressure does not follow the valve, this is wrong and nothing says so.** With the pressure held on, the emulator's program kept the high-cam table for as long as the drive went on, 5 s, with the valve shut. A switch or a wire that is at fault does the same. That is why it is asked for and not taken.
- **The first frame starts the half second too**, and so does a hole longer than it: the valve may have moved where nobody saw it. `DatalogFeed.Clear` does not: when the valve moved is known all the same. The `WhenNotTold` of the user does not fill the time after a move.
- **The age of the valve's byte.** In the single-byte protocol the values of a frame are asked for one after another, and the frame's time is that of the last. In both 23-value lists the engine speed comes in the first two of 25 exchanges and the pressure in the fifth. The valve comes in the 19th, and `114` or `11C` in the 24th. So the valve is younger than the engine speed, and older than the frame's time by six exchanges of 25: 4 ms at the 59 frames a second of the emulator. As the program changes the table 0.1 s or more after the valve, a frame that still says the old table is right about it unless those six exchanges take longer than that, which is a frame of more than 0.4 s. Such frames do not get that far: the pipeline bridges no hole longer than 0.25 s, so of frames 0.4 s apart none is counted, whatever the valve says (`FramesFurtherApartThanTheHoleThatIsBridgedAreNotCounted`: 100 frames, 100 `NoOperatingPoint`). At 0.25 s the six exchanges are 0.06 s. What this does mean is that an adapter that needs 16 ms for each exchange, 0.4 s for a frame, gives nothing at all with these lists (arithmetic; not tried with one).

One pipeline goes through the tables of all cams, with an accumulator for each, so that a fuel cut in one is known in the other.

## The other values

- **Engine speed**: 1,875,000 / `rpm_period`, as on the pages of the protocols.
- **Throttle**: 10 + (`tps` - 45) x 90 / 185 percent, the line through 45 counts at 10 % and 230 at 100 % of the [sample pipeline](Sample-pipeline.md#the-filters). Those are the ends of the emulator's sensor. A real one can end elsewhere. For how fast the throttle moves the error is that of the slope. `MinThrottle`, which is off unless the user sets it, goes by the percent itself: on a car whose shut throttle reads 5 % here, a limit of 5 lets it through.
- **Coolant**: the sensor curve the packs use as `temperature`. The emulator's 88 deg C came out as 85.5 on the eCtune and P72-type images and 87.7 on the others.
- **Fuel cut**: `true` at an injector time of zero. Above zero it is `false` on eCtune only, where both kinds of cut that were tried had it at zero, and null elsewhere: in the P30 type the rev limiter does not show ([why](Sample-pipeline.md#fuel-cut-from-the-injector-time)). The P72 type did show both in the one image tried, but the frame does not say which type it is of; the pipeline treats null and `false` alike, so nothing hangs on it. Where a list has no `injector` but `ram_3D4` and `ram_3D5`, both at zero are a cut. That was tried on one image.
- **Closed loop**: null. No value has been identified as its state.
- **Correction by the oxygen sensor** (`FrameReading.FuelTrim`): below, for the one image that sends it.

### The correction by the oxygen sensor

The framed list of `crome gold.bin` has the words at `148` and `14A`, low byte first, as values without a name. What they are was looked for in two ways, and both agree on `148`.

**Read in the listing** of the Gold ROM:

- The program multiplies the fuel by the word at `148`, the last of a chain of factors, and keeps the upper half of the product at `146` (`1D6C` to `1D70`). `8000` is therefore the value that changes nothing. `FrameReader` reads the word only in an image that has those three instructions; 70 images of the corpus have them, and one of these has the word in its list.
- The word is written at one place (`1C68`). When there is nothing to correct, `8000` goes there, or one of two words the program keeps from earlier corrections (`300`, `304`), or `8666` with certain of the bits in `112` to `115` set. Otherwise a step is added or taken off, depending on the oxygen sensor.
- It is held within two limits, `BC15`, which is 46.9 % more, and `5E20`, 26.5 % less.

**Seen on the emulator** (`trim.txt` below, one line of the record every 10 ms, and `DatalogFeedEcuTests` through the driver):

- As it is, the image has the correction switched off (the byte at `6005`, `Oxygen Sensor Enabled` of `obd1-p30`, is 0). `148` stayed at `8000` from the start of the engine on, whatever the voltage of the sensor.
- With `FF` at `6005` in a copy, at 3000 rpm and 45 kPa, it rose while the sensor stood at 0.1 V, to `BC15` and no further, and fell while it stood at 0.9 V. Each second it moved by about 5 %.
- The fuel followed it: `146` was 507 without a correction and 689 at +35.8 %, which is 1.359 times as much.
- With the throttle wide open it was `8000` at once.
- From key on until the engine ran, `148` was `0000`.
- P28-230, which has the correction switched on, did the same in larger steps and with a lower limit further down: it stood at 56 % less when the drive ended. Its stream does not send the word.

So `FuelTrim` is the word x 100 / 32768 - 100, in percent: above zero the ECU gives more fuel than the map says. `0000` is no value. The two halves are sent one after the other, and a step between them can make a reading wrong by up to 256 of 32768, 0.8 % (arithmetic).

**It does not say whether the loop is closed**, and `ClosedLoop` stays null. A correction passes through zero in closed loop, and in open loop the program can go on with one it has kept. Nothing is done with the value yet: a reading is counted the same whatever it is.

`14A` is another factor of the same chain. It fell from `2640` to `2000` in the 15 s after the engine had started, alike with the correction on and off, and stayed there. That looks like the extra fuel after a start; it was not looked at further, and `FrameReader` does not read it.

## The clock

As [the page of the pipeline](Sample-pipeline.md#which-clock) prescribes, and `DatalogFeed` does:

- **HRE stream**: `HreStreamDriver.EcuTime`. When `TimesFound` has gone up since the last frame, `RestartClock()` is called. The driver finds the ECU again by itself inside `Read`, so the feed cannot see it any other way. The ECU's clock comes round every 0.21 s, so by itself it cannot say how long a hole was. Two things are held against it, and where either makes the hole more than 0.1 s longer than the ECU's clock does, `ForgetPlaces()` is called:
  - **The PC's clock.** A program that did not call `Read` for a while, so that frames waited in the adapter, looks like a hole too. One delay of readings is lost for it and none is wrong.
  - **The frames that were lost.** When the program stalls until the adapter's buffer is full, the frames that waited come first and those that were lost come after them. By then all is read at once: the PC's clock says 0 s, and a hole of 5 s looks like one of 0.09 s. The sequence numbers say that 249 frames were lost. Lost frames and one, times how far apart the ECU sends them, is how long the hole was (`HreStreamDriver.Missed` and `FrameSeconds`).
- **The others**: the time that has gone by on a PC clock that only counts on (`TimeProvider.GetTimestamp`), taken when the frame has come. `RestartClock()` is never called for them: finding the ECU again does not start the PC's clock again, and the fuel cut before it is still so many seconds ago. A hole of more than 0.25 s forgets the places, as ever.

**What the 0.1 s means for lost frames** (arithmetic, in `DatalogFeedTests`). A hole shorter than a round of the clock is bridged and a longer one is not. One lost frame of the slowest stream is 0.197 s and is bridged; two are 0.295 s, which the clock says is 0.085, and are not. At 50 frames a second nine lost are bridged and ten are not.

**How far apart the frames are** is not known to the millisecond: they start when the main loop comes by. It only has to be right within a third. With s the real distance and f the one reckoned with, a hole of a round or more is found while s is below 1.35 f, and one of less than a round is not mistaken for one while s is above 0.68 f. `FrameSeconds` is n x 6.55 ms for a stream at `C0` + n, and 8.5 ms at the least for frames of 25 bytes. Seen on the emulator (`stream_rate.py`, two seconds and more at each), the mean distance in ms:

| Request | Reckoned with | 850 rpm | 3000 rpm | 6200 rpm | 7500 rpm |
|---|---|---|---|---|---|
| `C0` | 8.5 | 7.2 to 7.5 | 10.0 | 9.7 | 8.3 to 8.6 |
| `C1` | 8.5 | 7.1 to 7.5 | 10.0 | 9.7 | 8.3 to 8.6 |
| `C2` | 13.1 | 13.4 | 15.2 | 14.8 | 16.0 |
| `C3` | 19.7 | 19.9 to 20.1 | 20.0 | 20.4 | 21.3 |
| `C6` | 39.3 | 39.6 | 40.0 | 40.5 | 40.1 |
| `CF` | 98.3 | 98.8 | 100.0 | 99.7 | 99.1 |

The farthest are 1.22 and 0.84 times what is reckoned with.

**What stays open.** The sequence number is one byte. When 256 frames or a few more are lost behind frames that waited, it has come round and looks as if none or a few were: after about 2 s at `C0`, 5 s at `C3`, 25 s at `CF`, and again after each further 256. The hole is then missed when the frames left over are no more than about 0.3 s of them: at `C3` at most 15 of every 256 lengths it can have. The readings of one delay after it are then paired with places from before it. After that delay all places are newer than the hole, and nothing more is wrong. A program that reads without stalling does not get there, because there the PC's clock sees the hole.

## How to see it again

```
python tools/research/stream_rate.py p28-stream.bin hondaecu-cli "rpm=3000 map=60 tps=20 speed=60 in_gear"    # how far apart the frames are
dotnet test --filter "FullyQualifiedName~DatalogFeedEcuTests" --logger "console;verbosity=detailed"    # prints both places at each point
hondaecu-cli record P30USDMCivicD16Y8203.BIN cams.csv --drive cams.txt --ram 11F,22,0A3,1D3,1D6,1D7,1D8,1DA,1DB --table-reads cams.tr --table-range 6000-7FFF
```

The place the firmware worked out is a whole part of one byte and a share of two, low byte first: column `1D3` + `1D6`, low-cam row `1D8` + `1DA`, high-cam row `1D9` + `1DC` on the P30 type; `1DF` + `1E2`, `1E7` + `1EA`, `1E8` + `1EC` on the P72 type and eCtune; `1BC` + `1C0`, `1C6` + `1C2`, `1C7` + `1C4` on the later P28 program. `cams.txt`:

```
key on;     1;  rpm=0 map=100 tps=10
cranking;   1;  rpm=250 map=95 tps=10 starter
idle;       6;  rpm=850 map=35 tps=10
low cam;    4;  rpm=3000 map=95 tps=70 speed=60 in_gear
high cam;   4;  rpm=6500 map=95 tps=90 speed=120 in_gear vtec_pressure
back;       4;  rpm=2500 map=50 tps=20 speed=60 in_gear
```

`trim.txt`, with `--ram 146,147,148,149,14A,14B,1C6,1C7` on `crome gold.bin` and on a copy with `FF` at `6005`:

```
key on;      2;    rpm=0 map=101
cranking;    1.5;  rpm=300 map=95 starter
cold;        8;    rpm=800 map=35 ect=20
idle;        10;   rpm=800 map=35 ect=88
cruise;      8;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.45
lean;        4;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.1
rich;        6;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.9
lean again;  6;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.1
wide open;   4;    rpm=4000 map=98 tps=90 speed=80 in_gear o2=0.9
after;       4;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.9
```

`valve.txt`, with `--ram 22,11F,114` for the P30 type and `--ram 22,127,11C` for the P72 type:

```
key on;     1;  rpm=0 map=100 tps=10
cranking;   1;  rpm=250 map=95 tps=10 starter
idle;       6;  rpm=850 map=35 tps=10
low cam;    3;  rpm=3000 map=95 tps=70 speed=60 in_gear
high cam;   3;  rpm=6500 map=95 tps=90 speed=120 in_gear vtec_pressure
back;       3;  rpm=2500 map=50 tps=20 speed=60 in_gear
again;      5;  rpm=6500 map=95 tps=90 speed=120 in_gear
back again; 3;  rpm=2500 map=50 tps=20 speed=60 in_gear
third;      3;  rpm=6500 map=95 tps=90 speed=120 in_gear vtec_pressure
held;       5;  rpm=2500 map=50 tps=20 speed=60 in_gear vtec_pressure
```

## What was not done

- Nothing was tried on a car, with a real adapter or with a wideband. In the tests on the virtual ECU lambda is a made-up constant, so they show where a reading is counted and not that a reading is right.
- The sensor of the emulator is not the factory one: its 100 kPa reads `66`. The way from the reading to the column does not depend on that, the pressures in kPa do.
- How long the oil pressure takes to follow the valve in a car, and that the converter of a real ECU ends at 5 V, are taken as said above and were not measured.
- Whether bit 5 of `114` and `11C` ever is set on a healthy engine was not seen.
- `JoeyBuiltB16.bin` of the corpus cannot be logged: its list has an address twice, and `CromeLogging.Qd2` fails on it with an exception.
