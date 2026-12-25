# The sample pipeline

What happens to a frame of a datalog before its lambda reading is counted on the cells of a table ([#21](https://github.com/VIRUXE/honda-rom-editor/issues/21)): where in the table the reading belongs, which readings are left out and why, and what the frames of each protocol do and do not say about it. The code is `SamplePipeline`, `SampleSettings` and `Sample` of `HRE.Datalog`; what comes out goes to the [cell accumulator](Cell-accumulator.md).

Three kinds of statement are kept apart here:

- **Arithmetic**, checked by `SamplePipelineTests`: the pairing, the interpolation, what each filter refuses.
- **Seen on the emulator**: what the logged injector time says during a fuel cut, and what closed loop does to it.
- **Judgement**: every default value. None was measured, on a car or anywhere else. They are starting points.

## The delay

The oxygen sensor reads a mixture some time after the ECU made it. The fuel is injected, the cylinder goes through its strokes, the exhaust valve opens, the gas travels down the pipe, and the sensor takes its time to follow. By then the engine may be somewhere else in the table.

```
delay = seconds + turns x 60 / rpm
```

- **Why turns.** The strokes between the injection and the opening of the exhaust valve are a number of turns of the crank. The pipe between the valve and the sensor is a volume, and the engine pushes a volume of gas into it with each turn. Both take less time the faster the engine turns, in proportion.
- **Why a fixed part.** The sensor follows a change with a slowness of its own that has nothing to do with engine speed.
- **What the model leaves out.** An engine at light load pushes less gas into the pipe per turn than one at full load, so it needs more turns to fill it. The model has no load in it: one more number to find would be asked of the user for a part nobody has measured yet.
- **Which engine speed.** The one of the reading. If the speed changed much on the way, the delay is a little off.
- **A constant delay** is `turns = 0`.
- **An engine that stands still** moves no exhaust, so its delay has no end and its readings are paired with nothing.

The defaults are 0.1 s and four turns, by judgement:

| rpm | Delay, s |
|---|---|
| 800 | 0.400 |
| 2000 | 0.220 |
| 3000 | 0.180 |
| 6000 | 0.140 |
| 8000 | 0.130 |

The real delay depends on where the sensor sits, on the sensor and on its controller, and **has to be measured on the car**: hold the engine steady, change the fuel by a step, and time how long the reading takes to follow, at two engine speeds far apart. Two delays give the two numbers. Nothing in the editor does this yet.

## The pairing

The place in the table at `time of the reading - delay` is worked out in a straight line between the two samples around that moment, for the row and for the column. The reading is counted there.

There is no pairing, and the reading is refused as `NoOperatingPoint`, when:

- **the history does not reach back that far**: the first readings of a log. Two seconds are kept; a longer delay finds nothing.
- **the engine stands still**, as said above.
- **too many frames were lost on the way.** A hole of up to 0.25 s between two samples is bridged with the straight line; across a longer one nothing is paired, and the places start again at the sample after it. The slowest HRE stream sends a frame every 0.1 s, so there one lost frame, a hole of 0.197 to 0.205 s, is bridged and two in a row are not. A logger slower than four frames a second pairs nothing, and the count says so.
- **a frame on the way did not say where in the table the engine was**: its sample has no row and column.
- **the caller said that the places before do not belong with those after**: `SwitchTo()` or `ForgetPlaces()`, below.
- **the clock started again**: a time that goes backwards, or `RestartClock()`.

### What is forgotten when

| What happened | Places | Last fuel cut, throttle |
|---|---|---|
| A hole of more than 0.25 s | Forgotten | Kept |
| `SwitchTo()`: the engine is in another table now | Forgotten | Kept |
| `ForgetPlaces()`: it is not known how much time went by | Forgotten | Kept |
| A sample without a row and column | Forgotten | Kept, and its own fuel cut and throttle count |
| A time that goes backwards, or `RestartClock()`: the clock started from zero | Forgotten | Forgotten |

- **Why the cut and the throttle are kept.** The air of a fuel cut goes down the pipe whatever becomes of the frames, and a change of cams does not stop it. Were they forgotten there, the readings of a cut would be counted as soon as the places reached one delay back. With a delay of 0.2 s, the default half second after a cut, and a cut that ended at 1.00 s, a change of cams at 1.08 s would let the reading of 1.28 s in, where 1.72 s is the first one to be trusted.
- **Why a clock that started again forgets them.** Its times cannot be compared with those before: the cut may have been a second ago or an hour.
- **From the low-cam table to the high-cam one**, and back, `SwitchTo()` is to be called before the first sample of the other table, with the cells of that table: a place in the one and a place in the other cannot be interpolated between. The pipeline does not know of cams. One pipeline goes through both tables, and not one for each, because the second would not know of a cut that happened in the first.

### Which clock

| Protocol | Time of a sample |
|---|---|
| HRE stream | The ECU's clock, `HreStreamDriver.EcuTime`: when the values were copied, whatever the USB adapter did afterwards |
| eCtune, CROME QD2 and QD3 | The PC's clock when the frame came. None of the three sends a time, so it is late by the time on the line and in the adapter, and unevenly so |

What the pipeline needs of a clock:

- **It never goes back.** A time earlier than the last one is taken for a clock that started again. So the PC's clock is to be one that only counts on (`Stopwatch` in .NET), not the time of day, which Windows sets right now and then.
- **It may be coarse.** Several frames can have the same time: the last of them says where the engine was, and the fuel cut and the throttle of each count. A place is then off by what the engine moved in one step of the clock at most. With 83 frames a second and a clock that moves on every 15.6 ms, about one frame in four has the time of the one before, and every reading is paired from the first 0.2 s on, for a delay of that length.

Two things follow from how the ECU's clock works ([the HRE stream routine](HRE-stream.md)):

- It starts from zero when the ECU is found again. The new time can by chance be a little later than the last one, so whoever feeds the pipeline calls `RestartClock()` after the driver has connected again.
- It comes round every 0.21 s, so a hole longer than that looks shorter than it was by one round or more, and can look short enough to be bridged. The PC's clock tells: where it says that a hole was longer than the ECU's clock says by more than 0.1 s, half a round, `ForgetPlaces()` is to be called. It does not tell where frames waited in the adapter before the hole, because then those on both sides of it are read at once. There the sequence numbers tell: the lost frames and one, times how far apart the ECU sends them, is held against the ECU's clock by the same 0.1 s. A hole of 256 lost frames or a few more can still go unseen that way ([how, and how long](Datalog-feed.md#the-clock)). The one lost frame of the slowest stream is within a round, so all three agree on it but for the unevenness of the adapter, and it is bridged. A hole of 0.21 to 0.25 s, which would be bridged with a clock that counts on, is not bridged on the HRE stream. The ECU's time runs behind after such a hole, so a fuel cut before it is held against the readings a little longer than asked for, never shorter.

## The filters

A sample is held against them in this order, and the first that refuses it gives the reason. `SamplePipeline.Count` says how many samples each reason had.

| Reason | Refused when | Setting | Default |
|---|---|---|---|
| `NotMeasuring` | The sensor gave a voltage that is no mixture: it is at an end of its curve, unplugged, warming up or on a fault | Cannot be off | |
| `NoReading` | The frame has no lambda, or one that is infinite or not a number | Cannot be off | |
| `ColdEngine` | The coolant is below a temperature | `MinCoolant` | 70 deg C |
| `HotEngine` | The coolant is above a temperature | `MaxCoolant` | Off |
| `NoOperatingPoint` | See above | Cannot be off | |
| `FuelCut` | Fuel was cut anywhere from some time before the mixture was made up to the reading | `AfterFuelCut` | 0.5 s |
| `ThrottleMoving` | The throttle moved faster than this anywhere between the mixture and the reading | `MaxThrottleRate` | 20 % a second |
| `ThrottleLow` | The throttle was less open than this where the mixture was made | `MinThrottle` | Off |
| `WrongLoop`, `LoopNotKnown` | The state of the closed loop was not the one asked for, or not known | `Loop` | Off |
| `LambdaOutOfRange` | The reading is below the one limit or above the other | `MinLambda`, `MaxLambda` | 0.7 and 1.3 |

A setting of null switches a filter off; for `Loop` it is `Off`.

- **The sensor does not measure.** A lambda for the end of a curve can be one that could be true, so the limits below do not find it. Which voltages those are is a matter of [the sensor's curve](Datalog-feed.md#lambda); the pipeline is told by `Sample.NotMeasuring`. The frame is remembered like any other, as one without a reading is.
- **No reading.** Such a frame is remembered like any other: the place it gives, its throttle and its fuel cut count for the readings after it. A sensor may well give nothing during a cut, and the cut has to be known all the same. A lambda of zero or below is not a missing reading but a fault in how it was worked out, and throws.
- **Coolant.** A cold engine is given more fuel on purpose, by corrections that are not in the fuel map. 70 deg C is a judgement: below the 88 the emulator's warm engine stands at, by a margin.
- **Throttle, over the whole stretch.** A throttle opened between the mixture and its reading changes the fuel, the air and the delay on the way. When the reading comes the throttle may be steady again, so looking at the throttle of the reading's own frame would let it pass.
- **Throttle, over a tenth of a second.** The rate is not taken between neighbouring frames. One count of the stored throttle is half a percent (45 counts at 10 %, 230 at 100 %), and frames can come 7 ms apart: a reading that flickers by one count would look like 70 % a second. So each sample is compared with all those of the last 0.1 s, the change divided by the whole 0.1 s, which makes one count 5 % a second at most. It is also compared with the last sample before those, the change divided by the time between the two: with the first comparison alone a steady push would be read too low at every spacing of the frames that does not go into 0.1 s a whole number of times, by almost half at 52.4 ms. A short stab that ends where it began is seen too. The default of 20 % a second is two percent within that tenth of a second, about four counts.
- **How far open the throttle is.** `MinThrottle` is for someone who tunes load only and wants nothing of the overrun and the idle. Both samples around the moment the mixture was made have to be at the limit or above it. It is off: idle and light load are cells of the table like any other. The percent are only as good as [the line they are worked out by](Datalog-feed.md#the-other-values).
- **A hot engine.** `MaxCoolant` leaves out an engine that is hotter than the user wants to tune at. It is off, because nothing here says from which temperature on a program changes the fuel. A frame without the coolant is not held against its reading, as with a cold engine.
- **After a fuel cut.** The sensor reads air during a cut, and the exhaust of the last cut stroke arrives one delay after the fuel is back. `AfterFuelCut` comes on top of the delay: half a second for the walls of the intake to be wet again and the sensor to come back from its end stop. Zero leaves out what is read from the first frame of the cut until one delay after its last.
- **Before a fuel cut.** What is read in the first moments of a cut was made just before it, with the fuel on, and could be counted if the delay were exactly right. It is refused, whatever number `AfterFuelCut` is; only null, which switches the filter off, lets it in. Where the real delay is shorter than the one set, that reading is already of air, and air is so far from any mixture that a few such readings outweigh many good ones on a cell. The delay is a judgement until it is measured, and what is lost is one delay's worth of readings for each cut. That is reasoning; it was not tried on a log.
- **Not known.** Where a frame does not say whether fuel was cut, or how warm the engine is, nothing is refused for it: a filter acts on what it knows, and refusing all would make the protocol useless for tuning. `ClosedOnly` and `OpenOnly` are the other way round: whoever asks for one of them gets only readings known to be so, and `LoopNotKnown` tells them that the ROM does not say.

- **Lambda beyond the limits.** A reading of 1.4 is far more often a sensor at its end stop, a misfire or a cut that no frame told of than a cell that is 40 % lean. Such readings are few and far out, and pull a cell more than many good ones.
  - **Last in the order**, so that a reading of a known fuel cut is called that. What is counted here is what nothing else explains. A count that grows is a sign: of a sensor that is not what was said, of cuts the ROM does not tell of, or of a map that is a long way off.
  - **0.7 and 1.3 are a judgement.** The settings file a CROME user has starts at 0.80 and 1.20 (`MinLambda` and `MaxLambda` in `crome.ini`). That is close to where a map is tuned to on purpose: an engine with a turbo is run at about 0.8 at full load, and a cell a little rich of that would be refused. After a change of injectors a map can be off by more than 20 % too.
  - **What the limits cost.** A cell that really is beyond them stays empty and looks as if the engine had never been there; only the count tells. Whoever starts from a map that far off has to widen them or set them to null.
  - **What they do not have to catch** is a sensor at the end of its table where that lies inside the limits, 1.23 for one: that is `NotMeasuring`.

### Closed loop

In closed loop the ECU changes the fuel until the oxygen sensor reads around lambda 1. The state that counts is that of the moment the mixture was made, so both samples around that moment have to have it.

- **With a wideband sensor**, a reading taken in closed loop says how well the ECU holds lambda 1, not how far off the cell is: the correction has hidden that. For correcting a fuel map, open loop is the one to ask for, or closed loop is switched off in the ROM while tuning.
- **With a narrowband sensor**, the reading says something only close to lambda 1; elsewhere it says rich or lean and no more. Closed loop is where it is close to 1, so `ClosedOnly` keeps the readings that mean a number. That number is again what the ECU made of the cell, and not the cell's own error.
- **The default is `Off`** because no protocol says today which of the two it is (below), and any other choice would refuse every reading.

On the emulator the correction is large. With the P28-230 image held at 3000 rpm, 45 kPa and 15 % throttle, only the oxygen sensor's voltage was changed. At 0.1 V the logged injector time stood at 1170 counts; after three seconds at 0.9 V it was down to 855, a quarter less, with the engine at the same place in the table. It was still falling when the drive ended, so 855 is not a settled value: the correction goes at least that far.

## What the frames say

What becomes of a frame before it is a sample, and which cam's table it is of, is on [its own page](Datalog-feed.md). From the lists of values on the pages of the three protocols ([HRE stream](HRE-stream.md), [eCtune](eCtune-datalog.md), [CROME](CROME-datalog.md)):

| | Throttle | Coolant | Injector time | Closed loop | Frames a second, on the emulator |
|---|---|---|---|---|---|
| HRE stream | yes | yes | yes | no | 10 to 134, as asked |
| eCtune, full and short frame | yes | yes | yes | no | 72 (full) |
| CROME QD3, the one image | yes | yes | yes | no | 83 |
| CROME QD2, P30 type | yes | not in 8 of 40 images | in 4 of 40 images | no | 59, less through USB |
| CROME QD2, P72 type, 5 images | yes | yes | yes | no | |

"No" means that no value has been identified as the state of the closed loop, not that none of the values without a name could be it. "Not in" means not under a name the driver knows.

### Fuel cut from the injector time

No frame has a value known to be a fuel cut flag. The injector time does it, but not in every ROM. `tools/research/fuel_cut.py` records a drive on the emulator with the throttle closed at 4000 rpm and a pull past the rev limiter, and compares the time the injectors stood still with the value a logger would get:

| Image | Value | Throttle closed: still, of it at zero | Rev limiter: still, of it at zero |
|---|---|---|---|
| `P28-230.bin` (P30 type; the HRE stream's program) | `1C6` | 5.71 s, 5.71 s | 1.84 s, **0 s** |
| `crome gold.bin` (P30 type, QD3) | `1C6` | 5.71 s, 5.71 s | 0.50 s, **0 s** |
| `P30USDMCivicD16Y8203.BIN` (P30 type, QD2) | `1C6` | 5.71 s, 5.71 s | 1.73 s, **0 s** |
| The same | `3D4` | 5.71 s, 5.71 s | 1.73 s, 1.73 s |
| `eCt-273-v0.0.65.bin` (eCtune) | `19E` | 3.98 s, 3.98 s | 0.98 s, 0.98 s |
| `p2p_p75-rom.bin` (P72 type, QD2) | `3A6` | 5.30 s, 5.30 s | 1.94 s, 1.94 s |

- **The times are lower bounds.** The script counts the injectors as still only where none opened for about 0.11 s, 0.05 s to either side. A shorter cut is not seen, and a longer one comes out about 0.1 s too short.
- **An injector time of zero is a fuel cut**, in all of them. It never was zero in the cruise. Around the start and the end of a cut the value and the injectors differ by a few hundredths of a second.
- **In the three images of the P30 type a number above zero does not rule a cut out.** `1C6`, the value named `injector`, goes on as if nothing were the matter while the rev limiter holds the injectors shut. Those readings are of air, and look very lean. So for these ROMs the fuel cut is `true` at zero, `false` above it well below the rev limit, and has to be `null` or worked out from the limit near it. `FrameReader` gives `null` for anything above zero; the limit is not looked at.
- **`3D4` tells both cuts** in the one P30-type image it was tried on. The older QD2 lists send it, without a name in the driver.
- **Where there is no injector time** the fuel cut is not known. The throttle filter then catches the closing of the throttle and nothing of the cut that follows; its readings are at the closed-throttle end of the table and very lean.

## End to end

A made-up engine, with a true delay of 0.1 s and four turns, walks over a table of 6 by 6 cells: a second on each cell, 0.25 s to the next, five times round, about 50 samples a second unevenly apart. Every cell is off by its own amount, up to 10 percent. The log is read with a share of the true delay, and each cell's average is compared with what the cell is really off by. All numbers are in lambda.

| Delay used | Throttle filter | Off on average | Off at worst | Counted | Refused for the throttle |
|---|---|---|---|---|---|
| The true one | on | 0.00004 | 0.00028 | 7545 | 3694 |
| The true one | off | 0.0044 | 0.0113 | 11239 | 0 |
| Three quarters of it | on | 0.00018 | 0.0012 | 7990 | 3253 |
| None | on | 0.0062 | 0.0254 | 9444 | 1812 |
| None | off | 0.0132 | 0.0351 | 11256 | 0 |

- **Without the delay cells are told of their neighbours.** One is read 2.5 percent off its true value even with the throttle filter on.
- **The two work together.** With the right delay and no filter, the readings between two cells are still counted, on the right place, and pull each cell towards its neighbour as the [accumulator's page](Cell-accumulator.md) explains.
- **A delay that is a quarter too short costs little here**, because the filter leaves out most of what a wrong delay spoils and the engine rests a second on every cell. An engine that never rests would show more.
- The test proves the arithmetic. The made-up engine has the same formula for its delay as the pipeline, no noise and a sensor that follows at once, so it says nothing about how well the formula fits a real exhaust.

## How to see it again

```
dotnet test --filter "FullyQualifiedName~SamplePipeline" --logger "console;verbosity=detailed"     # prints the lines of the table above
python tools/research/fuel_cut.py P28-230.bin hondaecu-cli 1C6                                     # 3A6 for the P72 type, 19E for eCtune
hondaecu-cli record P28-230.bin loop.csv --drive loop.txt --ram 1C6,1C7                            # the closed-loop correction
```

`loop.txt`, for the last:

```
key on;      2;    rpm=0 map=101
cranking;    1.5;  rpm=300 map=95 starter
idle;        8;    rpm=800 map=35
cruise;      6;    rpm=3000 map=45 tps=15 speed=60 in_gear
lean;        3;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.1
rich;        3;    rpm=3000 map=45 tps=15 speed=60 in_gear o2=0.9
```

## What was not done

- Nothing was tried on a car or with a log from one: not the delay, not the defaults.
- A cut that ended while frames were being lost, before the log began or before the clock started again is not known of. The readings straight after can be lean from it.
- A sensor in air goes to the end of its curve, and those readings are left out. On its way there and back it passes through every lambda in between. At a rev limiter whose cut the protocol does not report, as with the three P30-type images above, the readings of that way are counted where they are within `MinLambda` and `MaxLambda`. How many they are on a car was not seen.
- Fuel is also added for a moment when the throttle opens. The filter looks a tenth of a second back from where the mixture was made, and to the frame before that; an enrichment that lasts longer than that is counted.
- The state of the closed loop was not found among the values without a name. The Gold ROM's frame has the size of the correction by the oxygen sensor, [which does not tell it](Datalog-feed.md#the-correction-by-the-oxygen-sensor). The pipeline does not use it.
