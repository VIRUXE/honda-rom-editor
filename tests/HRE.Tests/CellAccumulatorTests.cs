using HRE.Core;
using HRE.Datalog;

namespace HRE.Tests;

/// <summary>
/// The cell accumulator (issue 20): each lambda reading shared out among the four cells around
/// the engine by the weights the ECU reads the table with; per cell the hits, the weight, the
/// average in lambda and the variance.
/// </summary>
public class CellAccumulatorTests {
    private static CellReading Cell(CellAccumulator cells, int row, int col) => Assert.NotNull(cells.Cell(row, col));

    [Fact]
    public void AReadingOnACellGoesToThatCellAlone() {
        var cells = new CellAccumulator(4, 5);
        cells.Add(2, 3, 0.95);
        Assert.Equal(new CellReading(1, 1, 0.95, 0), Cell(cells, 2, 3));
        for (var row = 0; row < 4; row++) {
            for (var col = 0; col < 5; col++) {
                if ((row, col) != (2, 3)) Assert.Null(cells.Cell(row, col));
            }
        }
        Assert.Equal(1, cells.Samples);
    }

    [Fact]
    public void AReadingBetweenCellsIsSharedByHowNearEachIs() {
        var cells = new CellAccumulator(4, 5);
        // A quarter of the way from row 1 to row 2, halfway from column 2 to column 3.
        cells.Add(1.25, 2.5, 1.05);
        Assert.Equal(0.375, Cell(cells, 1, 2).Weight, 12);
        Assert.Equal(0.375, Cell(cells, 1, 3).Weight, 12);
        Assert.Equal(0.125, Cell(cells, 2, 2).Weight, 12);
        Assert.Equal(0.125, Cell(cells, 2, 3).Weight, 12);
        Assert.All(new[] { (1, 2), (1, 3), (2, 2), (2, 3) }, at => {
            var cell = Cell(cells, at.Item1, at.Item2);
            Assert.Equal(1, cell.Hits);
            Assert.Equal(1.05, cell.Lambda, 12);
            Assert.Equal(0, cell.Variance, 12);
        });
        Assert.Null(cells.Cell(0, 2));
        Assert.Null(cells.Cell(1, 1));
        Assert.Null(cells.Cell(3, 3));
    }

    [Fact]
    public void AReadingBetweenTwoCellsOfARowTouchesOnlyThose() {
        var cells = new CellAccumulator(3, 3);
        cells.Add(1, 0.2, 1.0);
        Assert.Equal(0.8, Cell(cells, 1, 0).Weight, 12);
        Assert.Equal(0.2, Cell(cells, 1, 1).Weight, 12);
        Assert.Null(cells.Cell(2, 0));
        Assert.Null(cells.Cell(2, 1));
    }

    [Fact]
    public void TheAverageCountsEachReadingByItsWeight() {
        var cells = new CellAccumulator(2, 2);
        cells.Add(0, 0, 0.90);     // weight 1 on cell (0, 0)
        cells.Add(0, 0.75, 1.10);  // weight 0.25
        cells.Add(0.5, 0, 1.00);   // weight 0.5
        var cell = Cell(cells, 0, 0);
        Assert.Equal(3, cell.Hits);
        Assert.Equal(1.75, cell.Weight, 12);
        var mean = (1 * 0.90 + 0.25 * 1.10 + 0.5 * 1.00) / 1.75;
        Assert.Equal(mean, cell.Lambda, 12);
        var variance = (1 * Sq(0.90 - mean) + 0.25 * Sq(1.10 - mean) + 0.5 * Sq(1.00 - mean)) / 1.75;
        Assert.Equal(variance, cell.Variance, 12);
    }

    [Fact]
    public void RunningTotalsAgreeWithTheSumsWorkedOutAtTheEnd() {
        const int rows = 6, cols = 7;
        var cells = new CellAccumulator(rows, cols);
        var random = new Random(20);
        var samples = new List<(double Row, double Col, double Lambda)>();
        for (var i = 0; i < 5000; i++) {
            var sample = (random.NextDouble() * (rows - 1), random.NextDouble() * (cols - 1), 0.7 + random.NextDouble() * 0.6);
            samples.Add(sample);
            cells.Add(sample.Item1, sample.Item2, sample.Item3);
        }
        for (var row = 0; row < rows; row++) {
            for (var col = 0; col < cols; col++) {
                double Weight((double Row, double Col, double Lambda) s) => Math.Max(0, 1 - Math.Abs(s.Row - row)) * Math.Max(0, 1 - Math.Abs(s.Col - col));
                var near = samples.Where(s => Weight(s) > 0).ToList();
                var weight = near.Sum(Weight);
                var mean = near.Sum(s => Weight(s) * s.Lambda) / weight;
                var variance = near.Sum(s => Weight(s) * Sq(s.Lambda - mean)) / weight;
                var cell = Cell(cells, row, col);
                Assert.Equal(near.Count, cell.Hits);
                Assert.Equal(weight, cell.Weight, 9);
                Assert.Equal(mean, cell.Lambda, 9);
                Assert.Equal(variance, cell.Variance, 9);
            }
        }
        // Every sample is shared out whole.
        var total = Enumerable.Range(0, rows).Sum(row => Enumerable.Range(0, cols).Sum(col => Cell(cells, row, col).Weight));
        Assert.Equal(5000, total, 6);
    }

    [Fact]
    public void AMixtureThatIsOffByTheSameEverywhereIsReadSoOnEveryCell() {
        var cells = new CellAccumulator(5, 5);
        var random = new Random(7);
        for (var i = 0; i < 2000; i++) cells.Add(random.NextDouble() * 4, random.NextDouble() * 4, 0.92);
        for (var row = 0; row < 5; row++) {
            for (var col = 0; col < 5; col++) {
                Assert.Equal(0.92, Cell(cells, row, col).Lambda, 12);
                Assert.Equal(0, Cell(cells, row, col).Variance, 12);
            }
        }
    }

    [Fact]
    public void ACellThatIsOffAloneIsReadNearerTheTruthTheNearerTheSamples() {
        // What the engine breathes is the table read between the cells: with one cell 10 percent
        // rich among cells that are right, lambda at a position is 1 less 0.1 times that cell's weight.
        static double Lambda(double row, double col) => 1 - 0.1 * Math.Max(0, 1 - Math.Abs(row - 2)) * Math.Max(0, 1 - Math.Abs(col - 2));
        var spread = new CellAccumulator(5, 5);
        var close = new CellAccumulator(5, 5);
        var random = new Random(3);
        for (var i = 0; i < 40000; i++) {
            double row = random.NextDouble() * 4, col = random.NextDouble() * 4;
            spread.Add(row, col, Lambda(row, col));
            if (Math.Abs(row - 2) < 0.2 && Math.Abs(col - 2) < 0.2) close.Add(row, col, Lambda(row, col));
        }
        var far = Cell(spread, 2, 2).Lambda;
        var near = Cell(close, 2, 2).Lambda;
        // Spread evenly, the samples read four ninths of what the cell is off by; within a fifth
        // of a cell of it, 82 percent.
        Assert.Equal(1 - 0.1 * 4 / 9, far, 0.003);
        Assert.Equal(1 - 0.1 * 0.817, near, 0.003);
        // Its neighbours are told of it too, less: they had a part in every mixture it was in.
        Assert.Equal(1 - 0.1 / 9, Cell(spread, 2, 1).Lambda, 0.003);
        Assert.Equal(1 - 0.1 / 36, Cell(spread, 1, 1).Lambda, 0.003);
        // The spread says which average is the surer one.
        Assert.True(Cell(close, 2, 2).Variance < Cell(spread, 2, 2).Variance);
    }

    [Fact]
    public void AnEngineAtTheEdgeOfTheTableCountsOnTheEdgeCells() {
        var cells = new CellAccumulator(3, 4);
        cells.Add(2, 3, 0.88);
        cells.Add(2, 2.5, 0.90);
        var corner = Cell(cells, 2, 3);
        Assert.Equal(2, corner.Hits);
        Assert.Equal(1.5, corner.Weight, 12);
        Assert.Equal((0.88 + 0.5 * 0.90) / 1.5, corner.Lambda, 12);
        Assert.Equal(0.5, Cell(cells, 2, 2).Weight, 12);
    }

    [Fact]
    public void ThePositionComesFromTheAxesOfTheTable() {
        float[] rpm = [1000, 2000, 4000];
        float[] pressure = [20, 40, 60, 80];
        var cells = new CellAccumulator(rpm.Length, pressure.Length);
        // An engine above the last row is at the last row, as it is for the ECU.
        cells.Add(TableMath.AxisPos(rpm, 9000), TableMath.AxisPos(pressure, 45), 0.97);
        cells.Add(TableMath.AxisPos(rpm, 2500), TableMath.AxisPos(pressure, 80), 1.02);
        Assert.Equal(0.75, Cell(cells, 2, 1).Weight, 6);
        Assert.Equal(0.25, Cell(cells, 2, 2).Weight, 6);
        Assert.Equal(0.75, Cell(cells, 1, 3).Weight, 6);
        Assert.Equal(0.25, Cell(cells, 2, 3).Weight, 6);
    }

    [Fact]
    public void WhatIsNotAReadingOrNotInTheTableIsRefused() {
        var cells = new CellAccumulator(3, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(-0.1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(2.01, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(0, 3.5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(double.NaN, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(0, 0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(0, 0, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Add(0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Cell(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => cells.Cell(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CellAccumulator(0, 4));
        Assert.Equal(0, cells.Samples);
        Assert.Null(cells.Cell(0, 0));
    }

    [Fact]
    public void ClearingForgetsEverySample() {
        var cells = new CellAccumulator(2, 2);
        cells.Add(0.5, 0.5, 0.9);
        cells.Clear();
        Assert.Equal(0, cells.Samples);
        Assert.Null(cells.Cell(0, 0));
        cells.Add(0, 0, 1.1);
        Assert.Equal(new CellReading(1, 1, 1.1, 0), Cell(cells, 0, 0));
    }

    private static double Sq(double x) => x * x;
}
