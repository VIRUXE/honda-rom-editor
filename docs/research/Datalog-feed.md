# From the frames to the pipeline

What stands between a datalog driver and the [sample pipeline](Sample-pipeline.md) ([#22](https://github.com/VIRUXE/honda-rom-editor/issues/22)): how a frame becomes a place in a fuel table, which fuel table, by which clock, and what the frames of each protocol cannot say. The code is `FrameReader`, `FuelTables` and `DatalogFeed` of `HRE.Datalog`, and `from_map` in the definition packs.

Four kinds of statement are kept apart here:

- **Arithmetic**, checked by `FrameReaderTests`, `DatalogFeedTests`, `MapStepTests` and `SamplePlaceTests` against figures worked out by hand.
- **Seen on the emulator**: a ROM ran on the virtual ECU, and what the frame or the ECU's RAM said was compared. `DatalogFeedEcuTests` does it again for seven images.
- **Read in the listing**: the instructions say so, and nobody has seen it happen.
- **Judgement**: a choice.

## What each protocol gives

| | HRE stream | eCtune, full frame | eCtune, short frame | CROME QD2, older lists | CROME QD2, 23 values | CROME QD3, the one image |
|---|---|---|---|---|---|---|
| Time | The ECU's clock | The PC's | The PC's | The PC's | The PC's | The PC's |
| Row, from the engine speed | yes | yes | yes | yes | yes | yes |
| Column, from the pressure sensor | yes | yes | yes | yes | yes | yes |
| Which cam's table | **no** | yes | **no** | yes | Only on the CROME Gold base | yes |
| Which of two sets of maps | One set | yes | **no** | One set | One set | One set |
| Throttle | yes | yes | yes | yes | yes | yes |
| Coolant | yes | yes | yes | Not in 8 of 37 images | yes | yes |
| Fuel cut | At zero injector time | yes | At zero injector time | At zero injector time, or both halves of it | At zero injector time | At zero injector time |
| Lambda | **no** | **no** | **no** | **no** | **no** | **no** |
| Closed loop | **no** | **no** | **no** | **no** | **no** | **no** |

The older lists are those with `ram_11F` or `ram_21F`: 37 images of the P30 type and 2 of the P72 type. The lists of 23 values are in 4 images of the P30 type and 2 of the P72 type. What is not told is null in `FrameReading`, and nothing is put in its place.

## Lambda

**No ROM sends lambda.** What every protocol sends, as `o2`, is the voltage at the ECU's oxygen sensor input: `05`, `17` and `2E` at 0.1, 0.45 and 0.9 V on the emulator, about 51 counts to the volt. That input is made for the factory sensor, which says rich or lean and close to lambda 1 no number worth averaging. Some people wire the output of a wideband controller there, and then the count does mean a lambda, but neither the ROM nor the frame says that they did, nor on what scale.

So `FrameReader` gives no lambda, every sample ends as `NoReading`, and nothing is counted, until the caller sets `FrameReader.Lambda`: what makes lambda of the stored count. That is for a user who knows what is wired to the input. No curve for any sensor is in the program. A wideband read by the PC on a cable of its own would come in by another road, which is not built.

## The column

A frame has the reading of the manifold pressure sensor, the upper eight bits of ten, and not the step the ECU looks the table up at. How the one becomes the other differs between programs, and the scale an axis is shown with does not say it. The packs and the shipped base now do, with `from_map` on the column axis of the fuel maps:

| Pack | Step for a reading | Holds when |
|---|---|---|
| `obd1-p30`, `obd1-p72`, `obd1-p28`, the P28-230 base | 2 x (reading - 24), for readings `0B` to `A1` | The two comparisons with the limits are where they are in the factory program; the limits are read from them |
| `uberdata-p72` | reading - 24, from `0B` up | |
| `crome-p30-boost`, `-boost1`, `-boost-rev`, `crome-p72-boost` | The reading | |
| `crome-gold` | The reading | The byte at `796A` is 0. With another the load comes from the throttle as well |
| `ectune-273` | The reading | Bits 0 and 1 of the byte at `5FAE` are clear for the first set of maps, bits 2 and 3 for the second. With others the columns are of something else |

All 139 images of the corpus that one of these packs describes have a `from_map` that holds.

**Seen on the emulator.** On twelve images, one or two for each pack and the eCtune ROM with either set of maps, the engine was held at six steady points between 850 and 6200 rpm and 35 and 130 kPa. The place worked out from the reading and the engine speed was compared with the one the firmware had worked out and kept in its RAM:

- **Column**: within 0.06 of a cell. The factory programs use the ninth bit of the reading, which the frame does not have, so theirs is up to one step further on.
- **Row**, on the axis of the cam in use: within 0.1 of a cell. The programs keep the engine speed in a coarser code than the frame has it. On the axis of the cam that is not in use the ECU's row was up to 0.23 away on eCtune, at 2200 rpm. The high cam was not reached on the `uberdata` and `boost-rev` images.
- **A reading beyond the limits.** At 200 kPa the sensor reads `BB`. The factory programs do not take it and go on with the column they had: 8.00, where the straight line gives 8.94. Such a frame has no place, `PressureNotTaken`.
- **The conditions.** With 1 or 2 written at `5FAE` in a copy of the eCtune ROM, or 1 at `796A` in one of the Gold ROM, the column of the ECU was not the one of the reading: 7 and 18 cells away at 4100 rpm and 95 kPa with the 1.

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
- **The valve is not the table in the factory programs.** `ram_022` goes up 0.1 s before the table changes, because the program waits for the oil pressure. In the Gold program both are switched by two instructions side by side. `FrameReader` takes the valve for the table only in an image that has those instructions, both to switch on and to switch off: of the corpus, the two Gold images and no other.
- **eCtune's flag of the second set blinks.** The firmware clears it and sets it again each time round its main loop, and one to two frames in three hundred are sent in between. Such a frame looks as if it were of the first set. No reading is counted wrongly for it, because nothing is paired across a change of table, but the pairing starts again, which costs one delay of readings each time. It happens only on a tune that uses the second set.

**Read in the listing.** Each of these programs can also take the high-cam table with the flag clear: when bit 5 of `114` (P30 type) or `11C` (P72 type, eCtune) is set and the engine turns fast enough. The frames have that byte. With its bit 5 set and the flag clear the table is not known.

**Where the frame does not tell**, the place is `TableNotKnown` and nothing is counted. That is the HRE stream on the P28-230 program, the short frame of eCtune, and the 23-value lists of CROME on a program that is not Gold. It is a judgement: guessing the low cam below some engine speed would be right most of the time, and wrong without a word when it is not. There are two ways out:

- **The user says it.** `FrameReader.WhenNotTold` takes a table the user names: an engine whose VTEC valve is unplugged, or that has none, only ever uses the low-cam one. If what they say is wrong, the readings go to the wrong table.
- **The HRE stream could send it.** The list of the routine in `features/datalog_serial.asm` is ours. With `11F` and `114` in it, `FrameReader` would know the cam with no other change. That was not done here.

One pipeline goes through the tables of all cams, with an accumulator for each, so that a fuel cut in one is known in the other.

## The other values

- **Engine speed**: 1,875,000 / `rpm_period`, as on the pages of the protocols.
- **Throttle**: 10 + (`tps` - 45) x 90 / 185 percent, the line through 45 counts at 10 % and 230 at 100 % of the [sample pipeline](Sample-pipeline.md#the-filters). Those are the ends of the emulator's sensor. A real one can end elsewhere, and only how fast the throttle moves is judged, so the error is that of the slope.
- **Coolant**: the sensor curve the packs use as `temperature`. The emulator's 88 deg C came out as 85.5 on the eCtune and P72-type images and 87.7 on the others.
- **Fuel cut**: `true` at an injector time of zero. Above zero it is `false` on eCtune only, where both kinds of cut that were tried had it at zero, and null elsewhere: in the P30 type the rev limiter does not show ([why](Sample-pipeline.md#fuel-cut-from-the-injector-time)). The P72 type did show both in the one image tried, but the frame does not say which type it is of; the pipeline treats null and `false` alike, so nothing hangs on it. Where a list has no `injector` but `ram_3D4` and `ram_3D5`, both at zero are a cut. That was tried on one image.
- **Closed loop**: null. No value has been identified as its state.

## The clock

As [the page of the pipeline](Sample-pipeline.md#which-clock) prescribes, and `DatalogFeed` does:

- **HRE stream**: `HreStreamDriver.EcuTime`. When `TimesFound` has gone up since the last frame, `RestartClock()` is called. The driver finds the ECU again by itself inside `Read`, so the feed cannot see it any other way. Where more than 0.1 s more went by on the PC's clock than on the ECU's, `ForgetPlaces()` is called. A program that did not call `Read` for a while, so that frames waited in the adapter, looks the same: one delay of readings is lost and none is wrong.
- **The others**: the time that has gone by on a PC clock that only counts on (`TimeProvider.GetTimestamp`), taken when the frame has come. `RestartClock()` is never called for them: finding the ECU again does not start the PC's clock again, and the fuel cut before it is still so many seconds ago. A hole of more than 0.25 s forgets the places, as ever.

## How to see it again

```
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

## What was not done

- Nothing was tried on a car, with a real adapter or with a wideband. In the tests on the virtual ECU lambda is a made-up constant, so they show where a reading is counted and not that a reading is right.
- The sensor of the emulator is not the factory one: its 100 kPa reads `66`. The way from the reading to the column does not depend on that, the pressures in kPa do.
- Whether bit 5 of `114` and `11C` ever is set on a healthy engine was not seen.
- `JoeyBuiltB16.bin` of the corpus cannot be logged: its list has an address twice, and `CromeLogging.Qd2` fails on it with an exception.
