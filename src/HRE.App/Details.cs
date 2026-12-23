using System.Globalization;
using HRE.Core;
using HRE.Definitions;

namespace HRE.App;

/// <summary>How serious a notice is. It picks the symbol and the colour; the words always say it too.</summary>
public enum Severity { Info, Good, Warning, Problem }

/// <summary>What a button on a page does.</summary>
public enum PageCommand { OpenFile, OpenRecent, OpenLink, SaveAs, Dismiss, StopSupportReminders, NewTune, ExportRom, MakeTune, StartTune, BackToRom }

/// <summary>A button on a page. <see cref="Argument"/> is the file or the address the command works on.</summary>
public sealed record PageAction(string Label, PageCommand Command, string? Argument = null, bool Primary = false);

/// <summary>One line of a section: a label and its value. An empty label makes the value a line of its own.</summary>
public sealed record DetailRow(string Label, string Value);

/// <summary>One piece of a page, top to bottom.</summary>
public abstract record PageBlock {
    /// <summary>A sentence or two of running text.</summary>
    public sealed record Paragraph(string Value) : PageBlock;

    /// <summary>Something the reader should not miss: a symbol, a heading and a sentence.</summary>
    public sealed record Notice(Severity Severity, string Heading, string Body) : PageBlock;

    /// <summary>
    /// Rows under a heading. A technical section holds what only matters to someone who works
    /// on the bytes (addresses, hashes, encodings); it is shown on request.
    /// </summary>
    public sealed record Section(string Heading, IReadOnlyList<DetailRow> Rows, bool Technical = false) : PageBlock;

    /// <summary>Buttons, under an optional heading.</summary>
    public sealed record Actions(IReadOnlyList<PageAction> Items, string? Heading = null) : PageBlock;

    /// <summary>The cells of a table, to read and to change.</summary>
    public sealed record Grid(RomDocument Document, ParamDef Def) : PageBlock;

    /// <summary>The value of a setting, to read and to change.</summary>
    public sealed record Setting(RomDocument Document, ParamDef Def) : PageBlock;

    /// <summary>A switch, to turn on and off.</summary>
    public sealed record Switch(RomDocument Document, ParamDef Def) : PageBlock;

    /// <summary>
    /// The notes of a ROM, to write in, and the choice of where they are kept: at the end of the
    /// ROM file, or in <see cref="SideFile"/> beside it when <see cref="Beside"/> is ticked. A null
    /// <see cref="SideFile"/> means the notes live in a tune: there is no choice to make.
    /// </summary>
    public sealed record Notes(RomDocument Document, string? SideFile, bool Beside) : PageBlock;

    /// <summary>A feature of a tune's program, to switch on and off. <see cref="Doc"/> says what it does.</summary>
    public sealed record Feature(string Key, string Label, string Doc, bool On, bool Enabled) : PageBlock;

    /// <summary>An option of a tune's program: one of several <see cref="Choices"/>, <see cref="Chosen"/> being the name of the one picked.</summary>
    public sealed record Choice(string Key, string Label, string Doc, IReadOnlyList<ChoiceDef> Choices, string Chosen, bool Enabled) : PageBlock;
}

/// <summary>What the page view shows: a title, a line under it and blocks.</summary>
public sealed record DetailPage(string Title, string Subtitle, IReadOnlyList<PageBlock> Blocks);

/// <summary>
/// Builds every page of the window, and so holds its wording. Rules: say what a thing means
/// before how it is stored; one word per thing; a problem says what happened and what to do;
/// addresses, hashes and encodings go in technical sections.
/// </summary>
public static partial class Details {
    public const string SupportedRomsUrl = "https://github.com/VIRUXE/honda-rom-editor/wiki/Supported-ROMs";

    /// <summary>Where a tip can be left. The program is free; a tip buys nothing extra.</summary>
    public const string SupportUrl = "https://ko-fi.com/viruxe";

    public const string FreeToUse = "Honda ROM Editor is free, and it stays free: no paid version, no locked features. If it saves you time, you can leave a tip on Ko-fi. A tip buys nothing extra.";

    /// <summary>What can be done in the cells of a table, said under them: the keys are not to be guessed.</summary>
    public const string GridHelp = "Move with the arrow keys; hold Shift to select more cells. Type a number and press Enter to change the selected cells, or press + and - to raise and lower them a step, Page Up and Page Down for a larger step. Ctrl+E sets them, adds to them or changes them by a percentage. Ctrl+C copies, Ctrl+V pastes. The right mouse button shows all of these.";

    /// <summary>
    /// What the two pictures of a table show and what can be done in them, said under the keys of
    /// the cells. A table of a single row or a single column has no surface, and its graph is its
    /// one line.
    /// </summary>
    public static string ChartHelp(ParamDef def) {
        var table = (ParamKind.Table)def.Kind;
        var (line, point) = table.Rows > 1 ? ("column", "row") : ("row", "column");
        var graph = $"The graph shows the {line} of the cell you are on as a line, with a point for each {point}. Drag a point up or down to change its cell, or press the up and down arrow keys. The left and right arrow keys move along the line";
        if (table.Rows > 1 && table.Cols > 1) graph += $", and with Ctrl to the next {line}";
        return table.Rows > 1 && table.Cols > 1
            ? $"{graph}. The surface shows the whole table. Drag it to turn it, or press the arrow keys; Home turns it back."
            : $"{graph}.";
    }

    /// <summary>What the injector time and the duty cycle of a fuel table stand for, said under its cells.</summary>
    public static readonly string FuelViewHelp =
        $"The engine gets the same fuel whichever way the table is shown. Injector time and duty cycle are worked out for a warm engine with the battery at {FuelViews.BatteryVolts:0} volts, and include the time the injectors take to open. " +
        $"In the duty cycle view a triangle in the corner marks cells over {FuelViews.DutyLimit:0} percent: there the injectors are near the end of what they can deliver, and more fuel needs bigger injectors or more fuel pressure.";

    /// <summary>A way of showing a fuel table, in words: "stored value", "injector time", "duty cycle".</summary>
    public static string FuelViewWords(FuelView view) => view switch {
        FuelView.Stored => "stored value",
        FuelView.Time => "injector time",
        FuelView.Duty => "duty cycle",
        _ => throw new ArgumentOutOfRangeException(nameof(view)),
    };

    /// <summary>What can be done in the field of a setting, said under it.</summary>
    public const string SwitchHelp = "Press the space bar, or click, to turn it on and off.";
    public const string SettingHelp = "Type a number and press Enter, or press the up and down arrow keys to raise and lower it a step.";

    /// <summary>What this version can and cannot do yet.</summary>
    public const string EarlyVersion = "It opens ROM files and tunes, lets you change their tables and settings, saves ROM files with the checksum corrected, and builds the ROM of a tune for the ECU you pick. It cannot log the engine or work with an emulator yet.";

    /// <summary>Where a problem with the program can be reported.</summary>
    public const string ReportUrl = "https://github.com/VIRUXE/honda-rom-editor/issues";

    private static readonly CultureInfo Format = CultureInfo.InvariantCulture;

    public static DetailPage Start(IReadOnlyList<DefinitionPack> packs, IReadOnlyList<ProjectException> packErrors, IReadOnlyList<string> recentFiles, TuneContext? tunes = null) {
        var blocks = new List<PageBlock>();
        if (packs.Count == 0) {
            blocks.Add(new PageBlock.Notice(Severity.Problem, "The ROM descriptions are missing", "Without them no file can be opened. They belong in the folder named packs next to the program. Install the program again."));
        }
        var first = new List<PageAction> { new("Open a file...", PageCommand.OpenFile, Primary: true) };
        // Without the assembler a new tune could never be built, changed or saved.
        if (tunes is { Bases.Count: > 0, Build: not null }) first.Add(new("Start a new tune", PageCommand.NewTune));
        blocks.Add(new PageBlock.Actions(first));
        blocks.Add(new PageBlock.Paragraph("Or drag a file from a folder and drop it anywhere in this window."));
        if (recentFiles.Count > 0) {
            blocks.Add(new PageBlock.Actions([.. recentFiles.Select(path => new PageAction(RecentLabel(path), PageCommand.OpenRecent, path))], "Recent files"));
        }
        blocks.Add(new PageBlock.Notice(Severity.Info, "Early version", EarlyVersion));
        blocks.Add(new PageBlock.Section("Free to use", [new("", FreeToUse)]));
        blocks.Add(new PageBlock.Actions([new PageAction("Support on Ko-fi", PageCommand.OpenLink, SupportUrl)]));
        blocks.Add(new PageBlock.Section("New here?", [
            new("", "A ROM is the program and the settings of an engine computer (ECU). It is read from the chip inside the ECU into a file, usually a .bin file of 32 KB."),
            new("", "Open such a file to see what it is and which fuel and ignition tables it holds."),
            new("", "A tune is a .hre file that keeps your changes apart from the ECU. Honda ROM Editor builds its ROM for the ECU you pick."),
        ]));
        if (packs.Count > 0) blocks.Add(new PageBlock.Section("ROMs this version can open", [.. packs.Select(p => new DetailRow("", p.Name))]));
        if (packErrors.Count > 0) {
            blocks.Add(new PageBlock.Notice(Severity.Warning,
                packErrors.Count == 1 ? "1 ROM description could not be loaded" : $"{packErrors.Count} ROM descriptions could not be loaded",
                "ROMs of that kind will not be recognised. The others open as usual."));
            blocks.Add(new PageBlock.Section("Descriptions that could not be loaded", [.. packErrors.Select(e => new DetailRow("", e.Message))], Technical: true));
        }
        if (tunes is { Errors.Count: > 0 }) {
            blocks.Add(new PageBlock.Notice(Severity.Warning,
                tunes.Errors.Count == 1 ? "1 tune program or ECU file could not be loaded" : $"{tunes.Errors.Count} tune programs or ECU files could not be loaded",
                "Tunes made on it, or that ECU, cannot be used. Everything else works as usual."));
            blocks.Add(new PageBlock.Section("Files that could not be loaded", [.. tunes.Errors.Select(e => new DetailRow("", e.Message))], Technical: true));
        }
        return new DetailPage("Honda ROM Editor", "See what is inside the ROM of a Honda engine computer.", blocks);
    }

    /// <summary>What to show when a file was not opened: what happened, what to do, and the way on.</summary>
    public static IReadOnlyList<PageBlock> Problem(OpenResult.Refused refused, int romSize, bool offerOpen = true) {
        var name = refused.FileName;
        var held = refused.Size is { } size ? $"It holds {Bytes(size)}; the ROMs this version opens hold {Bytes(romSize)}." : "";
        var (heading, body) = refused.Problem switch {
            OpenProblem.NotFound => ($"{name} is no longer there", "It may have been moved, renamed or deleted."),
            OpenProblem.IsFolder => ($"{name} is a folder, not a file", "Choose the ROM file inside it."),
            OpenProblem.InUse => ($"Another program is using {name}", "Close it there, then try again."),
            OpenProblem.Denied => ($"Windows did not let this program read {name}", "Check that you are allowed to open it."),
            OpenProblem.BadName => ("That is not a file name Windows accepts", "Choose the file with File > Open."),
            OpenProblem.Unreadable => ($"{name} could not be read", "Windows gave the reason shown under the technical details."),
            OpenProblem.Empty => ($"{name} is empty", "The copy, the download or the read from the chip did not finish. Get the file again."),
            OpenProblem.TooSmall => ($"{name} is too small to be a ROM", $"{held} It may be another kind of file, or the read from the chip stopped short."),
            OpenProblem.TooLarge => ($"{name} is too large to be a ROM", $"{held} It is another kind of file."),
            OpenProblem.UnknownRom => ($"This version does not know the ROM in {name}", "It matches none of the ROMs this version can open, so its tables cannot be shown. The file was not changed."),
            _ => throw new ArgumentOutOfRangeException(nameof(refused)),
        };
        var actions = new List<PageAction>();
        if (offerOpen) actions.Add(new("Choose another file...", PageCommand.OpenFile, Primary: true));
        if (refused.Problem == OpenProblem.UnknownRom) actions.Add(new("Which ROMs can be opened?", PageCommand.OpenLink, SupportedRomsUrl));
        actions.Add(new("Dismiss", PageCommand.Dismiss));

        var technical = new List<DetailRow> { new("File", refused.Path) };
        if (refused.Size is { } length) technical.Add(new("Size", $"{Bytes(length)} (0x{length:X})"));
        if (refused.Sha256 is { } hash) technical.Add(new("SHA-256", hash));
        if (refused.SystemMessage is { } message) technical.Add(new("Windows said", message));
        return [
            new PageBlock.Notice(Severity.Problem, heading, body.Trim()),
            new PageBlock.Actions(actions),
            new PageBlock.Section("About the file that was not opened", technical, Technical: true),
        ];
    }

    /// <summary>What to show when a file was not saved: what happened, that nothing is lost, and the way on.</summary>
    public static IReadOnlyList<PageBlock> Problem(SaveResult.Refused refused) {
        var name = refused.FileName;
        var (heading, body) = refused.Problem switch {
            SaveProblem.InUse => ($"Another program is using {name}", "Your changes are still here. Close the file there and save again, or save under another name."),
            SaveProblem.Denied => ($"Windows did not let this program write {name}", "Your changes are still here. The file may be read-only, or in a folder you cannot change: save under another name or in another folder."),
            SaveProblem.BadName => ("That is not a file name Windows accepts", "Your changes are still here. Choose another name."),
            SaveProblem.Unwritable => ($"{name} could not be saved", "Your changes are still here. Windows gave the reason shown under the technical details. Try another name or another folder."),
            _ => throw new ArgumentOutOfRangeException(nameof(refused)),
        };
        var technical = new List<DetailRow> { new("File", refused.Path) };
        if (refused.SystemMessage is { } message) technical.Add(new("Windows said", message));
        return [
            new PageBlock.Notice(Severity.Problem, heading, body),
            new PageBlock.Actions([new("Save as...", PageCommand.SaveAs, Primary: true), new("Dismiss", PageCommand.Dismiss)]),
            new PageBlock.Section("About the file that was not saved", technical, Technical: true),
        ];
    }

    /// <summary>What to show after the save that put a copy of the file aside: where the file as it was before is.</summary>
    public static IReadOnlyList<PageBlock> KeptCopy(SaveResult.Saved saved) => [
        new PageBlock.Notice(Severity.Good, $"Saved {Path.GetFileName(saved.Path)}",
            $"The file as it was before is kept next to it as {Path.GetFileName(saved.Backup)}. That copy is made once and is not changed again."),
        new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
    ];

    /// <summary>
    /// Whether a save is one after which the program reminds that it is free and can be tipped:
    /// the 10th, then every 50th after it. Rarely enough not to be in the way of work.
    /// </summary>
    public static bool RemindsOfSupport(int saves) => saves >= 10 && (saves - 10) % 50 == 0;

    /// <summary>The reminder above the page after a save: a tip is welcome, never needed, and it can be turned off.</summary>
    public static IReadOnlyList<PageBlock> SupportReminder(int saves) => [
        new PageBlock.Notice(Severity.Info, "Free to use",
            $"That makes {saves.ToString("N0", Format)} saves with Honda ROM Editor. It is free, and it stays free. If it saves you time, you can leave a tip on Ko-fi. A tip buys nothing extra."),
        new PageBlock.Actions([
            new("Support on Ko-fi", PageCommand.OpenLink, SupportUrl, Primary: true),
            new("Do not remind me again", PageCommand.StopSupportReminders),
            new("Dismiss", PageCommand.Dismiss),
        ]),
    ];

    /// <summary>What saving did), in a sentence or two: for a screen reader and for the line under the cells.</summary>
    public static string Said(SaveResult.Saved saved) {
        var said = $"Saved {Path.GetFileName(saved.Path)}.";
        if (saved.ChecksumCorrected) said += " The checksum was corrected.";
        if (saved.NotesFile is { } notes) said += $" The notes are in {Path.GetFileName(notes)}.";
        if (saved.Backup is { } backup) said += $" The file as it was before is kept as {Path.GetFileName(backup)}.";
        return said;
    }

    /// <summary>What to show when the program itself went wrong.</summary>
    public static IReadOnlyList<PageBlock> Fault(Exception fault) => [
        new PageBlock.Notice(Severity.Problem, "Something went wrong in Honda ROM Editor", "Your files were not changed. You can keep working; if it happens again, please report it with the technical details."),
        new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
        new PageBlock.Section("What went wrong", [new("", fault.ToString())], Technical: true),
    ];

    public static DetailPage Rom(RomSession session) {
        var (pack, image) = (session.Pack, session.Image);
        var blocks = new List<PageBlock>();
        if (pack.Doc.Length > 0) blocks.Add(new PageBlock.Paragraph(pack.Doc));
        switch (session.Checksum) {
            case ChecksumState.Valid:
                blocks.Add(new PageBlock.Notice(Severity.Good, "This file is intact", "Its checksum is correct. The checksum is a self-check built into the ROM: it shows that no byte was lost or changed by accident."));
                break;
            case ChecksumState.Wrong:
                blocks.Add(new PageBlock.Notice(Severity.Warning, "The checksum of this file is wrong", "The checksum is a self-check built into the ROM. The file may be damaged, or it was changed by a program that did not correct the checksum."));
                break;
        }
        if (session.OtherMatches.Count > 0) {
            blocks.Add(new PageBlock.Notice(Severity.Info, $"This file could also be {string.Join(" or ", session.OtherMatches.Select(p => p.Name))}",
                $"It fits more than one kind of ROM equally well. It is shown as {pack.Name}."));
        }

        var extra = image.Length - pack.RomSize;
        var about = new List<DetailRow> {
            new("Kind of ROM", pack.Name),
            new("Size", extra > 0 ? $"{Bytes(image.Length)}. The ROM is the first {Bytes(pack.RomSize)}; the rest is left alone." : Bytes(image.Length)),
            new("Checksum", session.Checksum switch {
                ChecksumState.Valid => "Correct",
                ChecksumState.Wrong => "Wrong",
                ChecksumState.None => "This kind of ROM has none",
                _ => throw new ArgumentOutOfRangeException(nameof(session)),
            }),
            new("Notes", NotesSummary(session.Document.Notes)),
        };
        blocks.Add(new PageBlock.Section("About this file", about));

        var categories = ParamTree.Build(session.Defs);
        if (categories.Count > 0) {
            blocks.Add(new PageBlock.Section("What is in this file", [.. categories.Select(c => new DetailRow(c.Name, string.Join(", ", c.Params.Select(p => p.Name))))]));
        }
        if (pack.Patches.Count > 0) {
            blocks.Add(new PageBlock.Section("Add-ons", [.. pack.Patches.Select(p => new DetailRow(p.Name, PatchEngine.Probe(p, image) switch {
                PatchState.Applied => "On",
                PatchState.NotApplied => "Off",
                PatchState.Conflict => "Cannot tell: this part of the ROM is not what the add-on expects, so it is left alone",
                _ => throw new ArgumentOutOfRangeException(nameof(session)),
            }))]));
        }
        if (session.Problems.Count > 0) blocks.Add(new PageBlock.Section("Not shown", [.. session.Problems.Select(p => new DetailRow("", p))], Technical: true));

        var checksum = pack.Checksum;
        var technical = new List<DetailRow> {
            new("File", session.Path),
            new("Size", $"{Bytes(image.Length)} (0x{image.Length:X})"),
            new("SHA-256", image.Sha256()),
            new("Description", pack.Id),
            new("Platform", PlatformName(pack.Platform)),
            new("Checksum rule", checksum.Kind == ChecksumKind.None
                ? "None"
                : $"Bytes {Range(checksum.Start, checksum.End - checksum.Start)} sum to zero, corrected at 0x{checksum.Location:X4}"),
        };
        if (pack.Datalog is { } datalog) technical.Add(new("Datalog protocol", datalog.Baud is { } baud ? $"{datalog.Protocol}, {baud} baud" : datalog.Protocol));
        blocks.Add(new PageBlock.Section("Technical details", technical, Technical: true));
        return new DetailPage(session.FileName, $"Recognised as {pack.Name}", blocks);
    }

    /// <summary>What the notes are for, said under them: the "In plain words" of the feature.</summary>
    public const string NotesHelp = "Write down what this tune is for: the car, the parts fitted, what you changed and why, with the date. The notes are saved with the tune, so you still have them when you open the file next year.";

    /// <summary>What the choice of where the notes are kept means, said under it.</summary>
    public static string NotesPlaceHelp(string sideFile) =>
        $"Normally the notes go at the end of the ROM file, after the ROM. A chip programmer writes only the ROM to the chip, so the engine computer never sees them. " +
        $"Some programmers complain that the file is longer than the chip; then tick this, and the notes go in {Path.GetFileName(sideFile)}, a text file that Notepad opens. It applies from the next save.";

    /// <summary>The notes in a line, for the page of the file: their first line, or where to write some.</summary>
    public static string NotesSummary(string notes) {
        var first = notes.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        if (first is null) return "None yet. Write some under Notes in the list.";
        return first.Length > 80 ? $"{first[..79].TrimEnd()}..." : first;
    }

    /// <summary>The page of the notes kept with the ROM.</summary>
    public static DetailPage Notes(RomSession session, bool beside) =>
        new("Notes", $"Kept with {session.FileName}", [new PageBlock.Notes(session.Document, RomNotes.SidePath(session.Path), beside)]);

    public static DetailPage Category(ParamCategory category) =>
        new(category.Name, Count(category.Params), [
            new PageBlock.Section("In this group", [.. category.Params.Select(p => new DetailRow(p.Name, p.Doc.Length > 0 ? p.Doc : KindText(p)))]),
        ]);

    public static DetailPage Param(RomDocument document, ParamDef def) {
        var image = document.Image;
        var blocks = new List<PageBlock>();
        // A table is there to be worked on: its cells come first, and what is said of it follows.
        if (def.Kind is ParamKind.Table) blocks.Add(new PageBlock.Grid(document, def));
        // So is a setting that can be changed: its value comes first, in a field.
        else if (def.Kind is ParamKind.Switch) blocks.Add(new PageBlock.Switch(document, def));
        else if (ValueEdit.CanChange(def)) blocks.Add(new PageBlock.Setting(document, def));
        if (def.Doc.Length > 0) blocks.Add(new PageBlock.Paragraph(def.Doc));
        var technical = new List<DetailRow>();
        if (def.Symbol is { } symbol) technical.Add(new("Symbol", symbol));
        // The cells of a curve lie between its breakpoints: its address is that of the whole list.
        var data = def.Spans()[0];
        technical.Add(new("Address", Range(data.Start, data.Length)));
        switch (def.Kind) {
            case ParamKind.Table table:
                var (min, max) = TableRange(image, def, table);
                // A curve is one row of values: only its columns are steps of something.
                var curve = table.Rows == 1 && def.RowAxis.IsFixed;
                var reading = new List<DetailRow>();
                if (!curve) reading.Add(new("Rows", AxisText(image, def.RowAxis, table.Rows)));
                reading.Add(new("Columns", AxisText(image, def.ColAxis, table.Cols)));
                reading.Add(new("Values", $"{Plain(min)} to {Plain(max)}{UnitSuffix(def)}"));
                if (def.Vtec is { } vtec) reading.Add(new("Used", vtec ? "While VTEC is on" : "While VTEC is off"));
                blocks.Add(new PageBlock.Section("How to read it", reading));
                technical.Add(new("Cells", $"{table.Rows} x {table.Cols}, {CellName(def.Cell)}"));
                AddScaling(technical, def);
                if (def.Multiplier is { } m) {
                    technical.Add(new("Column multiplier", $"{(m.Kind == MultiplierKind.Linear ? "Cell x byte" : "Cell x 2^byte")}, {Range(m.Offset, table.Cols)}"));
                }
                technical.Add(new("Row steps", AxisStorage(def.RowAxis, table.Rows)));
                technical.Add(new("Column steps", AxisStorage(def.ColAxis, table.Cols)));
                break;
            case ParamKind.Switch flag:
                var held = image[def.Offset];
                technical.Add(new("Stored", flag.Mask == byte.MaxValue
                    ? $"{held}: on when the byte is not 0"
                    : $"{held}: on when the bits {Hex(flag.Mask)} are set"));
                break;
            case ParamKind.Word or ParamKind.ByteValue:
                var raw = ParamAccess.Value(image, def);
                if (ValueEdit.CanChange(def)) {
                    var (least, most) = ValueEdit.Range(def);
                    var decimals = ValueEdit.Decimals(def);
                    var step = ValueEdit.Step(def, raw);
                    blocks.Add(new PageBlock.Section("What it can be set to", [
                        new("Range", $"{TableEdit.Text(least, decimals)} to {TableEdit.Text(most, decimals)}{UnitSuffix(def)}"),
                        // Where the steps are not all the same, the one that counts is the one around the value as it stands.
                        new(def.Conversion == Conversion.Linear ? "Step" : "Step here", $"{TableEdit.Text(step, Math.Max(decimals, step >= 1f ? 0 : TableEdit.DecimalsFor(step)))}{UnitSuffix(def)}"),
                    ]));
                } else {
                    blocks.Add(new PageBlock.Section("What it is set to", [
                        new("Value", $"{Plain(def.Display(raw))}{UnitSuffix(def)}"),
                        new("Can be changed", "No: this value is fixed"),
                    ]));
                }
                technical.Add(new("Stored", def.Kind is ParamKind.ByteValue ? $"{raw}, one byte" : $"{raw}, 16-bit, {(def.LittleEndian ? "low byte first" : "high byte first")}"));
                AddScaling(technical, def);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(def));
        }
        blocks.Add(new PageBlock.Section("Technical details", technical, Technical: true));
        return new DetailPage(def.Name, def.Category, blocks);
    }

    /// <summary>"2 tables", "1 table and 1 setting": what a list of parameters holds, in the window's words.</summary>
    public static string Count(IReadOnlyCollection<ParamDef> defs) {
        var tables = defs.Count(d => d.Kind is ParamKind.Table);
        var settings = defs.Count - tables;
        string[] parts = [
            tables == 0 ? "" : tables == 1 ? "1 table" : $"{tables} tables",
            settings == 0 ? "" : settings == 1 ? "1 setting" : $"{settings} settings",
        ];
        var said = parts.Where(p => p.Length > 0).ToList();
        return said.Count == 0 ? "Nothing to show" : string.Join(" and ", said);
    }

    /// <summary>What kind of thing a parameter is, in a few words: for lists and tool tips.</summary>
    public static string KindText(ParamDef def) => def.Kind switch {
        ParamKind.Table { Rows: 1 } t => $"Curve of {t.Cols} points{(def.Unit.Length > 0 ? $", in {def.Unit}" : "")}",
        ParamKind.Table t => $"Table, {t.Rows} rows by {t.Cols} columns{(def.Unit.Length > 0 ? $", in {def.Unit}" : "")}",
        ParamKind.Word or ParamKind.ByteValue => def.Unit.Length > 0 ? $"Single value, in {def.Unit}" : "Single value",
        ParamKind.Switch => "Switch, on or off",
        _ => throw new ArgumentOutOfRangeException(nameof(def)),
    };

    /// <summary>A whole number of bytes with its unit: "1 byte", "32,768 bytes".</summary>
    public static string Bytes(long count) => count == 1 ? "1 byte" : $"{count.ToString("N0", Format)} bytes";

    private static string RecentLabel(string path) => $"{Path.GetFileName(path)}   ({Path.GetDirectoryName(path)})";

    private static string AxisText(RomImage image, Axis axis, int n) {
        if (n == 0) return axis.Label;
        var values = ParamAccess.AxisValues(image, axis, n);
        return $"{axis.Label}: {n} steps, from {Plain(values[0])} to {Plain(values[^1])}";
    }

    private static string AxisStorage(Axis axis, int n) => axis.IsFixed
        ? "Not in the ROM: fixed by the description"
        : axis.Stride != 0
            ? $"{EncodingName(axis.Encoding)}, each before its value, {Range(axis.Start(n), axis.StoredLength(n))}"
            : $"{EncodingName(axis.Encoding)}, {Range(axis.Offset, axis.StoredLength(n))}";

    private static void AddScaling(List<DetailRow> rows, ParamDef def) {
        if (def.Conversion == Conversion.Linear && def.Scale == 1f && def.Bias == 0f) return;
        var bias = def.Bias == 0f ? "" : def.Bias > 0f ? $" + {Exact(def.Bias)}" : $" - {Exact(-def.Bias)}";
        rows.Add(new("Shown as", def.Conversion switch {
            Conversion.Reciprocal => $"{Exact(def.Scale)} / stored{bias}",
            Conversion.Log => $"{Exact(def.Scale)} x 2^(stored / 64) x (1 + (stored mod 64) / 64){bias}: doubles every 64 steps",
            Conversion.Temperature => def.Scale == 1f && def.Bias == 0f ? "the temperature sensor curve, in degrees Celsius" : $"the temperature sensor curve in degrees Celsius x {Exact(def.Scale)}{bias}",
            _ => $"stored x {Exact(def.Scale)}{bias}",
        }));
    }

    private static string Hex(byte value) => $"0x{value:X2}";

    private static (float Min, float Max) TableRange(RomImage image, ParamDef def, ParamKind.Table table) {
        var (min, max) = (float.MaxValue, float.MinValue);
        for (var row = 0; row < table.Rows; row++) {
            for (var col = 0; col < table.Cols; col++) {
                var value = ParamAccess.CellDisplay(image, def, row, col);
                (min, max) = (Math.Min(min, value), Math.Max(max, value));
            }
        }
        return table.Rows * table.Cols == 0 ? (0f, 0f) : (min, max);
    }

    private static string PlatformName(RomPlatform platform) => platform switch {
        RomPlatform.Obd1Oki66207 => "OBD1, OKI MSM66207",
        RomPlatform.Obd0Oki66k => "OBD0, OKI 66k family",
        RomPlatform.Obd0I8051 => "OBD0, 8051 family",
        _ => throw new ArgumentOutOfRangeException(nameof(platform)),
    };

    private static string CellName(CellFormat cell) => cell switch {
        CellFormat.U8 => "8-bit",
        CellFormat.U16BigEndian => "16-bit, high byte first",
        CellFormat.U16LittleEndian => "16-bit, low byte first",
        _ => throw new ArgumentOutOfRangeException(nameof(cell)),
    };

    private static string EncodingName(AxisEncoding encoding) => encoding switch {
        AxisEncoding.Words => "16-bit words",
        AxisEncoding.DeltaBytes => "Bytes, each the step from the one before",
        AxisEncoding.Bytes => "Bytes",
        AxisEncoding.LogBytes => "Bytes on a logarithmic scale",
        AxisEncoding.PlainBytes => "Bytes",
        AxisEncoding.WordsLittleEndian => "16-bit words, low byte first",
        _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
    };

    /// <summary>A byte range the way a hex editor shows it: first and last address.</summary>
    private static string Range(int start, int length) =>
        length <= 0 ? $"0x{start:X4}" : $"0x{start:X4} to 0x{start + length - 1:X4} ({Bytes(length)})";

    private static string UnitSuffix(ParamDef def) => def.Unit.Length > 0 ? " " + def.Unit : "";

    /// <summary>A number for reading: whole from a thousand up, one decimal below.</summary>
    private static string Plain(float value) => value.ToString(Math.Abs(value) >= 1000f ? "0" : "0.#", Format);

    /// <summary>A number as the definition states it, for the technical rows.</summary>
    private static string Exact(float value) => value.ToString("0.####", Format);
}
