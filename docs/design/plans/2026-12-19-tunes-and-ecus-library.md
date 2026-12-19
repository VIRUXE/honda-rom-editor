# Tunes and ECUs in the library: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The library can read and write a `.hre` tune, knows bases and ECUs, says how a tune fits an ECU, and builds a tune for an ECU into a ROM image.

**Architecture:** A base (program source, shipped in `bases/`) and a tune (`.hre`, the tuner's decisions) replace the one-folder source project as what a build starts from; the folder form stays readable. ECUs are data files in `ecus/`; a base lists the ECUs it builds for, and the assembler gets the ECU as the define `ECU`. Nothing in the window changes in this plan.

**Tech stack:** .NET 11, C#, xunit, Tomlyn (through `TomlReader`), the `rasm66k` assembler as an external program.

**Spec:** `docs/design/Tune-projects-and-ECUs.md`. This plan covers its stage 1 and the library half of stage 3. The window (stage 2 and the rest of 3) and the P07 / P1G build (stage 4) get their own plans.

## Global constraints

- Opening brace on the statement's line; run `dotnet format` before each commit. Static classes for stateless logic; no mutable static state.
- No emoji anywhere. Public text never names the programs whose compatibility labels are `ectune-compat` and `crome-compat` as sources of knowledge.
- No ROM image in the repository: under `bases/` only `.asm`, `.inc`, `.toml` and `README.md`.
- No code from hts2p07 (GPL version 3); this repository is under the Unlicense.
- Never invent a hardware fact. A statement about a board comes from the spec, the wiki, an issue or the source; otherwise the text says "Not studied yet."
- Messages a user can see are in plain words for a first-time user.
- Search with ripgrep (`rg`), never `grep -r`.
- Work on `main`, one commit per task, no branches, no push. Commit messages are a plain sentence, as in `git log`.
- Tests are named as sentences in PascalCase, as the existing ones. Tests that need the assembler use `[AssemblerFact]` and are skipped without it.
- Run: `dotnet test HondaRomEditor.slnx`. Every test passes after every task.

## Agents

| Task | Implementer | Reviewer |
|---|---|---|
| 1 Base moves into the repository | sonnet, medium effort | opus, medium |
| 2 ECU files | sonnet, low | sonnet, medium |
| 3 The `.hre` file | sonnet, medium | opus, medium |
| 4 How a tune fits an ECU | sonnet, low | sonnet, medium |
| 5 Building a tune | sonnet, high | opus, high |
| 6 Documentation and issues | sonnet, low | sonnet, low |
| Whole-plan review at the end | | opus, high |

## Review focus

1. A `.hre` saved by a text editor with CRLF line endings, or whose notes hold `"""`, a backslash or non-ASCII text: it reads, and writes back to the same tune. (Task 3)
2. A tune that names a feature or option the base does not have (made on a newer base, or hand-edited): it opens, the setting is kept on save, and the build reports it without failing. (Tasks 3, 5)
3. An edit on a symbol the base lacks, or past the end of the ROM: the build fails with the reason, and the tune is not altered. (Task 5)
4. A base folder that cannot be written (installed under Program Files) and a build folder whose path has spaces and non-ASCII letters: the build writes only into the build folder. (Task 5)
5. Two edits for the same symbol and offset in one `.hre`: refused on reading, naming the symbol and offset, since which one wins would be a guess. (Task 3)

## Files

- Create `bases/p28-230/**` (moved in), `ecus/p28.ecu.toml`, `ecus/p07-lean.ecu.toml`, `ecus/p30.ecu.toml`, `ecus/p72.ecu.toml`
- Create `src/HRE.Definitions/RomBase.cs`, `Ecu.cs`, `Tune.cs`, `EcuFit.cs`; `src/HRE.Build/TuneBuilder.cs`
- Modify `src/HRE.Definitions/Project.cs` (manifest keys), `src/HRE.App/HRE.App.csproj` (copy `bases/` and `ecus/`), `tests/HRE.Tests/WorkspaceTests.cs`
- Create `tests/HRE.Tests/ShippedBaseTests.cs`, `EcuTests.cs`, `TuneFileTests.cs`, `EcuFitTests.cs`, `TuneBuildTests.cs`; `tests/fixtures/minibase/**`
- Modify `docs/wiki/ROM-approach.md`, `README.md`; create `docs/wiki/Tunes.md`

---

### Task 1: The base moves into the repository

**Files:** create `bases/p28-230/`, `src/HRE.Definitions/RomBase.cs`, `tests/HRE.Tests/ShippedBaseTests.cs`; modify `Project.cs`, `HRE.App.csproj`, `WorkspaceTests.cs`.

**Interfaces, produces:**
- `ProjectManifest.Version` (`int`, key `version`, 1..65535, default 1).
- `ProjectManifest.Ecus` (`IReadOnlyList<BaseEcu>`), from `[[ecus]]` tables: `public sealed record BaseEcu(string Id, long Value, IReadOnlyList<string> Open)`; keys `id`, `value` (0..65535), `open` (array of strings, default empty). The first entry is the ECU the base was written for. Ids and values are unique. A manifest without `[[ecus]]` has an empty list.
- `ProjectManifest.EcuKey = "ECU"`: the define the source tests. No feature or option may use this key.
- `config` and `overlay` become optional in the manifest (defaults `"config.inc"`, `"overlay.toml"`).
- `public sealed class RomBase { string Id; string Root; ProjectManifest Manifest; DefinitionsFile Definitions; string EntryPath; static RomBase Open(string root); }`. `Id` is the folder's name. Errors are `ProjectException`, as in `Project.Open`.
- `public static class RomBases { static (IReadOnlyList<RomBase> Bases, IReadOnlyList<ProjectException> Errors) LoadDirectory(string directory); }`: every sub-folder that holds a `project.toml`, in name order; a missing directory gives none.
- `Workspace.RepositoryRoot`, `Workspace.P28Base` (`<repo>/bases/p28-230`), `Workspace.P28Stock` now `hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin`.

- [ ] **Step 1:** Copy `C:\dev\honda\hondaromeditor\roms\p28-230` to `bases/p28-230`, leaving out `build/`, `.gitignore`, `overlay.toml` and any `.bin`. Leave the original where it is. `config.inc` stays, holding the defaults. Add to its `project.toml`: `version = 1` and

```toml
[[ecus]]
id = "p28"
value = 0
```

- [ ] **Step 2:** Write the failing tests in `ShippedBaseTests.cs`:
  - `TheBasesFolderHoldsTextOnly`: every file under `bases/` has the extension `.asm`, `.inc` or `.toml`, or is named `README.md`.
  - `EveryShippedBaseOpens`: `RomBases.LoadDirectory` on `bases/` gives no errors and a base with `Id == "p28-230"`, `Manifest.Version == 1`, `Manifest.Ecus` equal to one entry `("p28", 0, [])`.
  - `[AssemblerFact] TheP28BaseAssemblesToTheFactoryRom` (requires `Workspace.P28Stock`): assembled with the manifest's defaults and `ECU=0`, the image's SHA-256 is the manifest's `base_sha256` and equals the stock file's.
  - In `ProjectTests.cs`: a manifest with two `[[ecus]]` of the same id, of the same value, and a feature whose key is `ECU`, each throw `HreFormatException` naming the id, value or key.
- [ ] **Step 3:** Run `dotnet test HondaRomEditor.slnx --filter "ShippedBaseTests|ProjectTests"`; the new tests fail to compile or fail.
- [ ] **Step 4:** Implement the manifest keys, `BaseEcu`, `RomBase`, `RomBases`. Point `Workspace.P28Project` users at `Workspace.P28Base`; a test that saves into the project copies it to a temporary folder first. Add `bases\**` and `ecus\**` to `HRE.App.csproj` the way `packs\**` is copied.
- [ ] **Step 5:** `dotnet test HondaRomEditor.slnx`: all pass. `dotnet format`. Commit: "The P28-230 base ships with the editor, as source only".

### Task 2: ECU files

**Files:** create `src/HRE.Definitions/Ecu.cs`, the four files in `ecus/`, `tests/HRE.Tests/EcuTests.cs`.

**Interfaces, produces:**
- `public sealed record EcuDef(string Id, string Name, string Doc, bool Tested, string? TestedBy, IReadOnlyList<string> Notices, IReadOnlyList<string> Differs)`.
- `public static class Ecus { const string FileSuffix = ".ecu.toml"; static EcuDef Parse(string text); static EcuDef Load(string path); static (IReadOnlyList<EcuDef> Ecus, IReadOnlyList<ProjectException> Errors) LoadDirectory(string directory); }`, behaving as `DefinitionPacks` does (path order, a repeated id is an error, not fatal).
- Keys: `id`, `name`, `doc` (required, not empty), `tested` (required), `tested_by` (optional; required when `tested` is true), `notices`, `differs` (arrays of strings, default empty). `id` is lower-case letters, digits and `-`.

The files, with exactly these facts (wording may be polished, facts may not be added):
- `p28`: name "P28". Doc: the code on the case label reads 37820-P28; the board the P28-230 program was written for. `tested = false`. No notices, no differs.
- `p07-lean`: name "P07 / P1G (lean burn, two processors)". Doc: board 02D01560, which has a second processor (M66201) next to the main one for the factory wideband sensor; a P07 without the second processor is a P28 for this purpose. `tested = false`. Notices: "An external wideband goes on pin D12. Pin D14 belongs to the second processor and cannot be read."; "The factory lean-burn mode is not part of this program." Differs: one sentence per row of the table in the spec's section "The P07 / P1G build", in plain words (starter, VTEC pressure switch, A/C request, two further inputs, crank phase output, port start values, D10).
- `p72`: name "P72". `tested = false`. Differs: "Has a knock sensor and intake runner control, which this program does not drive yet."
- `p30`: name "P30". `tested = false`. Differs: "Not studied yet: what differs from the P28 board is not written down."

- [ ] **Step 1:** Write the failing tests: `ReadsEveryKey` (a full file gives the record), `ATestedEcuNamesWhoTestedIt` (`tested = true` without `tested_by` throws), `AnIdHasNoCapitalsOrSpaces`, `ARepeatedIdIsReportedNotFatal`, `EveryShippedEcuReads` (the four ids, no errors, none tested).
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement `Ecu.cs` and write the four files.
- [ ] **Step 4:** All tests pass; `dotnet format`; commit: "ECU files: what the editor knows about a board".

### Task 3: The `.hre` file

**Files:** create `src/HRE.Definitions/Tune.cs`, `tests/HRE.Tests/TuneFileTests.cs`.

**Interfaces, produces:**
- `public sealed record Tune { required string Base; required int BaseVersion; string Notes = ""; IReadOnlyDictionary<string, bool> Features; IReadOnlyDictionary<string, string> Options; Overlay Overlay = Overlay.Empty; }` (dictionaries ordered by key, ordinal; default empty).
- `public static class TuneFile { const string FileSuffix = ".hre"; const int FormatVersion = 1; static Tune Parse(string text); static string Render(Tune tune); static Tune Load(string path); static void Save(string path, Tune tune); }`.
- The format is the one in the spec's section "The `.hre` file": `hre`, `base`, `base_version`, `notes`, `[features]`, `[options]`, `[[edit]]`. No `ecu` key; a file that has one is refused ("a tune does not name an ECU").
- `Parse` throws `HreFormatException`: `hre` missing or above 1 ("made by a newer version of the editor"), unknown top-level key, a feature that is not true or false, an option that is not a string, two edits with the same symbol and offset.
- `Render` writes `\n` line endings, keys in the order above, notes as a multi-line basic string whose escaping survives `"""` and backslashes; empty tables and empty notes are left out. `Parse(Render(t))` equals `t`, and `Render(Parse(Render(t)))` equals `Render(t)`.
- `Load` and `Save` wrap errors in `ProjectException`; `Save` writes a temporary file beside the target and moves it over.

- [ ] **Step 1:** Write the failing tests: `ReadsTheExampleOfTheDesign` (the spec's example without its `ecu` line), `WritesWhatItRead` (round trip, both directions), `NotesKeepQuotesBackslashesAndOtherAlphabets` (notes `a """ b \ ç 日本`), `ReadsWindowsLineEndings`, `AnEmptyTuneIsThreeLines` (`hre`, `base`, `base_version`), `RefusesANewerFormat`, `RefusesAnEcuKey`, `RefusesTwoEditsOfOneByte` (message holds the symbol and the offset), `KeepsSettingsItDoesNotKnow` (a feature `FEATURE_FROM_THE_FUTURE = true` survives the round trip), `SavingLeavesNoTemporaryFile`.
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement `Tune.cs`, reusing `OverlayOps.Parse`'s edit reading and `TomlReader.Quote`.
- [ ] **Step 4:** All tests pass; `dotnet format`; commit: "The .hre file: one text file that holds a tune".

### Task 4: How a tune fits an ECU

**Files:** create `src/HRE.Definitions/EcuFit.cs`, `tests/HRE.Tests/EcuFitTests.cs`.

**Interfaces, consumes:** `RomBase`, `BaseEcu`, `EcuDef`, `Tune`.

**Interfaces, produces:**
- `public enum FitState { Fits, FitsWithOpenPoints, CannotBuild }`
- `public sealed record EcuFit(FitState State, IReadOnlyList<string> Points)`
- `public static class EcuFits { static EcuFit Of(RomBase romBase, EcuDef ecu); }`:
  - the base lists the ECU with no `open`: `Fits`, no points;
  - lists it with `open`: `FitsWithOpenPoints`, the points are the `open` strings;
  - does not list it: `CannotBuild`, the points are the ECU's `differs`; when those are empty, the single point "Not studied yet."
- `public enum BaseAge { Same, Older, Newer }` and `static BaseAge RomBase.AgeOf(Tune tune)`: the tune's `BaseVersion` against the manifest's `Version` (`Older` means the tune was made on an older base). Throws `ArgumentException` when `tune.Base != Id`.

- [ ] **Step 1:** Write the failing tests with manifests built in the test: `AnEcuTheBaseBuildsForFits`, `OpenPointsAreListed`, `AnEcuTheBaseDoesNotListCannotBeBuiltAndSaysWhatDiffers`, `AnEcuNobodyStudiedSaysSo`, `ATuneFromAnOlderBaseIsOlder`, and on the shipped files `TheP28BaseFitsTheP28AndNothingElseYet` (`p28` fits; `p07-lean`, `p30`, `p72` cannot be built).
- [ ] **Step 2:** Run them; they fail. **Step 3:** Implement. **Step 4:** All pass; `dotnet format`; commit: "Whether a base builds for an ECU, and what is open when it does".

### Task 5: Building a tune

**Files:** create `src/HRE.Build/TuneBuilder.cs`, `tests/fixtures/minibase/` (`project.toml`, `main.asm`, `config.inc`, `definitions.toml`), `tests/HRE.Tests/TuneBuildTests.cs`.

**Interfaces, consumes:** `RomBase`, `Tune`, `BaseEcu`, `Rasm66kTool.AssembleAsync`, `OverlayOps.Apply`, `Checksum.Fix`, `ParamDefinitions.Resolve`, `BuildResult`.

**Interfaces, produces:**
- `public static class TuneBuilder { static Task<BuildResult> BuildAsync(RomBase romBase, Tune tune, string ecuId, Rasm66kTool assembler, string buildDirectory, CancellationToken cancel = default); }`
  - Defines: every feature of the manifest (the tune's value, else the default) as 1 or 0; every option (the tune's choice, else the default) as the choice's value; `ECU` as the value of the base's entry for `ecuId`.
  - Writes only into `buildDirectory` (created when absent): `<base id>.bin` and `<base id>.map.json`. Nothing is written into the base's folder.
  - `BuildResult.Problems` gains, without failing the build: a feature or option of the tune the base does not declare ("This tune switches on FEATURE_X, which this program does not have."), in key order.
  - Throws `ArgumentException` when the base does not list `ecuId` or `tune.Base != romBase.Id`; throws `HreFormatException` when the tune sets an option to a choice the base does not offer.
  - An overlay that cannot be applied gives a result without an image and the reason in `Problems`, as `ProjectBuilder` does.
- `tests/fixtures/minibase`: the `miniproj` fixture as a base (no overlay), with `version = 2`, two `[[ecus]]` (`a` = 0, `b` = 1 with `open = ["One input is not read yet."]`), and in `main.asm` one byte `ecu_byte` that is `11h` when `ECU == 0` and `22h` when `ECU == 1`.

- [ ] **Step 1:** Write the failing tests (`[AssemblerFact]`, building into a fresh temporary folder each):
  - `ATuneWithNothingChangedBuildsTheBase`: the image equals the fixture assembled directly with its defaults.
  - `TheEcuChoosesTheCode`: `ecu_byte` is `0x11` for `a` and `0x22` for `b`; every other byte except the checksum is equal.
  - `PickingAnotherEcuAndBackGivesTheFirstImage`, with one edit in the tune, and the edit present in all three images.
  - `AFeatureOfTheTuneOverridesTheDefault` (`FEATURE_X = false` guts the routine, as in `BuildTests`).
  - `ASettingTheBaseLacksIsReportedAndTheRomIsStillBuilt`.
  - `AnEditOnAMissingSymbolFailsWithTheReason` (no image; the problem names the symbol; the `Tune` object is unchanged).
  - `AnEcuTheBaseDoesNotListIsRefused`.
  - `NothingIsWrittenIntoTheBase`: the base copied to a temporary folder and made read-only still builds, and its file list is unchanged; the build folder's path holds a space and `ç`.
  - `[AssemblerFact] TheP28TuneWithNothingChangedIsTheFactoryRom` (requires `Workspace.P28Stock`): SHA-256 equals `base_sha256`.
- [ ] **Step 2:** Run them; they fail.
- [ ] **Step 3:** Implement `TuneBuilder`. `ProjectBuilder` stays as it is.
- [ ] **Step 4:** All tests pass; `dotnet format`; commit: "A tune builds into a ROM for the ECU that is picked".

### Task 6: Documentation and issues

**Files:** modify `docs/wiki/ROM-approach.md`, `README.md`; create `docs/wiki/Tunes.md`.

- [ ] **Step 1:** `docs/wiki/Tunes.md`: what a tune, a base and an ECU are, the `.hre` format key by key, the three fit states, in the wiki's plain style; link it from `Home.md` and from `ROM-approach.md`, whose "Source projects" section says the tuner's part now lives in a `.hre`. Credit hts2p07 by link for the P07 / P1G wiring facts.
- [ ] **Step 2:** README roadmap: one row for tunes and ECUs, "in progress", naming what is in (the file, bases, ECU files, building) and what is next (the window, the P07 / P1G build).
- [ ] **Step 3:** Draft, in the final report and without creating them, four GitHub issues, one per stage of the spec, each with an "In plain words" section. The person running the plan creates them.
- [ ] **Step 4:** `dotnet test HondaRomEditor.slnx` passes; commit: "Wiki and README: tunes, bases and ECUs".

## Not in this plan

- The window: opening, creating, editing, saving and exporting a tune; the ECU selector; remembering the ECU per tune. Next plan.
- The P07 / P1G build of the base (`IF ECU` blocks, research note). Its own plan; it turns `p07-lean` from "cannot be built yet" into "fits, with open points".
- Features limited to some ECUs in `project.toml`: no feature needs it yet.
