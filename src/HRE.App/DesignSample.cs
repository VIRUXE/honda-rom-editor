using HRE.Core;

namespace HRE.App;

/// <summary>
/// A made-up fuel map, for the Visual Studio designer: it runs none of the program, so the page
/// shows this table, with its grid, graph and surface, where the program shows the one selected.
/// </summary>
public static class DesignSample {
    private const int Rows = 12;
    private const int Cols = 10;

    public static ParamDef Def { get; } = new() {
        Category = "Fuel",
        Name = "Fuel Map (example)",
        Doc = "An example table, shown only in the Visual Studio designer.",
        Offset = 0,
        Kind = new ParamKind.Table(Rows, Cols),
        RowAxis = Axis.Fixed("RPM", [.. Enumerable.Range(0, Rows).Select(i => (ushort)(500 + i * 600))]),
        ColAxis = Axis.Fixed("MAP kPa", [.. Enumerable.Range(0, Cols).Select(i => (ushort)(20 + i * 9))]),
    };

    /// <summary>A new document holding the table: cells that rise with load and peak in the middle of the revs.</summary>
    public static RomDocument Document() {
        var bytes = new byte[Rows * Cols];
        for (var row = 0; row < Rows; row++) {
            for (var col = 0; col < Cols; col++) {
                var revs = Math.Sin(Math.PI * row / (Rows - 1));
                bytes[row * Cols + col] = (byte)Math.Round(20 + 18 * col + 40 * revs);
            }
        }
        return new RomDocument(new RomImage(bytes));
    }

    /// <summary>The page of the table, with the engine shown running between four of its cells.</summary>
    public static void Show(PageView view) {
        view.Page = Details.Param(Document(), Def);
        view.Grid?.Trace = (5.4f, 6.3f);
    }
}
