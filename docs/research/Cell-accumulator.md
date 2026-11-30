# The cell accumulator

How lambda readings are gathered on the cells of a table ([#20](https://github.com/VIRUXE/honda-rom-editor/issues/20)): why a reading is shared among four cells, what is kept for each cell, and what the average of a cell does and does not say. Everything here is arithmetic, checked by `CellAccumulatorTests`; nothing was read from a ROM.

## Why four cells

The ECU does not use one cell. It reads a table between the four cells around the engine's position, each counted by how near the engine is to it ([OBD1 firmware types](OBD1-firmware-types.md)). A quarter of the way from row 1 to row 2 and halfway from column 2 to column 3, the fuel is

| | Column 2 | Column 3 |
|---|---|---|
| Row 1 | 0.375 | 0.375 |
| Row 2 | 0.125 | 0.125 |

of each cell. A lambda reading taken there is the result of that mixture of four cells, so it is counted on the same four cells with the same four weights. Counting it whole on the nearest cell would blame one cell for what four did, and a cell would be told the same by a sample dead on it as by one almost halfway to its neighbour.

The position is the one `TableMath.TablePos` gives, measured in stored units as the ECU measures it. An engine beyond the last row or column is at the edge of the table for the ECU, and is counted on the edge cells.

## What is kept for a cell

| Value | What it is |
|---|---|
| Hits | How many samples gave the cell any weight |
| Weight | The sum of those weights. A sample on the cell adds 1, a sample halfway to the next cell adds a half |
| Lambda | The average of the readings, each counted by its weight: the sum of weight x lambda, divided by the weight |
| Variance | The average of the squared distances from that average, each counted by its weight, in lambda squared |

- **The weight says more than the hits.** Forty samples that each passed at the far corner of a cell's reach add up to less than one sample dead on it.
- **The variance is divided by the weight**, not by the hits less one. It describes how the readings that were gathered are spread, and is zero for a cell one sample fell on. It is for comparing cells and for showing which averages are steady, not an estimate of the sensor's noise.
- **Nothing is stored per sample.** The average and the spread are kept up as each reading comes: with `W` the weight so far including the new reading, `w` its weight and `x` its lambda,

  ```
  d      = x - mean
  mean   = mean + d * w / W
  spread = spread + w * d * (x - mean)        (the new mean)
  variance = spread / W
  ```

  The two factors of the last product always have the same sign, so the spread cannot go below zero. Over 5000 random samples on a table of 6 by 7 the running values agree with the sums worked out at the end to nine decimal places, for every cell.

## Why lambda

A sensor does not give lambda in a straight line: the voltage of a narrowband sensor steps at lambda 1, and a wideband controller's output has its own curve. The average of two voltages is not the voltage of the average mixture. So each reading is turned into lambda first and the accumulator takes lambda only; it refuses what is not a number above zero.

## What the average of a cell says

- **A mixture that is off by the same everywhere is read exactly so on every cell**, wherever the samples fell, with a variance of zero.
- **A cell that is off alone is read as less off than it is**, because every reading it had a part in was made with its neighbours too, and they were right. With one cell 10 percent rich among cells that are right and the samples spread evenly over the table:

  | Cell | Reads | Of the 10 percent |
  |---|---|---|
  | The cell itself | 0.956 | four ninths |
  | A cell beside it, above or below it | 0.989 | one ninth |
  | A cell across a corner | 0.997 | one thirty-sixth |
  | The cell itself, from samples within a fifth of a cell of it only | 0.918 | 82 percent |

  So a correction taken from these averages goes the right way and is too small where the error is in one place, and each further pass of logging and correcting takes away more of what is left. The nearer the samples are to a cell, the more of its own error they show, and the smaller its variance.
- **The variance of a cell is not only noise.** In the example the readings on the cell that is off range from 0.90 to 1.00 with a steady engine and a perfect sensor, because they were taken at different distances from it. A large variance says the readings on the cell disagree; a table that is uneven around it is one reason.

## How to see it again

```
dotnet test --filter FullyQualifiedName~CellAccumulator
```

The fractions follow from the weights: a cell's weight falls in a straight line from 1 on the cell to 0 on the next, so along one axis the average of the weight over its reach is a half, of its square a third, and of its product with the neighbour's weight a twelfth. The cell reads (1/3 / 1/2) squared = 4/9 of its own error; a neighbour beside it (1/12 / 1/2) x (1/3 / 1/2) = 1/9; a neighbour across a corner (1/6) squared = 1/36.
