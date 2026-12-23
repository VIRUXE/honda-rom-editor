using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using HRE.App;

namespace HRE.Shots;

/// <summary>
/// Saves a picture of the main window, for the documentation and for checking the theme:
/// <c>HRE.Shots [options] out.png [rom.bin|tune.hre [parameter name]]</c>. A tune is built first, with
/// the programs, the ECUs and the assembler the program itself finds. The window is shown without
/// taking the keyboard focus and is read back from the window manager, so it need not be on top.
/// It starts from default settings and saves none. Options: <c>--technical</c> shows the
/// technical details; <c>--zoom=1.5</c> sets the text size; <c>--cell=row,col</c> moves to a cell
/// of the table, which scrolls it into view; <c>--trace=row,col</c> shows the engine running at
/// that position between cells, with made-up counts of readings around it; <c>--size=1180x1300</c>
/// sets the size of the window, which may be taller than the screen; <c>--hold=seconds</c>
/// keeps the window up after the picture, to read what it gives a screen reader from another process;
/// <c>--ask</c> takes the picture of the question about changes that are not saved, in place of the main window;
/// <c>--change</c> takes the picture of the dialog that changes the selected cells, with the three by three cells from <c>--cell</c> on selected;
/// <c>--show=graph</c> or <c>--show=surface</c> scrolls that picture of the table into view;
/// <c>--turn=turn,tilt</c> turns the surface to those angles, in degrees;
/// <c>--select=top,left,bottom,right</c> selects that block of cells;
/// <c>--interpolate=rows|columns|both</c> interpolates the selection before the picture;
/// <c>--menu=edit|cells</c> takes the picture of the Edit menu, or of the menu of the right button on the cells;
/// <c>--smooth</c> takes the picture of the window that smooths the selection, in place of the main window;
/// <c>--fuel=stored|time|duty</c> shows a fuel table as stored value, injector time or duty cycle;
/// <c>--notes=text</c> shows the notes page with that text written in it, a <c>|</c> for each new line;
/// <c>--ecu=id</c> starts a tune on that ECU, as if it had been picked last, without the first-time question;
/// <c>--switch=id</c> picks that ECU in the selector once the first build has ended, and waits for its build;
/// <c>--page=name</c> selects the entry of the list with that text, <c>Features</c> for example;
/// <c>--export=path</c> exports the ROM of the tune there once it is built, and prints what came of it;
/// <c>--no-assembler</c> opens a tune as if the assembler had not been found;
/// <c>--make-tune</c> runs File &gt; Make a tune from this ROM on the ROM that was opened, and waits for the report;
/// <c>--open-ecu-list</c> opens the list of the ECU selector before the picture, which then holds the window and the open list below it.
/// </summary>
internal static partial class Program {
    private const int ShowNoActivate = 4;
    private const uint RenderFullContent = 2;

    [STAThread]
    private static int Main(string[] all) {
        var settings = new AppSettings();
        var args = new List<string>();
        (int Row, int Col)? cell = null;
        (float Row, float Col)? trace = null;
        (float Turn, float Tilt)? turn = null;
        string? show = null;
        var hold = 0.0;
        var ask = false;
        var change = false;
        var smooth = false;
        Size? size = null;
        float[]? select = null;
        string? interpolate = null;
        string? menu = null;
        string? fuel = null;
        string? notes = null;
        string? pageName = null;
        string? export = null;
        string? switchTo = null;
        var noAssembler = false;
        var makeTune = false;
        var openEcuList = false;
        static float[] Pair(string arg) => [.. arg[(arg.IndexOf('=') + 1)..].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];
        foreach (var arg in all) {
            if (arg == "--technical") settings.ShowTechnical = true;
            else if (arg == "--ask") ask = true;
            else if (arg == "--change") change = true;
            else if (arg == "--smooth") smooth = true;
            else if (arg.StartsWith("--zoom=", StringComparison.Ordinal)) settings.TextZoom = double.Parse(arg["--zoom=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            else if (arg.StartsWith("--cell=", StringComparison.Ordinal)) cell = ((int)Pair(arg)[0], (int)Pair(arg)[1]);
            else if (arg.StartsWith("--trace=", StringComparison.Ordinal)) trace = (Pair(arg)[0], Pair(arg)[1]);
            else if (arg.StartsWith("--hold=", StringComparison.Ordinal)) hold = Pair(arg)[0];
            else if (arg.StartsWith("--turn=", StringComparison.Ordinal)) turn = (Pair(arg)[0], Pair(arg)[1]);
            else if (arg.StartsWith("--show=", StringComparison.Ordinal)) show = arg["--show=".Length..];
            else if (arg.StartsWith("--select=", StringComparison.Ordinal)) select = Pair(arg);
            else if (arg.StartsWith("--interpolate=", StringComparison.Ordinal)) interpolate = arg["--interpolate=".Length..];
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal)) menu = arg["--menu=".Length..];
            else if (arg.StartsWith("--fuel=", StringComparison.Ordinal)) fuel = arg["--fuel=".Length..];
            else if (arg.StartsWith("--notes=", StringComparison.Ordinal)) notes = arg["--notes=".Length..];
            else if (arg.StartsWith("--ecu=", StringComparison.Ordinal)) settings.LastEcu = arg["--ecu=".Length..];
            else if (arg.StartsWith("--page=", StringComparison.Ordinal)) pageName = arg["--page=".Length..];
            else if (arg.StartsWith("--export=", StringComparison.Ordinal)) export = arg["--export=".Length..];
            else if (arg.StartsWith("--switch=", StringComparison.Ordinal)) switchTo = arg["--switch=".Length..];
            else if (arg == "--no-assembler") noAssembler = true;
            else if (arg == "--make-tune") makeTune = true;
            else if (arg == "--open-ecu-list") openEcuList = true;
            else if (arg.StartsWith("--size=", StringComparison.Ordinal)) size = new Size((int)Pair(arg.Replace('x', ','))[0], (int)Pair(arg.Replace('x', ','))[1]);
            else args.Add(arg);
        }
        if (args.Count is < 1 or > 3) {
            Console.Error.WriteLine("usage: HRE.Shots [--technical] [--zoom=1.5] [--cell=row,col] [--trace=row,col] [--show=graph|surface] [--turn=turn,tilt] [--size=WxH] [--hold=seconds] [--ask] [--change] [--select=top,left,bottom,right] [--interpolate=rows|columns|both] [--menu=edit|cells] [--smooth] [--fuel=stored|time|duty] [--notes=text] [--ecu=id] [--switch=id] [--page=name] [--export=path] [--no-assembler] [--make-tune] [--open-ecu-list] out.png [rom.bin|tune.hre [parameter name]]");
            return 2;
        }
        AppStartup.Configure();
        var (packs, errors) = AppStartup.LoadPacks();
        var tunes = AppStartup.LoadTunes();
        if (noAssembler) tunes = tunes with { Build = null };
        using var form = new MainForm(packs, errors, settings, tunes) { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        // The list tells what is chosen in it only once it is a window; made now, as the window tests make it, so that
        // making it later does not choose its first entry again and clear a notice already above the page.
        _ = form.Tree.Handle;
        if (size is { } wanted) {
            form.MaximumSize = wanted;
            form.Size = wanted;
        }
        if (args.Count > 1) {
            form.OpenFile(args[1]);
            // The tables of a tune are listed once its ROM is built.
            if (!WaitForBuild(form)) return 1;
            if (switchTo is not null) {
                if (form.CurrentTune?.Choices.Any(c => c.Ecu.Id == switchTo) != true) {
                    Console.Error.WriteLine($"no ECU `{switchTo}` to pick for this tune");
                    return 1;
                }
                form.PickEcu(switchTo);
                if (!WaitForBuild(form)) return 1;
            }
        }
        if (makeTune) {
            form.MakeTuneFromRom();
            // The report is on the page once the program is built to compare the ROM with.
            for (var until = DateTime.UtcNow.AddSeconds(60); form.ImportReady is { IsCompleted: false } && DateTime.UtcNow < until;) Settle();
        }
        if (export is not null) {
            Console.WriteLine(form.ExportTo(export) ? $"exported {export}" : form.Page.Page?.Blocks is [PageBlock.Notice refused, ..] ? refused.Heading : "not exported");
        }
        if (pageName is not null) {
            var entry = form.Tree.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Text == pageName);
            if (entry is null) {
                Console.Error.WriteLine($"no entry named `{pageName}` in the list");
                return 1;
            }
            form.Tree.SelectedNode = entry;
        }
        if (args.Count > 2 && !form.SelectParam(args[2])) {
            Console.Error.WriteLine($"no parameter named `{args[2]}`");
            return 1;
        }
        if (notes is not null && form.ShowNotes()) form.Page.Notes!.Text = notes.Replace("|", "\r\n");

        using var question = new ChangesForm(form.Session?.FileName ?? "tune.bin", DarkTheme.BarFont(form.Font, settings.TextZoom)) { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        Control window = ask ? question : form;
        ShowWindow(window.Handle, ShowNoActivate);
        Settle();
        ChangeCellsForm? changing = null;
        SmoothForm? smoothing = null;
        if (form.Page.Grid is { } grid) {
            if (fuel is { } shown) {
                var choice = form.Page.Controls.OfType<Panel>().SingleOrDefault(p => p.AccessibleName == "Show the fuel as")?.Controls.OfType<ThemedRadioButton>().ElementAtOrDefault(shown switch { "time" => 1, "duty" => 2, _ => 0 });
                choice?.Checked = true;
                Settle();
            }
            if (cell is { } at) grid.CurrentCell = grid[at.Col, at.Row];
            if (change) {
                var (top, left) = cell ?? (0, 0);
                grid.ClearSelection();
                for (var row = top; row < Math.Min(top + 3, grid.RowCount); row++) {
                    for (var col = left; col < Math.Min(left + 3, grid.ColumnCount); col++) grid[col, row].Selected = true;
                }
                changing = grid.NewChangeDialog();
                changing.StartPosition = FormStartPosition.Manual;
                changing.Location = new Point(40, 40);
                window = changing;
                ShowWindow(window.Handle, ShowNoActivate);
            }
            if (select is [var top0, var left0, var bottom0, var right0]) {
                grid.ClearSelection();
                for (var row = (int)top0; row <= (int)bottom0; row++) {
                    for (var col = (int)left0; col <= (int)right0; col++) grid[col, row].Selected = true;
                }
            }
            if (interpolate is { } way) {
                grid.Interpolate(way switch { "rows" => HRE.Core.Interpolation.AlongRows, "columns" => HRE.Core.Interpolation.AlongColumns, _ => HRE.Core.Interpolation.Both });
            }
            if (smooth) {
                smoothing = grid.NewSmoothDialog();
                smoothing.StartPosition = FormStartPosition.Manual;
                smoothing.Location = new Point(40, 40);
                window = smoothing;
                ShowWindow(window.Handle, ShowNoActivate);
            }
            if (menu == "cells" && grid.ContextMenuStrip is { } cells) {
                cells.Show(form, new Point(form.Width / 2, form.Height / 3));
                window = cells;
            }
            if (trace is { } where) {
                grid.Trace = where;
                // Readings as a log would leave them: many where the engine is, fewer around it.
                grid.Hits = [.. Enumerable.Range(0, grid.RowCount * grid.ColumnCount).Select(i => {
                    var (dr, dc) = (i / grid.ColumnCount - where.Row, i % grid.ColumnCount - where.Col);
                    return (int)(240 * MathF.Exp(-(dr * dr + dc * dc) / 3f));
                })];
            }
            Settle();
        }
        if (turn is { } angles && form.Page.Surface is { } surface) surface.TurnBy(angles.Turn - surface.Turn, angles.Tilt - surface.Tilt);
        if ((show == "graph" ? form.Page.Graph : show == "surface" ? form.Page.Surface : (Control?)null) is { } picture) {
            form.Page.ScrollControlIntoView(picture);
            Settle();
        }
        if (menu == "edit" && form.MainMenuStrip?.Items[1] is ToolStripMenuItem edit) {
            edit.ShowDropDown();
            Settle();
            window = edit.DropDown;
        }
        // The open list is a window of its own, over the main one: both are read back, each where it is on the screen.
        List<IntPtr> windows = [window.Handle];
        if (openEcuList) {
            if (!form.TuneBar.Visible) {
                Console.Error.WriteLine("no ECU list to open: open a tune");
                return 1;
            }
            form.EcuList.DroppedDown = true;
            Settle();
            var info = new ComboInfo { Size = Marshal.SizeOf<ComboInfo>() };
            if (!form.EcuList.DroppedDown || !GetComboBoxInfo(form.EcuList.Handle, ref info) || info.List == IntPtr.Zero) {
                Console.Error.WriteLine("the ECU list did not open");
                return 1;
            }
            windows.Add(info.List);
        }
        var rects = windows.Select(w => {
            GetWindowRect(w, out var r);
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }).ToList();
        var bounds = rects.Aggregate(Rectangle.Union);
        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        for (var i = 0; i < windows.Count; i++) {
            using var part = new Bitmap(rects[i].Width, rects[i].Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(part)) {
                var dc = g.GetHdc();
                var printed = PrintWindow(windows[i], dc, RenderFullContent);
                g.ReleaseHdc(dc);
                if (!printed) {
                    Console.Error.WriteLine("the window could not be read back");
                    return 1;
                }
            }
            using var whole = Graphics.FromImage(bitmap);
            whole.DrawImageUnscaled(part, rects[i].Left - bounds.Left, rects[i].Top - bounds.Top);
        }
        if (openEcuList) form.EcuList.DroppedDown = false;
        bitmap.Save(args[0], ImageFormat.Png);
        Console.WriteLine($"{args[0]}: {bitmap.Width} x {bitmap.Height}");
        for (var until = DateTime.UtcNow.AddSeconds(hold); DateTime.UtcNow < until;) Settle();
        changing?.Dispose();
        smoothing?.Dispose();
        return 0;
    }

    /// <summary>Waits until the ROM of the open tune is built, a minute at most. False when it was not.</summary>
    private static bool WaitForBuild(MainForm form) {
        for (var until = DateTime.UtcNow.AddSeconds(60); form.IsBuilding; Settle()) {
            if (DateTime.UtcNow > until) {
                Console.Error.WriteLine("the build did not end");
                return false;
            }
        }
        return true;
    }

    /// <summary>Lets the window paint itself, title bar included.</summary>
    private static void Settle() {
        for (var i = 0; i < 20; i++) {
            Application.DoEvents();
            Thread.Sleep(25);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>What Windows tells of a drop-down list: here, the window of its open list.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ComboInfo {
        public int Size;
        public Rect Item, Button;
        public int ButtonState;
        public IntPtr Combo, Edit, List;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetComboBoxInfo(IntPtr combo, ref ComboInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr window, out Rect bounds);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
}
