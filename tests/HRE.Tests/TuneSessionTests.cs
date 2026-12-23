using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The tune session: opening a tune, the ECU it starts on, edits followed into the tune, builds
/// asked for again when the tune changed under them, saving and exporting. Builds are the fakes of
/// <see cref="FakeTuneBuilds"/>, held by a <see cref="BuildGate"/> where a test needs a build to
/// run. Each test runs on a thread of its own, with no synchronization context, so build results
/// are taken in on the thread pool: a test waits for <see cref="TuneSession.WhenIdle"/> before it
/// looks, never longer than ten seconds.
/// </summary>
public sealed class TuneSessionTests : IDisposable {
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string Plain = "hre = 1\nbase = \"minibase\"\nbase_version = 2\n";

    private readonly List<string> made = [];
    private readonly List<TuneSession> sessions = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_tunesession_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var session in sessions) {
            session.Dispose();
            session.WhenIdle().Wait(Patience);
        }
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    /// <summary>Runs the test on a thread of its own, without a synchronization context; a test that does not end in a minute fails.</summary>
    private static void Isolated(Action body) {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                body();
            } catch (Exception e) {
                failure = e;
            }
        }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(1)), "the test did not end: something is stuck");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>A folder for the test's files, a build root inside it, a gate and the context of the fake builds.</summary>
    private (string Folder, BuildGate Gate, TuneContext Context) Setup() {
        var folder = NewFolder();
        var gate = new BuildGate();
        return (folder, gate, FakeTuneBuilds.Context(Path.Combine(folder, "builds"), gate));
    }

    private TuneSession Opened(string path, TuneContext context, AppSettings settings) {
        var result = TuneSession.Open(path, context, settings);
        var opened = Assert.IsType<TuneOpenResult.Opened>(result);
        sessions.Add(opened.Session);
        return opened.Session;
    }

    private TuneSession Started(TuneContext context, AppSettings settings) {
        var session = TuneSession.New(FakeTuneBuilds.MiniBase, context, settings);
        sessions.Add(session);
        return session;
    }

    private static void Idle(TuneSession session) => Assert.True(session.WhenIdle().Wait(Patience), "waited ten seconds for the build");

    private static void Until(Func<bool> condition, string what) => Assert.True(SpinWait.SpinUntil(condition, Patience), $"waited ten seconds for {what}");

    private static AppSettings OnEcu(string ecu) => new() { LastEcu = ecu };

    private static RomDocument Document(TuneSession session) {
        Assert.NotNull(session.Shown);
        Assert.NotNull(session.Shown.Document);
        return session.Shown.Document;
    }

    private static byte[] ImageOf(TuneSession session) => Document(session).Image.ToArray();

    private static string WithEdits(params (string Symbol, int Offset, int Value)[] edits) {
        var text = new StringBuilder(Plain);
        foreach (var (symbol, offset, value) in edits) text.Append(CultureInfo.InvariantCulture, $"\n[[edit]]\nsymbol = \"{symbol}\"\noffset = {offset}\nvalue = {value}\n");
        return text.ToString();
    }

    private static OverlayEdit Edit(string symbol, uint offset, byte value) => new(symbol, offset, value);

    [Fact]
    public void ATuneOpensOnTheEcuItWasLastUsedWith() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var settings = new AppSettings();
        settings.RememberEcu(path, "b");
        settings.LastEcu = "a";

        // The same file named another way is the same tune.
        var session = Opened(Path.Combine(folder, ".", "mytune.hre"), context, settings);
        Assert.Equal(path, session.Path);
        Assert.Equal("b", session.EcuId);
        Assert.False(session.FirstEcuChoice);
        Assert.Equal("b", settings.LastEcu);
        Idle(session);
        Assert.Equal("b", session.Shown!.EcuId);
        Assert.Equal(0x22, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        Assert.Equal(1, gate.Started);
    });

    [Fact]
    public void AnUnseenTuneOpensOnTheLastEcuUsed() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "unseen.hre", Plain);
        var settings = OnEcu("b");
        var session = Opened(path, context, settings);
        Assert.Equal("b", session.EcuId);
        Assert.False(session.FirstEcuChoice);
        Assert.Equal("b", settings.EcuFor(path));
        Idle(session);
        Assert.Equal("b", session.Shown!.EcuId);
    });

    [Fact]
    public void TheVeryFirstTuneAsksForTheEcuAndIsBuiltForTheFirstOneMeanwhile() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "first.hre", Plain);
        var settings = new AppSettings();
        var session = Opened(path, context, settings);
        Assert.True(session.FirstEcuChoice);
        Assert.Equal("a", session.EcuId);
        Assert.Null(settings.LastEcu);
        Assert.Null(settings.EcuFor(path));
        Idle(session);
        Assert.Equal("a", session.Shown!.EcuId);

        var picked = 0;
        session.EcuChanged += () => picked++;
        session.PickEcu("b");
        Assert.Equal("b", session.EcuId);
        Assert.False(session.FirstEcuChoice);
        Assert.Equal(1, picked);
        Assert.Equal("b", settings.LastEcu);
        Assert.Equal("b", settings.EcuFor(path));
        Idle(session);
        Assert.Equal("b", session.Shown!.EcuId);
    });

    [Fact]
    public void PickingTheEcuShownTheFirstTimeRemembersItWithoutBuildingAgain() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "first.hre", Plain);
        var settings = new AppSettings();
        var session = Opened(path, context, settings);
        Idle(session);
        var picked = 0;
        session.EcuChanged += () => picked++;
        session.PickEcu("a");
        Assert.False(session.FirstEcuChoice);
        Assert.Equal("a", settings.EcuFor(path));
        Assert.Equal(1, picked);
        session.PickEcu("a");
        Assert.Equal(1, picked);
        Idle(session);
        Assert.Equal(1, gate.Started);
    });

    [Fact]
    public void AnEcuThatNoLongerExistsFallsBackToTheLastUsed() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "old.hre", Plain);
        var settings = new AppSettings();
        settings.RememberEcu(path, "gone");
        settings.LastEcu = "b";
        var session = Opened(path, context, settings);
        Assert.Equal("b", session.EcuId);
        Assert.False(session.FirstEcuChoice);
        Assert.Equal("b", settings.EcuFor(path));

        // When the last one is gone too, the tune is built for the ECU its program was written for, and the question is asked.
        var other = FakeTuneBuilds.WriteTune(folder, "older.hre", Plain);
        var lost = new AppSettings();
        lost.RememberEcu(other, "gone");
        lost.LastEcu = "also-gone";
        var fallback = Opened(other, context, lost);
        Assert.Equal("a", fallback.EcuId);
        Assert.True(fallback.FirstEcuChoice);
        Assert.Equal("gone", lost.EcuFor(other));
    });

    [Fact]
    public void OpeningRefusesEachKindOfFileWithItsReason() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var settings = OnEcu("a");
        TuneOpenResult.Refused Refused(string path, TuneOpenProblem problem) {
            var refused = Assert.IsType<TuneOpenResult.Refused>(TuneSession.Open(path, context, settings));
            Assert.Equal(problem, refused.Problem);
            return refused;
        }

        Refused("bad\0name.hre", TuneOpenProblem.BadName);
        var missing = Refused(Path.Combine(folder, "missing.hre"), TuneOpenProblem.NotFound);
        Assert.Equal("missing.hre", missing.FileName);
        Refused(Directory.CreateDirectory(Path.Combine(folder, "a folder.hre")).FullName, TuneOpenProblem.IsFolder);

        var notToml = Refused(FakeTuneBuilds.WriteTune(folder, "text.hre", "this is not a tune {\n"), TuneOpenProblem.NotATune);
        Assert.NotNull(notToml.Detail);
        var binary = Path.Combine(folder, "binary.hre");
        File.WriteAllBytes(binary, [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 37 % 256))]);
        Refused(binary, TuneOpenProblem.NotATune);
        var large = Path.Combine(folder, "large.hre");
        File.WriteAllText(large, Plain + new string('#', (int)TuneSession.LargestFile));
        Refused(large, TuneOpenProblem.NotATune);

        var newer = Refused(FakeTuneBuilds.WriteTune(folder, "newer.hre", "hre = 2\nbase = \"minibase\"\nbase_version = 2\nfuture = 1\n"), TuneOpenProblem.NewerFormat);
        Assert.NotNull(newer.Detail);
        var twice = Refused(FakeTuneBuilds.WriteTune(folder, "twice.hre", WithEdits(("tbl_fuel", 1, 5), ("tbl_fuel", 1, 6))), TuneOpenProblem.Damaged);
        Assert.Contains("tbl_fuel", twice.Detail);
        var unknown = Refused(FakeTuneBuilds.WriteTune(folder, "unknown.hre", "hre = 1\nbase = \"nope\"\nbase_version = 1\n"), TuneOpenProblem.UnknownBase);
        Assert.Equal("nope", unknown.BaseId);
        var newerBase = Refused(FakeTuneBuilds.WriteTune(folder, "newer-base.hre", "hre = 1\nbase = \"minibase\"\nbase_version = 3\n"), TuneOpenProblem.NewerBase);
        Assert.Equal("minibase", newerBase.BaseId);
        Assert.Equal("minibase", newerBase.BaseName);

        var held = FakeTuneBuilds.WriteTune(folder, "held.hre", Plain);
        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            var inUse = Refused(held, TuneOpenProblem.InUse);
            Assert.NotNull(inUse.SystemMessage);
        }

        Assert.Equal(0, gate.Started);
        Assert.False(Directory.Exists(Path.Combine(folder, "builds")));
    });

    [Fact]
    public void ATuneFromAnOlderBaseOpensAndTakesTheNewVersionWhenSaved() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "older.hre", "hre = 1\nbase = \"minibase\"\nbase_version = 1\n");
        var session = Opened(path, context, OnEcu("a"));
        Assert.Equal(BaseAge.Older, session.Age);
        Assert.False(session.IsDirty);
        Assert.Equal(1, session.Saved.BaseVersion);
        Idle(session);
        Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.Equal(BaseAge.Same, session.Age);
        Assert.Contains("base_version = 2\n", File.ReadAllText(path));
        Assert.Equal(2, TuneFile.Parse(File.ReadAllText(path)).BaseVersion);
        Assert.False(session.IsDirty);
    });

    [Fact]
    public void TheListOfEcusPutsTheProgramsOwnFirst() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "list.hre", Plain), context, OnEcu("a"));
        Assert.Equal(["a", "b", "c"], session.Choices.Select(c => c.Ecu.Id));
        Assert.Equal([FitState.Fits, FitState.FitsWithOpenPoints, FitState.CannotBuild], session.Choices.Select(c => c.State));
        Assert.Same(FakeTuneBuilds.EcuB, session.Choices[1].Ecu);

        // An ECU of the program without an ECU file is listed under its id; the others follow by name, capitals aside.
        var z = new EcuDef("z", "another board", "One more.", false, null, [], []);
        var sparse = Started(context with { Ecus = [FakeTuneBuilds.EcuC, z, FakeTuneBuilds.EcuA] }, OnEcu("a"));
        Assert.Equal(["a", "b", "z", "c"], sparse.Choices.Select(c => c.Ecu.Id));
        Assert.Equal(new EcuDef("b", "b", "", false, null, [], []), sparse.Choices[1].Ecu);
        Assert.Equal(FitState.FitsWithOpenPoints, sparse.Choices[1].State);
        Assert.Equal(FitState.CannotBuild, sparse.Choices[2].State);
    });

    [Fact]
    public void PickingAnEcuRebuildsAndDoesNotMakeTheTuneUnsaved() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "pick.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.Equal(0x11, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        var changed = 0;
        session.TuneChanged += () => changed++;
        session.PickEcu("b");
        Idle(session);
        Assert.Equal(0x22, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        Assert.False(session.IsDirty);
        Assert.Equal(0, changed);
    });

    [Fact]
    public void PickingAnotherEcuAndBackGivesTheFirstImageAndLeavesTheFileAsItWas() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "back.hre", WithEdits(("tbl_fuel", 4, 99)));
        var before = File.ReadAllBytes(path);
        var session = Opened(path, context, OnEcu("a"));
        Idle(session);
        var first = ImageOf(session);
        Assert.Equal(99, first[FakeTuneBuilds.TblFuel + 4]);
        session.PickEcu("b");
        Idle(session);
        Assert.False(session.IsDirty);
        Assert.Equal(0x22, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        session.PickEcu("a");
        Idle(session);
        Assert.False(session.IsDirty);
        Assert.Equal(first, ImageOf(session));
        Assert.Equal(before, File.ReadAllBytes(path));
    });

    [Fact]
    public void AnEcuTheBaseCannotBuildShowsTheTuneReadOnlyAsBuiltForTheFirstEcu() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "c.hre", Plain), context, OnEcu("b"));
        Idle(session);
        session.PickEcu("c");
        Assert.Equal("a", session.BuildEcu.Id);
        Idle(session);
        Assert.Equal("c", session.EcuId);
        Assert.Equal(FitState.CannotBuild, session.Fit.State);
        Assert.Equal("a", session.Shown!.EcuId);
        Assert.True(Document(session).IsReadOnly);
        Assert.Equal(0x11, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        Assert.False(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));
        Assert.False(session.IsDirty);

        // Back on an ECU the program builds for, the tune can be changed again.
        session.PickEcu("a");
        Idle(session);
        Assert.False(Document(session).IsReadOnly);
    });

    [Fact]
    public void AnEcuTheBaseCannotBuildIsReadOnlyAtOnceWhenTheImageStaysTheSame() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "c-now.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x33)]));
        var edited = Document(session);
        var shown = 0;
        session.ShownChanged += () => shown++;

        // Built for a either way: the image on screen is shown again, read only, and nothing is built.
        gate.Hold();
        session.PickEcu("c");
        Assert.False(session.IsBuilding);
        Assert.Equal(1, shown);
        Assert.NotSame(edited, Document(session));
        Assert.True(Document(session).IsReadOnly);
        Assert.Equal(0x33, ImageOf(session)[FakeTuneBuilds.TblFuel]);
        Assert.False(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x44)]));
        Assert.False(edited.IsReadOnly, "the document left behind is not the one on screen");

        // And back: it can be changed again at once, with the edit still in it.
        session.PickEcu("a");
        Assert.False(session.IsBuilding);
        Assert.False(Document(session).IsReadOnly);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x44)]));
        Assert.Equal([Edit("tbl_fuel", 0, 0x33), Edit("tbl_fuel", 1, 0x44)], session.Current.Overlay.Edits);
        Assert.Equal(1, gate.Started);
        gate.Release();
    });

    [Fact]
    public void AFeatureTheProgramDoesNotKnowStaysInTheFile() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "unknown-feature.hre", Plain + "\n[features]\nFEATURE_GONE = true\n");
        var session = Opened(path, context, OnEcu("a"));
        Idle(session);
        session.SetFeature("FEATURE_X", false);
        Idle(session);
        Assert.IsType<SaveResult.Saved>(session.Save(path));
        var saved = TuneFile.Parse(File.ReadAllText(path));
        Assert.True(saved.Features["FEATURE_GONE"]);
        Assert.False(saved.Features["FEATURE_X"]);
    });

    [Fact]
    public void AClosedSessionDoesNothing() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "closed.hre", Plain);
        var before = File.ReadAllBytes(path);
        var session = Opened(path, context, new AppSettings());
        Idle(session);
        var raised = 0;
        session.TuneChanged += () => raised++;
        session.EcuChanged += () => raised++;
        session.ShownChanged += () => raised++;
        session.BuildingChanged += () => raised++;
        session.Dispose();

        session.PickEcu("b");
        session.SetFeature("FEATURE_X", false);
        session.SetOption("DATALOG_PROTOCOL", "third");
        Assert.IsType<SaveResult.Refused>(session.Save(path));
        Assert.Equal(0, raised);
        Assert.Equal("a", session.EcuId);
        Assert.False(session.IsDirty);
        Assert.False(session.IsBuilding);
        Assert.Equal(1, gate.Started);
        Assert.Equal(before, File.ReadAllBytes(path));
    });

    [Fact]
    public void AnEditInTheTableBecomesAnEditOfTheTune() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "edit.hre", Plain), context, OnEcu("a"));
        Idle(session);
        var changed = 0;
        session.TuneChanged += () => changed++;
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 2, 0x77)]));
        Assert.Equal([Edit("tbl_fuel", 2, 0x77)], session.Current.Overlay.Edits);
        Assert.True(session.IsDirty);
        Assert.Equal(1, changed);
        Assert.Empty(session.Saved.Overlay.Edits);
    });

    [Fact]
    public void UndoingEveryEditLeavesTheTuneAsItWasSaved() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "undo.hre", WithEdits(("tbl_fuel", 5, 9), ("tbl_fuel", 1, 8))), context, OnEcu("a"));
        Assert.False(session.IsDirty);
        Assert.Equal([Edit("tbl_fuel", 1, 8), Edit("tbl_fuel", 5, 9)], session.Saved.Overlay.Edits);
        Idle(session);
        var document = Document(session);
        Assert.True(document.Apply("Change", [(FakeTuneBuilds.TblFuel + 3, 0x01)]));
        Assert.True(session.IsDirty);
        Assert.True(document.Undo());
        Assert.False(session.IsDirty);
        Assert.Equal(session.Saved, session.Current);
    });

    [Fact]
    public void AnEditMadeWhileTheRomIsBuiltIsKept() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "during.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.Equal(1, gate.Started);
        gate.Hold();
        session.PickEcu("b");
        Until(() => gate.Started == 2, "the build for b to start");
        Assert.True(session.IsBuilding);

        // The image still on screen is the one built for a; the edit goes into the tune at once.
        Assert.Equal("a", session.Shown!.EcuId);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x66)]));
        Assert.Equal([Edit("tbl_fuel", 1, 0x66)], session.Current.Overlay.Edits);

        gate.Release();
        Idle(session);
        Assert.Equal(3, gate.Started);
        Assert.Equal([Edit("tbl_fuel", 1, 0x66)], session.Current.Overlay.Edits);
        Assert.Equal("b", session.Shown!.EcuId);
        Assert.Equal(0x66, ImageOf(session)[FakeTuneBuilds.TblFuel + 1]);
        Assert.Equal(0x22, ImageOf(session)[FakeTuneBuilds.EcuByte]);
        Assert.Equal(session.Current, session.Shown.Job.Tune);
    });

    [Fact]
    public void SwitchingAFeatureRebuildsAndMarksTheTuneUnsaved() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "feature.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.Equal(1, ImageOf(session)[FakeTuneBuilds.FeatureByte]);
        var changed = 0;
        session.TuneChanged += () => changed++;
        session.SetFeature("FEATURE_X", false);
        Assert.True(session.IsDirty);
        Assert.Equal(1, changed);
        Assert.False(session.Current.Features["FEATURE_X"]);
        Idle(session);
        Assert.Equal(0, ImageOf(session)[FakeTuneBuilds.FeatureByte]);
    });

    [Fact]
    public void SwitchingAFeatureBackLeavesTheTuneAsItWas() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "back.hre", Plain), context, OnEcu("a"));
        session.SetFeature("FEATURE_X", false);
        session.SetFeature("FEATURE_X", true);
        Assert.False(session.IsDirty);
        Assert.True(session.Current.Equals(session.Saved));
        Assert.Empty(session.Current.Features);

        // A file that names the feature keeps naming it.
        var named = FakeTuneBuilds.WriteTune(folder, "named.hre", Plain + "\n[features]\nFEATURE_X = true\n");
        var before = File.ReadAllBytes(named);
        var other = Opened(named, context, OnEcu("a"));
        other.SetFeature("FEATURE_X", false);
        other.SetFeature("FEATURE_X", true);
        Assert.False(other.IsDirty);
        Assert.True(other.Current.Features["FEATURE_X"]);
        Idle(other);
        Assert.IsType<SaveResult.Saved>(other.Save(named));
        Assert.Equal(before, File.ReadAllBytes(named));
    });

    [Fact]
    public void ChoosingAnOptionRebuilds() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "option.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.Equal(0, ImageOf(session)[FakeTuneBuilds.OptionByte]);
        session.SetOption("DATALOG_PROTOCOL", "third");
        Assert.True(session.IsDirty);
        Assert.Equal("third", session.Current.Options["DATALOG_PROTOCOL"]);
        Idle(session);
        Assert.Equal(2, ImageOf(session)[FakeTuneBuilds.OptionByte]);
        session.SetOption("DATALOG_PROTOCOL", "stock");
        Assert.False(session.IsDirty);
        Idle(session);
        Assert.Equal(0, ImageOf(session)[FakeTuneBuilds.OptionByte]);
    });

    [Fact]
    public void ASettingTheProgramDoesNotHaveIsRefused() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "refused.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.Throws<ArgumentException>(() => session.SetFeature("FEATURE_NOPE", true));
        Assert.Throws<ArgumentException>(() => session.SetOption("NOPE", "stock"));
        Assert.Throws<ArgumentException>(() => session.SetOption("DATALOG_PROTOCOL", "warp"));
        Assert.Throws<ArgumentException>(() => session.PickEcu("zz"));
        Assert.False(session.IsDirty);
        Assert.Equal("a", session.EcuId);
        Assert.False(session.IsBuilding);
        Assert.Equal(1, gate.Started);
    });

    [Fact]
    public void NotesTypedWithWindowsLineEndingsAreSavedWithPlainOnes() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "notes.hre", Plain);
        var session = Opened(path, context, OnEcu("a"));
        Idle(session);
        var changed = 0;
        session.TuneChanged += () => changed++;
        Document(session).SetNotes("Stage 1.\r\n240 cc injectors.\r\n");
        Assert.Equal("Stage 1.\n240 cc injectors.\n", session.Current.Notes);
        Assert.True(session.IsDirty);
        Assert.Equal(1, changed);
        Assert.IsType<SaveResult.Saved>(session.Save(path));
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("\r", text);
        Assert.Equal("Stage 1.\n240 cc injectors.\n", TuneFile.Parse(text).Notes);
        Assert.False(session.IsDirty);
    });

    [Fact]
    public void SavingWritesTheTuneAndKeepsTheFirstCopy() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "save.hre", WithEdits(("tbl_fuel", 5, 9)));
        var original = File.ReadAllBytes(path);
        var session = Opened(path, context, OnEcu("a"));
        Idle(session);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x10)]));
        var changed = 0;
        session.TuneChanged += () => changed++;

        var saved = Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.Equal(new SaveResult.Saved(path, path + RomSession.BackupSuffix, ChecksumCorrected: false), saved);
        Assert.Equal(original, File.ReadAllBytes(path + RomSession.BackupSuffix));
        Assert.False(session.IsDirty);
        Assert.Equal(1, changed);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal((byte)'h', bytes[0]);
        Assert.Equal(session.Saved, TuneFile.Parse(Encoding.UTF8.GetString(bytes)));
        Assert.Equal([Edit("tbl_fuel", 0, 0x10), Edit("tbl_fuel", 5, 9)], session.Saved.Overlay.Edits);
        Assert.False(File.Exists(path + ".tmp"));

        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x11)]));
        var again = Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.Null(again.Backup);
        Assert.Equal(original, File.ReadAllBytes(path + RomSession.BackupSuffix));
        Assert.Equal(session.Saved, TuneFile.Parse(File.ReadAllText(path)));
    });

    [Fact]
    public void ATuneStartedWithValuesIsUnsavedAndOffersItsName() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var start = new Tune {
            Base = "minibase",
            BaseVersion = 1,
            Notes = "From a ROM.",
            Overlay = new Overlay([new OverlayEdit("tbl_fuel", 3, 0x66), new OverlayEdit("tbl_fuel", 1, 0x99)]),
        };
        var session = TuneSession.New(FakeTuneBuilds.MiniBase, context, OnEcu("a"), start, "mine.hre");
        sessions.Add(session);
        Assert.Null(session.Path);
        Assert.Equal("New tune", session.FileName);
        Assert.Equal("mine.hre", session.SuggestedName);
        // What it holds is in no file, so it is a change from the first moment; it is on the program's version, its values in order.
        Assert.True(session.IsDirty);
        Assert.Equal(new Tune { Base = "minibase", BaseVersion = 2 }, session.Saved);
        Assert.Equal(2, session.Current.BaseVersion);
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99), new OverlayEdit("tbl_fuel", 3, 0x66)], session.Current.Overlay.Edits);
        Idle(session);
        Assert.Equal(1, gate.Started);
        Assert.Equal(0x99, session.Shown!.Document!.Image[FakeTuneBuilds.TblFuel + 1]);
        Assert.Equal(0x66, session.Shown.Document.Image[FakeTuneBuilds.TblFuel + 3]);
        Assert.False(session.Shown.Document.CanUndo);

        var path = Path.Combine(folder, "mine.hre");
        Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.False(session.IsDirty);
        Assert.Equal(session.Current, TuneFile.Load(path));
        Assert.Equal("From a ROM.", TuneFile.Load(path).Notes);

        // A tune started nowhere offers no name, and one for another program is not started.
        Assert.Null(Started(context, OnEcu("a")).SuggestedName);
        Assert.Throws<ArgumentException>(() => TuneSession.New(FakeTuneBuilds.MiniBase, context, OnEcu("a"), start with { Base = "other" }, null));
    });

    [Fact]
    public void ANewTuneIsSavedUnderTheNameGiven() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var settings = OnEcu("b");
        var session = Started(context, settings);
        Assert.Null(session.Path);
        Assert.Equal("New tune", session.FileName);
        Assert.Equal("tune-b.bin", session.ExportName);
        Assert.Equal(new Tune { Base = "minibase", BaseVersion = 2 }, session.Saved);
        Assert.False(session.IsDirty);
        Idle(session);
        Assert.Equal(1, gate.Started);
        Assert.Equal("b", session.Shown!.EcuId);

        var path = Path.Combine(folder, "fresh.hre");
        var saved = Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.Null(saved.Backup);
        Assert.Equal(path, session.Path);
        Assert.Equal("fresh.hre", session.FileName);
        Assert.Equal("fresh-b.bin", session.ExportName);
        Assert.False(File.Exists(path + RomSession.BackupSuffix));
        Assert.Equal("b", settings.EcuFor(path));
        Assert.Equal(Plain, File.ReadAllText(path));
    });

    [Fact]
    public void SavingToAFileInUseSaysSoAndKeepsTheChanges() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "held.hre", Plain);
        var session = Opened(path, context, OnEcu("a"));
        Idle(session);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x10)]));
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            var refused = Assert.IsType<SaveResult.Refused>(session.Save(path));
            Assert.Equal(SaveProblem.InUse, refused.Problem);
            Assert.Equal("held.hre", refused.FileName);
        }
        Assert.True(session.IsDirty);
        Assert.Equal([Edit("tbl_fuel", 0, 0x10)], session.Current.Overlay.Edits);
        Assert.Equal(Plain, File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.False(File.Exists(path + RomSession.BackupSuffix));
    });

    [Fact]
    public void ExportWritesTheRomForThePickedEcuUnderItsName() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain), context, OnEcu("a"));
        Idle(session);
        session.PickEcu("b");
        Idle(session);
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 3, 0x99)]));
        Assert.Equal("mytune-b.bin", session.ExportName);

        var path = Path.Combine(folder, session.ExportName);
        Assert.Equal(new ExportResult.Written(path, "b"), session.Export(path));
        var written = File.ReadAllBytes(path);
        Assert.Equal(Checksum.Fix(Document(session).Image).ToArray(), written);
        Assert.Equal(0x8000, written.Length);
        Assert.Equal(0x22, written[FakeTuneBuilds.EcuByte]);
        Assert.Equal(0x99, written[FakeTuneBuilds.TblFuel + 3]);
        Assert.True(Checksum.IsValid(new RomImage(written)));
        Assert.False(File.Exists(path + ".tmp"));

        // A file that is there is replaced, and no copy is kept.
        Assert.IsType<ExportResult.Written>(session.Export(path));
        Assert.False(File.Exists(path + RomSession.BackupSuffix));
    });

    [Fact]
    public void ExportIsRefusedForAnEcuThatCannotBeBuilt() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "c.hre", Plain), context, OnEcu("a"));
        session.PickEcu("c");
        Idle(session);
        Assert.Equal("c-c.bin", session.ExportName);
        var path = Path.Combine(folder, session.ExportName);
        var refused = Assert.IsType<ExportResult.Refused>(session.Export(path));
        Assert.Equal(ExportProblem.CannotBuild, refused.Problem);
        Assert.False(File.Exists(path));
    });

    [Fact]
    public void ExportIsRefusedWhileTheRomIsBuilt() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "busy.hre", Plain), context, OnEcu("a"));
        Idle(session);
        gate.Hold();
        session.PickEcu("b");
        var path = Path.Combine(folder, session.ExportName);
        var refused = Assert.IsType<ExportResult.Refused>(session.Export(path));
        Assert.Equal(ExportProblem.NotReady, refused.Problem);
        Assert.False(File.Exists(path));

        gate.Release();
        Idle(session);
        Assert.Equal(new ExportResult.Written(path, "b"), session.Export(path));
        Assert.Equal(0x22, File.ReadAllBytes(path)[FakeTuneBuilds.EcuByte]);
    });

    [Fact]
    public void ExportToAFileInUseSaysSo() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "held.hre", Plain), context, OnEcu("a"));
        Idle(session);
        var path = Path.Combine(folder, session.ExportName);
        File.WriteAllText(path, "in use");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            var refused = Assert.IsType<ExportResult.Refused>(session.Export(path));
            Assert.Equal(ExportProblem.InUse, refused.Problem);
            Assert.Equal("held-a.bin", refused.FileName);
        }
        Assert.Equal("in use", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    });

    [Fact]
    public void WithoutTheAssemblerTheTuneOpensButIsNotBuilt() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "nothing.hre", Plain);
        var session = Opened(path, context with { Build = null }, OnEcu("a"));
        Assert.False(session.CanBuild);
        Assert.False(session.IsBuilding);
        Assert.True(session.WhenIdle().IsCompleted);
        Assert.Null(session.Shown);
        session.PickEcu("b");
        session.SetFeature("FEATURE_X", false);
        Assert.False(session.IsBuilding);
        Assert.Null(session.Shown);
        Assert.True(session.IsDirty);
        Assert.Equal(ExportProblem.NotReady, Assert.IsType<ExportResult.Refused>(session.Export(Path.Combine(folder, "x.bin"))).Problem);
        Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.False(Directory.Exists(Path.Combine(folder, "builds")));
    });

    [Fact]
    public void ABuildThatThrowsIsToldAndShowsNoTables() => Isolated(() => {
        var (folder, _, context) = Setup();
        var failing = context with { Build = (_, _, _, _, _) => Task.FromException<BuildResult>(new BuildToolException("could not start the assembler")) };
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "throws.hre", Plain), failing, OnEcu("a"));
        Idle(session);
        Assert.IsType<BuildToolException>(session.BuildFailure);
        Assert.Null(session.Shown);
        Assert.False(session.IsBuilding);
    });

    [Fact]
    public void AnEditThatCannotBeMadeGivesNoTablesButTheTuneStays() => Isolated(() => {
        var (folder, _, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "lost.hre", WithEdits(("no_such_symbol", 0, 1))), context, OnEcu("a"));
        Idle(session);
        Assert.NotNull(session.Shown);
        Assert.Null(session.Shown.Document);
        Assert.Empty(session.Shown.Defs);
        Assert.Null(session.BuildFailure);
        Assert.Contains(session.Shown.Result.Problems, p => p.Contains("no_such_symbol"));
        Assert.Equal(ExportProblem.NotReady, Assert.IsType<ExportResult.Refused>(session.Export(Path.Combine(folder, "x.bin"))).Problem);
    });

    [Fact]
    public void ClosingStopsTheBuildAndRemovesTheBuildFolder() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "close.hre", Plain), context, OnEcu("a"));
        Idle(session);
        Assert.True(Directory.Exists(session.BuildFolder));
        Assert.StartsWith(Path.Combine(folder, "builds"), session.BuildFolder);
        gate.Hold();
        session.PickEcu("b");
        Until(() => gate.Started == 2, "the build for b to start");
        var raised = 0;
        session.ShownChanged += () => Interlocked.Increment(ref raised);
        session.BuildingChanged += () => Interlocked.Increment(ref raised);

        session.Dispose();
        Idle(session);
        Assert.Equal(1, gate.Cancelled);
        Until(() => !Directory.Exists(session.BuildFolder), "the build folder to go");
        Assert.Equal(0, Volatile.Read(ref raised));
        session.Dispose();
    });

    [Fact]
    public void EachBuildMarksItsFolderAsInUse() => Isolated(() => {
        var (folder, _, context) = Setup();
        var seen = new List<DateTime?>();
        var fake = context.Build!;
        var watching = context with {
            Build = (romBase, tune, ecu, buildFolder, cancel) => {
                lock (seen) seen.Add(Directory.Exists(buildFolder) ? Directory.GetLastWriteTimeUtc(buildFolder) : null);
                return fake(romBase, tune, ecu, buildFolder, cancel);
            },
        };
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "touch.hre", Plain), watching, OnEcu("a"));
        Idle(session);
        Directory.SetLastWriteTimeUtc(session.BuildFolder, DateTime.UtcNow.AddDays(-3));
        session.PickEcu("b");
        Idle(session);
        lock (seen) {
            Assert.Equal(2, seen.Count);
            Assert.Null(seen[0]);
            Assert.True(seen[1] > DateTime.UtcNow.AddHours(-1), "the folder was not marked before the build");
        }
    });

    [AssemblerFact]
    public void TheMiniBaseTuneIsBuiltAndExportedAsTheLibraryBuildsIt() => Isolated(() => {
        var folder = NewFolder();
        var context = new TuneContext([FakeTuneBuilds.MiniBase], [FakeTuneBuilds.EcuA, FakeTuneBuilds.EcuB], Path.Combine(folder, "builds")) {
            Build = TuneContext.With(Tools.Assembler!),
        };
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "real.hre", WithEdits(("tbl_fuel", 4, 99))), context, OnEcu("a"));
        Idle(session);
        Assert.Null(session.BuildFailure);
        session.PickEcu("b");
        Idle(session);
        // A change made in the window, as a cell of the table would make it.
        var fuel = (int)session.Shown!.Result.Map!.Get("tbl_fuel")!.Value;
        Assert.True(Document(session).Apply("Change", [(fuel + 1, 0x55)]));
        Assert.Contains(Edit("tbl_fuel", 1, 0x55), session.Current.Overlay.Edits);
        var path = Path.Combine(folder, session.ExportName);
        Assert.Equal(new ExportResult.Written(path, "b"), session.Export(path));

        var expected = TuneBuilder.BuildAsync(FakeTuneBuilds.MiniBase, session.Current, "b", Tools.Assembler!, Path.Combine(folder, "library")).WaitAsync(TimeSpan.FromMinutes(1)).GetAwaiter().GetResult();
        Assert.True(expected.Succeeded);
        Assert.Equal(expected.Image!.ToArray(), File.ReadAllBytes(path));
        Assert.Equal(99, File.ReadAllBytes(path)[0x104]);
        Assert.Equal(0x55, File.ReadAllBytes(path)[fuel + 1]);
    });

    [Fact]
    public void AChangeToADocumentThatWasReplacedReachesTheTuneAndIsBuiltIn() => Isolated(() => {
        var (folder, gate, context) = Setup();
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "replaced.hre", Plain), context, OnEcu("a"));
        Idle(session);
        var replaced = Document(session);
        session.PickEcu("b");
        Idle(session);
        Assert.NotSame(replaced, Document(session));
        Assert.Equal(2, gate.Started);

        // A dialog that was open over the table of the ROM replaced is answered now: the change goes into the tune.
        gate.Hold();
        var changes = 0;
        session.TuneChanged += () => changes++;
        Assert.True(replaced.Apply("Change", [(FakeTuneBuilds.TblFuel + 2, 0x77)]));
        Assert.Equal([Edit("tbl_fuel", 2, 0x77)], session.Current.Overlay.Edits);
        Assert.True(session.IsDirty);
        Assert.Equal(1, changes);
        // The ROM on screen does not hold it: it is built again.
        Assert.True(session.IsBuilding);

        // A change on screen meanwhile is kept beside it.
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x66)]));
        Assert.Equal([Edit("tbl_fuel", 1, 0x66), Edit("tbl_fuel", 2, 0x77)], session.Current.Overlay.Edits);

        gate.Release();
        Idle(session);
        Assert.Equal("b", session.Shown!.EcuId);
        Assert.Equal(session.Current, session.Shown.Job.Tune);
        Assert.Equal(0x77, ImageOf(session)[FakeTuneBuilds.TblFuel + 2]);
        Assert.Equal(0x66, ImageOf(session)[FakeTuneBuilds.TblFuel + 1]);
        Assert.Equal(0x22, ImageOf(session)[FakeTuneBuilds.EcuByte]);

        // Once a build has ended after it, the document replaced is let go.
        var tune = session.Current;
        Assert.True(replaced.Apply("Change", [(FakeTuneBuilds.TblFuel + 3, 0x55)]));
        Assert.Equal(tune, session.Current);
        Assert.False(session.IsBuilding);
    });

    [Fact]
    public void PicksThatShowTheSameImageLetGoOfAllButTheDocumentTheyReplace() => Isolated(() => {
        var (folder, gate, context) = Setup();
        // On a: c is built as a, the ECU the program was written for, so each pick shows the same image again without a build.
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "picks.hre", Plain), context, OnEcu("a"));
        Idle(session);
        var first = Document(session);
        session.PickEcu("c");
        session.PickEcu("a");
        var third = Document(session);
        session.PickEcu("c");
        session.PickEcu("a");
        Assert.Equal(1, gate.Started);
        Assert.False(session.IsBuilding);
        // Followed: the one on screen and the one it replaced, however many picks came before.
        Assert.Equal(2, session.FollowedCount);

        // The documents of earlier picks are let go: a change in them is not one of the tune.
        var tune = session.Current;
        Assert.True(first.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x71)]));
        Assert.True(third.Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x72)]));
        Assert.Equal(tune, session.Current);
        Assert.False(session.IsBuilding);

        // The one on screen still is.
        Assert.True(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel + 2, 0x73)]));
        Assert.Equal([Edit("tbl_fuel", 2, 0x73)], session.Current.Overlay.Edits);
    });

    [Fact]
    public void PickingAnEcuThatCannotBeBuiltMakesTheImageOnScreenReadOnlyAtOnce() => Isolated(() => {
        var (folder, gate, context) = Setup();
        // Shown as built for b: c is built as a, the ECU the program was written for.
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "other.hre", Plain), context, OnEcu("b"));
        Idle(session);
        Assert.False(Document(session).IsReadOnly);
        gate.Hold();
        session.PickEcu("c");
        Assert.True(session.IsBuilding);
        Assert.Equal("b", session.Shown!.EcuId);
        Assert.True(Document(session).IsReadOnly);
        Assert.False(Document(session).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));
        Assert.False(session.IsDirty);
        gate.Release();
        Idle(session);
        Assert.Equal("a", session.Shown!.EcuId);
        Assert.True(Document(session).IsReadOnly);

        // And while another build runs.
        var running = Opened(FakeTuneBuilds.WriteTune(folder, "running.hre", Plain), context, OnEcu("a"));
        Idle(running);
        gate.Hold();
        running.PickEcu("b");
        Until(() => gate.Started == 4, "the build for b to start");
        Assert.False(Document(running).IsReadOnly);
        running.PickEcu("c");
        Assert.True(Document(running).IsReadOnly);
        Assert.False(Document(running).Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));
        Assert.False(running.IsDirty);
        gate.Release();
        Idle(running);
        Assert.Equal("a", running.Shown!.EcuId);
        Assert.True(Document(running).IsReadOnly);
    });

    [AssemblerFact]
    public void AP28TuneEditedAndExportedForTheP07IsTheRomTheLibraryBuilds() => Isolated(() => {
        var folder = NewFolder();
        // The programs and ECUs as the application loads them, from the repository.
        var context = AppStartup.LoadTunes(Workspace.RepositoryRoot) with { BuildRoot = Path.Combine(folder, "builds"), Build = TuneContext.With(Tools.Assembler!) };
        var p28 = Assert.Single(context.Bases, b => b.Id == "p28-230");
        var session = TuneSession.New(p28, context, OnEcu("p28"));
        sessions.Add(session);
        Idle(session);
        Assert.Null(session.BuildFailure);
        Assert.Equal("p28", session.Shown!.EcuId);

        // A cell of a fuel table, raised as the window would.
        var fuel = session.Shown.Defs.First(d => d.Category == "Fuel" && d.Kind is ParamKind.Table);
        var document = Document(session);
        var at = fuel.Offset;
        var value = (byte)(document.Image[at] + 1);
        Assert.True(document.Apply("Change", [(at, value)]));
        Assert.Single(session.Current.Overlay.Edits);

        session.PickEcu("p07-lean");
        Idle(session);
        Assert.Null(session.BuildFailure);
        Assert.Equal("p07-lean", session.Shown!.EcuId);
        var path = Path.Combine(folder, session.ExportName);
        Assert.Equal(new ExportResult.Written(path, "p07-lean"), session.Export(path));

        var expected = TuneBuilder.BuildAsync(p28, session.Current, "p07-lean", Tools.Assembler!, Path.Combine(folder, "library")).WaitAsync(TimeSpan.FromMinutes(1)).GetAwaiter().GetResult();
        Assert.True(expected.Succeeded);
        var exported = File.ReadAllBytes(path);
        Assert.Equal(Checksum.Fix(expected.Image!).ToArray(), exported);
        var fuelOnP07 = expected.Defs.Single(d => d.Name == fuel.Name);
        Assert.Equal(value, exported[fuelOnP07.Offset]);
        Assert.True(Checksum.IsValid(new RomImage(exported)));
    });
}
