using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.App;

/// <summary>The pages of a tune: how it fits the ECU picked, its features, its notes, and every refusal in plain words.</summary>
public static partial class Details {
    /// <summary>What is said of an ECU nobody has run a tune on yet, wherever the ECU is named.</summary>
    public const string Untested = "Not run on a real engine computer yet";

    /// <summary>What File > New tune says while it cannot be used: why, in plain words.</summary>
    public const string NewTuneUnavailable = "Not available: Honda ROM Editor did not find the program rasm66k, which it needs to build the ROM of a tune";

    /// <summary>How a program fits an ECU, in words: the state is never left to a colour or a symbol.</summary>
    public static string FitWords(FitState state) => state switch {
        FitState.Fits => "Fits",
        FitState.FitsWithOpenPoints => "Fits, with open points",
        FitState.CannotBuild => "Cannot be built yet",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>An ECU as the selector lists it, and as a screen reader reads it: name, state and whether it was run on a real engine computer.</summary>
    public static string EcuItem(EcuDef ecu, FitState state) => $"{ecu.Name} - {FitWords(state)}{UntestedSuffix(ecu)}";

    /// <summary>How the program fits the ECU in a line, with whether the ECU was run on a real engine computer.</summary>
    public static string FitLine(EcuFit fit, EcuDef ecu) => $"{FitWords(fit.State)}{UntestedSuffix(ecu)}";

    /// <summary>The symbol and colour of a fit state; the words come first.</summary>
    public static Severity FitSeverity(FitState state) => state switch {
        FitState.Fits => Severity.Good,
        FitState.FitsWithOpenPoints => Severity.Warning,
        FitState.CannotBuild => Severity.Problem,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static string UntestedSuffix(EcuDef ecu) => ecu.Tested ? "" : $". {Untested}.";

    /// <summary>A sentence that names an ECU, ended, and followed by <see cref="Untested"/> when nobody has run a tune on that ECU yet.</summary>
    public static string WithUntested(string sentence, EcuDef ecu) => ecu.Tested ? $"{sentence}." : $"{sentence}. {Untested}.";

    /// <summary>The title of the dialog that asks where to export the ROM: the ECU it is for, and whether nobody has run a tune on it yet.</summary>
    public static string ExportTitle(EcuDef ecu) => ecu.Tested ? $"Export the ROM for the {ecu.Name}" : $"Export the ROM for the {ecu.Name} (not run on a real engine computer yet)";

    /// <summary>What is said when another ECU is picked and its ROM is being built.</summary>
    public static string BuildingTold(TuneSession s) => WithUntested($"Building the ROM for the {s.BuildEcu.Name}", s.BuildEcu);

    /// <summary>What is said once the ROM for the ECU picked is on screen, or when it was already.</summary>
    public static string ShownTold(TuneSession s) => s.Fit.State == FitState.CannotBuild
        ? $"{WithUntested($"Cannot be built for the {s.Ecu.Name} yet", s.Ecu)} {WithUntested($"Shown as built for the {s.BuildEcu.Name}", s.BuildEcu)}"
        : WithUntested($"Built for the {s.Ecu.Name}. {FitWords(s.Fit.State)}", s.Ecu);

    /// <summary>What is said when an ECU is picked and nothing can be built on this computer.</summary>
    public static string PickedUnbuiltTold(TuneSession s) => $"{WithUntested($"{s.Ecu.Name} picked", s.Ecu)} The ROM cannot be built on this computer.";

    /// <summary>What is said once a ROM is exported.</summary>
    public static string ExportedTold(ExportResult.Written written, TuneSession s) => WithUntested($"Exported {Path.GetFileName(written.Path)} for the {s.Ecu.Name}", s.Ecu);

    /// <summary>The first page of a tune: whether it fits the ECU picked, what is left open, and what the tune holds.</summary>
    public static DetailPage Tune(TuneSession s) {
        var manifest = s.Base.Manifest;
        var (ecu, fit, written) = (s.Ecu, s.Fit, WrittenFor(s));
        var shown = s.Shown;
        var document = shown?.Document;
        // With no ROM built there are no tables to call built for an ECU, and "fits" is not yet what has been shown.
        var noRom = document is null;
        var blocks = new List<PageBlock>();

        if (!s.CanBuild) {
            blocks.Add(new PageBlock.Notice(Severity.Problem, "The ROM of this tune cannot be built on this computer",
                "Honda ROM Editor needs the program rasm66k to build it, and did not find it. Put rasm66k.exe in the folder of Honda ROM Editor, then start Honda ROM Editor again."));
            blocks.Add(new PageBlock.Paragraph("Until then the tune is shown as it is written, and cannot be changed."));
            blocks.Add(new PageBlock.Section("Where rasm66k was looked for", [.. s.Context.AssemblerPlaces.Select(p => new DetailRow("", p))], Technical: true));
        }

        blocks.AddRange(BuildProblem(s));

        if (s.IsBuilding) {
            blocks.Add(new PageBlock.Notice(Severity.Info, $"Building the ROM for the {s.BuildEcu.Name}",
                shown is null ? "The tables appear in the list when it is ready." : "The tables stay as they were until it is ready."));
        }

        if (s.FirstEcuChoice) {
            blocks.Add(new PageBlock.Notice(Severity.Info, "Which ECU will this tune go into?",
                noRom
                    ? "Pick the ECU at the top of the window; you can change it at any time."
                    : $"It is built for the {written} for now. Pick the ECU at the top of the window; you can change it at any time."));
        }

        if (s.Age == BaseAge.Older) {
            blocks.Add(new PageBlock.Notice(Severity.Info, $"Made on an older version of the {manifest.Name} program",
                $"It is built on version {manifest.Version.ToString(Format)}, the one this version of Honda ROM Editor has. The tune takes that version when you save it."));
        }

        var (heading, body) = fit.State switch {
            FitState.Fits => ($"Fits the {ecu.Name}", noRom ? "The program is made for this ECU and nothing is left open." : "The program builds for this ECU and nothing is left open."),
            FitState.FitsWithOpenPoints => ($"Fits the {ecu.Name}, with open points", noRom
                ? "The program is made for this ECU, with open points. Each is listed under Open points."
                : "The program builds for this ECU, but some things are not handled yet. Each is listed under Open points."),
            _ => (CannotBuildHeading(ecu), noRom
                ? "The program has no build for this ECU yet, so no ROM is exported for it."
                : $"The program has no build for this ECU yet, so no ROM is exported for it. The tune is shown as built for the {written}, and cannot be changed while this ECU is picked."),
        };
        // Nothing has been built to say it fits: the words still say so, but without the green of a ROM that does.
        var severity = noRom && fit.State == FitState.Fits ? Severity.Info : FitSeverity(fit.State);
        blocks.Add(new PageBlock.Notice(severity, heading, body));

        var about = new List<DetailRow> {
            new("ECU", ecu.Name),
            new("State", FitWords(fit.State)),
            new("Tested", ecu.Tested ? $"Run on a real engine computer{(ecu.TestedBy is { Length: > 0 } by ? $" by {by}" : "")}" : Untested),
        };
        if (ecu.Doc.Length > 0) about.Add(new("How to recognise it", ecu.Doc));
        blocks.Add(new PageBlock.Section("This tune on this ECU", about));

        if (fit.State != FitState.Fits && fit.Points.Count > 0) {
            blocks.Add(new PageBlock.Section(fit.State == FitState.FitsWithOpenPoints ? "Open points" : "What is known to differ on this board", [.. fit.Points.Select(p => new DetailRow("", p))]));
        }
        if (ecu.Notices.Count > 0) blocks.Add(new PageBlock.Section($"Good to know about the {ecu.Name}", [.. ecu.Notices.Select(n => new DetailRow("", n))]));
        if (LackingSection(s) is { } lacking) blocks.Add(lacking);

        var features = manifest.Features;
        var summary = new List<DetailRow> {
            new("Made on", $"{manifest.Name}, version {manifest.Version.ToString(Format)}"),
            new("Built for", document is null ? "Not built yet" : EcuName(s, shown!.EcuId)),
        };
        if (features.Count > 0) summary.Add(new("Features", $"{features.Count(f => FeatureOn(s, f))} of {features.Count} switched on"));
        var changed = s.Current.Overlay.Edits.Count;
        summary.Add(new("Changed values", changed == 0 ? "None yet" : changed == 1 ? "1 value" : $"{changed.ToString("N0", Format)} values"));
        summary.Add(new("Notes", document is null && s.Current.Notes.Length == 0 ? "None" : NotesSummary(s.Current.Notes)));
        blocks.Add(new PageBlock.Section("About this tune", summary));

        if (document is null && s.Current.Notes.Length > 0) blocks.Add(new PageBlock.Section("Notes", [new("", s.Current.Notes)]));
        if (document is not null) {
            var categories = ParamTree.Build(shown!.Defs);
            if (categories.Count > 0) {
                blocks.Add(new PageBlock.Section("What is in this tune", [.. categories.Select(c => new DetailRow(c.Name, string.Join(", ", c.Params.Select(p => p.Name))))]));
            }
        }

        if (shown is not null) {
            var expected = TuneBuilder.LackingSettings(manifest, s.Current);
            var others = shown.Result.Problems.Where(p => !expected.Contains(p)).ToList();
            if (others.Count > 0) blocks.Add(new PageBlock.Section("Other things the build reported", [.. others.Select(p => new DetailRow("", p))], Technical: true));
        }

        var technical = new List<DetailRow> {
            new("File", s.Path ?? "Not saved yet"),
            new("Program folder", s.Base.Root),
            new("Program version", manifest.Version.ToString(Format)),
            new("ECU id", s.EcuId),
            new("ECU number in the program", manifest.Ecus.FirstOrDefault(e => e.Id == s.EcuId) is { } listed ? listed.Value.ToString(Format) : "None: the program has no build for it"),
            new("Build folder", s.BuildFolder),
        };
        if (document is not null) technical.Add(new("SHA-256", document.Image.Sha256()));
        blocks.Add(new PageBlock.Section("Technical details", technical, Technical: true));

        return new DetailPage(s.FileName, $"Tune made on the {manifest.Name} program", blocks);
    }

    /// <summary>
    /// Why the last build gave no ROM, when it gave none: what went wrong in plain words, the way on,
    /// and what was said, for the technical section. The first page and the Features page both
    /// start with it. Empty after a build that gave a ROM, and while none has ended.
    /// </summary>
    public static IReadOnlyList<PageBlock> BuildProblem(TuneSession s) {
        var blocks = new List<PageBlock>();
        if (s.BuildFailure is { } failure) {
            blocks.Add(new PageBlock.Notice(Severity.Problem, $"The ROM for the {s.Ecu.Name} could not be built", FailureBody(s, failure)));
            blocks.Add(ReportActions());
            blocks.Add(new PageBlock.Section("What went wrong", [new("", failure.Message)], Technical: true));
        }
        if (s.Shown is not { Document: null } shown) return blocks;
        if (shown.Result.Assembled is null) {
            blocks.Add(new PageBlock.Notice(Severity.Problem, "The program of this tune could not be built",
                "The program that comes with Honda ROM Editor did not build. This is a fault in Honda ROM Editor; please report it with the technical details."));
            blocks.Add(ReportActions());
            blocks.Add(new PageBlock.Section("What the assembler said", [.. shown.Result.Diagnostics.Select(d => new DetailRow("", d.ToString()))], Technical: true));
            return blocks;
        }
        blocks.Add(new PageBlock.Notice(Severity.Problem, "Some changed values of this tune do not fit this program",
            "They point at places the program does not have, so the ROM was not built. Your tune was not changed. You can still save it: these values are kept in the file. A newer version of Honda ROM Editor may know them."));
        if (shown.Result.Misfits.Count > 0) blocks.Add(new PageBlock.Section("Changed values that do not fit", [.. MisfitLines(s.Base.Definitions, shown.Result.Misfits).Select(line => new DetailRow("", line))]));
        return blocks;
    }

    /// <summary>
    /// The changed values that do not fit, in words: by the table or setting of the program they are
    /// of, as the user knows it, and why; those of one table for one reason on one line. The names
    /// the program's source gives its places are in the technical section, with what the build said.
    /// </summary>
    internal static IEnumerable<string> MisfitLines(DefinitionsFile definitions, IReadOnlyList<OverlayMisfit> misfits) =>
        misfits.GroupBy(m => (Place: PlaceOf(definitions, m.Edit.Symbol), m.Kind)).Select(group => {
            var count = group.Count();
            var values = count == 1 ? "a changed value" : $"{count} changed values";
            if (group.Key.Place is not { } place) {
                var told = count == 1 ? "A changed value is" : $"{count} changed values are";
                return group.Key.Kind == OverlayErrorKind.UnknownSymbol
                    ? $"{told} for a table or setting this program does not have."
                    : $"{told} past the end of the ROM, in a place that is not a table or setting of this program.";
            }
            return group.Key.Kind == OverlayErrorKind.UnknownSymbol
                ? $"{place}: this program has no place for {(count == 1 ? "it" : $"these {count} values")}."
                : $"{place}: {values} {(count == 1 ? "lies" : "lie")} past the end of the ROM.";
        });

    /// <summary>
    /// The table or setting of the program, or the part of a table, that a name of its source stands
    /// for; null when none does. Steps shared by several tables are named with every table that
    /// shares them, the first few by name and the others counted.
    /// </summary>
    private static string? PlaceOf(DefinitionsFile definitions, string symbol) {
        if (definitions.Params.FirstOrDefault(p => p.Symbol == symbol) is { } own) return own.Name;
        var parts = new List<(string Part, string Table)>();
        foreach (var p in definitions.Params) {
            if (p.RowAxis is AxisSpec.AtSymbol rows && rows.Symbol == symbol) parts.Add(("rows", p.Name));
            if (p.ColAxis is AxisSpec.AtSymbol cols && cols.Symbol == symbol) parts.Add(("columns", p.Name));
            if (p.Multiplier?.Symbol == symbol) parts.Add(("multipliers", p.Name));
        }
        static string Its(string part) => part == "multipliers" ? "the multipliers of its columns" : $"the steps of its {part}";
        static string Of(string part) => part == "multipliers" ? "the multipliers of the columns of" : $"the steps of the {part} of";
        if (parts.Count == 0) return null;
        if (parts.Count == 1) return $"{parts[0].Table}, {Its(parts[0].Part)}";
        var named = parts.GroupBy(p => p.Part).Select(g => $"{Of(g.Key)} {Tables([.. g.Select(p => p.Table)])}");
        var place = string.Join(" and ", named);
        return $"{char.ToUpperInvariant(place[0])}{place[1..]}, which share them";
    }

    /// <summary>"A", "A and B", "A, B and C"; past four, the first three and how many more.</summary>
    private static string Tables(IReadOnlyList<string> names) {
        const int Named = 3;
        if (names.Count > Named + 1) return $"{string.Join(", ", names.Take(Named))} and {names.Count - Named} more tables";
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
    }

    /// <summary>The page of the notes kept in the tune.</summary>
    public static DetailPage TuneNotes(TuneSession s) {
        var document = s.Shown?.Document ?? throw new InvalidOperationException("the notes of a tune are shown only while a ROM of it is on screen");
        return new DetailPage("Notes", $"Kept in {s.FileName}", [new PageBlock.Notes(document, null, false)]);
    }

    /// <summary>The page of the features and options of the tune's program.</summary>
    public static DetailPage Features(TuneSession s) {
        var manifest = s.Base.Manifest;
        // A switch whose build went wrong is told here too, where it was switched.
        var blocks = new List<PageBlock>(BuildProblem(s)) {
            new PageBlock.Paragraph("Each one changes the program that is built into the ROM. Switching one builds the ROM again, and is a change to the tune that you save."),
        };
        if (!s.CanBuild) blocks.Add(new PageBlock.Paragraph("They cannot be switched while the ROM cannot be built on this computer."));
        if (manifest.Features.Count == 0 && manifest.Options.Count == 0) blocks.Add(new PageBlock.Paragraph("This program has nothing to switch."));
        foreach (var feature in manifest.Features) {
            blocks.Add(new PageBlock.Feature(feature.Key, feature.Label, feature.Doc, FeatureOn(s, feature), s.CanBuild));
        }
        foreach (var option in manifest.Options) {
            blocks.Add(new PageBlock.Choice(option.Key, option.Label, option.Doc, option.Choices, s.Current.Options.GetValueOrDefault(option.Key, option.Default), s.CanBuild));
        }
        if (LackingSection(s) is { } lacking) blocks.Add(lacking);
        return new DetailPage("Features", $"What the {manifest.Name} program does in this tune", blocks);
    }

    /// <summary>What is said above the tables of a tune that cannot be built for the ECU picked: they cannot be changed.</summary>
    public static PageBlock.Notice ReadOnlyNotice(TuneSession s) =>
        new(Severity.Info, $"Read only while the {s.Ecu.Name} is picked",
            $"This tune cannot be built for the {s.Ecu.Name} yet, so its tables are shown as built for the {WrittenFor(s)} and cannot be changed. Pick an ECU it fits to change them.");

    /// <summary>What to show when a tune file was not opened: what happened, what to do, and the way on.</summary>
    public static IReadOnlyList<PageBlock> Problem(TuneOpenResult.Refused refused, bool offerOpen = true) {
        var name = refused.FileName;
        var (heading, body) = refused.Problem switch {
            TuneOpenProblem.NotFound => ($"{name} is no longer there", "It may have been moved, renamed or deleted."),
            TuneOpenProblem.IsFolder => ($"{name} is a folder, not a file", "Choose the tune file inside it."),
            TuneOpenProblem.InUse => ($"Another program is using {name}", "Close it there, then try again."),
            TuneOpenProblem.Denied => ($"Windows did not let this program read {name}", "Check that you are allowed to open it."),
            TuneOpenProblem.BadName => ("That is not a file name Windows accepts", "Choose the file with File > Open."),
            TuneOpenProblem.Unreadable => ($"{name} could not be read", "Windows gave the reason shown under the technical details."),
            TuneOpenProblem.NotATune => ($"{name} is not a tune", "A tune is a text file made by Honda ROM Editor, and this one could not be read as one. The file was not changed."),
            TuneOpenProblem.NewerFormat => ($"{name} was made by a newer version of Honda ROM Editor", "Update the program to open it. The file was not changed."),
            TuneOpenProblem.Damaged => ($"{name} holds something this version does not understand", "Part of it is not written the way a tune is; the reason is under the technical details. The file was not changed."),
            TuneOpenProblem.UnknownBase => ($"This version does not have the program {name} is made on", $"The tune is made on {refused.BaseId}, which this version does not include. Update Honda ROM Editor to open it. The file was not changed."),
            TuneOpenProblem.NewerBase => ($"{name} was made on a newer version of the {refused.BaseName} program", "This version of Honda ROM Editor has an older one. Update the program to open it. The file was not changed."),
            _ => throw new ArgumentOutOfRangeException(nameof(refused)),
        };
        var actions = new List<PageAction>();
        if (offerOpen) actions.Add(new("Choose another file...", PageCommand.OpenFile, Primary: true));
        actions.Add(new("Dismiss", PageCommand.Dismiss));

        var technical = new List<DetailRow> { new("File", refused.Path) };
        if (refused.Detail is { Length: > 0 } detail) technical.Add(new("Reason", detail));
        if (refused.SystemMessage is { Length: > 0 } message) technical.Add(new("Windows said", message));
        if (refused.BaseId is { Length: > 0 } baseId) technical.Add(new("Program it is made on", baseId));
        return [
            new PageBlock.Notice(Severity.Problem, heading, body),
            new PageBlock.Actions(actions),
            new PageBlock.Section("About the file that was not opened", technical, Technical: true),
        ];
    }

    /// <summary>What to show when a ROM was not exported: what happened, what to do, and the way on.</summary>
    public static IReadOnlyList<PageBlock> Problem(ExportResult.Refused refused, TuneSession s) {
        var name = refused.FileName;
        switch (refused.Problem) {
            case ExportProblem.CannotBuild:
                return [
                    new PageBlock.Notice(Severity.Problem, CannotBuildHeading(s.Ecu), "The program has no build for this ECU yet, so no ROM is exported for it. What is known to differ on that board is on the first page of the tune."),
                    new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
                ];
            case ExportProblem.NotReady:
                return [
                    new PageBlock.Notice(Severity.Warning, "The ROM of this tune is not ready", "It is still being built, or it could not be built. The first page of the tune says which."),
                    new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
                ];
        }
        var (heading, body) = refused.Problem switch {
            ExportProblem.InUse => ($"Another program is using {name}", "Close it there and export again, or choose another name."),
            ExportProblem.Denied => ($"Windows did not let this program write {name}", "The file may be read-only, or in a folder you cannot change. Export under another name or in another folder."),
            ExportProblem.BadName => ("That is not a file name Windows accepts", "Choose another name."),
            ExportProblem.Unwritable => ($"{name} could not be written", "Windows gave the reason shown under the technical details. Try another name or another folder."),
            _ => throw new ArgumentOutOfRangeException(nameof(refused)),
        };
        var technical = new List<DetailRow> { new("File", refused.Path) };
        if (refused.SystemMessage is { Length: > 0 } message) technical.Add(new("Windows said", message));
        return [
            new PageBlock.Notice(Severity.Problem, heading, body),
            new PageBlock.Actions([new("Export again...", PageCommand.ExportRom, Primary: true), new("Dismiss", PageCommand.Dismiss)]),
            new PageBlock.Section("About the file that was not written", technical, Technical: true),
        ];
    }

    /// <summary>What to show after a ROM was exported: where it is, and the ECU it is for.</summary>
    public static IReadOnlyList<PageBlock> Exported(ExportResult.Written written, TuneSession s) => [
        new PageBlock.Notice(Severity.Good, "ROM exported", WithUntested($"Written to {written.Path}. It is built for the {s.Ecu.Name}", s.Ecu)),
        new PageBlock.Actions([new("Dismiss", PageCommand.Dismiss)]),
    ];

    private static string CannotBuildHeading(EcuDef ecu) => $"Cannot be built for the {ecu.Name} yet";

    private static PageBlock.Actions ReportActions() => new([new("Report a problem", PageCommand.OpenLink, ReportUrl)]);

    /// <summary>Whether a feature is on in the tune: what the tune says, else what the program does by default.</summary>
    private static bool FeatureOn(TuneSession s, FeatureDef feature) => s.Current.Features.TryGetValue(feature.Key, out var on) ? on : feature.Default;

    private static string WrittenFor(TuneSession s) => EcuName(s, s.Base.WrittenFor.Id);

    private static string EcuName(TuneSession s, string ecuId) => s.Choices.FirstOrDefault(c => c.Ecu.Id == ecuId)?.Ecu.Name ?? ecuId;

    /// <summary>What the tune sets that the program does not have, listed rather than hidden: it stays in the tune.</summary>
    private static PageBlock.Section? LackingSection(TuneSession s) {
        var lacking = TuneBuilder.LackingSettings(s.Base.Manifest, s.Current);
        if (lacking.Count == 0) return null;
        return new PageBlock.Section("Settings this program does not have", [
            .. lacking.Select(l => new DetailRow("", l)),
            new DetailRow("", "They stay in the tune, unused, and are kept when it is saved."),
        ]);
    }

    /// <summary>Why a build gave nothing, in the window's words; the exception's own message goes in the technical section.</summary>
    private static string FailureBody(TuneSession s, Exception failure) {
        const string Stopped = "The rasm66k program stopped without building it. The reason is under the technical details; your tune was not changed.";
        switch (failure) {
            case BuildToolException:
                return Stopped;
            case HreFormatException:
                foreach (var (key, choice) in s.Current.Options.OrderBy(p => p.Key, StringComparer.Ordinal)) {
                    if (s.Base.Manifest.Options.FirstOrDefault(o => o.Key == key) is { } option && option.Choice(choice) is null) {
                        return $"The tune sets {option.Label} to \"{choice}\", which this program does not offer. Pick one of its choices under Features.";
                    }
                }
                return Stopped;
            case IOException or UnauthorizedAccessException:
                return "Windows did not let Honda ROM Editor write in its folder for builds. The reason is under the technical details; your tune was not changed.";
            default:
                return "Something went wrong while it was built. The reason is under the technical details; your tune was not changed.";
        }
    }
}
