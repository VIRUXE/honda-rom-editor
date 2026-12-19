# Tunes in the window: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The window opens, starts, edits, saves and exports a tune (`.hre`), with the ECU picked in a selector beside the file name, the three fit states said in words, and the ECU remembered for each tune. Opening a `.bin` stays exactly as it is.

**Architecture:** A `TuneSession` stands beside the existing `RomSession`, which is not changed. It holds the tune as read and as edited, the ECU picked, and the build on screen; builds go through a `TuneBuildQueue` that runs `TuneBuilder` one at a time off the window's thread and keeps only the newest result. The build on screen is a `RomDocument` like the one of a `.bin`, so the list, the pages and the table grid are reused unchanged; every change to it is turned back into edits of the tune with `OverlayOps.Track`. `MainForm` holds either a `RomSession` or a `TuneSession`, never both, and branches only where the two differ. The ECU selector is a bar under the menu, laid out in the designer, shown while a tune is open.

**Tech stack:** .NET 11, C#, WinForms, xunit, Tomlyn (through `TomlReader`), the `rasm66k` assembler as an external program.

**Spec:** `docs/design/Tune-projects-and-ECUs.md`, stage 2 (the window: open, new, edit, save, export) and the window half of stage 3 (the selector, the three fit states, "This tune on this ECU", notices, the ECU remembered per tune). The library half of stage 3 and stages 1 and 4 are done (`git log`: "A tune builds into a ROM for the ECU that is picked" and the P07 / P1G commits).

## Global constraints

- **The designer.** Controls of a form are laid out in its `.Designer.cs`, not created in code at run time; what is shown inside a control (the pages of `PageView`, the cells of a grid) is that control's own business, as today. Custom drawing only inside a control. Black theme from `DarkTheme`; the accent is Honda red, used only as `DarkTheme.Accent` is used today. Reuse the `Themed*` controls.
- **Accessible, modern, simple.** Everything reachable by keyboard; every new control has an accessible name; a state is never shown by colour alone (words first, a symbol second, colour third); plain words for a first-time user. In the window "ECU", "tune", "program" and "feature" are fine; "base", "overlay", "manifest", "define", "symbol", "assemble" are not, except in sections marked technical. Every problem says what happened and what to do in at most three short sentences, offers the way on as a button, and never says "error", "invalid", "failed" or "exception". The wording rules of `docs/wiki/Design-principles.md` apply to every string this plan adds; the texts given in the tasks are the decision, word for word.
- **Tuning first; `.bin` unchanged.** Nothing here may make opening or editing a `.bin` slower or different. `RomSession` is not modified. Every existing test in `AppShellTests`, `EditingTests`, `NotesTests`, `TableGridTests`, `InterpolateTests`, `SmoothTests` and `ChangeSelectionTests` keeps passing without being edited, except where a task names the exact change.
- **One way, not two.** No second menu item, shortcut or option for something that already has one. Open is one command for both kinds of file; Save and Save as work on whichever is open; Export ROM exists only for tunes (a `.bin` is written with Save as).
- **Threads.** `TuneSession` and everything in the window run on the window's thread. Only the run of the assembler (inside `TuneBuildQueue`) happens elsewhere; its results come back through the `SynchronizationContext` that was current when the queue was made.
- Static classes for stateless logic; no mutable static state. Opening brace on the statement's line; `dotnet format` before each commit. Tests are named as sentences in PascalCase, as the existing ones; tests that need the assembler use `[AssemblerFact]` and are skipped without it. Window tests run through `AppShellTests.OnUiThread`.
- No ROM image in the repository (a `.hre` written for a picture or a test stays outside it, in the temporary folder or in `.superpowers/`). No emoji anywhere. Public text never names another tuning program's source code as a source of knowledge.
- x64 first, ARM64 also: nothing architecture-specific.
- Search with ripgrep (`rg`), never `grep -r`.
- Work on `main`, one commit per task, no branches, no push. Commit messages are a plain sentence, as in `git log`, ending with the attribution lines the session gives.
- Run: `dotnet test HondaRomEditor.slnx`. Every test passes after every task, and the program starts and opens a `.bin` as before.

## Agents

| Task | Implementer | Reviewer |
|---|---|---|
| 1 What the window needs from the library | sonnet, medium effort | sonnet, medium |
| 2 Remembered ECUs, build folders, the tune context | sonnet, low | sonnet, medium |
| 3 The build queue | opus, high | opus, high |
| 4 The tune session | opus, high | opus, high |
| 5 Pages for a tune | sonnet, high | opus, medium |
| 6 The window: open, new, save, export | opus, high | opus, high |
| 7 The ECU selector | opus, high | opus, high |
| 8 Wiki, README, pictures | sonnet, medium | opus, medium |
| Whole-plan review at the end | | opus, high |

## Review focus

1. **An edit lost when the ECU or a feature is switched during a build.** A cell changed while a build runs is folded into the tune at once; the build that ends afterwards was made from the older tune and must be thrown away and asked for again, never shown over the edit. (Tasks 3, 4, 7: `AnEditMadeWhileTheRomIsBuiltIsKept`, `SwitchingTheEcuDuringABuildLosesNoEdit`.)
2. **A `.bin` session that changed.** Opening, editing, saving, the notes beside the ROM, the title, the status bar, the list: all as before. Every `MainForm` branch tests for a `RomSession` first and leaves its code path as it was. (Task 6: `ABinStillOpensAsBeforeAfterATune`, and the existing tests untouched.)
3. **A build left running, or a build folder left behind,** when the window closes, another file is opened, or the tune is closed while the assembler runs. (Tasks 3, 4, 6: dispose order, `ClosingTheWindowStopsTheBuild`.)
4. **The ECU selector out of reach of the keyboard or a screen reader, or a state shown by colour alone.** Alt+U, Tab and F6 reach it; each item's text, which a screen reader reads, says the state and "Not run on a real engine computer yet". (Task 7.)
5. **A ROM exported under the wrong ECU name, or with the image of another ECU,** for instance right after a switch, while the build for the new ECU is still running, or for an ECU that cannot be built. (Tasks 4, 6: the export guards and `ExportName`.)

## Decisions made in this plan

Each: the decision; why; what it costs if it is wrong.

1. **`TuneSession` beside `RomSession`, which is not touched; `MainForm` holds one or the other.** The `.bin` path cannot regress through shared code. Cost: about a dozen `MainForm` methods branch; a common interface may be wanted later.
2. **The selector is a bar under the menu** (file name, "ECU" list, the state in words, the build state), visible only while a tune is open. It is "next to the file name", reachable with Tab, Alt+U and F6, unlike a status bar item. Cost: one row of height while a tune is open.
3. **The first time ever, no dialog:** the tune is built for the ECU the base was written for, and its first page asks "Which ECU will this tune go into?" with the selector one key away. Nothing is remembered until the user picks an ECU once. The principles keep questions for what cannot be undone. Cost: someone who ignores the notice exports for the P28, though the file name says `-p28`.
4. **A rebuild (ECU, feature, option) starts a new document whose undo list is empty;** the edits stay in the tune. Undo steps are byte addresses, which may move between builds. Cost: Ctrl+Z cannot reach edits made before a rebuild, and a feature switch is undone by switching it back, not by Ctrl+Z. The wiki says so.
5. **Edits made during a build are kept by building again,** not by locking the window: when a build ends and the tune it was made from is no longer the tune in the window (cells changed meanwhile), its result is thrown away and the current tune is built. Cost: one more run of the assembler in that case.
6. **An overtaken build is not cancelled, only thrown away when it ends;** only closing cancels. `rasm66k` takes about a second; killing it on every key press of the selector adds failure modes. Cost: a quick second switch waits for the running build.
7. **One build folder per open tune:** `%LOCALAPPDATA%\HondaRomEditor\builds\<new guid>`, deleted when the tune is closed; folders left by a crash and older than a day are deleted at start. Two windows with the same tune never share a folder. Cost: nothing built is reused between runs.
8. **Edits are followed with `OverlayOps.Track` after every change of the document, and the edits of a tune are kept in one order** (symbol, then offset, ordinal). Undoing back to the saved values gives an equal tune, so it is no longer unsaved. Cost: the first save of a hand-written `.hre` may reorder its `[[edit]]` tables.
9. **A feature or option set back to what the file had is written as the file had it;** one the file did not name, set back to the default, is removed again. Switching there and back leaves the file byte for byte as it was. Cost: none known.
10. **Saving a tune follows saving a ROM** (`docs/research/Saving.md`): a temporary file, then `File.Replace`; the first time a file is replaced it is kept as `<name>.hre.bak`, never overwritten afterwards; the tune takes the base's version number; notes are written with `\n` line endings. **Export makes no copy** of a `.bin` it replaces: it is an output, and the dialog asks before replacing. Cost: a replaced export is gone, after the user said yes.
11. **Export writes the image on screen with its checksum corrected,** not a new run of the assembler: it is the build of the tune (edits are only ever made inside the tables the build knows). Cost: if the window ever drifted from the tune, the ROM would follow the window; a test pins the export to `TuneBuilder`'s output.
12. **"Cannot be built yet" is read-only through `RomDocument.IsReadOnly`:** the image cannot change, the notes can, and features can still be switched. The tune itself is fine; only the board is not supported. Cost: none known.
13. **No assembler: the tune opens as text of what it holds.** The list has Overview and Features only, nothing can be changed, Save and Export are off. A build that gives no image (an edit on a place the program lacks, a program that does not build, a run that throws) shows the same two entries with the reason; the tune can still be saved. Cost: notes cannot be edited in those states.
14. **Menu:** File > New tune (Ctrl+N) and File > Export ROM... (Ctrl+Shift+E) are added; Open opens both kinds; Export is off for a `.bin`. Cost: none known.
15. **New tune uses the first base in name order** (only `p28-230` ships). Cost: when a second base ships, New tune needs a choice; listed under "Not in this plan".
16. **`ProjectBuilder` and the folder form stay as they are.** `BuildTests` and `HreStreamTests` depend on them and the window does not. Cost: two build paths until a later plan moves those tests to tunes.
17. **No registration of `.hre` with Windows.** None exists for `.bin` either; the command line (`HondaRomEditor.exe file.hre`) opens it, as it opens a `.bin`. Cost: double-clicking a `.hre` in Explorer does nothing until an installer registers it.
18. **The list of ECUs:** the ECUs the base builds for, in the base's order, then every other ECU file by name. An ECU the base lists that has no ECU file is shown under its id, with no facts. Cost: none known.
19. **Features and options get a list entry of their own, "Features",** not a section of the first page: switching one rebuilds and would move the first page under the reader. Cost: one more entry in the list.
20. **The labels and descriptions of the P28-230 base's features are rewritten in plain words** (Task 8), keeping every fact and adding none; addresses and instruction names move to the base's README. The window shows them as they are. Cost: if a fact is lost in the rewrite, the reviewer must catch it against the old text.

## Files

- Modify `src/HRE.Definitions/Overlay.cs`, `src/HRE.Definitions/Tune.cs`, `src/HRE.Core/RomDocument.cs`, `src/HRE.Build/Rasm66kTool.cs`, `src/HRE.Build/TuneBuilder.cs`
- Modify `src/HRE.App/HRE.App.csproj`, `AppSettings.cs`, `Program.cs`, `Details.cs`, `PageView.cs`, `ParamTree.cs`, `TableGrid.cs`, `SettingBox.cs`, `SwitchBox.cs`, `MainForm.cs`, `MainForm.Designer.cs`
- Create `src/HRE.App/BuildFolders.cs`, `TuneContext.cs`, `TuneBuildQueue.cs`, `TuneSession.cs`, `Details.Tunes.cs`, `EcuSelector.cs`
- Create `tests/HRE.Tests/FakeTuneBuilds.cs`, `TuneSettingsTests.cs`, `TuneBuildQueueTests.cs`, `TuneSessionTests.cs`, `TuneDetailsTests.cs`, `TuneWindowTests.cs`; modify `OverlayTests.cs`, `TuneFileTests.cs`, `TuneBuildTests.cs`, `BuildTests.cs`, `TableGridTests.cs`
- Modify `tools/HRE.Shots/Program.cs` (Tasks 6 and 7), `bases/p28-230/project.toml` (labels and docs only), `bases/p28-230/README.md`, `docs/wiki/Tunes.md`, `Application.md`, `Design-principles.md`, `docs/research/Saving.md`, `docs/research/README.md`, `README.md`; retake `docs/assets/start.png`, create `docs/assets/tune.png`

---

### Task 1: What the window needs from the library

**Files:** modify `src/HRE.Definitions/Overlay.cs`, `src/HRE.Definitions/Tune.cs`, `src/HRE.Core/RomDocument.cs`, `src/HRE.Build/Rasm66kTool.cs`, `src/HRE.Build/TuneBuilder.cs`, `src/HRE.App/HRE.App.csproj`, `src/HRE.App/TableGrid.cs`, `SettingBox.cs`, `SwitchBox.cs`; tests in `OverlayTests.cs`, `TuneFileTests.cs`, `TuneBuildTests.cs`, `BuildTests.cs`, `TableGridTests.cs`.

**Consumes:** `OverlayOps.FromDiff(RomImage baseImage, RomImage edited, IEnumerable<ParamDef> defs, int? checksumAt)` and `OverlayOps.Fold(Overlay existing, Overlay fresh, IEnumerable<ParamDef> defs, SymbolMap map, RomImage rom)`, which exist; `TuneBuilder`'s private `LackingSettings`.

**Produces:**
- `public static Overlay OverlayOps.Sorted(Overlay overlay)`: the same edits ordered by `Symbol` (ordinal), then `Offset`.
- `public static Overlay OverlayOps.Track(Overlay existing, RomImage assembled, RomImage edited, IReadOnlyList<ParamDef> defs, SymbolMap map, int? checksumAt)` = `Sorted(Fold(existing, FromDiff(assembled, edited, defs, checksumAt), defs, map, edited))`. The doc comment says: the edits of a tune after the image on screen changed; `assembled` is the image as built before any edit, `edited` the image on screen.
- `public bool RomDocument.IsReadOnly { get; init; }` (default false). When true, `Apply` changes nothing and returns false, and `Undo`/`Redo` have nothing to do (no step can exist). `SetNotes` works as before: only the image is read-only. Doc comment says exactly that.
- `public static IReadOnlyList<string> Rasm66kTool.Candidates()`: the paths `Locate` tries, in its order: the value of `HRE_RASM66K` when set and not blank, the file next to the application, then the file in each folder of `PATH`. `Locate()` becomes `Candidates().FirstOrDefault(File.Exists) is { } path ? new Rasm66kTool(path) : null`.
- `public static long? TuneFile.FormatVersionOf(string text)`: the integer `hre` of the text when it is TOML with an integer `hre` at the top; null otherwise (not TOML, no `hre`, `hre` not an integer). Never throws. Line endings as in `Parse`.
- `TuneBuilder.LackingSettings` becomes `public static IReadOnlyList<string> LackingSettings(ProjectManifest manifest, Tune tune)`, same texts, same order; `BuildAsync` keeps using it.
- `HRE.App.csproj` gains `<ProjectReference Include="..\HRE.Build\HRE.Build.csproj" />`.
- `TableGrid`, `SettingBox`, `SwitchBox` honour `Document.IsReadOnly`: the grid sets `ReadOnly = true` in its constructor when the document is read-only; the setting box sets `ReadOnly = true`; the switch box sets `AutoCheck = false` and `Turn` returns without doing anything. Nothing else in them changes.

- [ ] **Step 1:** Write the failing tests:
  - `OverlayTests`: `SortedOrdersBySymbolThenOffset`; `TrackingAnEditAddsItUnderItsSymbol` (one byte of `tbl` changed in `edited` gives one edit `("tbl", offset, value)`); `TrackingAnEditTakenBackGivesTheOverlayBack` (an existing overlay of two edits written in reverse order, applied to the image, one more cell changed and changed back: `Track` equals `Sorted(existing)`); `TrackingKeepsEditsOutsideTheTables` (an edit on a symbol no parameter covers survives).
  - In the test class that holds `RomDocument` tests (`EditingTests` or `CoreTests`, wherever `RomDocument` is tested now): `AReadOnlyDocumentTakesNoChangeButTakesNotes` (`Apply` returns false, image and `IsDirty` unchanged, no `Changed` event; `SetNotes` changes the notes and makes it dirty); `ADocumentCanBeChangedUnlessSaidOtherwise`.
  - `TableGridTests`: `TheCellsOfAReadOnlyDocumentCannotBeChanged` (on the UI thread: grid `ReadOnly`, `NudgeMore(1)` leaves the image as it was; a `SettingBox` is `ReadOnly`; a `SwitchBox` has `AutoCheck == false` and `Turn(true)` changes nothing).
  - `BuildTests` (`DiagnosticsTests` class is fine): `TheAssemblerIsLookedForInThreePlaces` (with `HRE_RASM66K` set to a path in a temporary folder for the test and restored after: it is the first candidate, the second is in `AppContext.BaseDirectory`, the rest end in the file name inside each `PATH` folder).
  - `TuneFileTests`: `TheFormatVersionIsReadWithoutReadingTheRest` (`"hre = 2\nfuture_key = 1"` gives 2, though `Parse` refuses the unknown key; `"hre = 1\r\nbase = \"x\""` gives 1; `"base = \"x\""` gives null; `"hre = \"1\""` gives null; `"not toml {"` gives null).
  - `TuneBuildTests` (not an `[AssemblerFact]`): `WhatTheBaseLacksIsListedInPlainWords` (a tune with `FEATURE_FROM_THE_FUTURE = true` and option `NEW_OPTION = "x"` on the minibase gives exactly `"This tune switches on FEATURE_FROM_THE_FUTURE, which this program does not have."` and `"This tune sets NEW_OPTION, which this program does not have."`).
- [ ] **Step 2:** `dotnet test HondaRomEditor.slnx --filter "OverlayTests|TuneFileTests|TuneBuildTests|DiagnosticsTests|TableGridTests|EditingTests|CoreTests"`: the new tests fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** `dotnet test HondaRomEditor.slnx`: all pass. `dotnet format`. Commit: "What the window needs from the library: edits followed into the tune, a ROM that is read only, where the assembler is looked for".

### Task 2: Remembered ECUs, build folders, the tune context

**Files:** modify `src/HRE.App/AppSettings.cs`, `src/HRE.App/Program.cs` (only `AppStartup`); create `src/HRE.App/BuildFolders.cs`, `src/HRE.App/TuneContext.cs`, `tests/HRE.Tests/TuneSettingsTests.cs`.

**Consumes:** `RomBases.LoadDirectory`, `Ecus.LoadDirectory`, `Rasm66kTool.Locate`, `Rasm66kTool.Candidates` (Task 1), `TuneBuilder.BuildAsync`.

**Produces:**
- In `AppSettings.cs`: `public sealed record TuneEcu(string Path, string Ecu);` and on `AppSettings`:
  - `public const int MostTuneEcus = 200;`
  - `public string? LastEcu { get; set; }`: the id of the ECU last picked for any tune.
  - `public List<TuneEcu> TuneEcus { get; set; } = [];`: the ECU last used with each tune file, the latest first.
  - `public string? EcuFor(string path)`: the ECU remembered for that file (path compared ignoring case); null when none.
  - `public void RememberEcu(string? path, string ecuId)`: sets `LastEcu`; when `path` is not null, puts `(path, ecuId)` first, removes an older entry for the same path, and keeps at most `MostTuneEcus`.
  - `Repair()` also: a null list becomes empty; entries with a blank path or ECU are dropped; one entry per path (ignoring case), the first kept; at most `MostTuneEcus`; a blank `LastEcu` becomes null.
- `public static class BuildFolders` in `BuildFolders.cs`:
  - `public static string DefaultRoot` = `%LOCALAPPDATA%\HondaRomEditor\builds` (`Environment.SpecialFolder.LocalApplicationData`).
  - `public static string NewFolder(string root)` = `Path.Combine(root, Guid.NewGuid().ToString("N"))`; not created (the builder creates it).
  - `public static void Delete(string folder)`: deletes it with everything in it; never throws (a file held open is left).
  - `public static int CleanUp(string root, DateTime olderThanUtc)`: deletes every sub-folder of `root` last written before `olderThanUtc`; returns how many went; never throws; a missing root gives 0.
- In `TuneContext.cs`:
  - `public delegate Task<BuildResult> BuildTune(RomBase romBase, Tune tune, string ecuId, string buildFolder, CancellationToken cancel);`
  - `public sealed record TuneContext(IReadOnlyList<RomBase> Bases, IReadOnlyList<EcuDef> Ecus, string BuildRoot)` with init properties `BuildTune? Build` (null when the assembler was not found), `IReadOnlyList<string> AssemblerPlaces` (default empty: where the assembler was looked for), `IReadOnlyList<ProjectException> Errors` (default empty: bases and ECU files that could not be read); `public static TuneContext None { get; }` = no bases, no ECUs, `BuildFolders.DefaultRoot`, no build; `public static BuildTune With(Rasm66kTool assembler)` = `(b, t, e, f, c) => TuneBuilder.BuildAsync(b, t, e, assembler, f, c)`.
- `public static TuneContext AppStartup.LoadTunes(string? programFolder = null)`: bases from `<folder>/bases`, ECUs from `<folder>/ecus` (folder defaults to `AppContext.BaseDirectory`), `Errors` both error lists, `Build = Rasm66kTool.Locate() is { } a ? TuneContext.With(a) : null`, `AssemblerPlaces = Rasm66kTool.Candidates()`, `BuildRoot = BuildFolders.DefaultRoot`.

- [ ] **Step 1:** Write the failing tests in `TuneSettingsTests.cs`: `TheEcuOfEachTuneIsRemembered` (`RememberEcu` then `SettingsFile.Save` and `Load` give the same `LastEcu` and `EcuFor`; the path is found in another case); `RememberingAnEcuPutsTheTuneFirstAndKeepsTheListShort` (201 tunes keep 200, the newest first, one entry per path); `ADamagedListOfEcusIsMended` (a settings file with `"TuneEcus": null`, then one with blank and repeated entries, read through `SettingsFile.Load`); `ANewBuildFolderIsInsideTheRootAndNotYetMade`; `OldBuildFoldersAreCleanedUpAndNewOnesKept` (`Directory.SetLastWriteTimeUtc`); `DeletingAFolderWithAFileInUseDoesNotThrow` (a file inside opened with `FileShare.None`); `TheProgramFindsItsBasesAndEcus` (`AppStartup.LoadTunes(Workspace.RepositoryRoot)` has the base `p28-230`, the ECUs `p28`, `p07-lean`, `p30`, `p72`, no errors, and `AssemblerPlaces` is not empty).
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** All tests pass; `dotnet format`; commit: "The ECU of each tune is remembered, and builds get a folder of their own".

### Task 3: The build queue

**Files:** create `src/HRE.App/TuneBuildQueue.cs`, `tests/HRE.Tests/TuneBuildQueueTests.cs`.

**Consumes:** `Tune`, `BuildResult`.

**Produces:**
- `public sealed record BuildJob(Tune Tune, string PickedEcuId, string BuildEcuId);`: the tune as it was when the build was asked for, the ECU picked in the window, and the ECU the build is for (the ECU the base was written for when the picked one cannot be built).
- `public sealed record BuildDone(BuildJob Job, BuildResult? Result, Exception? Failure);`: exactly one of `Result` and `Failure` is set.
- `public sealed class TuneBuildQueue : IDisposable`:
  - `public TuneBuildQueue(Func<BuildJob, CancellationToken, Task<BuildResult>> run, SynchronizationContext? context)`
  - `public bool IsBuilding { get; }`
  - `public event Action<BuildDone>? Finished;`
  - `public event Action? BusyChanged;`
  - `public void Request(BuildJob job);`
  - `public Task WhenIdle();`
  - `public void Dispose();`

The rules, which the class's doc comment states:
1. At most one job runs at a time. A job is started with `Task.Run`, so even the part of `run` before its first `await` is off the caller's thread.
2. `Request` while nothing runs starts the job. `Request` while a job runs makes the new job the pending one, replacing any pending job, which is dropped without running.
3. `IsBuilding` turns true in `Request` (on the caller's thread, which raises `BusyChanged` there when the queue was idle) and turns false only when a job ends with nothing pending.
4. When a job ends, one callback is posted to `context` (or run where the job ended when `context` is null). In it, in this order: the job is marked ended; if it is the latest job requested, `Finished` is raised with its result or its failure, otherwise the result is dropped; if a job is pending (a handler of `Finished` may have requested one), it starts; if nothing runs or is pending, `IsBuilding` turns false, `BusyChanged` is raised and `WhenIdle` tasks complete. So a `Request` from a `Finished` handler keeps the queue busy without `IsBuilding` flickering.
5. State is guarded by a lock; events are raised outside it.
6. An exception thrown by `run` is reported as `BuildDone.Failure`, never thrown. After `Dispose`, an `OperationCanceledException` from the cancelled run is dropped silently.
7. `Dispose` cancels the token of the running job, drops the pending one, raises nothing afterwards, and does not block. `Request` after `Dispose` throws `ObjectDisposedException`. `WhenIdle` after `Dispose` completes when the cancelled job has ended, so the caller may then delete the build folder.
8. `WhenIdle` completes at once when idle.

- [ ] **Step 1:** Write the failing tests, with `context: null` unless said, each job held by a `TaskCompletionSource` the test releases, and a timeout of 10 seconds on every wait: `OneJobRunsAndFinishes`; `JobsRunOneAtATime` (the most jobs inside `run` at once is 1); `ANewerRequestReplacesThePendingOne` (A held, then B, then C: A and C run, B never; `Finished` is raised once, for C); `TheResultOfAJobThatWasOvertakenIsDropped`; `AFailureIsReportedNotThrown`; `IsBuildingIsTrueFromTheRequestUntilTheLastJobEnds` (`BusyChanged` raised twice in all, also when a `Finished` handler requests another job); `DisposingCancelsTheRunningJobAndRaisesNothing` (the token seen by `run` is cancelled; no event after; `WhenIdle` completes; `Request` throws); `EventsArriveOnTheContext` (a small `SynchronizationContext` in the test that queues posted callbacks: nothing is raised until the test runs the queue, then `Finished` and `BusyChanged` run on the test's thread).
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run the queue tests 20 times in a row (`for ($i = 0; $i -lt 20; $i++) { dotnet test HondaRomEditor.slnx --no-build --filter TuneBuildQueueTests }`); none fails. Then the full suite. `dotnet format`; commit: "Builds run one at a time, away from the window, and only the newest is shown".

### Task 4: The tune session

**Files:** create `src/HRE.App/TuneSession.cs`, `tests/HRE.Tests/FakeTuneBuilds.cs`, `tests/HRE.Tests/TuneSessionTests.cs`.

**Consumes:** `TuneFile.Parse`, `TuneFile.Render`, `TuneFile.FormatVersionOf`, `TuneFile.FormatVersion`, `RomBases.Find`, `RomBase.AgeOf`, `RomBase.WrittenFor`, `EcuFits.Of`, `EcuDef`, `OverlayOps.Sorted`, `OverlayOps.Track`, `RomDocument` (with `IsReadOnly`), `Checksum.Fix(RomImage)`, `SaveResult` and `SaveProblem` (in `RomSession.cs`, reused unchanged), `RomSession.BackupSuffix`, `AppSettings.EcuFor`, `RememberEcu`, `LastEcu`, `TuneContext`, `BuildFolders`, `TuneBuildQueue`, `BuildJob`, `BuildDone`.

**Produces** (all in `TuneSession.cs`, namespace `HRE.App`):
- `public enum TuneOpenProblem { NotFound, IsFolder, InUse, Denied, BadName, Unreadable, NotATune, NewerFormat, Damaged, UnknownBase, NewerBase }`
- `public abstract record TuneOpenResult` with `sealed record Opened(TuneSession Session)` and `sealed record Refused(TuneOpenProblem Problem, string Path, string? Detail = null, string? SystemMessage = null, string? BaseId = null, string? BaseName = null)`; `Refused.FileName` as in `OpenResult.Refused`. `Detail` is the library's message (for the technical section only).
- `public enum ExportProblem { CannotBuild, NotReady, InUse, Denied, BadName, Unwritable }`
- `public abstract record ExportResult` with `sealed record Written(string Path, string EcuId)` and `sealed record Refused(ExportProblem Problem, string Path, string? SystemMessage = null)` with `FileName`.
- `public sealed record EcuChoice(EcuDef Ecu, FitState State);` (Task 5 gives it its text.)
- `public sealed class TuneView { public required BuildJob Job { get; init; } public required BuildResult Result { get; init; } public RomDocument? Document { get; init; } public IReadOnlyList<ParamDef> Defs => Document is null ? [] : Result.Defs; public string EcuId => Job.BuildEcuId; }`: one build on screen. `Document` is null when the result has no image.
- `public sealed class TuneSession : IDisposable` with:
  - `public const long LargestFile = 4 << 20;` (a larger file is not read: it is not a tune).
  - `public static TuneOpenResult Open(string path, TuneContext context, AppSettings settings)`
  - `public static TuneSession New(RomBase romBase, TuneContext context, AppSettings settings)`
  - `public string? Path { get; }` (null until a new tune is saved), `public string FileName` (the file's name, or `"New tune"`), `public RomBase Base`, `public TuneContext Context`
  - `public Tune Saved { get; }`, `public Tune Current { get; }`, `public bool IsDirty => !Current.Equals(Saved)`
  - `public BaseAge Age { get; }` (from opening; `Same` after a save)
  - `public bool FirstEcuChoice { get; }` (no ECU had ever been picked; false after the first `PickEcu`)
  - `public string EcuId { get; }`, `public EcuDef Ecu`, `public EcuFit Fit => EcuFits.Of(Base, Ecu)`, `public EcuDef BuildEcu` (the ECU of the build asked for: `Ecu` when the base lists it, else the ECU the base was written for), `public IReadOnlyList<EcuChoice> Choices`
  - `public string BuildFolder { get; }` (`BuildFolders.NewFolder(context.BuildRoot)`), `public bool CanBuild => Context.Build is not null`, `public bool IsBuilding`, `public TuneView? Shown { get; }`, `public Exception? BuildFailure { get; }`
  - `public int ChecksumAt => Base.Manifest.RomSize - 1;`
  - `public string ExportName`: `<stem>-<EcuId>.bin`, the stem being the tune file's name without extension, or `tune` for a new tune.
  - events `ShownChanged`, `BuildingChanged`, `TuneChanged`, `EcuChanged` (all `Action`)
  - `public void PickEcu(string ecuId)`, `public void SetFeature(string key, bool on)`, `public void SetOption(string key, string choice)`, `public SaveResult Save(string path)`, `public ExportResult Export(string path)`, `public Task WhenIdle()`, `public void Dispose()`

Behaviour, which the tests pin:
- **Open**, in this order: full path (`BadName` on a path Windows refuses); a folder is `IsFolder`; a missing file `NotFound`; a file over `LargestFile` is `NotATune` without being read; reading classified as `RomSession.Open` does (`Denied`, `InUse` for HResults `0x80070020` and `0x80070021`, otherwise `Unreadable` with the system message; copy the two constants privately, `RomSession` stays untouched). Then `TuneFile.Parse`; on `HreFormatException e`: `FormatVersionOf(text)` null is `NotATune`, above `TuneFile.FormatVersion` is `NewerFormat`, otherwise `Damaged`; `Detail = e.Message` in each case. Then the base: `RomBases.Find(context.Bases, tune.Base)` null is `UnknownBase` (`BaseId = tune.Base`); `AgeOf` `Newer` is `NewerBase` (`BaseId`, `BaseName = Manifest.Name`). Only then is a session made.
- **The ECU at start:** `settings.EcuFor(path)`, else `settings.LastEcu`, else the ECU the base was written for; an id that is not among `Choices` falls through to the next. `FirstEcuChoice` is true when neither `EcuFor(path)` nor `LastEcu` gave one. When it is false, `settings.RememberEcu(path, EcuId)` is called at once. `New` does the same without a path.
- **`Choices`:** the base's ECUs in the order of its `[[ecus]]`, each with its `EcuDef` from `context.Ecus` (or, when there is none, `new EcuDef(id, id, "", false, null, [], [])`), then every other ECU of `context.Ecus` by `Name`, ignoring case. `State = EcuFits.Of(Base, ecu).State`.
- **`Saved` and `Current`** start equal: the tune read, with `Overlay = OverlayOps.Sorted(tune.Overlay)`. `New` starts them as `new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version }`.
- **Building:** the session owns a `TuneBuildQueue` made with `SynchronizationContext.Current` and the run `(job, cancel) => context.Build!(Base, job.Tune, job.BuildEcuId, BuildFolder, cancel)`. When `CanBuild`, `Open` and `New` request a build of `Current` for `EcuId`. `IsBuilding` mirrors the queue, and `BuildingChanged` is raised with its `BusyChanged`.
- **A build ends** (`Finished`): if `job.BuildEcuId` is not the build ECU of the current `EcuId`, or `job.Tune` differs from `Current` in anything that changes the ROM (base, features, options, edits; notes and `BaseVersion` do not count), the result is dropped and `Current` is requested again; `Shown` stays. Otherwise: a `Failure` sets `BuildFailure` and `Shown = null`; a result sets `BuildFailure = null` and `Shown = new TuneView { Job, Result, Document = image is null ? null : new RomDocument(image, Current.Notes) { IsReadOnly = Fit.State == FitState.CannotBuild } }`. The session unsubscribes from the old document, subscribes to the new one's `Changed` and `NotesChanged` (before raising anything, so it is always the first handler), then raises `ShownChanged`.
- **An edit:** on the document's `Changed`, `Current = Current with { Overlay = OverlayOps.Track(Current.Overlay, Shown.Result.Assembled!, Shown.Document.Image, Shown.Result.Defs, Shown.Result.Map!, ChecksumAt) }`, then `TuneChanged`. On `NotesChanged`, `Current = Current with { Notes = document.Notes.ReplaceLineEndings("\n") }`, then `TuneChanged`.
- **`PickEcu(id)`:** an id not among `Choices` throws `ArgumentException`. Sets `EcuId`, `FirstEcuChoice = false`, `settings.RememberEcu(Path, id)`, raises `EcuChanged`, and when `CanBuild` requests `Current` for the build ECU of `id`. It never changes `Current` or `Saved`. The same id again does nothing.
- **`SetFeature(key, on)` / `SetOption(key, choice)`:** a key the base does not declare, or a choice its option does not offer, throws `ArgumentException`. When `Saved` names the key, the key is set; when it does not and the value is the base's default, the key is removed; otherwise it is set. Raises `TuneChanged` and requests a build when `CanBuild` and the tune changed.
- **`Save(path)`:** `BadName` and a folder as in `RomSession.Save`. Writes `Current with { BaseVersion = Base.Manifest.Version, Notes = Current.Notes.ReplaceLineEndings("\n"), Overlay = OverlayOps.Sorted(Current.Overlay) }` as `TuneFile.Render` text, UTF-8 without a byte order mark, to `<full>.tmp`; when the file exists, `File.Replace(tmp, full, backup, ignoreMetadataErrors: true)` with `backup = full + RomSession.BackupSuffix` when no such file exists yet, else null; otherwise `File.Move`. Failures classified exactly as `RomSession.Save` does (`Denied`, `InUse`, `Unwritable`; the temporary file deleted). On success: `Path = full`, `Saved = Current = written`, `Age = Same`, `settings.RememberEcu(full, EcuId)` unless `FirstEcuChoice`, `TuneChanged`; returns `new SaveResult.Saved(full, backup, ChecksumCorrected: false)`.
- **`Export(path)`:** `Fit.State == CannotBuild` is `Refused(CannotBuild)`; building, no `Shown`, no `Shown.Document`, or `Shown.EcuId != EcuId` is `Refused(NotReady)`. Otherwise writes `Checksum.Fix(Shown.Document.Image).Bytes` to `<full>.tmp` and moves it over the file (`overwrite: true`, no copy kept); failures classified as for `Save`. Returns `Written(full, EcuId)`.
- **`Dispose`:** disposes the queue, unsubscribes from the document, then after the queue's `WhenIdle` deletes `BuildFolder` with `BuildFolders.Delete` (not awaited). `WhenIdle()` returns the queue's.

`tests/HRE.Tests/FakeTuneBuilds.cs`: `internal static class FakeTuneBuilds` and `internal sealed class BuildGate`, used again by Tasks 5 to 7:
- `FakeTuneBuilds.MiniBase`: `RomBase.Open` of `tests/fixtures/minibase`, found as `TuneBuildTests` finds it (id `minibase`, version 2, ECUs `a` = 0 and `b` = 1, `b` with the open point "One input is not read yet."; feature `FEATURE_X` "Feature X", on by default; option `DATALOG_PROTOCOL` "Datalog protocol", default `stock`, choices `stock` 0, `second` 1, `third` 2).
- `FakeTuneBuilds.Ecus`: `a` = `EcuDef("a", "Board A", "The board of the tests.", false, null, [], [])`; `b` = `EcuDef("b", "Board B", "Another board.", true, "a bench in the tests", ["Pin 9 is not used."], [])`; `c` = `EcuDef("c", "Board C", "A board the program has no build for.", false, null, [], ["Its starter is read elsewhere."])`.
- `FakeTuneBuilds.Context(string buildRoot, BuildGate? gate = null)`: `new TuneContext([MiniBase], Ecus, buildRoot) { Build = Build(gate), AssemblerPlaces = ["C:\\nowhere\\rasm66k.exe"] }`.
- `FakeTuneBuilds.Build(BuildGate? gate)`: a `BuildTune` that keeps the contract of `TuneBuilder.BuildAsync` without the assembler: it throws `ArgumentException` for an ECU the base does not list and `HreFormatException` for an option choice the base does not offer; creates the build folder and writes the image there as `minibase.bin`; waits on the gate when one is given (honouring the token). The assembled image is 0x8000 bytes of `0xFF` with, in a `SymbolMap` of the same size: `tbl_fuel` at 0x200 (six bytes 0x40 to 0x45), `tbl_fuel_rpm` at 0x210 (0x10, 0x20), `tbl_fuel_map` at 0x218 (0x30, 0x40, 0x50), `rev_limit` at 0x220 (two bytes 0x1F, 0x40), `ecu_byte` at 0x120 (0x11 for `a`, 0x22 for `b`), `feature_byte` at 0x130 (1 when `FEATURE_X` is on, else 0), `option_byte` at 0x131 (the chosen value of `DATALOG_PROTOCOL`). `Defs` = `ParamDefinitions.Resolve(MiniBase.Definitions, map).Defs`; `Problems` = `TuneBuilder.LackingSettings(manifest, tune)`; the overlay is applied with `OverlayOps.Apply` and the checksum fixed with `Checksum.Fix`; an `OverlayException` gives a result with `Assembled` and no `Image`, its message added to `Problems`. Tests assert on bytes, not on shown values.
- `BuildGate`: `Hold()`, `Release()`, `int Started` (builds that reached the gate), and an internal wait used by `Build`.
- `FakeTuneBuilds.WriteTune(string folder, string name, string text)` writes a `.hre` and returns its path.

- [ ] **Step 1:** Write the failing tests in `TuneSessionTests.cs` (each in a temporary folder deleted afterwards; `SynchronizationContext.Current` is null in these tests, so build results are taken in on the thread pool: wait for `WhenIdle()` before looking):
  - `ATuneOpensOnTheEcuItWasLastUsedWith`; `AnUnseenTuneOpensOnTheLastEcuUsed`; `TheVeryFirstTuneAsksForTheEcuAndIsBuiltForTheFirstOneMeanwhile` (`FirstEcuChoice`, `EcuId == "a"`, `LastEcu` still null; after `PickEcu("b")` it is `"b"` and `FirstEcuChoice` is false); `AnEcuThatNoLongerExistsFallsBackToTheLastUsed`.
  - `OpeningRefusesEachKindOfFileWithItsReason`: missing, a folder, a text that is not TOML, a binary file, `hre = 2`, two edits of one byte (`Damaged`), `base = "nope"` (`UnknownBase`, `BaseId == "nope"`), `base_version = 3` (`NewerBase`), a file held with `FileShare.None` (`InUse`). Nothing is built for any of them (`gate.Started == 0`).
  - `ATuneFromAnOlderBaseOpensAndTakesTheNewVersionWhenSaved` (`base_version = 1` on minibase version 2: `Age == Older`, not dirty; saved file has `base_version = 2`).
  - `TheListOfEcusPutsTheProgramsOwnFirst` (`Choices` are a, b, c with states Fits, FitsWithOpenPoints, CannotBuild).
  - `PickingAnEcuRebuildsAndDoesNotMakeTheTuneUnsaved` (byte 0x120 goes from 0x11 to 0x22; `IsDirty` false).
  - `PickingAnotherEcuAndBackGivesTheFirstImageAndLeavesTheFileAsItWas` (with one edit in the file: the image after a, b, a equals the first byte for byte; the file's bytes are unchanged; never dirty).
  - `AnEcuTheBaseCannotBuildShowsTheTuneReadOnlyAsBuiltForTheFirstEcu` (`PickEcu("c")`: `Shown.EcuId == "a"`, `Shown.Document.IsReadOnly`, `Fit.State == CannotBuild`).
  - `AnEditInTheTableBecomesAnEditOfTheTune` (`Shown.Document.Apply` of one cell of `tbl_fuel`: `Current.Overlay` holds `("tbl_fuel", offset, value)`, dirty, `TuneChanged` raised once).
  - `UndoingEveryEditLeavesTheTuneAsItWasSaved` (a file whose two edits are written in reverse order; change a third cell, undo: not dirty).
  - `AnEditMadeWhileTheRomIsBuiltIsKept` (gate held; `PickEcu("b")`; edit a cell in the document still shown; release: `Current` has the edit, a second build ran, `Shown` is for `b` and its image has the edit).
  - `SwitchingAFeatureRebuildsAndMarksTheTuneUnsaved` (byte 0x130 goes to 0); `SwitchingAFeatureBackLeavesTheTuneAsItWas` (not dirty, `Current.Equals(Saved)`); `ChoosingAnOptionRebuilds` (byte 0x131 is 2 for `third`); `ASettingTheProgramDoesNotHaveIsRefused`.
  - `NotesTypedWithWindowsLineEndingsAreSavedWithPlainOnes`.
  - `SavingWritesTheTuneAndKeepsTheFirstCopy` (the `.hre.bak` holds the file as it was; a second save leaves it; the saved text reads back to `Saved`); `ANewTuneIsSavedUnderTheNameGiven` (`Path` and `FileName` change; no `.bak`); `SavingToAFileInUseSaysSoAndKeepsTheChanges`.
  - `ExportWritesTheRomForThePickedEcuUnderItsName` (`ExportName == "mytune-b.bin"`; the file is `Checksum.Fix` of the document's image, 0x8000 bytes, with byte 0x120 = 0x22); `ExportIsRefusedForAnEcuThatCannotBeBuilt`; `ExportIsRefusedWhileTheRomIsBuilt` (gate held after a switch); `ExportToAFileInUseSaysSo`.
  - `WithoutTheAssemblerTheTuneOpensButIsNotBuilt` (`Build = null`: opened, `CanBuild` false, `Shown` null, `IsBuilding` false).
  - `ABuildThatThrowsIsToldAndShowsNoTables` (a `BuildTune` that throws `BuildToolException`: `BuildFailure` set, `Shown` null).
  - `ClosingStopsTheBuildAndRemovesTheBuildFolder` (gate held; `Dispose`; the token is cancelled; after `WhenIdle` and a short wait the folder is gone).
  - `[AssemblerFact] TheMiniBaseTuneIsBuiltAndExportedAsTheLibraryBuildsIt`: a context with `Build = TuneContext.With(Tools.Assembler!)` and real ECU defs for `a` and `b`; a tune with one edit of `tbl_fuel`; pick `b`; export; the file equals the image of `TuneBuilder.BuildAsync` for the same tune and ECU in another folder.
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run `TuneSessionTests` 10 times in a row; none fails. Full suite passes. `dotnet format`; commit: "A tune session: open, edit, build for the ECU, save and export, without the window".

### Task 5: Pages for a tune

**Files:** modify `src/HRE.App/Details.cs` (`public static partial class Details`, `PageCommand`, `PageBlock`, `ReportUrl`, `EarlyVersion`, `Start`), `PageView.cs`, `ParamTree.cs`, `TuneSession.cs` (only `EcuChoice.ToString`); create `src/HRE.App/Details.Tunes.cs`, `tests/HRE.Tests/TuneDetailsTests.cs`.

**Consumes:** `TuneSession` and its members (Task 4), `TuneOpenResult.Refused`, `ExportResult.Refused`, `EcuFit`, `FitState`, `EcuDef`, `TuneBuilder.LackingSettings`, `Rasm66kTool`'s `BuildToolException`, `Details.NotesSummary`, `ParamTree.Build`, `FakeTuneBuilds` (tests).

**Produces:**
- `PageCommand` gains `NewTune` and `ExportRom`.
- `public const string Details.ReportUrl = "https://github.com/VIRUXE/honda-rom-editor/issues";` (`MainForm.ReportUrl` is changed to use it in Task 6).
- `PageBlock.Notes(RomDocument Document, string? SideFile, bool Beside)`: a null `SideFile` means the notes live in the tune; `PageView` then shows no "Keep the notes in a separate file" box and no text about it. `Details.Notes` for a ROM is unchanged.
- `PageBlock.Feature(string Key, string Label, string Doc, bool On, bool Enabled)` and `PageBlock.Choice(string Key, string Label, string Doc, IReadOnlyList<ChoiceDef> Choices, string Chosen, bool Enabled)`.
- `ListPage` becomes `{ Notes, Features }`.
- `PageView`: `event Action<string, bool>? FeatureSwitched` (key, on), `event Action<string, string>? OptionChosen` (key, choice name), `public bool FocusNamed(string accessibleName)` (gives the focus to the control of the page with that accessible name; false when none). A `Feature` block is a `ThemedCheckBox` (`Text` and `AccessibleName` = label, `AccessibleDescription` = doc, `Checked`, `Enabled`), its doc under it in `DarkTheme.TextDim`; only a change made by the user raises `FeatureSwitched`. A `Choice` block is its label as a heading, then a `Panel` (`AccessibleRole.Grouping`, `AccessibleName` = label) of `ThemedRadioButton`s laid out as the fuel views are (`Text` = choice label, `AccessibleDescription` = choice doc, checked when its name is `Chosen`, `Enabled`), its doc under it; checking one raises `OptionChosen`. Both keep the reading column, tab order and sizes from the font, as the other blocks.
- `EcuChoice.ToString()` returns `Details.EcuItem(Ecu, State)`.
- `Details.Start(packs, packErrors, recentFiles, TuneContext? tunes = null)`.
- In `Details.Tunes.cs` (all `public static`): `string FitWords(FitState)`, `const string Untested`, `string EcuItem(EcuDef, FitState)`, `string FitLine(EcuFit, EcuDef)`, `Severity FitSeverity(FitState)`, `DetailPage Tune(TuneSession)`, `DetailPage TuneNotes(TuneSession)`, `DetailPage Features(TuneSession)`, `PageBlock.Notice ReadOnlyNotice(TuneSession)`, `IReadOnlyList<PageBlock> Problem(TuneOpenResult.Refused refused, bool offerOpen = true)`, `IReadOnlyList<PageBlock> Problem(ExportResult.Refused refused, TuneSession session)`.

The words, exactly ("{ecu}" is `Ecu.Name`, "{built}" the name of the ECU of `Shown`, or of `BuildEcu` while nothing is shown, "{written}" the name of the ECU the base was written for, "{program}" `Base.Manifest.Name`):
- `FitWords`: `Fits`; `Fits, with open points`; `Cannot be built yet`. `Untested` = `Not run on a real engine computer yet`. `EcuItem` = `"{Name} - {FitWords}"`, followed by `". Not run on a real engine computer yet."` when the ECU is not tested (so `"Board A - Fits. Not run on a real engine computer yet."`, `"Board B - Fits, with open points"`). `FitLine` = `FitWords`, followed by `". Not run on a real engine computer yet."` when not tested. `FitSeverity`: `Good`, `Warning`, `Problem`.
- `Start`: the first `Actions` block holds "Open a file..." (primary) and, when `tunes` has a base, "Start a new tune" (`NewTune`). The "New here?" section gains the row "A tune is a .hre file that keeps your changes apart from the ECU. Honda ROM Editor builds its ROM for the ECU you pick." When `tunes.Errors` is not empty: a warning notice, heading "1 tune program or ECU file could not be loaded" or "{n} tune programs or ECU files could not be loaded", body "Tunes made on it, or that ECU, cannot be used. Everything else works as usual.", then a technical section "Files that could not be loaded" with each message. `EarlyVersion` = "It opens ROM files and tunes, lets you change their tables and settings, saves ROM files with the checksum corrected, and builds the ROM of a tune for the ECU you pick. It cannot log the engine or work with an emulator yet."
- `Tune(s)`: title `s.FileName`, subtitle "Tune made on the {program} program". Blocks in this order, each only when its condition holds:
  1. `!s.CanBuild`: notice Problem "The ROM of this tune cannot be built on this computer" / "Honda ROM Editor needs the program rasm66k to build it, and did not find it. Put rasm66k.exe in the folder of Honda ROM Editor, then open the tune again."; paragraph "Until then the tune is shown as it is written, and cannot be changed."; technical section "Where rasm66k was looked for", one bare row per `Context.AssemblerPlaces`.
  2. `s.BuildFailure` set: notice Problem "The ROM for the {ecu} could not be built", body by the exception: `BuildToolException` "The rasm66k program stopped without building it. The reason is under the technical details; your tune was not changed."; `HreFormatException` "The tune sets {option label} to \"{choice}\", which this program does not offer. Pick one of its choices under Features." (the first option of `Current` whose choice the base does not offer; when none is found, the `BuildToolException` text); `IOException` or `UnauthorizedAccessException` "Windows did not let Honda ROM Editor write in its folder for builds. The reason is under the technical details; your tune was not changed."; anything else "Something went wrong while it was built. The reason is under the technical details; your tune was not changed.". Then actions "Report a problem" (`OpenLink`, `ReportUrl`); technical section "What went wrong" with the exception's message.
  3. `Shown` has no document and `Result.Assembled` is null: notice Problem "The program of this tune could not be built" / "The program that comes with Honda ROM Editor did not build. This is a fault in Honda ROM Editor; please report it with the technical details."; actions "Report a problem"; technical section "What the assembler said", one row per diagnostic.
  4. `Shown` has no document and `Result.Assembled` is set: notice Problem "Some changed values of this tune do not fit this program" / "They point at places the program does not have, so the ROM was not built. Your tune was not changed; the values are listed under the technical details."
  5. `s.IsBuilding`: notice Info "Building the ROM for the {BuildEcu.Name}" / "The tables appear in the list when it is ready." when nothing is shown, else "The tables stay as they were until it is ready."
  6. `s.FirstEcuChoice`: notice Info "Which ECU will this tune go into?" / "It is built for the {written} for now. Pick the ECU at the top of the window; you can change it at any time."
  7. `s.Age == Older`: notice Info "Made on an older version of the {program} program" / "It is built on version {Manifest.Version}, the one this version of Honda ROM Editor has. The tune takes that version when you save it."
  8. Always: notice by `FitSeverity`: Fits "Fits the {ecu}" / "The program builds for this ECU and nothing is left open."; FitsWithOpenPoints "Fits the {ecu}, with open points" / "The program builds for this ECU, but some things are not handled yet. Each is listed under This tune on this ECU."; CannotBuild "Cannot be built for the {ecu} yet" / "The program has no build for this ECU yet, so no ROM is exported for it. The tune is shown as built for the {written}, and cannot be changed while this ECU is picked."
  9. Always: section "This tune on this ECU": rows ("ECU", {ecu}), ("State", `FitWords`), ("Tested", tested ? "Run on a real engine computer by {TestedBy}" : `Untested`), ("How to recognise it", `Doc`) when the doc is not empty.
  10. Points (not for Fits): section "Open points" (FitsWithOpenPoints) or "What is known to differ on this board" (CannotBuild), one bare row per point.
  11. ECU notices: section "Good to know about the {ecu}", one bare row each.
  12. `TuneBuilder.LackingSettings(manifest, Current)` not empty: section "Settings this program does not have", one bare row each, then the bare row "They stay in the tune, unused, and are kept when it is saved."
  13. Always: section "About this tune": ("Made on", "{program}, version {Manifest.Version}"), ("Built for", {built} or "Not built yet"), ("Features", "{on} of {count} switched on") when the base has features, ("Changed values", "None yet" / "1 value" / "{n} values"), ("Notes", `NotesSummary(Current.Notes)`; when there is no Notes page, "None" for empty notes).
  14. No document on screen and notes not empty: section "Notes" with the notes as one bare row.
  15. A document on screen: section "What is in this tune", as "What is in this file" on a ROM's page.
  16. `Shown.Result.Problems` other than the lacking settings: technical section "Other things the build reported".
  17. Technical section "Technical details": ("File", `Path` or "Not saved yet"), ("Program folder", `Base.Root`), ("Program version", version), ("ECU id", `EcuId`), ("ECU number in the program", the base's value for `EcuId`, or "None: the program has no build for it"), ("Build folder", `BuildFolder`), ("SHA-256", of the image on screen) when there is one.
- `TuneNotes(s)`: title "Notes", subtitle "Kept in {FileName}", one `Notes` block on `Shown.Document` with `SideFile` null.
- `Features(s)`: title "Features", subtitle "What the {program} program does in this tune". Paragraph "Each one changes the program that is built into the ROM. Switching one builds the ROM again, and is a change to the tune that you save." When `!s.CanBuild`: paragraph "They cannot be switched while the ROM cannot be built on this computer." Then one `Feature` per feature of the base (`On` = `Current`'s value or the default; `Enabled = s.CanBuild`), one `Choice` per option (`Chosen` = `Current`'s or the default). A base with neither: paragraph "This program has nothing to switch." Then the "Settings this program does not have" section as in `Tune`.
- `ReadOnlyNotice(s)`: notice Info "Read only while the {ecu} is picked" / "This tune cannot be built for the {ecu} yet, so its tables are shown as built for the {written} and cannot be changed. Pick an ECU it fits to change them."
- `Problem(TuneOpenResult.Refused, offerOpen)`: heading / body by problem ({name} = `refused.FileName`):
  - NotFound "{name} is no longer there" / "It may have been moved, renamed or deleted."
  - IsFolder "{name} is a folder, not a file" / "Choose the tune file inside it."
  - InUse "Another program is using {name}" / "Close it there, then try again."
  - Denied "Windows did not let this program read {name}" / "Check that you are allowed to open it."
  - BadName "That is not a file name Windows accepts" / "Choose the file with File > Open."
  - Unreadable "{name} could not be read" / "Windows gave the reason shown under the technical details."
  - NotATune "{name} is not a tune" / "A tune is a text file made by Honda ROM Editor, and this one could not be read as one. The file was not changed."
  - NewerFormat "{name} was made by a newer version of Honda ROM Editor" / "Update the program to open it. The file was not changed."
  - Damaged "{name} holds something this version does not understand" / "Part of it is not written the way a tune is; the reason is under the technical details. The file was not changed."
  - UnknownBase "This version does not have the program {name} is made on" / "The tune is made on {BaseId}, which this version does not include. Update Honda ROM Editor to open it. The file was not changed."
  - NewerBase "{name} was made on a newer version of the {BaseName} program" / "This version of Honda ROM Editor has an older one. Update the program to open it. The file was not changed."
  Actions as for a ROM: "Choose another file..." (`OpenFile`, primary) when `offerOpen`, then "Dismiss". Technical section "About the file that was not opened": ("File", path), ("Reason", `Detail`), ("Windows said", `SystemMessage`), ("Program it is made on", `BaseId`), each when set.
- `Problem(ExportResult.Refused, s)` ({name} = `refused.FileName`, {ecu} = `s.Ecu.Name`):
  - CannotBuild: notice Problem "Cannot be built for the {ecu} yet" / "The program has no build for this ECU yet, so no ROM is exported for it. What is known to differ on that board is on the first page of the tune."; actions "Dismiss".
  - NotReady: notice Warning "The ROM of this tune is not ready" / "It is still being built, or it could not be built. The first page of the tune says which."; actions "Dismiss".
  - InUse "Another program is using {name}" / "Close it there and export again, or choose another name."; Denied "Windows did not let this program write {name}" / "The file may be read-only, or in a folder you cannot change. Export under another name or in another folder."; BadName "That is not a file name Windows accepts" / "Choose another name."; Unwritable "{name} could not be written" / "Windows gave the reason shown under the technical details. Try another name or another folder." These four: notice Problem; actions "Export again..." (`ExportRom`, primary), "Dismiss"; technical section "About the file that was not written": ("File", path), ("Windows said", message).

- [ ] **Step 1:** Write the failing tests in `TuneDetailsTests.cs`, building sessions with `FakeTuneBuilds` (waiting for `WhenIdle`):
  - `EachFitStateIsSaidOnTheFirstPage` (ECUs a, b, c: the notice heading and severity, the "State" row, the open point of `b`, the "differs" row of `c`).
  - `AnEcuNotRunOnRealHardwareSaysSoWhereverItIsNamed` (`EcuItem` and `FitLine` of `a` end with "Not run on a real engine computer yet."; the "Tested" row of `a`; `b`'s say who tested it).
  - `TheNoticesOfTheEcuAreOnTheFirstPage` (`b`'s "Pin 9 is not used.").
  - `SettingsTheProgramDoesNotHaveAreListedNotHidden`.
  - `TheFirstPageAsksForTheEcuTheVeryFirstTime`; `ATuneFromAnOlderProgramSaysSo`; `WhileBuildingThePageSaysSo` (gate held).
  - `WithoutTheAssemblerThePageSaysWhereItWasLookedFor` (the places only in the technical section).
  - `ABuildThatThrowsIsToldInPlainWordsWithAWayOn`.
  - `TheFeaturesPageListsEveryFeatureAndOption` (minibase: one `Feature` "Feature X" on, one `Choice` "Datalog protocol" on "stock"; all `Enabled` false without the assembler).
  - `EveryRefusalToOpenATuneIsToldInPlainWordsWithAWayOn` and `EveryRefusalToExportIsToldInPlainWordsWithAWayOn` (as `EveryProblemIsToldInPlainWordsWithAWayOn`: severity, no "0x", no system words outside the technical section, no "error|invalid|failed|exception", first action and last action as specified; the CannotBuild refusal's heading equals the first page's CannotBuild heading).
  - `TheWindowsWordsAreKeptOnTunePages` (the plain text, outside technical sections and leaving out the labels and docs the base itself gives (the minibase's option doc says "assembled"; the shipped base's texts are Task 8's), of every page above holds none of "overlay", "manifest", "define", "symbol", "base program", "assemble").
  - `TheStartPageOffersANewTuneOnlyWhenThereIsAProgram`.
  - `PageView` tests, on the UI thread: `AFeatureIsACheckBoxThatSaysWhatItDoes` (name, description, `FeatureSwitched` raised once on a click, not when the page is built); `AnOptionIsAGroupOfChoices` (`OptionChosen` with the choice's name); `SwitchesThatCannotBeUsedAreShownDisabled`; `NotesKeptInATuneOfferNoSeparateFile` (no `NotesPlace`); `TheFocusCanBePutBackOnAControlByItsName`.
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement. `Details.Notes`, `Details.Rom`, `Details.Param` and the existing blocks of `PageView` behave as before.
- [ ] **Step 4:** All tests pass; `dotnet format`; commit: "Pages for a tune: how it fits the ECU, its features, its notes, and every refusal in plain words".

### Task 6: The window: open, new, save, export

**Files:** modify `src/HRE.App/MainForm.cs`, `MainForm.Designer.cs`, `Program.cs`, `tools/HRE.Shots/Program.cs`; create `tests/HRE.Tests/TuneWindowTests.cs`.

**Consumes:** everything of Tasks 2, 4 and 5: `TuneContext`, `AppStartup.LoadTunes`, `BuildFolders.CleanUp`, `TuneSession` (`Open`, `New`, `Save`, `Export`, `Shown`, `IsDirty`, `CanBuild`, `IsBuilding`, `FileName`, `Path`, `Fit`, `Ecu`, `ExportName`, events, `SetFeature`, `SetOption`, `Dispose`), `TuneOpenResult`, `ExportResult`, `Details.Tune`, `TuneNotes`, `Features`, `ReadOnlyNotice`, both new `Problem` overloads, `Details.Start(..., tunes)`, `Details.ReportUrl`, `PageCommand.NewTune`, `ExportRom`, `ListPage.Features`, `PageView.FeatureSwitched`, `OptionChosen`, `FocusNamed`.

**Produces:**
- `public MainForm(IReadOnlyList<DefinitionPack> packs, IReadOnlyList<ProjectException> packErrors, AppSettings settings, TuneContext? tunes = null)`; null means `TuneContext.None`. Existing callers compile unchanged.
- `public TuneSession? CurrentTune { get; private set; }`. At most one of `Session` and `CurrentTune` is set.
- `public void OpenFile(string path)`: a path ending in `.hre` (ignoring case) goes to `OpenTune`, any other to `OpenRom`, which keeps its behaviour. Drag and drop, the recent files (menu and page) and `Program.Main` call `OpenFile`.
- `public void OpenTune(string path)`, `public void NewTune()`, `public bool ExportRom()` (asks for the file), `internal bool ExportTo(string path)`, `internal bool IsBuilding => CurrentTune?.IsBuilding == true`.
- Designer, in the File menu, in this order: `newTuneItem` ("&New tune", Ctrl+N, description "Start a tune on the program that comes with Honda ROM Editor, with nothing changed"), `openItem` (description now "Choose a tune or a ROM file to open"), `recentMenu`, `closeItem`, separator, `saveItem` (description now "Save the changes to the file that is open"), `saveAsItem` (description now "Save as another file, and go on working in that one"), `exportItem` ("&Export ROM...", Ctrl+Shift+E, description "Write the ROM of this tune for the ECU that is picked, to put on a chip"), separator, `exitItem`. Click handlers as the existing ones.
- `Program.Main`: `BuildFolders.CleanUp(BuildFolders.DefaultRoot, DateTime.UtcNow.AddDays(-1))` before the window; `new MainForm(packs, errors, settings, AppStartup.LoadTunes())`; `form.OpenFile(path)` for a path on the command line.

What the window does:
- **Open dialog:** title "Open a tune or a ROM file", filter `Tunes and ROM files (*.hre;*.bin)|*.hre;*.bin|Tunes (*.hre)|*.hre|ROM files (*.bin)|*.bin|All files (*.*)|*.*`, same `ClientGuid`. `PageCommand.OpenFile` uses it.
- **`OpenTune(path)`:** `TuneSession.Open(path, tunes, settings)`. Refused: as a refused ROM (`settings.Forget` for `NotFound`; problem = `Details.Problem(refused, offerOpen: Session is not null || CurrentTune is not null)`; page shown and focused; announced). Opened: `LeaveRom()` (which now covers a tune, below); if refused by the user, the new session is disposed and nothing changes; otherwise the old tune is dropped (`DropTune()`: unsubscribe, `Dispose`, null), `Session = null`, `CurrentTune` = the new one, its events subscribed, `settings.Remember(path)`, `ShowSession()`, announce "Opened {FileName}. Building the ROM for the {BuildEcu.Name}." (without the assembler: "Opened {FileName}. The ROM cannot be built on this computer.").
- **`NewTune()`:** off (menu item disabled, page button absent) when `tunes.Bases` is empty. `LeaveRom()`, drop the open file, `TuneSession.New(tunes.Bases[0], tunes, settings)`, show it, announce "New tune on the {program} program. Building the ROM for the {BuildEcu.Name}." `PageCommand.NewTune` calls it.
- **`OpenRom` (the `.bin` path):** after `LeaveRom()` returns true, `DropTune()`. Nothing else in it changes.
- **`LeaveRom()`:** a tune that `IsDirty` asks `AskAboutChanges(FileName)` as a ROM does; Save means `Save()`.
- **Save:** a tune with a `Path` saves there through `SaveTo`; a new tune goes to Save as. Save as for a tune: title "Save the tune as", filter `Tunes (*.hre)|*.hre|All files (*.*)|*.*`, `DefaultExt = "hre"`, file name `FileName` or `tune.hre` for a new tune, `ClientGuid` `6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e03`. `SaveTo(path)` with a tune calls `CurrentTune.Save(path)` and handles the result exactly as for a ROM (recent files, `Saves`, the kept copy or the reminder, `Details.Said`, the refusal page). The `.bin` branch is untouched.
- **`ExportRom()`:** with no tune, nothing. When `Fit.State` is `CannotBuild`, no dialog: `Details.Problem(new ExportResult.Refused(ExportProblem.CannotBuild, ExportName), CurrentTune)` is shown above the page at once, focused and announced. Otherwise a save dialog: title "Export the ROM for the {ecu}", filter `ROM files (*.bin)|*.bin|All files (*.*)|*.*`, `DefaultExt = "bin"`, file name `ExportName`, the tune's folder (or the user's documents for a new tune), `OverwritePrompt = true`, `ClientGuid` `6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e04`; then `ExportTo`. `ExportTo(path)`: `Written` tells "Exported {file name} for the {ecu}."; `Refused` shows `Details.Problem(refused, CurrentTune)` above the page, focused and announced. `PageCommand.ExportRom` calls `ExportRom()`.
- **Menu states (`ShowEditState`):** undo and redo from `Session?.Document ?? CurrentTune?.Shown?.Document`; close and notes when either is open (notes only when the tune has a Notes page); save and save as when a ROM is open or a tune with `CanBuild`; export when a tune is open and not building; new tune when a base exists. Title as for a ROM with `CurrentTune.FileName` and `IsDirty`.
- **The list for a tune:** "Overview" (tag: the session; tooltip "What this tune is, and how it fits the ECU"), "Notes" (only when a document is shown; tooltip "What you wrote about this tune"), "Features" (`ListPage.Features`; tooltip "What the program in this tune does, switched on or off"), then the categories of `Shown.Defs`, as for a ROM. When the list is built again after a build, the entry that was selected is selected again (by its kind and name; the Overview when it is gone), and when the focus was in the page it is put back with `FocusNamed` on the accessible name of the control that had it.
- **Pages for a tune (`BuildPage`):** a table or setting → `Details.Param(Shown.Document, def)`, with `Details.ReadOnlyNotice` before its blocks when the document is read-only; a category → `Details.Category`; Notes → `TuneNotes`; Features → `Features`; otherwise `Details.Tune`. Problems are put above, as for a ROM.
- **Events of the tune:** `ShownChanged` → `ShowSession()` keeping the selection as above; `TuneChanged` → `ShowEditState()`, and `page.Revise(BuildPage())` unless the Notes page is shown; `BuildingChanged` → `ShowEditState()` and `page.Revise(BuildPage())` when the Overview is shown; `EcuChanged` → the same as `BuildingChanged`. The window does not subscribe to the tune's documents: `TuneChanged` follows every change of them.
- **Page events:** `FeatureSwitched` → `CurrentTune.SetFeature` and announce "{label} switched on. Building the ROM again." (or "off"); `OptionChosen` → `CurrentTune.SetOption` and announce "{label}: {choice label}. Building the ROM again."
- **Status bar for a tune:** file label `FileName` (tooltip the path, or "Not saved yet"; accessible name "Tune: {path or FileName}"); kind label "{program} program" (tooltip "The program this tune is made on"; accessible name "Program: {program}"); no checksum label.
- **Start page:** `Details.Start(packs, packErrors, settings.RecentFiles, tunes)`.
- **Closing:** `CloseRom()` and `OnFormClosing` drop the tune after `LeaveRom()`.
- `MainForm.ReportUrl` uses `Details.ReportUrl`.

- [ ] **Step 1:** Write the failing tests in `TuneWindowTests.cs` (on the UI thread, in a temporary folder, with `FakeTuneBuilds.Context`; menu items found through `form.MainMenuStrip` by their text; a helper `PumpUntil(Func<bool> done)` runs `Application.DoEvents()` and sleeps 10 ms until `done` or 30 seconds, then fails):
  - `TheWindowOpensATuneAndShowsItsTables` (after `OpenFile("mytune.hre")` and pumping until not building: title "mytune.hre - Honda ROM Editor"; list "Overview", "Notes", "Features", "Fuel", "Limits"; status texts "mytune.hre", "minibase program"; the file in the recent files; `Session` null).
  - `ABinStillOpensAsBeforeAfterATune` (open a tune, then `mini.bin` as in `TheWindowShowsTheFileItOpens`: the same title, list, status texts; `CurrentTune` null; the tune's build folder is gone after pumping).
  - `ANewTuneIsMadeOnTheProgramWithNothingChanged` (`newTuneItem.PerformClick()`: title "New tune - Honda ROM Editor", not unsaved; `SaveTo` a path makes it that file).
  - `AnEditInTheWindowLandsInTheTuneFileAndInTheExportedRom` (select "Fuel Map (Low Cam)", `page.Grid.NudgeMore(1)` on the first cell; title says changes not saved; `SaveTo` writes an `[[edit]]` for `tbl_fuel`; `ExportTo` writes a ROM whose byte at 0x200 is the new value and whose checksum is right).
  - `SwitchingAFeatureMarksTheTuneUnsavedAndKeepsThePage` (select Features, raise the check box's click: unsaved; after the build the Features page is still selected).
  - `LeavingAnUnsavedTuneAsksFirst` (`AskAboutChanges` returns Cancel: the tune stays; Discard: it goes).
  - `ATuneThatCannotBeOpenedIsExplainedAndWhatWasOpenStays`.
  - `ExportForAnEcuThatCannotBeBuiltIsRefusedInWords` (`settings.RememberEcu(path, "c")` before opening: `ExportTo` returns false; the first block's heading is "Cannot be built for the Board C yet"; no file written).
  - `ATablePageOfAReadOnlyTuneSaysWhy` (ECU `c`: the table page starts with "Read only while the Board C is picked"; the grid is read-only).
  - `TheFileMenuHasNewTuneAndExport` (Ctrl+N and Ctrl+Shift+E; export disabled for a `.bin` and with nothing open; enabled for a built tune).
  - `ClosingTheWindowStopsTheBuild` (gate held; `form.Close()`; no exception; the build folder is gone after pumping and releasing).
  - `[AssemblerFact] TheMiniBaseTuneOpensBuildsAndExportsInTheWindow` (real build; exported bytes equal `TuneBuilder.BuildAsync`'s image for the same tune and ECU).
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement. Lay out the two menu items in `MainForm.Designer.cs` as the existing items are; create no control in `MainForm.cs`.
- [ ] **Step 4: The picture tool.** `tools/HRE.Shots` builds the window with `AppStartup.LoadTunes()`, opens its file with `OpenFile`, and after opening waits until `form.IsBuilding` is false (settling as now; at most 60 seconds, then exit code 1 with "the build did not end"). New options, added to the usage line and the doc comment: `--ecu=id` (sets `settings.LastEcu` before opening, so the tune starts on that ECU without the first-time question); `--page=name` (selects the top entry of the list with that text, for example `Features`); `--export=path` (calls `form.ExportTo(path)` after the build and prints "exported <path>", or the heading of the first block of the page when refused); `--no-assembler` (the context `with { Build = null }`). The third argument still names a table or setting. The tool still saves no settings.
- [ ] **Step 5:** Full suite passes, the existing window tests unchanged. Take two pictures into a scratch folder outside the repository: the stock P28 ROM of the workspace corpus (`Workspace.P28Stock`) with `Fuel Map (Low Cam)`, which must look as `docs/assets/shell.png` does; and a tune written in the scratch folder as `hre = 1`, `base = "p28-230"`, `base_version = 1` (the picture tool reads the bases shipped next to the program, so the fixture's minibase is not there), with `--ecu=p28` and `HRE_RASM66K` pointing at the workspace's assembler build (`<workspace>/rasm66k/target/release/rasm66k.exe`, the one `Tools.Assembler` finds), on its Overview. Say in the report what each shows. `dotnet format`; commit: "The window opens, starts, saves and exports tunes; ROM files open as before".

### Task 7: The ECU selector

**Files:** create `src/HRE.App/EcuSelector.cs`; modify `MainForm.Designer.cs`, `MainForm.cs`, `tools/HRE.Shots/Program.cs`; add tests to `TuneWindowTests.cs`.

**Consumes:** `TuneSession.Choices`, `EcuId`, `Ecu`, `Fit`, `BuildEcu`, `IsBuilding`, `Shown`, `PickEcu`, `EcuChanged`, `BuildingChanged`, `ShownChanged`; `EcuChoice` (with its `ToString` from Task 5); `Details.FitLine`, `FitSeverity`, `FitWords`; `Glyphs.For`, `Glyphs.Render`, `DarkTheme`; `PageView.FocusNamed`; the window of Task 6.

**Produces:**
- `public sealed class EcuSelector : ComboBox`: `DropDownStyle = DropDownList`, `DrawMode = OwnerDrawVariable`, `AccessibleName = "ECU"`, `AccessibleDescription = "The engine computer this tune is built for. Picking another builds the ROM again; the tune itself does not change."`; `public event Action<string>? Picked` (raised from `OnSelectionChangeCommitted`, so only by the user, also for each arrow key press while it is closed); `public void SetChoices(IReadOnlyList<EcuChoice> choices, string selectedId)` (replaces the items and the selection without raising `Picked`); `public string? SelectedId`; `public void ApplyTheme()`. It draws each item itself: the symbol of `FitSeverity` in its colour, the ECU's name, " - " and `FitWords` in `DarkTheme.Text` on `DarkTheme.Surface` (`DarkTheme.Selection` and `SelectionText` for the highlighted item); in the open list an untested ECU gets a second line in `DarkTheme.TextDim`, "Not run on a real engine computer yet". The text a screen reader gets is the item's `ToString()`, which says all of it. All sizes come from the font. It shows in the designer as an empty list.
- In `MainForm.Designer.cs`, docked at the top under the menu (added to `Controls` between `split` and `status`, so it docks under the menu): `tuneBar` (`FlowLayoutPanel`, `AutoSize`, `WrapContents = true`, `Visible = false`, `AccessibleName = "Tune"`, `AccessibleRole = Grouping`), holding in order `tuneFileLabel` (`Label`), `ecuLabel` (`Label`, `Text = "EC&U"`, `UseMnemonic = true`), `ecuSelector` (`EcuSelector`), `fitLabel` (`Label`, with an image beside the text), `buildLabel` (`Label`, `Visible = false`). Tab order: `tuneBar` first, `ecuLabel` just before `ecuSelector`, so Alt+U puts the focus in the list.
- `internal void PickEcu(string id)`: what picking in the selector does (used by the picture tool and the tests); the selector's `Picked` calls it.
- For the tests, as `Tree` and `Page` are now: `internal FlowLayoutPanel TuneBar`, `internal Label TuneFileLabel`, `internal Label EcuLabel`, `internal EcuSelector EcuList`, `internal Label FitLabel`, `internal Label BuildLabel`.
- `internal IReadOnlyList<Control> F6Order`: the parts F6 moves between: the list, the page, and the selector while a tune is open.

What the window does:
- While a tune is open, `tuneBar` is visible; with a ROM or nothing, hidden (the `.bin` window has no new row). `tuneFileLabel` shows `FileName` (accessible name "Tune: {FileName}"); `ecuSelector` shows `Choices` with `EcuId` selected; `fitLabel` shows `Details.FitLine(Fit, Ecu)` in the colour of `FitSeverity` with its symbol as the image (`Glyphs.Render`), accessible name "State: {FitLine}"; `buildLabel` shows, while building, "Building the ROM for the {BuildEcu.Name}..." and is hidden otherwise. These are brought up to date on opening, `EcuChanged`, `BuildingChanged`, `ShownChanged` and `TuneChanged` (the file name after a save). The bar takes the bar font in `ApplyTextSize` and its colours in `ApplyTheme` (`DarkTheme.Surface` behind, `DarkTheme.Text` for the labels); the selector's width is that of its widest item, from the font.
- `Picked(id)` → `CurrentTune.PickEcu(id)` and announce "Building the ROM for the {BuildEcu.Name}." When a build is shown afterwards, announce "Built for the {ecu}. {FitWords}." or, for an ECU that cannot be built, "Cannot be built for the {ecu} yet. Shown as built for the {written}." Nothing asks, nothing marks the tune unsaved.
- F6 moves to the next of `F6Order` from the one that holds the focus (the first when none does); Shift+F6 to the one before. With a ROM open, F6 behaves as before.
- When a build replaces the document while the focus is in the selector, the focus stays there.

- [ ] **Step 1:** Write the failing tests in `TuneWindowTests.cs`:
  - `TheEcuSelectorIsBesideTheFileNameAndListsEveryEcu` (for a tune: `tuneBar` visible, `tuneFileLabel` "mytune.hre", items in order with the texts "Board A - Fits. Not run on a real engine computer yet.", "Board B - Fits, with open points", "Board C - Cannot be built yet. Not run on a real engine computer yet."; for a `.bin`: `tuneBar` hidden).
  - `PickingAnEcuRebuildsAtOnceWithoutAskingAndKeepsTheTuneSaved` (pick `b` through `PickEcu`: no question asked (`AskAboutChanges` fails the test if called), title without "(changes not saved)", the image byte 0x120 = 0x22 after pumping, the first page says "Fits the Board B, with open points").
  - `TheStateOfTheEcuIsSaidInWordsNotOnlyInColour` (`fitLabel` text for a, b and c; its accessible name).
  - `TheSelectorIsReachedFromTheKeyboard` (`ecuLabel.UseMnemonic` and `&U` in its text; `ecuLabel.TabIndex + 1 == ecuSelector.TabIndex` in the bar; `F6Order` is list, page, selector for a tune and list, page for a ROM; the selector's accessible name and description).
  - `TheBarSaysWhenTheRomIsBeingBuilt` (gate held: `buildLabel` visible with "Building the ROM for the Board B..."; released: hidden).
  - `TheEcuPickedIsRememberedForTheTune` (pick `b`, close, open again: on `b`; another unseen tune opens on `b`).
  - `TheFirstTimeTheWindowAsksForTheEcuOnTheFirstPage` (fresh settings: the notice "Which ECU will this tune go into?"; after a pick it is gone).
  - `SwitchingTheEcuDuringABuildLosesNoEdit` (gate held after picking `b`; nudge a cell on the page still shown; release and pump: the tune holds the edit, the new grid shows it, the title says changes not saved).
  - `PickingAndPickingBackLeavesTheTuneFileAsItWas` (pick b, then a: file bytes unchanged, not unsaved, image as at first).
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement. The bar and its controls are laid out in `MainForm.Designer.cs` only.
- [ ] **Step 4:** `tools/HRE.Shots` gains `--switch=id` (calls `form.PickEcu(id)` after the first build, then waits again until `form.IsBuilding` is false), in its usage line and doc comment.
- [ ] **Step 5:** Full suite passes. Take pictures of the P28-230 tune of Task 6 Step 5 into a scratch folder: with `--ecu=p28`, with `--ecu=p28 --switch=p07-lean`, with `--switch=p30`, and at `--zoom=2`; check that the bar does not clip and that the state is in words beside its colour; say what each shows in the report. `dotnet format`; commit: "The ECU selector, beside the file name, with the state of each ECU in words".

### Task 8: Wiki, README, pictures

**Files:** modify `bases/p28-230/project.toml` (labels and docs only), `bases/p28-230/README.md`, `docs/wiki/Tunes.md`, `docs/wiki/Application.md`, `docs/wiki/Design-principles.md`, `docs/research/Saving.md`, `docs/research/README.md`, `README.md`; retake `docs/assets/start.png`; create `docs/assets/tune.png`.

**Consumes:** the picture tool's options from Tasks 6 and 7 (`--ecu`, `--switch`, `--page`, `--export`, `--no-assembler`, `--zoom`, `--size`, the third argument naming a table); the window as Tasks 6 and 7 leave it.

- [ ] **Step 1:** Read the window as it now is (run the picture tool once on a P28-230 tune) so the wiki describes what is there, not what the plan said.
- [ ] **Step 2: Plain words in the base.** In `bases/p28-230/project.toml`, rewrite the `label` and `doc` of `FEATURE_DTC_FREEZE_FRAME` and `FEATURE_EVAP_PURGE`, and the `doc` of `DATALOG_PROTOCOL` and its choices, for a first-time user: what the engine does with it on and off. Keep every fact and add none; RAM addresses, instruction names and pin names move to `bases/p28-230/README.md`, under the key of each feature, word for word. `version` does not change (no byte of the ROM does). `ShippedBaseTests` and the factory-ROM test still pass.
- [ ] **Step 3: Wiki and README.**
  - `docs/wiki/Tunes.md`: the window part replaces "The window cannot open or save a tune yet": opening (File > Open, dropping, the command line), File > New tune, the bar with the ECU list and the state in words, what each state means for export, the first-time question, that picking an ECU is not a change to the tune and is remembered per tune, Features, saving with the kept copy, File > Export ROM and its file name, what happens without rasm66k and where it is looked for, and that a rebuild starts the undo list afresh. "Not in yet": importing a `.bin`, a run on real hardware, shipping rasm66k with the program.
  - `docs/wiki/Application.md`: "Opening a file" (tunes too), a section "Tunes" pointing to Tunes.md, the File menu items, the keyboard table (Ctrl+N, Ctrl+Shift+E, Alt+U, F6 among the list, the page and the ECU list), "What is remembered" (the ECU of each tune, the last ECU), "Saving" (tunes, Export ROM).
  - `docs/wiki/Design-principles.md`, the table of words: add the rows "Program (that a tune is made on)" / "base", "Changed value" / "edit, overlay entry", "Build the ROM" / "assemble".
  - `docs/research/Saving.md`: a section "Saving a tune" (the same temporary file, `File.Replace` and kept copy as `<name>.hre.bak`; the base version taken on saving; notes with plain line endings; Export ROM writes through a temporary file and keeps no copy, after the dialog asked).
  - `docs/research/README.md`: the new options of `HRE.Shots`.
  - `README.md` roadmap row "Tunes and ECUs": the window is in (open, new, edit, save, export, the ECU list); next: importing a `.bin`, and shipping rasm66k with the program.
- [ ] **Step 4: Pictures and the run of the program.** Point `HRE_RASM66K` at the workspace's assembler build (`<workspace>/rasm66k/target/release/rasm66k.exe`, the one `Tools.Assembler` finds). Write, outside the repository, `.superpowers/sdd/2026-12-20-tunes-in-the-window/shots/stage1.hre`: base `p28-230`, `base_version = 1`, notes "Stage 1, 240 cc injectors.", `FEATURE_EVAP_PURGE = false`, and two `[[edit]]` on `fuel_low_cam` at offsets 0 and 1. Then, with `dotnet run --project tools/HRE.Shots --`, into that `shots/` folder:
  1. `01-first-time.png`: `stage1.hre`, no `--ecu` (the first-time question).
  2. `02-p28-fits.png`: `--ecu=p28`.
  3. `03-p07-open-points.png`: `--ecu=p28 --switch=p07-lean` (the switch itself is exercised).
  4. `04-p30-cannot-build.png`: `--ecu=p28 --switch=p30`.
  5. `05-p30-table-read-only.png`: `--ecu=p28 --switch=p30`, third argument `Fuel Map (Low Cam)`.
  6. `06-features.png`: `--ecu=p07-lean --page=Features`.
  7. `07-export-refused.png`: `--ecu=p28 --switch=p30 --export=<shots>/refused.bin`; the output says the refusal and no file is written.
  8. `08-exported.png`: `--ecu=p28 --switch=p07-lean --export=<shots>/stage1-p07-lean.bin`; check with PowerShell that the file is 32,768 bytes and that its bytes sum to 0 modulo 256.
  9. `09-no-assembler.png`: `--no-assembler`.
  10. `10-zoom2.png`: `--zoom=2 --ecu=p07-lean`.
  11. `11-bin-unchanged.png`: the stock P28 ROM of the workspace corpus (`Workspace.P28Stock`) with `Fuel Map (Low Cam)`, compared by eye with `docs/assets/shell.png`.
  Retake `docs/assets/start.png` (no file, `--size` as the existing picture) and make `docs/assets/tune.png` from shot 3; reference `tune.png` from `docs/wiki/Tunes.md` with a describing alt text. Look at every picture against the checklist of `Design-principles.md` (nothing clipped at twice the text size, the state in words beside its colour, the focus visible) and list in the report what was seen in each.
- [ ] **Step 5:** `dotnet test HondaRomEditor.slnx` passes; `dotnet format`; commit: "Wiki, README and pictures: tunes in the window". The report lists the picture paths for the user.

## Not in this plan

- Importing an existing `.bin` into a tune: its own design.
- Choosing among several bases for New tune (only `p28-230` ships).
- Shipping `rasm66k` with the program, for x64 and ARM64. Until then a user without it gets the "cannot be built on this computer" page.
- Undo across a rebuild, and feature switches as undo steps.
- Retiring `ProjectBuilder` and the folder form of a project (`BuildTests`, `HreStreamTests` move to tunes first).
- Registering `.hre` (and `.bin`) with Windows: no installer exists.
- Features limited to some ECUs in `project.toml`: no feature needs it yet.
- Sending the built image to an emulator; comparing a tune's ROM between two ECUs.
- A P07 board in the virtual ECU.

## Self-review

Every requirement of the design's stages 2 and 3 that concerns the window, and where it is built:

| Requirement | Task |
|---|---|
| Open a `.hre`: find the base, build for the ECU picked, show it as a `.bin` is shown, no folder beside the file | 2 (build folder), 4, 6 |
| New tune on the base with nothing changed | 4, 6 |
| A change to a cell or value becomes an edit (symbol, offset, value) | 1 (`Track`), 4 |
| Changing a feature, an option or the ECU builds again and applies the edits again | 4, 5 (Features page), 6, 7 |
| Picking another ECU is not a change and does not make the tune unsaved; no confirmation | 4, 7 |
| Save writes the `.hre` through a temporary file and keeps the first copy | 4, 6 |
| Export ROM writes the `.bin`, its name says the ECU, refused for an ECU that cannot be built | 4, 5, 6 |
| Without the assembler: says so and where it looks; the tune opens read-only as text | 1 (`Candidates`), 2, 4, 5 |
| An older base: a notice, the new number on saving; a newer base, a newer format, an unknown base: refused in plain words | 1 (`FormatVersionOf`), 4, 5 |
| The selector, always visible next to the file name, listing every ECU known | 7 |
| The three states, by words as well as colour, in the selector and on the first page | 5, 7 |
| "This tune on this ECU": state, open points, known differences, notices, read-only as built for the first ECU | 1 (`IsReadOnly`), 4, 5 |
| Settings of the tune the build does not use, shown on the first page | 1 (`LackingSettings`), 5 |
| "Not run on a real engine computer yet" wherever an untested ECU is named | 5, 7 |
| The ECU remembered per tune; an unseen tune on the last ECU; the first time, it asks | 2, 4, 5, 7 |
| Builds one at a time, off the window's thread, the newest replacing a pending one, shown while building | 3, 4, 5, 7 |
| Notes in the notes control, line endings made plain before writing | 4, 5 |
| Library messages kept for the technical sections; build problems on the first page | 5 |
| A locked or missing output file on export is told, not a crash | 4, 5, 6 |
| The command line opens a `.hre` as it opens a `.bin`; opening a `.bin` unchanged | 6 |
| Tests: switching and back gives the first image and leaves the file as it was; an edit lands in the `.hre` and in the exported ROM; the three states; refusals; window tests for open, new, the selector and export | 4, 6, 7 |

Names used across tasks were checked against where they are defined: `OverlayOps.Track`, `OverlayOps.Sorted`, `RomDocument.IsReadOnly`, `Rasm66kTool.Candidates`, `TuneFile.FormatVersionOf`, `TuneBuilder.LackingSettings` (Task 1); `TuneEcu`, `AppSettings.LastEcu`, `EcuFor`, `RememberEcu`, `BuildFolders`, `BuildTune`, `TuneContext`, `AppStartup.LoadTunes` (Task 2); `BuildJob`, `BuildDone`, `TuneBuildQueue` (Task 3); `TuneOpenProblem`, `TuneOpenResult`, `ExportProblem`, `ExportResult`, `EcuChoice`, `TuneView`, `TuneSession` and its members, `FakeTuneBuilds`, `BuildGate` (Task 4); `Details.FitWords`, `Untested`, `EcuItem`, `FitLine`, `FitSeverity`, `Tune`, `TuneNotes`, `Features`, `ReadOnlyNotice`, the two `Problem` overloads, `ReportUrl`, `PageCommand.NewTune`, `ExportRom`, `PageBlock.Feature`, `Choice`, `ListPage.Features`, `PageView.FeatureSwitched`, `OptionChosen`, `FocusNamed` (Task 5); `MainForm.CurrentTune`, `OpenFile`, `OpenTune`, `NewTune`, `ExportRom`, `ExportTo`, `IsBuilding` (Task 6); `EcuSelector`, `MainForm.PickEcu`, `F6Order` (Task 7). Nothing is left to be decided later.
