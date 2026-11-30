namespace HRE.Datalog;

/// <summary>What the samples that fell on one cell of a table say about it.</summary>
/// <param name="Hits">How many samples gave the cell any weight.</param>
/// <param name="Weight">
/// The sum of the weights they gave it: a sample dead on the cell counts as one, a sample halfway
/// to the next cell as a half. It is what says how much the average can be trusted.
/// </param>
/// <param name="Lambda">The average of their lambda readings, each counted by its weight.</param>
/// <param name="Variance">
/// How far the readings were spread around that average, each counted by its weight: the average
/// of the squared distances, in lambda squared. Zero for a cell one sample fell on.
/// </param>
public readonly record struct CellReading(int Hits, double Weight, double Lambda, double Variance);

/// <summary>
/// Gathers lambda readings on the cells of a table. The ECU reads a table between four cells,
/// each counted by how near the engine is to it; a reading is shared out among the same four
/// cells by the same weights, so each cell is told about the mixture in the measure it made it.
/// Readings are averaged as lambda: a sensor's voltage is turned into lambda before it comes
/// here, never averaged first.
/// </summary>
public sealed class CellAccumulator {
    private readonly int[] hits;
    private readonly double[] weights;
    private readonly double[] means;
    private readonly double[] spreads;

    public CellAccumulator(int rows, int cols) {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(cols, 1);
        Rows = rows;
        Cols = cols;
        hits = new int[rows * cols];
        weights = new double[rows * cols];
        means = new double[rows * cols];
        spreads = new double[rows * cols];
    }

    public int Rows { get; }

    public int Cols { get; }

    /// <summary>How many samples were added.</summary>
    public int Samples { get; private set; }

    /// <summary>
    /// Adds one reading taken with the engine at (<paramref name="row"/>, <paramref name="col"/>),
    /// a position between the cells as <c>TableMath.TablePos</c> gives it: 2.25 is a quarter of
    /// the way from row 2 to row 3. A position on a cell gives that cell the whole reading; an
    /// engine beyond the table is at its edge, as it is for the ECU.
    /// </summary>
    public void Add(double row, double col, double lambda) {
        if (!(row >= 0 && row <= Rows - 1)) throw new ArgumentOutOfRangeException(nameof(row), row, $"the table has rows 0 to {Rows - 1}");
        if (!(col >= 0 && col <= Cols - 1)) throw new ArgumentOutOfRangeException(nameof(col), col, $"the table has columns 0 to {Cols - 1}");
        if (!double.IsFinite(lambda) || lambda <= 0) throw new ArgumentOutOfRangeException(nameof(lambda), lambda, "lambda is a number above zero");
        int r0 = (int)row, c0 = (int)col;
        double fr = row - r0, fc = col - c0;
        Share(r0, c0, (1 - fr) * (1 - fc), lambda);
        Share(r0, c0 + 1, (1 - fr) * fc, lambda);
        Share(r0 + 1, c0, fr * (1 - fc), lambda);
        Share(r0 + 1, c0 + 1, fr * fc, lambda);
        Samples++;
    }

    /// <summary>
    /// Counts <paramref name="lambda"/> on one cell by <paramref name="weight"/>. The average and
    /// the spread are kept up as the readings come, so no reading is stored. A cell beyond the
    /// last row or column is only ever named with a weight of zero.
    /// </summary>
    private void Share(int row, int col, double weight, double lambda) {
        if (weight <= 0) return;
        var i = row * Cols + col;
        hits[i]++;
        weights[i] += weight;
        var distance = lambda - means[i];
        means[i] += distance * weight / weights[i];
        spreads[i] += weight * distance * (lambda - means[i]);
    }

    /// <summary>What was gathered on a cell, or null when no sample came near it.</summary>
    public CellReading? Cell(int row, int col) {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows);
        ArgumentOutOfRangeException.ThrowIfNegative(col);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(col, Cols);
        var i = row * Cols + col;
        if (hits[i] == 0) return null;
        return new CellReading(hits[i], weights[i], means[i], spreads[i] / weights[i]);
    }

    /// <summary>Forgets every sample.</summary>
    public void Clear() {
        Array.Clear(hits);
        Array.Clear(weights);
        Array.Clear(means);
        Array.Clear(spreads);
        Samples = 0;
    }
}
