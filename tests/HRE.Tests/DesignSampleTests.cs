using System.Drawing;
using System.Globalization;
using HRE.App;

namespace HRE.Tests;

public class DesignSampleTests {
    [Fact]
    public void TheDesignerIsShownATableWithItsGridGraphAndSurface() => AppShellTests.OnUiThread(() => {
        using var view = new PageView { Size = new Size(1000, 1400) };
        DesignSample.Show(view);
        Assert.Equal(DesignSample.Def.Name, view.Page?.Title);
        Assert.NotNull(view.Grid);
        Assert.NotNull(view.Graph);
        Assert.NotNull(view.Surface);
        Assert.Equal((5.4f, 6.3f), view.Grid.Trace);
        // The cells rise with load.
        static int Cell(object? value) => int.Parse(value!.ToString()!, CultureInfo.InvariantCulture);
        Assert.True(Cell(view.Grid[9, 0].Value) > Cell(view.Grid[0, 0].Value));
    });
}
