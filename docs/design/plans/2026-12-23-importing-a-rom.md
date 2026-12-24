# Importing a ROM into a tune: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A ROM file that is open in the window can be made into a new tune. Every table and setting that is carried over holds the numbers the ROM holds; a page lists what carries over, what does not and why, before anything is made; the ROM file is never changed.

**Architecture:** A program (base) names in `project.toml` the kinds of ROM (definition packs) whose tables mean the same as its own. `TuneImports.Plan` in `HRE.Definitions` pairs the ROM's tables (as its pack resolves them) with the program's (as its definitions resolve on the program built with nothing changed) by name, and copies the stored bytes of each pair that is kept the same way on both sides into changed values; it needs no assembler and no window. `RomImports` in `HRE.App` finds the program for an open ROM, builds the program once through the `BuildTune` of the `TuneContext`, runs the plan and compares the whole ROM where it is the same kind as the program's own build. `Details.Import` turns the result into a page of the standard blocks. `MainForm` gets one command, one list entry and one way to start a tune that is not empty.

**Tech stack:** .NET 11, C#, WinForms, xunit, Tomlyn (through `TomlReader`), the `rasm66k` assembler as an external program.

**Spec:** `docs/design/Importing-a-ROM-into-a-tune.md`, all five stages.

## Global constraints

- **Never guess.** Nothing in `TuneImports` converts, rounds, interpolates or compares with a tolerance. A pair is carried over or refused with a reason; there is no third outcome.
- **The designer.** The one new control (a menu item) is laid out in `MainForm.Designer.cs`. The report is a page of the blocks `PageView` has; no new control, no new block.
- **Words.** The wording rules of `docs/wiki/Design-principles.md` apply to every string: "ROM", "kind of ROM", "table", "setting", "steps", "program", "changed value"; never "pack", "base", "symbol", "overlay", "axis", "breakpoint", "import" as a noun in the window, nor "error", "invalid", "failed". Addresses and ids only in technical sections. Public text names other tuning programs only as what made a ROM, never their source code as a source of knowledge.
- **`.bin` unchanged.** `RomSession` is not modified. A ROM opened in a window without tune programs (`TuneContext.None`) shows exactly the pages it shows today. Changes to `MainForm`, `TuneSession`, `Details.cs` and `Details.Tunes.cs` are additive and small: other branches change them too.
- Private fields are plain camelCase. Opening brace on the statement's line; `dotnet format` before each commit. Tests are named as sentences in PascalCase; tests that need the assembler use `[AssemblerFact]`, tests that need the corpus `[WorkspaceFact]` or `[AssemblerFact(path)]`, and are skipped without them; tests that show a window are in the collection `ShownWindows.Name` and run through `AppShellTests.OnUiThread`.
- No ROM image in the repository. Search with ripgrep.
- One commit per task, on this branch, no push. Commit messages are a plain sentence.
- Run: `dotnet test HondaRomEditor.slnx`, with `HRE_WORKSPACE` pointing at the workspace when the repository is a worktree. Every test passes after every task.

## Decisions made in this plan

1. **The report is a list entry, "Tune from this ROM", added by the command,** not a dialog and not blocks above the first page. It is a page like the others: reached by keyboard, read by a screen reader, kept while the ROM is open, and worked out again from the ROM on screen each time it is shown. Cost: the list of a ROM grows by one entry once the command was used.
2. **The program is built once per run of the editor and kept in memory;** its build folder is deleted as soon as the build has returned. The program does not change while the editor runs. Cost: about a megabyte kept; a program file changed on disk during a run is not seen.
3. **`TuneSession.New` gets a second form that takes the tune to start with and the name to offer.** `Saved` is the empty tune, `Current` the one started with, so the title says "changes not saved" and closing asks. Cost: one more optional path through the private constructor.
4. **Changed values of column multipliers are written under the multipliers' own symbol,** which the program gives them in stage 1; where a program gives none, under the table's symbol at the offset behind its cells. Cost: none known.
5. **A table whose bytes equal the program's is "carried over, the same",** not left out: the tuner asked about every table.
6. **The check on the whole skips the checksum byte,** then says whether correcting the checksum of the tune's ROM gives the file exactly. A ROM with a wrong checksum is thus still "the same ROM, with its checksum put right".
7. **Ctrl+Shift+T** for the command: T is its access key in the menu. (Ctrl+Shift+N, first written here, is View > Notes.)
8. **One picture is added, of the report,** because the picture tool takes it with one small option (`--make-tune`). No existing picture is retaken: other branches retake pictures of the same window.

## Files

- Modify `bases/p28-230/definitions.toml`, `aliases.inc`, `project.toml`, `README.md`
- Modify `src/HRE.Definitions/Project.cs`; create `src/HRE.Definitions/TuneImport.cs`
- Create `src/HRE.App/RomImports.cs`, `src/HRE.App/Details.Import.cs`; modify `Details.cs` (`PageCommand`), `ParamTree.cs` (`ListPage`), `TuneSession.cs`, `MainForm.cs`, `MainForm.Designer.cs`
- Create `tests/HRE.Tests/TuneImportTests.cs`, `RomImportTests.cs`, `ImportDetailsTests.cs`, `ImportWindowTests.cs`; modify `ShippedBaseTests.cs`, `ProjectTests.cs`, `FakeTuneBuilds.cs`
- Modify `docs/wiki/Tunes.md`, `Application.md`, `README.md`, `docs/design/Tune-projects-and-ECUs.md` (one pointer)

---

### Task 1: The program describes its maps as the ROM keeps them

**Files:** `bases/p28-230/aliases.inc`, `definitions.toml`, `README.md`; tests in `ShippedBaseTests.cs`.

- `aliases.inc` gains `load_steps EQU tbl_7000`, `rpm_steps_low_cam EQU tbl_700a`, `rpm_steps_high_cam EQU tbl_701e`, `fuel_low_cam_multipliers EQU tbl_7032 + 200`, `fuel_high_cam_multipliers EQU tbl_7104 + 200`.
- `definitions.toml`: the four maps as `packs/obd1-p30.pack.toml` describes them, with a symbol wherever the pack has an address: `doc` as in the pack; fuel `scale = 0.25`, no unit, `multiplier = { symbol = "...", kind = "linear" }`; `row_axis = { label = "RPM", symbol = "rpm_steps_low_cam", encoding = "log-bytes", scale = 500 }` (high cam: `encoding = "bytes", scale = 35.2126`); `col_axis = { label = "MAP kPa", symbol = "load_steps", encoding = "bytes", scale = 0.36105, bias = 11.43 }`. No `injector_time`: it needs a curve. The three fixed words stay. `version` stays 1: no byte of the ROM changes.

- [x] **Step 1:** Failing tests in `ShippedBaseTests`: `OpensTheP28Project` now expects `AxisSpec.AtSymbol` for both axes of the four maps and a multiplier on the two fuel maps; `[AssemblerFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")] TheP28BaseShowsItsMapsAsTheKindOfRomItIsDoes`: the program built with nothing changed for `p28`, and the stock ROM read through the pack that recognises it, give for each of the four maps the same name, size, bytes covered (`Spans()`), cell values (`ParamAccess.CellDisplay`) and steps (`ParamAccess.AxisValues`).
- [x] **Step 2:** Run them; they fail. **Step 3:** Implement. **Step 4:** Full suite; `dotnet format`; commit: "The P28-230 program describes its four maps as the ROM keeps them: steps and fuel multipliers in the ROM, fuel as the .bin shows it".

### Task 2: A program names the kinds of ROM it takes tables from

**Files:** `src/HRE.Definitions/Project.cs`, `bases/p28-230/project.toml`; tests in `ProjectTests.cs`, `ShippedBaseTests.cs`.

**Produces:** `public IReadOnlyList<string> ProjectManifest.Imports { get; init; } = [];` from `[[imports]]` tables with the one key `pack` (a string, not empty; any other key is refused; a pack named twice is refused: "the kind of ROM x is named twice under [[imports]]"). `p28-230` names `obd1-p30` and `obd1-p28`, with a comment saying what the entry asserts and where each was checked.

- [x] **Step 1:** Failing tests: `ProjectTests`: `AManifestNamesTheKindsOfRomItTakesTablesFrom`, `AKindOfRomNamedTwiceIsRefused`, `AnImportWithoutAPackOrWithAnotherKeyIsRefused`, `AManifestWithoutImportsTakesNone`. `ShippedBaseTests`: `EveryKindOfRomAShippedBaseTakesTablesFromIsAShippedPack` (and of the base's `rom_size`); `TheP28BaseTakesTablesFromTheTwoFactoryPrograms`.
- [x] **Step 2 to 4:** fail, implement, full suite, format, commit: "A program names the kinds of ROM whose tables mean the same as its own".

### Task 3: The plan

**Files:** create `src/HRE.Definitions/TuneImport.cs`, `tests/HRE.Tests/TuneImportTests.cs`.

**Consumes:** `ParamDef`, `Axis`, `ParamKind`, `ParamAccess`, `RomImage`, `Overlay`, `OverlayEdit`, `OverlayOps.Sorted`.

**Produces:**
- `public abstract record ImportRefusal` with the cases `TwoOfOneName(bool InRom)`, `AnotherKind`, `AnotherSize(int Rows, int Cols, int ProgramRows, int ProgramCols)`, `AnotherForm`, `Curve`, `AnotherSteps(string Label)`, `StepsNotKept(string Label)`, `SharedWith(string Other)`, `OutOfRange(float Value, float Least, float Most, string Unit)`, `Fixed`.
- `public sealed record ImportItem(string Name, string Category, ImportRefusal? Refusal, int Values, int Changed, int ChangedSteps)` with `bool Carried => Refusal is null`. `Values` is the cells of a table, 1 for a value or a switch; `Changed` the cells whose stored bytes, or whose column's multiplier, differ from the program's; `ChangedSteps` the steps of its rows and columns that differ. All three are 0 for a refusal.
- `public sealed record TuneImport(Overlay Overlay, IReadOnlyList<ImportItem> Items, IReadOnlyList<ParamDef> NotInProgram, IReadOnlyList<ParamDef> NotInRom)`.
- `public static class TuneImports { public static TuneImport Plan(RomImage rom, IReadOnlyList<ParamDef> romDefs, RomImage program, IReadOnlyList<ParamDef> programDefs); }`

The rules, which the doc comment states:
1. `Items` has one entry per distinct name the program has and the ROM has too, in the program's order. `NotInProgram`: the ROM's parameters whose name the program lacks, in the ROM's order. `NotInRom`: the program's whose name the ROM lacks.
2. A name that occurs more than once on either side: `TwoOfOneName`.
3. A table against a value or switch: `AnotherKind`. A table against a table: a curve on either side (`CellStride != 0` or an axis `Stride != 0`) is `Curve`; other rows or columns `AnotherSize`; another `Cell`, `Scale`, `Bias`, `Conversion`, `Unit` or `Vtec`, or multipliers on one side only or of another kind, `AnotherForm`. Then each axis, rows first: both fixed with equal values is fine; one fixed, or both fixed and different, `StepsNotKept(label of the program's axis)`; both stored with another `Encoding`, `Scale`, `Bias` or `Conversion`, `AnotherSteps`; stored the same way but the program's axis has no symbol and the bytes differ, `StepsNotKept`.
4. A value against a value: a word against a byte or a switch against either, `AnotherForm`; another `Cell`, `Scale`, `Bias`, `Conversion`, `Unit`, or another mask of a switch, `AnotherForm`; the ROM's stored value outside the program's `Min`..`Max`: `Fixed` when those are equal, else `OutOfRange` (shown values). A switch takes only its bits; the other bits of the byte stay the program's.
5. What passes gives its bytes: for each byte of the program's cells, multipliers and stored steps, the byte the ROM holds at the same place of its own table.
6. Shared bytes: a pair that would change a byte (its ROM byte differs from the program's) is refused with `SharedWith(name)` when another parameter of the program covers that byte and is not a pair that passes and gives the same byte. This is repeated until nothing more is refused.
7. Every byte of the surviving pairs that differs from the program's becomes one edit: under the parameter's symbol for its cells, the axis's symbol for steps, the multiplier's symbol (else the parameter's symbol at the offset behind the cells) for multipliers; one edit per (symbol, offset); the result is `OverlayOps.Sorted`.
8. A program parameter without a symbol is an `ArgumentException`: the program side comes from a program.

- [x] **Step 1:** Failing tests in `TuneImportTests.cs`, on images and `ParamDef`s made in the test (a helper builds a ROM side at one set of addresses and a program side at another, with symbols): `ATableWithChangedCellsGivesExactlyThoseChangedValues`; `ATableThatIsTheSameIsCarriedOverWithNothingToChange`; `ChangedStepsAreCarriedOverUnderTheSymbolOfTheSteps`; `ChangedMultipliersAreCarriedOverAndCountTheCellsOfTheirColumn`; `ATableOfAnotherSizeIsRefused`; `ATableKeptInAnotherFormIsRefused` (scale, unit, cell width, multipliers on one side, each in turn); `StepsCountedInAnotherWayAreRefused`; `StepsThatAreNotInTheRomCannotBeComparedUnlessTheyAreEqualLists`; `ACurveIsRefused`; `ATableAgainstAValueIsRefused`; `AValueIsCarriedOverWhenTheProgramAllowsIt`; `AValueOutsideWhatTheProgramAllowsIsRefused`; `AFixedValueIsRefusedUnlessItIsTheSame`; `ASwitchTakesOnlyItsBits`; `TwoTablesThatShareStepsAndDisagreeAreBothRefused`; `ATableThatSharesChangedStepsWithOneNotCarriedOverIsRefused`; `TwoTablesThatShareStepsAndAgreeAreCarriedOverWithOneSetOfChangedValues`; `ANameThatOccursTwiceIsRefused`; `WhatTheProgramLacksAndWhatTheRomLacksAreListed`; `ApplyingThePlanShowsTheRomsNumbersInTheProgram` (every carried table read back from `program.With(edits)` gives the ROM's `CellDisplay` and `AxisValues`); `TheChangedValuesAreSortedAndNoneIsTwice`; `AProgramTableWithoutASymbolIsNotAProgram`.
- [x] **Step 2 to 4:** fail, implement, full suite, format, commit: "The plan of an import: each table of a ROM paired with the program's by name, its stored numbers copied, or the reason it is not".

### Task 4: A ROM, the program it can become a tune on, and the check on the whole

**Files:** create `src/HRE.App/RomImports.cs`, `tests/HRE.Tests/RomImportTests.cs`; modify `tests/HRE.Tests/FakeTuneBuilds.cs`.

**Produces** (namespace `HRE.App`):
- `public enum ImportBar { NoProgram, FitsTwoKinds, KindNotTaken, NoAssembler }`
- `public sealed record ImportTarget(RomBase Base, RomImage Assembled, SymbolMap Map, IReadOnlyList<ParamDef> Defs);`
- `public sealed class ImportBuildException(string message, BuildResult? result = null, Exception? inner = null) : Exception`
- `public enum WholeCheck { AnotherKind, Same, SameButChecksum, Differs }`
- `public sealed record ImportReport { FileName, Pack, Base, Plan, Tune, Whole, DifferentHere (the ROM's parameters the program lacks whose bytes differ from the program's ROM; same kind only), SameHere (how many of them do not), OtherBytes, OtherRanges, AddOnsOn, HasNotes }` with `int Carried`, `int Known` (`Plan.Items.Count + Plan.NotInProgram.Count`).
- `public static class RomImports`:
  - `ImportBar? Bar(RomSession session, TuneContext context)`: null when a tune can be made. In this order: no base at all `NoProgram`; `session.OtherMatches` not empty `FitsTwoKinds`; no base names `session.Pack.Id` with the pack's `RomSize` `KindNotTaken`; `context.Build` null `NoAssembler`.
  - `RomBase? ProgramFor(DefinitionPack pack, TuneContext context)`: the first base that names the pack.
  - `Task<ImportTarget> BuildProgramAsync(RomBase romBase, TuneContext context, CancellationToken cancel)`: the tune with nothing changed, for `romBase.WrittenFor.Id`, in `BuildFolders.NewFolder(context.BuildRoot)`, which is deleted when the build has returned, whatever came of it. No image, map or assembled image: `ImportBuildException` with the result.
  - `ImportReport Report(RomSession session, ImportTarget target, IReadOnlyList<DefinitionPack> packs)`: the plan on the first `RomSize` bytes of the image on screen; the tune (`Base`, the program's `Version`, the plan's changed values, the ROM's notes with plain line endings); add-ons whose probe says applied; and the check: the kinds are the same when `DefinitionPacks.Identify(packs, target.Assembled)` puts `session.Pack` first, alone. Then the changed values are applied to `target.Assembled` and compared with the ROM, the checksum byte left out: no difference is `Same` when `Checksum.Fix` of it equals the ROM, else `SameButChecksum`; any difference is `Differs`, with `DifferentHere`, `SameHere`, `OtherBytes` (differing bytes no parameter of the ROM covers) and `OtherRanges` (those bytes as ranges, in order).
- `FakeTuneBuilds`: `MiniRomPack` and `OtherRomPack`, two packs made in code for images of the fake build (`Fuel Map (Low Cam)` 2 x 3 at 0x200 with its steps at 0x210 and 0x218, `Rev Limiter` at 0x220, both as the minibase has them, and a byte `Idle Trim` at 0x230 the minibase lacks; fingerprints on the byte at 0x120: 0x11 and 0x33); `MiniBaseTakingRoms(string folder)`, a copy of the minibase whose manifest names both; `ImportContext(folder, gate)`.

- [x] **Step 1:** Failing tests in `RomImportTests.cs` (no window): `ARomOfAKindTheProgramNamesCanBecomeATune`; `EachReasonATuneCannotBeMadeIsToldApart` (the four bars, in their order); `TheProgramIsBuiltWithNothingChangedAndItsFolderIsGone`; `ABuildThatGivesNoImageIsToldNotThrownAsSomethingElse`; `ARomWithOneCellChangedGivesOneChangedValueAndIsTheSameRom`; `ARomWithAWrongChecksumIsTheSameRomButForItsChecksum`; `ADifferenceInATableTheProgramLacksIsNamed`; `ADifferenceOutsideEveryTableIsCountedAndItsPlaceKept`; `ARomOfAnotherKindIsNotComparedAsAWhole`; `TheNotesOfTheRomGoIntoTheTune`; `AddOnsThatAreOnAreListed`; `OnlyTheRomItselfIsRead` (an image with notes after the 32 KiB). Corpus tests, `[AssemblerFact(...)]` with `Category = Corpus`: `TheFactoryRomOfTheProgramBecomesATuneWithNothingChanged` (`Whole == Same`, no edits, four items carried); `EveryImageOfAKindTheProgramNamesCarriesItsFourMapsOver` (every corpus image expected as `obd1-p30` or `obd1-p28`: the four maps are carried, and the program's image with the edits applied shows the image's cells and steps); `ATuneOfTheProgramsOwnRomWithOneCellChangedIsThatRomAgain` (built with `TuneBuilder` from the report's tune: the bytes of the changed ROM); `AnImageOfAKindTheProgramDoesNotNameIsBarred`.
- [x] **Step 2 to 4:** fail, implement, full suite, format, commit: "A ROM is matched with the program it can become a tune on, and compared as a whole where it is the same kind of ROM".

### Task 5: The pages

**Files:** create `src/HRE.App/Details.Import.cs`, `tests/HRE.Tests/ImportDetailsTests.cs`; modify `Details.cs` (`PageCommand` gains `MakeTune`, `StartTune`, `BackToRom`), `ParamTree.cs` (`ListPage` gains `Import`).

**Produces** (in `Details`, all `public static`): `IReadOnlyList<PageBlock> ImportOffer(RomSession, TuneContext)`; `DetailPage RomWithOffer(RomSession, TuneContext)` (the offer goes before the first technical section; with no bases the page is `Rom(session)` unchanged); `string ImportBarWords(ImportBar)` (for the menu item's description); `DetailPage ImportWorking(RomSession, RomBase)`; `DetailPage ImportFailed(RomSession, RomBase, Exception)`; `DetailPage Import(ImportReport)`; `string ImportTold(ImportReport)`; `IReadOnlyList<PageBlock> ImportStarted(ImportReport)`; `string ImportStartedTold(ImportReport)`; `string RefusalWords(ImportRefusal, ImportReport)`; `const string ImportEntry = "Tune from this ROM"`.

The words ({file} the ROM's file name, {program} `Base.Manifest.Name`, {kind} `Pack.Name`, {ecu} the name of the ECU the program was written for):
- **Offer**, a section "A tune from this ROM". Can: row "A tune keeps the tables of this ROM in a file of its own, apart from the engine computer, so that the ROM can be built for another ECU. A page shows what carries over before anything is made; this file is not changed.", then the button "Make a tune from this ROM" (`MakeTune`). `KindNotTaken`: "Not possible yet for this kind of ROM. Honda ROM Editor does not know yet how the tables of {kind} carry over to the program tunes are made on." `FitsTwoKinds`: "Not possible for this file: it fits more than one kind of ROM equally well, and which one it is would be a guess." `NoAssembler`: "Not possible on this computer: Honda ROM Editor did not find the program rasm66k, which it needs to build the ROM of a tune." `NoProgram`: no section.
- **Working**: title "A tune from {file}", subtitle "What carries over to the {program} program", notice Info "Looking at what carries over" / "Honda ROM Editor is building the {program} program to compare its tables with this ROM. This takes a moment, once."
- **Failed**: the same title; notice Problem "The {program} program could not be built" / "So this ROM could not be compared with it, and no tune was made. The reason is under the technical details; the ROM was not changed."; buttons "Report a problem", "Back to the ROM"; technical section "What went wrong".
- **Report**, in the order of the design. Count notice: Good "{n} of {m} tables and settings carry over" (Warning when some known table is refused or different here; "Nothing in this ROM carries over" as Problem when n is 0) / "Nothing is made until you press Start the tune. {file} is not changed." (n = 0: "Each table is listed below with the reason. To start from the program as it comes, use File > New tune.") Whole: `Same` Good "The tune builds this very ROM" / "Built for the {ecu}, the tune gives {file} back byte for byte."; `SameButChecksum` the same heading / "Built for the {ecu}, the tune gives {file} back with one difference: its checksum, which was wrong in the file, is correct."; `Differs` with `OtherBytes > 0` Warning "{Bytes} of this ROM differ from the program outside its tables" / "They are not tables or settings Honda ROM Editor knows, so they are not carried over. The ROM may be another version of the program, or its program was changed."; `AnotherKind` Warning "This ROM runs another program" / "It is {kind}; tunes are made on the {program} program. The tables listed as carried over mean the same in both. What else that program does differently is not carried over." Buttons: "Start the tune" (`StartTune`, primary; absent when n = 0), "Back to the ROM" (`BackToRom`). Sections: "Carried over" (name; "The same as in the program", or "{c} of {v} values differ from the program's", with ", and {s} of its steps" or "Its values are the same; {s} of its steps differ"; a value: "Differs from the program's"); "Not carried over" (name; `RefusalWords`); "Different in this ROM, and not in the program yet" (same kind: `DifferentHere` by group, then the row "{k} more are the same in this ROM as in the program." when k > 0); "Not in the program yet" (another kind: `NotInProgram` by group), each starting with the row "The {program} program has no table or setting of these names yet. In a tune they stay as the program has them."; "Left as the program has them" (`NotInRom` by group); "Also" (("Notes", "Carried over" / "None in this ROM"), ("Add-ons", "{names}: on in this ROM, and not carried over. An add-on changes the program of a ROM, not its tables.") when any, ("Features", "As the {program} program comes"), ("ECU", "Picked once the tune is open: a tune belongs to no ECU")); technical "Technical details" (kind id, program id and version, changed values, other differing bytes and their ranges, at most 20).
- `RefusalWords`: `TwoOfOneName` "This ROM has more than one table or setting of this name, and which one is meant would be a guess." (program side: "The program has more than one..."); `AnotherKind` "It is not the same kind of thing in this ROM as in the program."; `AnotherSize` "It has {r} rows by {c} columns in this ROM and {pr} by {pc} in the program. A table is not stretched to another size: its numbers would no longer be the ones in the ROM."; `AnotherForm` "Its numbers are kept in another form in this ROM than in the program, and numbers are not converted."; `Curve` "Curves are not carried over yet."; `AnotherSteps` "Its steps ({label}) are counted in another way in this ROM than in the program, and are not converted."; `StepsNotKept` "Its steps ({label}) are not kept where they can be compared with the program's."; `SharedWith` "In the program it shares steps with {other}, and the two do not carry over together with the same steps."; `OutOfRange` "This ROM has {value}{unit}; the program allows {least} to {most}{unit}."; `Fixed` "The program does not let this value be changed, and this ROM has another."
- `ImportTold`: "{n} of {m} tables and settings of {file} carry over. Nothing is made until you press Start the tune." `ImportStarted`: notice Good "Tune made from {file}" / "It holds {changed values} and is not saved yet. Save it to keep it. {file} was not changed.", button "Dismiss". `ImportStartedTold`: "Tune made from {file}. It is not saved yet."

- [x] **Step 1:** Failing tests in `ImportDetailsTests.cs` (reports made with `RomImports.Report` on the fakes, and by hand where a refusal needs it): `TheOfferIsAButtonOnTheFirstPageOfTheRom`; `TheOfferSaysWhyNotInsteadOfOfferingTheButton` (three bars); `ARomWithoutTuneProgramsShowsItsFirstPageAsBefore` (blocks equal `Details.Rom`); `TheReportCountsWhatCarriesOverAndOffersToStart`; `NothingCarriedOverOffersNoStart`; `TheSameRomIsSaidSo` (both forms); `OtherDifferencesAreCountedInWordsAndPlacedInTheTechnicalDetails`; `AnotherProgramIsSaidSo`; `EveryTableOfTheRomIsInOneOfTheLists`; `EveryRefusalIsASentenceInTheWindowsWords` (every case: ends with a full stop, no "0x", none of "error|invalid|failed|exception|pack|symbol|overlay|axis|breakpoint|base" outside technical sections); `TheWorkingAndTheFailedPagesSayWhatHappensAndWhatToDo`; `WhatIsSaidWhenTheTuneIsStarted`.
- [x] **Step 2 to 4:** fail, implement, full suite, format, commit: "The pages of an import: the offer on a ROM's first page, the report, and every reason in a sentence".

### Task 6: The window

**Files:** modify `src/HRE.App/TuneSession.cs`, `MainForm.cs`, `MainForm.Designer.cs`; create `tests/HRE.Tests/ImportWindowTests.cs`.

**Produces:**
- `public static TuneSession TuneSession.New(RomBase romBase, TuneContext context, AppSettings settings, Tune start, string? suggestedName)`: `Saved` is the empty tune on the base, `Current` is `start` with its changed values sorted; `ArgumentException` when `start.Base` is not the base. `public string? SuggestedName { get; }`: the file name to offer when the tune is first saved; null otherwise.
- Designer: `makeTuneItem`, after `newTuneItem`: "Make a &tune from this ROM", Ctrl+Shift+T, description "Start a tune that holds the tables of the ROM that is open. A page shows what carries over first".
- `MainForm`: `public void MakeTuneFromRom()`; `internal bool StartImportedTune()`; `internal Task? ImportReady` (the build of the program the report waits for; for tests and the picture tool).

What the window does:
- The first page of a ROM is `Details.RomWithOffer(session, tunes)`.
- `importItem` is enabled when a ROM is open and `RomImports.Bar` is null; otherwise its description is `Details.ImportBarWords` of the bar, or the designer's text when no ROM is open.
- `MakeTuneFromRom()`: nothing without a ROM or with a bar. Adds the entry `Details.ImportEntry` (tag `ListPage.Import`, tool tip "What of this ROM carries over to a tune") after Notes when it is not there, selects it, puts the keyboard on the page. The program's build is asked for once per base and kept (`Task<ImportTarget>`); while it runs the entry's page is `ImportWorking`; when it ends, if that ROM is still open, the page is shown again (`Import` or `ImportFailed`), the keyboard goes to its first button when the entry is selected, and `ImportTold` (or the failure's heading) is announced. A build that failed is asked for again by the next command.
- The page of the entry is worked out from the ROM on screen each time it is built.
- `PageCommand.MakeTune` calls `MakeTuneFromRom`; `StartTune` calls `StartImportedTune`; `BackToRom` selects Overview and puts the keyboard in the list.
- `StartImportedTune()`: false without a ROM, a bar, or a finished build. Finishes typing, makes the report, and when nothing carries over does nothing. Then `LeaveRom()` (false leaves everything as it was); the ROM is let go; `TuneSession.New(base, tunes, settings, report.Tune, <stem of the ROM's file>.hre)`; the tune is used as `NewTune` uses one; `ImportStarted` is above its first page; `ImportStartedTold` is announced.
- Save as for a tune without a path offers `SuggestedName` when it has one, in the folder Windows last saved a tune in, as today.

- [x] **Step 1:** Failing tests in `ImportWindowTests.cs` (`[Collection(ShownWindows.Name)]`, on the UI thread, with `FakeTuneBuilds.ImportContext`): `TheFileMenuOffersToMakeATuneFromTheOpenRom` (text, shortcut, disabled with nothing open and for a tune, enabled for a ROM of a kind the program names); `TheCommandIsOffWithItsReasonForAKindTheProgramDoesNotName`; `TheFirstPageOfTheRomOffersTheCommand` (the button runs it); `TheCommandShowsTheReportAsAnEntryOfTheListAndChangesNothing` (entries "Overview", "Notes", "Tune from this ROM", ...; the page's title; the ROM file's bytes as they were; `Session` still set; no tune); `TheReportFollowsAChangeMadeInATable` (nudge a cell, select the entry again: one more changed value); `StartingTheTuneOpensAnUnsavedTuneWithTheRomsValuesAndNotes` (title "New tune (changes not saved) - Honda ROM Editor", `Current.Overlay` and notes, the notice above the first page, `SuggestedName == "mini.hre"`; after the build the tune's table shows the ROM's cell; the ROM file is as it was); `StartingTheTuneAsksAboutUnsavedChangesOfTheRomFirst` (Cancel keeps the ROM and its page); `BackToTheRomSelectsItsFirstPage`; `ABuildOfTheProgramThatGivesNothingIsToldOnThePage`; `ARomInAWindowWithoutTuneProgramsIsShownAsBefore`. `TuneSessionTests`: `ATuneStartedWithValuesIsUnsavedAndOffersItsName`.
- [x] **Step 2 to 4:** fail, implement (the menu item in the designer only), full suite, the window tests five times in a row, format, commit: "The window makes a tune from the ROM that is open, after showing what carries over".

### Task 7: Wiki, README

**Files:** `docs/wiki/Tunes.md`, `docs/wiki/Application.md`, `README.md`, `bases/p28-230/README.md` (if it describes the definitions), `docs/design/Tune-projects-and-ECUs.md` (the non-goal points at this design), this plan (what is done).

- [x] **Step 1:** Run the window once on a corpus ROM (the picture tool, into the scratch folder) and read the report as it is, so the wiki describes what is there.
- [x] **Step 2:** `Tunes.md`: a section "Making a tune from a ROM" (which ROMs, what is carried over, what is not, the check on the whole, starting and saving), the `[[imports]]` key of a program, and "Not in yet" brought up to date. `Application.md`: the File menu, the keyboard table (Ctrl+Shift+T), the first page of a ROM. README roadmap row: importing a `.bin` is in; next: more kinds of ROM, builds for more ECUs.
- [x] **Step 3:** A picture of the report, if the picture tool takes it with one option; otherwise none, said in the report. (Taken: `docs/assets/tune-from-rom.png`, with `HRE.Shots --make-tune --size=1180x960` on a factory ROM of the workspace corpus copied to `b16a.bin`.)
- [x] **Step 4:** Full suite; commit: "Wiki and README: making a tune from a ROM".

## As built

All seven tasks are built, each in its own commit, and all five stages of the design are done. The steps above are ticked. Where the code differs from the text of this plan, the code and its tests are right:

- **The shortcut** is Ctrl+Shift+T (decision 7).
- **Signatures.** `Details.RefusalWords(ImportRefusal)`; `Details.Import(ImportReport, IReadOnlyList<EcuDef>)`; `Details.ImportBarWords(ImportBar, DefinitionPack)`. There is no `ImportStartedTold`: the notice above the tune's first page is announced as every notice is. The menu item is `makeTuneItem`. `TuneImports.Plan` takes the two images and the two lists of tables; `ImportRefusal.AnotherKind` is "a table on one side and a single value on the other".
- **Wording.** Several sentences were reworded while the pages were read on real ROMs: the offer says "Not available..." as the menu does; the count notice is plain information unless a known table is refused; a ROM of the same kind gets one more notice, "{n} tables and settings more differ from the program", when tables the program lacks differ in it. The sentences are in `Details.Import.cs`, each held by a test in `ImportDetailsTests.cs`.
- **Tests** carry the names in the test files; a few were merged or renamed (`TheCommandIsOffWithItsReasonWhenNoTuneCanBeMade`, `ABuildOfTheProgramThatGivesNothingIsToldOnThePageAndTriedAgain`), and `ARomOfAnotherKindTheProgramNamesIsReportedAsAnotherProgram` was added.
- **The picture tool** has `--make-tune`, which runs the command on the ROM it opened and waits for the report.

What the corpus of the workspace showed (72 ROM files of the two kinds the program names): in every one the four maps carry over and read back the same in the tune's ROM. Two files are the very program, and the tune builds them byte for byte. In the 36 other files of the same kind, 13 to 20 tables the program lacks differ, and 1,100 to 3,100 bytes differ outside every known table; the report says both. So a tune made from such a ROM holds its four maps and the rest of the P28-230 program, and the next step that matters is more tables in the program.

## Not in this plan

- Converting tables between sizes, steps or units; importing the boost ROMs of other tuning programs. Its own design.
- Kinds of ROM beyond the two factory programs: each is added to `[[imports]]` once checked.
- Curves, and the tables the program has no definition for yet.
- Choosing among several programs; a command that asks for the `.bin` when none is open.
- Keeping the report with the tune after it is started.

## Self-review

| Requirement of the design | Task |
|---|---|
| A program describes its steps and multipliers as the ROM keeps them | 1 |
| A program names the kinds of ROM it takes tables from; only those are imported | 2, 4 |
| A ROM that fits two kinds is not imported | 4, 5 |
| Pairs by name; carried over only when kept the same way; stored numbers copied | 3 |
| Steps compared in stored form, carried over, never where a table that shares them is not | 3 |
| Every table of the ROM is in one of the lists, with its reason | 3, 5 |
| The check on the whole for the same kind of ROM; the notice for another kind | 4, 5 |
| Notes carried over; add-ons, features, ECU said | 4, 5 |
| The command in the File menu and on the ROM's first page, with the reason when it is off | 5, 6 |
| The report before anything is made; the ROM file never changed; nothing saved | 6 |
| Start the tune: asks about unsaved ROM changes, opens an unsaved tune, offers the ROM's name | 6 |
| Keyboard and screen reader: standard blocks, the keyboard on the main button, what happened announced | 5, 6 |
