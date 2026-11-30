# Injector time

How the factory programs turn a fuel cell into the time the injectors are open, which is what the injector time and duty cycle views of a fuel table show ([#79](https://github.com/VIRUXE/honda-rom-editor/issues/79)), and what that changed in the packs.

## What was found

- The fuel lookup returns cell x column multiplier, interpolated, as a 16-bit number. On the P28 with ROM number 230 (a P30-type program) the lookup is called at `126E`; at `1276` the accumulator holds 320 (`0140h`) for cells of 40 with multipliers of 8, and 1280 for cells of 160.
- The corrections multiply that number. Then, for each cylinder (`1FC1` to `1FE4` in the same image), the dead time of the injectors is added (`VCAL 5`, a signed add that saturates) and the sum is scaled by 5/4:

  ```
  4FB9  MOV  er0, #0005h
  4FBD  MUL               ; x 5
  4FBF  SRL  er1 ; ROR A  ; / 2
  4FC2  SRL  er1 ; ROR A  ; / 2
  ```

  The result goes to `3AE` to `3B4`, one word per cylinder, and from there to timer 0, which counts 3.2 microseconds ([hondaecu-cli, INJECTION.md](https://github.com/VIRUXE/hondaecu-cli/blob/main/docs/INJECTION.md), from the MSM66207 manual).
- So one unit of cell x multiplier, and one count of the dead-time curve, is 3.2 x 5/4 = **4 microseconds** of injector time while the corrections stand at 1.
- The same instructions are in every factory image of the three programs in the corpus: 70 of 70 P30-type images at `4FB9`, 34 of 34 P28-type images at `5991`, 31 of 31 P72-type images at `4E53`.

## How it was measured

On the [hondaecu-cli](https://github.com/VIRUXE/hondaecu-cli) emulator, which runs the image with a warm engine model. `tools/research/injector_time.py` fills every fuel map with one cell value and one multiplier, sets the full-load enrichment maps to 1.00 so that they change nothing, and prints the last pulse width the emulator measured on the injector outputs in 3 seconds at 3000 rpm, after half a second of warming up.

| Image | Cell x multiplier | Pulse width |
|---|---|---|
| P28, ROM 230 (P30 type) | 40 x 8 = 320 | 1.899 ms |
| P28, ROM 230 (P30 type) | 160 x 8 = 1280 | 5.832 ms |
| P28, ROM 304 (P28 type) | 40 x 8 = 320 | 1.899 ms |
| P28, ROM 304 (P28 type) | 160 x 8 = 1280 | 5.831 ms |

- Slope: 3.933 ms over 960 units, 4.096 microseconds a unit. That is 4 microseconds times 1.024: the corrections of the emulator's warm engine come to 1.024 together. They were not taken apart one by one.
- Intercept: 0.588 ms at zero fuel. The emulator holds the battery reading at `93h` (14.1 V); both images' dead-time curves give 148 counts there, and 148 x 4 microseconds is 0.592 ms. Read at 3.2 microseconds a count it would be 0.474 ms, which the measurement rules out: the dead time is added before the 5/4.
- In the first second the pulse widths are a little longer (1.969 and 6.099 ms): an enrichment after starting is still fading.
- With the full-load enrichment maps at 0 the pulse widths are the same as at 128: the program does not let that factor fall below 1.

To see it again:

```
python tools/research/injector_time.py <image> <hondaecu-cli> p30 3000 40 8
python tools/research/injector_time.py <image> <hondaecu-cli> p30 3000 160 8
python tools/research/injector_scaler.py
```

## What the editor does with it

- The packs of the two factory programs give the fuel maps (main and EGR) `injector_time = { ms_per_unit = 0.004, dead_time = "Injector Dead Time" }`.
- Injector time = cell x multiplier x 0.004 ms + the dead time at 14 V. Every correction is taken as 1: it is the time on a warm engine, which is what a fuel map is tuned for. 14 V is about what a running engine charges at.
- Duty cycle = injector time / the length of an engine cycle at the engine speed of the row. An injector opens once every two turns of the crank, so a cycle lasts 120000 / rpm ms, and duty in percent = injector time x rpm / 1200.
- Cells over 85 percent duty are marked. 85 percent is where tuners usually take an injector to be at its limit; the number is a rule of thumb, not something the ROM holds.
- The dead time curve was shown at 3.2 microseconds a count, 20 percent too short. It is now read at 4 microseconds: on ROM 304, 2.56 ms at 8 V and below and 0.40 ms at the top of the scale.

## What is not established

- The cranking fuel curve is still read at 3.2 microseconds a count. On its way to the timer it passes through further multipliers (`13EA` to `1415` in ROM 230, and a quartering when the starter signal is off) before the same 5/4, and what those come to on a cranking engine was not measured.
- The P72 pack has no dead-time curve yet, so its fuel maps are shown as stored only, although its program holds the same scaling.
- The packs for ROMs changed by tuning programs keep the stored view: their firmware was not checked for the same path.
- The corrections were taken together. A cold engine, hot intake air or the oxygen sensor's trim move the real injector time away from what the view shows, by their factor.
