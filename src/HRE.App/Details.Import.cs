using HRE.Core;
using HRE.Definitions;

namespace HRE.App;

/// <summary>The pages of making a tune from a ROM: the offer on the ROM's first page, the report of what carries over, and every reason in a sentence.</summary>
public static partial class Details {
    /// <summary>The command, on its button and in the File menu.</summary>
    public const string MakeTuneLabel = "Make a tune from this ROM";

    /// <summary>The entry of the list that holds the report.</summary>
    public const string ImportEntry = "Tune from this ROM";

    /// <summary>What the entry of the list is, for its tool tip.</summary>
    public const string ImportEntryTip = "What of this ROM carries over to a tune";

    /// <summary>What File > Make a tune from this ROM says while it can be used.</summary>
    public const string MakeTuneDescription = "Start a tune that holds the tables of the ROM that is open. A page shows what carries over first";

    /// <summary>What File > Make a tune from this ROM says while no ROM is open.</summary>
    public const string MakeTuneNoRom = "Not available: open a ROM file first";

    private const string ImportHeading = "A tune from this ROM";

    /// <summary>Why a tune cannot be made from the ROM that is open, as the File menu says it: no full stop, like every description there.</summary>
    public static string ImportBarWords(ImportBar bar, DefinitionPack pack) => bar switch {
        ImportBar.NoProgram => "Not available: Honda ROM Editor has no program to make a tune on",
        ImportBar.FitsTwoKinds => "Not available: this file fits more than one kind of ROM equally well, and which one it is would be a guess",
        ImportBar.KindNotTaken => $"Not available yet for this kind of ROM: Honda ROM Editor does not know yet how the tables of {pack.Name} carry over to the program that tunes are made on",
        ImportBar.NoAssembler => NewTuneUnavailable,
        _ => throw new ArgumentOutOfRangeException(nameof(bar)),
    };

    /// <summary>
    /// What the first page of a ROM says about making a tune from it: the button, or why there is
    /// none. Nothing when the editor has no program to make tunes on.
    /// </summary>
    public static IReadOnlyList<PageBlock> ImportOffer(RomSession session, TuneContext context) => RomImports.Bar(session, context) switch {
        null => [
            new PageBlock.Section(ImportHeading, [new("", "A tune keeps the tables of this ROM in a file of its own, apart from the engine computer, so that the ROM can be built for another ECU. A page shows what carries over before anything is made, and this file is not changed.")]),
            new PageBlock.Actions([new(MakeTuneLabel, PageCommand.MakeTune)]),
        ],
        ImportBar.NoProgram => [],
        { } bar => [new PageBlock.Section(ImportHeading, [new("", $"{ImportBarWords(bar, session.Pack)}.")])],
    };

    /// <summary>The first page of a ROM, with what <see cref="ImportOffer"/> says put before its technical details.</summary>
    public static DetailPage RomWithOffer(RomSession session, TuneContext context) {
        var page = Rom(session);
        var offer = ImportOffer(session, context);
        if (offer.Count == 0) return page;
        var blocks = page.Blocks.ToList();
        var at = blocks.FindIndex(b => b is PageBlock.Section { Technical: true });
        blocks.InsertRange(at < 0 ? blocks.Count : at, offer);
        return page with { Blocks = blocks };
    }

    private static string ImportTitle(string fileName) => $"A tune from {fileName}";

    private static string ImportSubtitle(RomBase romBase) => $"What carries over to the {romBase.Manifest.Name} program";

    private static PageAction BackToRom() => new("Back to the ROM", PageCommand.BackToRom);

    /// <summary>The page of the report while the program is being built to compare the ROM with.</summary>
    public static DetailPage ImportWorking(RomSession session, RomBase romBase) => new(ImportTitle(session.FileName), ImportSubtitle(romBase), [
        new PageBlock.Notice(Severity.Info, "Looking at what carries over",
            $"Honda ROM Editor is building the {romBase.Manifest.Name} program to compare its tables with this ROM. This takes a moment, once."),
        new PageBlock.Actions([BackToRom()]),
    ]);

    /// <summary>What is said when the program could not be built to compare the ROM with.</summary>
    public static string ImportFailedTold(RomBase romBase) => $"The {romBase.Manifest.Name} program could not be built";

    /// <summary>The page of the report when the program could not be built to compare the ROM with.</summary>
    public static DetailPage ImportFailed(RomSession session, RomBase romBase, Exception failure) {
        var said = failure is ImportBuildException { Result: { } result }
            ? result.Diagnostics.Select(d => d.ToString()).Concat(result.Problems).ToList()
            : [];
        if (said.Count == 0) said.Add((failure.InnerException ?? failure).Message);
        return new DetailPage(ImportTitle(session.FileName), ImportSubtitle(romBase), [
            new PageBlock.Notice(Severity.Problem, ImportFailedTold(romBase),
                "So this ROM could not be compared with it, and no tune was made. The ROM was not changed. Try again to build it once more; if it happens again, please report it with the technical details."),
            new PageBlock.Actions([new("Try again", PageCommand.MakeTune), new("Report a problem", PageCommand.OpenLink, ReportUrl), BackToRom()]),
            new PageBlock.Section("What went wrong", [.. said.Select(line => new DetailRow("", line))], Technical: true),
        ]);
    }

    /// <summary>The report: what of the ROM carries over to a tune, what does not and why, and what else differs. Nothing is made by showing it.</summary>
    public static DetailPage Import(ImportReport report, IReadOnlyList<EcuDef> ecus) {
        var (plan, file, program) = (report.Plan, report.FileName, report.Base.Manifest.Name);
        var ecu = ecus.FirstOrDefault(e => e.Id == report.Base.WrittenFor.Id)?.Name ?? report.Base.WrittenFor.Id;
        var (carried, known) = (report.Carried, report.Known);
        var refused = plan.Items.Where(i => !i.Carried).ToList();
        var blocks = new List<PageBlock>();

        if (carried == 0) {
            blocks.Add(new PageBlock.Notice(Severity.Warning, "Nothing in this ROM carries over",
                "Each table and setting is listed below with the reason. To start from the program as it comes, start a new tune."));
        } else {
            var rest = known - carried;
            blocks.Add(new PageBlock.Notice(refused.Count > 0 ? Severity.Warning : Severity.Info, ImportCount(report),
                (rest == 0 ? "" : rest == 1 ? "The other one stays as the program has it, and is listed below with the reason. " : $"The other {rest.ToString("N0", Format)} stay as the program has them, and are listed below with the reason. ")
                + $"Nothing is made until you press Start the tune, and {file} is not changed."));
        }

        switch (report.Whole) {
            case WholeCheck.Same:
                blocks.Add(new PageBlock.Notice(Severity.Good, "The tune builds this very ROM", report.Beyond == 0
                    ? $"Built for the {ecu}, the tune gives {file} back byte for byte."
                    : $"Built for the {ecu}, the tune gives back the ROM that {file} starts with: its {Bytes(report.Pack.RomSize)} are the same in both. {BeyondWords(report)}"));
                break;
            case WholeCheck.SameButChecksum:
                blocks.Add(new PageBlock.Notice(Severity.Good, "The tune builds this very ROM", report.Beyond == 0
                    ? $"Built for the {ecu}, the tune gives {file} back with one difference: the checksum, which is not correct in the ROM as it is here, is corrected."
                    : $"Built for the {ecu}, the tune gives back the ROM that {file} starts with, with one difference: the checksum, which is not correct in the ROM as it is here, is corrected. {BeyondWords(report)}"));
                break;
            case WholeCheck.AnotherKind:
                blocks.Add(new PageBlock.Notice(Severity.Warning, "This ROM runs another program",
                    $"It is {report.Pack.Name}; tunes are made on the {program} program. The tables listed as carried over mean the same in both. Everything else in the tune is as the {program} program has it, not as this ROM has it."));
                break;
            case WholeCheck.Differs:
                if (report.DifferentHere.Count > 0) {
                    blocks.Add(new PageBlock.Notice(Severity.Warning, $"{Things(report.DifferentHere.Count)} more {(report.DifferentHere.Count == 1 ? "differs" : "differ")} from the program",
                        $"The {program} program has no table or setting of {(report.DifferentHere.Count == 1 ? "that name" : "these names")} yet, so in the tune {(report.DifferentHere.Count == 1 ? "it is" : "they are")} as the program has {(report.DifferentHere.Count == 1 ? "it" : "them")}, not as this ROM has {(report.DifferentHere.Count == 1 ? "it" : "them")}. See \"Different in this ROM\" below."));
                }
                if (report.OtherBytes > 0) {
                    blocks.Add(new PageBlock.Notice(Severity.Warning, $"{Bytes(report.OtherBytes)} of this ROM {(report.OtherBytes == 1 ? "differs" : "differ")} from the program outside its tables",
                        "They are not tables or settings Honda ROM Editor knows, so they are not carried over. They may be tables it does not know yet, or the program of this ROM differs: another version, or one that was changed."));
                }
                break;
        }

        blocks.Add(new PageBlock.Actions(carried == 0 ? [new("Start a new tune", PageCommand.NewTune), BackToRom()] : [new("Start the tune", PageCommand.StartTune, Primary: true), BackToRom()]));

        if (carried > 0) blocks.Add(new PageBlock.Section("Carried over", [.. plan.Items.Where(i => i.Carried).Select(i => new DetailRow(i.Name, CarriedWords(i)))]));
        if (refused.Count > 0) blocks.Add(new PageBlock.Section("Not carried over", [.. refused.Select(i => new DetailRow(i.Name, RefusalWords(i.Refusal!)))]));

        var lacking = $"The {program} program has no table or setting of these names yet. In a tune they stay as the program has them.";
        if (report.Whole == WholeCheck.AnotherKind) {
            if (plan.NotInProgram.Count > 0) blocks.Add(new PageBlock.Section("Not in the program yet", [new("", lacking), .. ByGroup(plan.NotInProgram)]));
        } else if (report.DifferentHere.Count > 0 || report.SameHere > 0) {
            var rows = new List<DetailRow>();
            if (report.DifferentHere.Count > 0) rows.Add(new("", lacking));
            rows.AddRange(ByGroup(report.DifferentHere));
            if (report.SameHere > 0) {
                rows.Add(new("", report.DifferentHere.Count == 0
                    ? $"{Things(report.SameHere)} of this ROM that the {program} program has no name for yet {(report.SameHere == 1 ? "is" : "are")} the same in this ROM as in the program."
                    : $"{Things(report.SameHere)} more {(report.SameHere == 1 ? "is" : "are")} the same in this ROM as in the program."));
            }
            blocks.Add(new PageBlock.Section(report.DifferentHere.Count > 0 ? "Different in this ROM, and not in the program yet" : "Not in the program yet", rows));
        }
        if (plan.NotInRom.Count > 0) {
            blocks.Add(new PageBlock.Section("Left as the program has them", [new("", "This kind of ROM has no table or setting of these names, so nothing was read for them."), .. ByGroup(plan.NotInRom)]));
        }

        var also = new List<DetailRow> { new("Notes", report.HasNotes ? "Carried over" : "None in this ROM") };
        if (report.AddOnsOn.Count > 0) {
            also.Add(new("Add-ons", $"{string.Join(", ", report.AddOnsOn)}: on in this ROM, and not carried over. An add-on changes the program of a ROM, not its tables."));
        }
        if (report.Base.Manifest.Features.Count > 0 || report.Base.Manifest.Options.Count > 0) also.Add(new("Features", $"As the {program} program comes. You can switch them once the tune is open."));
        also.Add(new("ECU", "Picked once the tune is open: a tune belongs to no ECU."));
        blocks.Add(new PageBlock.Section("Also", also));

        var edits = report.Tune.Overlay.Edits.Count;
        var technical = new List<DetailRow> {
            new("Description", report.Pack.Id),
            new("Program", $"{report.Base.Id}, version {report.Base.Manifest.Version.ToString(Format)}"),
            new("Changed bytes carried over", edits.ToString("N0", Format)),
        };
        if (report.OtherRanges.Count > 0) {
            const int Shown = 20;
            var places = string.Join(", ", report.OtherRanges.Take(Shown).Select(r => r.Length == 1 ? $"0x{r.Start:X4}" : $"0x{r.Start:X4}-0x{r.End - 1:X4}"));
            technical.Add(new("Other bytes that differ", report.OtherRanges.Count > Shown ? $"{places}, and {(report.OtherRanges.Count - Shown).ToString("N0", Format)} more places" : places));
        }
        blocks.Add(new PageBlock.Section("Technical details", technical, Technical: true));
        return new DetailPage(ImportTitle(file), ImportSubtitle(report.Base), blocks);
    }

    /// <summary>What the file holds after the ROM that was compared, which the tune does not build.</summary>
    private static string BeyondWords(ImportReport report) => report.BeyondRepeats
        ? $"The rest of the file, {Bytes(report.Beyond)}, is that ROM again; the tune builds it once."
        : $"The file has {Bytes(report.Beyond)} more after it, which the tune does not hold.";

    /// <summary>"4 of 57 tables and settings carry over".</summary>
    private static string ImportCount(ImportReport report) =>
        $"{report.Carried.ToString("N0", Format)} of {report.Known.ToString("N0", Format)} tables and settings carry over";

    /// <summary>"1 table or setting", "3 tables and settings".</summary>
    private static string Things(int count) => count == 1 ? "1 table or setting" : $"{count.ToString("N0", Format)} tables and settings";

    /// <summary>The parameters as rows of their groups, as the first page of a ROM lists what is in it.</summary>
    private static IEnumerable<DetailRow> ByGroup(IReadOnlyList<ParamDef> defs) =>
        ParamTree.Build(defs).Select(c => new DetailRow(c.Name, string.Join(", ", c.Params.Select(p => p.Name))));

    /// <summary>What is said of a table or setting that is carried over: how much of it differs from the program's.</summary>
    public static string CarriedWords(ImportItem item) {
        if (item.Changed == 0 && item.ChangedSteps == 0) return "The same as in the program";
        if (item.Values == 1) return "Differs from the program's";
        var steps = item.ChangedSteps == 1 ? "1 of its steps" : $"{item.ChangedSteps.ToString("N0", Format)} of its steps";
        if (item.Changed == 0) return $"Its values are the same as the program's; {steps} {(item.ChangedSteps == 1 ? "differs" : "differ")}";
        var values = $"{item.Changed.ToString("N0", Format)} of {item.Values.ToString("N0", Format)} values {(item.Changed == 1 ? "differs" : "differ")} from the program's";
        return item.ChangedSteps == 0 ? values : $"{values}, and so {(item.ChangedSteps == 1 ? "does" : "do")} {steps}";
    }

    /// <summary>Why a table or setting is not carried over, in a sentence.</summary>
    public static string RefusalWords(ImportRefusal refusal) => refusal switch {
        ImportRefusal.TwoOfOneName { InRom: true } => "This ROM has more than one table or setting of this name, and which one is meant would be a guess.",
        ImportRefusal.TwoOfOneName => "The program has more than one table or setting of this name, and which one is meant would be a guess.",
        ImportRefusal.AnotherKind => "It is a table on one side and a single value on the other.",
        ImportRefusal.AnotherSize s => $"It has {s.Rows} {(s.Rows == 1 ? "row" : "rows")} by {s.Cols} {(s.Cols == 1 ? "column" : "columns")} in this ROM and {s.ProgramRows} by {s.ProgramCols} in the program. A table is not stretched to another size: its numbers would no longer be the ones in the ROM.",
        ImportRefusal.AnotherForm => "Its numbers are kept in another form in this ROM than in the program, and numbers are not converted.",
        ImportRefusal.Curve => "Curves are not carried over yet.",
        ImportRefusal.AnotherSteps s => $"Its steps ({s.Label}) are counted in another way in this ROM than in the program, and are not converted.",
        ImportRefusal.StepsNotKept s => $"Its steps ({s.Label}) are not kept where they can be compared with the program's.",
        ImportRefusal.MultipliersNotKept => "The multipliers of its columns differ from the program's, and a tune on this program cannot change them.",
        ImportRefusal.SharedWith s => $"In the program it shares its steps with {s.Other}, and the two do not carry over together with the same steps.",
        ImportRefusal.OutOfRange r => $"This ROM has {Plain(r.Value)}{UnitSuffix(r.Unit)}; the program allows {Plain(r.Least)} to {Plain(r.Most)}{UnitSuffix(r.Unit)}.",
        ImportRefusal.Fixed => "The program does not let this value be changed, and this ROM has another.",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal)),
    };

    private static string UnitSuffix(string unit) => unit.Length == 0 || unit == "raw" ? "" : $" {unit}";

    /// <summary>What is said when the report is shown.</summary>
    public static string ImportTold(ImportReport report) => report.Carried == 0
        ? $"Nothing in {report.FileName} carries over to a tune. The reasons are on the page."
        : $"{ImportCount(report)}. Nothing is made until you press Start the tune.";

    /// <summary>What is shown above the first page of the tune that was started from a ROM.</summary>
    public static IReadOnlyList<PageBlock> ImportStarted(ImportReport report) {
        var edits = report.Tune.Overlay.Edits.Count;
        var holds = edits == 0 ? "no changed values, because the tables that carried over are the same as the program's" : edits == 1 ? "1 changed value" : $"{edits.ToString("N0", Format)} changed values";
        return [
            new PageBlock.Notice(Severity.Good, $"Tune made from {report.FileName}",
                $"It holds {holds}{(report.HasNotes ? ", and the notes of the ROM" : "")}. It is not saved yet: save it to keep it. {report.FileName} was not changed."),
            new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
        ];
    }
}
