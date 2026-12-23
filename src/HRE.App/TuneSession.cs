using System.Text;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.App;

/// <summary>Why a tune file was not opened.</summary>
public enum TuneOpenProblem {
    NotFound,
    IsFolder,
    InUse,
    Denied,
    BadName,

    /// <summary>Windows gave another reason; <see cref="TuneOpenResult.Refused.SystemMessage"/> has its words.</summary>
    Unreadable,

    /// <summary>The file is not a tune at all: too large, not text of the kind a tune is, or without the format number.</summary>
    NotATune,

    /// <summary>The tune was written by a newer version of the program.</summary>
    NewerFormat,

    /// <summary>A tune, but something in it cannot be read.</summary>
    Damaged,

    /// <summary>The program the tune is made on is not one this copy has.</summary>
    UnknownBase,

    /// <summary>The tune was made on a newer version of its program than this copy has.</summary>
    NewerBase,
}

/// <summary>What came of opening a tune file: a session to work in, or the reason there is none.</summary>
public abstract record TuneOpenResult {
    public sealed record Opened(TuneSession Session) : TuneOpenResult;

    /// <summary>
    /// The file was left alone. <see cref="Detail"/> is what the library said, for the technical
    /// section only; <see cref="SystemMessage"/> what Windows said; <see cref="BaseId"/> and
    /// <see cref="BaseName"/> name the program the tune is made on, when that is the reason.
    /// </summary>
    public sealed record Refused(TuneOpenProblem Problem, string Path, string? Detail = null, string? SystemMessage = null, string? BaseId = null, string? BaseName = null) : TuneOpenResult {
        public string FileName => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : Path;
    }
}

/// <summary>Why a ROM was not exported.</summary>
public enum ExportProblem {
    /// <summary>The program has no build for the ECU picked.</summary>
    CannotBuild,

    /// <summary>The ROM for the ECU picked is not built yet, or could not be built.</summary>
    NotReady,

    InUse,
    Denied,
    BadName,

    /// <summary>Windows gave another reason; <see cref="ExportResult.Refused.SystemMessage"/> has its words.</summary>
    Unwritable,
}

/// <summary>What came of exporting: the ROM file written and the ECU it is for, or the reason there is none.</summary>
public abstract record ExportResult {
    public sealed record Written(string Path, string EcuId) : ExportResult;

    /// <summary>Nothing was written: a file that was there is as it was.</summary>
    public sealed record Refused(ExportProblem Problem, string Path, string? SystemMessage = null) : ExportResult {
        public string FileName => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : Path;
    }
}

/// <summary>An ECU in the selector, and how the tune's program fits it. Said as the selector shows it: name, state and whether it was run on a real engine computer.</summary>
public sealed record EcuChoice(EcuDef Ecu, FitState State) {
    public override string ToString() => Details.EcuItem(Ecu, State);
}

/// <summary>One build on screen. <see cref="Document"/> is null when the build gave no image.</summary>
public sealed class TuneView {
    public required BuildJob Job { get; init; }
    public required BuildResult Result { get; init; }
    public RomDocument? Document { get; init; }

    /// <summary>The parameters to show: none when there is no image to show them in.</summary>
    public IReadOnlyList<ParamDef> Defs => Document is null ? [] : Result.Defs;

    /// <summary>The ECU the image was built for.</summary>
    public string EcuId => Job.BuildEcuId;
}

/// <summary>
/// A tune opened from a file, or started new: the tune as last saved and as it is now, the program
/// it is made on, the ECU picked, and the build on screen. Every change of the image on screen is
/// turned back into edits of the tune, and so is a change of the image it replaced, until another
/// replaces it in turn; a change of the ECU, a feature or an option builds again.
/// The tune is the truth: a build that ends after the tune changed is thrown away and asked for
/// again, so no edit is lost to it. Used from the window's thread; builds run elsewhere and come
/// back through the <see cref="SynchronizationContext"/> current when the session was made.
/// </summary>
public sealed class TuneSession : IDisposable {
    /// <summary>A tune is a short text; a larger file is not read: it is not a tune.</summary>
    public const long LargestFile = 4 << 20;

    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    /// <summary>What <see cref="File.Replace(string, string, string?)"/> reports when the file to replace is held by another program.</summary>
    private const int UnableToRemoveReplaced = unchecked((int)0x80070497);

    private const string NewTuneName = "New tune";

    private readonly AppSettings settings;
    private readonly TuneBuildQueue queue;

    /// <summary>The documents whose changes go into the tune: the one on screen, and the one it replaced.</summary>
    private readonly Dictionary<RomDocument, Followed> followed = new(ReferenceEqualityComparer.Instance);

    private bool disposed;

    /// <summary>A document followed into the tune: the build it holds, the image as it was after its last change, and what was subscribed to it.</summary>
    private sealed class Followed(TuneView view, RomImage seen) {
        public TuneView View { get; } = view;
        public RomImage Seen { get; set; } = seen;
        public Action? Changed { get; set; }
        public Action? NotesChanged { get; set; }
    }

    /// <param name="saved">The tune as it counts as saved, when that is not <paramref name="tune"/>: a tune started with values in it has never been saved with them.</param>
    private TuneSession(string? path, Tune tune, RomBase romBase, BaseAge age, TuneContext context, AppSettings settings, Tune? saved = null) {
        Path = path;
        Base = romBase;
        Context = context;
        Age = age;
        this.settings = settings;
        Current = tune;
        Saved = saved ?? tune;
        Choices = ChoicesFor(romBase, context.Ecus);
        BuildFolder = BuildFolders.NewFolder(context.BuildRoot);

        var remembered = path is null ? null : Known(settings.EcuFor(path));
        var chosen = remembered ?? Known(settings.LastEcu);
        FirstEcuChoice = chosen is null;
        EcuId = chosen ?? romBase.WrittenFor.Id;
        if (!FirstEcuChoice) settings.RememberEcu(path, EcuId);

        queue = new TuneBuildQueue(Run, SynchronizationContext.Current);
        queue.Finished += OnFinished;
        queue.BusyChanged += OnBusyChanged;
        if (CanBuild) RequestBuild();
    }

    /// <summary>The file the tune was opened from or last saved to; null for a new tune never saved.</summary>
    public string? Path { get; private set; }

    /// <summary>The file's name, or "New tune".</summary>
    public string FileName => Path is null ? NewTuneName : System.IO.Path.GetFileName(Path);

    /// <summary>The program the tune is made on.</summary>
    public RomBase Base { get; }

    public TuneContext Context { get; }

    /// <summary>The tune as it is in its file (for a new tune, as it was started).</summary>
    public Tune Saved { get; private set; }

    /// <summary>The tune as it is now.</summary>
    public Tune Current { get; private set; }

    public bool IsDirty => !Current.Equals(Saved);

    /// <summary>How old the program version the tune was made on is, as it was opened; <see cref="BaseAge.Same"/> once saved.</summary>
    public BaseAge Age { get; private set; }

    /// <summary>No ECU had ever been picked when the tune was opened, and none has been picked since.</summary>
    public bool FirstEcuChoice { get; private set; }

    /// <summary>The ECU picked.</summary>
    public string EcuId { get; private set; }

    public EcuDef Ecu => EcuNamed(EcuId);

    /// <summary>How the program fits the ECU picked.</summary>
    public EcuFit Fit => EcuFits.Of(Base, Ecu);

    /// <summary>The ECU the build is for: the one picked when the program lists it, else the one the program was written for.</summary>
    public EcuDef BuildEcu => BuildEcuFor(EcuId);

    /// <summary>The ECUs the program builds for, in its order, then every other ECU the program knows, by name.</summary>
    public IReadOnlyList<EcuChoice> Choices { get; }

    /// <summary>The folder this tune is built in; deleted when the session is closed.</summary>
    public string BuildFolder { get; }

    /// <summary>Whether the assembler was found: without it the tune opens, but nothing is built.</summary>
    public bool CanBuild => Context.Build is not null;

    public bool IsBuilding => queue.IsBuilding;

    /// <summary>The build on screen; null before the first build ends, without the assembler, and after a build that threw.</summary>
    public TuneView? Shown { get; private set; }

    /// <summary>
    /// Whether the image on screen, as changed on screen since, is the ROM of the tune as it is now:
    /// built with the features and options it has. False while a change of them waits for its build,
    /// and while nothing is on screen.
    /// </summary>
    public bool ShowsCurrentProgram => Shown is { } shown && SameProgram(shown.Job.Tune, Current);

    /// <summary>Why the last build gave nothing; null after a build that gave a result.</summary>
    public Exception? BuildFailure { get; private set; }

    /// <summary>The byte of the checksum: never an edit of the tune, it is worked out on every build.</summary>
    public int ChecksumAt => Base.Manifest.RomSize - 1;

    /// <summary>The name proposed for the exported ROM: the tune's name and the ECU, as in <c>mytune-p28.bin</c>.</summary>
    public string ExportName => $"{(Path is null ? "tune" : System.IO.Path.GetFileNameWithoutExtension(Path))}-{EcuId}.bin";

    /// <summary><see cref="Shown"/> changed.</summary>
    public event Action? ShownChanged;

    /// <summary><see cref="IsBuilding"/> changed.</summary>
    public event Action? BuildingChanged;

    /// <summary><see cref="Current"/> or <see cref="Saved"/> changed, or the tune got another file.</summary>
    public event Action? TuneChanged;

    /// <summary><see cref="EcuId"/> or <see cref="FirstEcuChoice"/> changed.</summary>
    public event Action? EcuChanged;

    /// <summary>
    /// Reads a tune file and finds the program it is made on. Never throws for a file that is
    /// missing, unreadable or not a tune: the result says which, in a way that can be told to the user.
    /// When the assembler was found the first build is asked for at once.
    /// </summary>
    public static TuneOpenResult Open(string path, TuneContext context, AppSettings settings) {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        string full;
        try {
            full = System.IO.Path.GetFullPath(path);
        } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
            return new TuneOpenResult.Refused(TuneOpenProblem.BadName, path);
        }
        if (Directory.Exists(full)) return new TuneOpenResult.Refused(TuneOpenProblem.IsFolder, full);

        string text;
        try {
            var info = new FileInfo(full);
            if (!info.Exists) return new TuneOpenResult.Refused(TuneOpenProblem.NotFound, full);
            if (info.Length > LargestFile) return new TuneOpenResult.Refused(TuneOpenProblem.NotATune, full);
            text = File.ReadAllText(full);
        } catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
            return new TuneOpenResult.Refused(TuneOpenProblem.NotFound, full);
        } catch (UnauthorizedAccessException e) {
            return new TuneOpenResult.Refused(TuneOpenProblem.Denied, full, SystemMessage: e.Message);
        } catch (IOException e) when (e.HResult is SharingViolation or LockViolation) {
            return new TuneOpenResult.Refused(TuneOpenProblem.InUse, full, SystemMessage: e.Message);
        } catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException) {
            return new TuneOpenResult.Refused(TuneOpenProblem.Unreadable, full, SystemMessage: e.Message);
        }

        Tune tune;
        try {
            tune = TuneFile.Parse(text);
        } catch (HreFormatException e) {
            var problem = TuneFile.FormatVersionOf(text) switch {
                null => TuneOpenProblem.NotATune,
                > TuneFile.FormatVersion => TuneOpenProblem.NewerFormat,
                _ => TuneOpenProblem.Damaged,
            };
            return new TuneOpenResult.Refused(problem, full, Detail: e.Message);
        }

        if (RomBases.Find(context.Bases, tune.Base) is not { } romBase) {
            return new TuneOpenResult.Refused(TuneOpenProblem.UnknownBase, full, BaseId: tune.Base);
        }
        var age = romBase.AgeOf(tune);
        if (age == BaseAge.Newer) {
            return new TuneOpenResult.Refused(TuneOpenProblem.NewerBase, full, BaseId: romBase.Id, BaseName: romBase.Manifest.Name);
        }
        return new TuneOpenResult.Opened(new TuneSession(full, tune with { Overlay = OverlayOps.Sorted(tune.Overlay) }, romBase, age, context, settings));
    }

    /// <summary>A tune on <paramref name="romBase"/> with nothing changed, not yet saved anywhere.</summary>
    public static TuneSession New(RomBase romBase, TuneContext context, AppSettings settings) {
        ArgumentNullException.ThrowIfNull(romBase);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        return new TuneSession(null, new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version }, romBase, BaseAge.Same, context, settings);
    }

    /// <summary>
    /// A tune on <paramref name="romBase"/> that starts as <paramref name="start"/> (what was carried
    /// over from a ROM), not yet saved anywhere. It counts as changed from the first moment: what it
    /// holds is in no file. <paramref name="suggestedName"/> is the file name offered when it is
    /// first saved.
    /// </summary>
    public static TuneSession New(RomBase romBase, TuneContext context, AppSettings settings, Tune start, string? suggestedName) {
        ArgumentNullException.ThrowIfNull(romBase);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(start);
        if (start.Base != romBase.Id) throw new ArgumentException($"the tune is for the base {start.Base}, not {romBase.Id}", nameof(start));
        var blank = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
        var tune = start with { BaseVersion = romBase.Manifest.Version, Overlay = OverlayOps.Sorted(start.Overlay) };
        return new TuneSession(null, tune, romBase, BaseAge.Same, context, settings, blank) { SuggestedName = suggestedName };
    }

    /// <summary>The file name to offer when a tune that was started from a ROM is first saved; null otherwise.</summary>
    public string? SuggestedName { get; private init; }

    /// <summary>
    /// Picks the ECU the tune is shown and exported for, and builds for it. Not a change of the
    /// tune: it does not make it unsaved. The ECU already picked again does nothing, unless no ECU
    /// had been picked yet: then the pick is remembered, as it was the user's. When the build is
    /// for the same ECU as before (an ECU the program cannot be built for falls back to the one it
    /// was written for) and the image on screen is that of the tune, nothing is built: the image is
    /// shown again at once, read only or not as the new ECU wants. An ECU the program cannot be built
    /// for makes the image on screen read only at once in any case, while its build runs. After
    /// <see cref="Dispose"/>, does nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The id is not one of <see cref="Choices"/>.</exception>
    public void PickEcu(string ecuId) {
        if (disposed) return;
        if (Known(ecuId) is null) throw new ArgumentException($"the ECU {ecuId} is not one of the choices", nameof(ecuId));
        if (ecuId == EcuId && !FirstEcuChoice) return;
        var changed = ecuId != EcuId;
        var builtFor = BuildEcuFor(EcuId).Id;
        EcuId = ecuId;
        FirstEcuChoice = false;
        settings.RememberEcu(Path, ecuId);
        EcuChanged?.Invoke();
        if (!changed) return;
        if (BuildEcuFor(ecuId).Id == builtFor && Shown is { Document: { } document } shown && shown.EcuId == builtFor && SameProgram(shown.Job.Tune, Current)) {
            // The same image, so that a board the program cannot be built for is read only from now,
            // not only once a build that would give the same bytes has ended.
            Show(new TuneView {
                Job = shown.Job,
                Result = shown.Result,
                Document = new RomDocument(document.Image, Current.Notes) { IsReadOnly = Fit.State == FitState.CannotBuild },
            });
            return;
        }
        if (Fit.State == FitState.CannotBuild && Shown is { Document: { IsReadOnly: false } editable } before) {
            // Another image is to be built, but this ECU cannot be changed from the moment it is picked.
            Show(new TuneView {
                Job = before.Job,
                Result = before.Result,
                Document = new RomDocument(editable.Image, Current.Notes) { IsReadOnly = true },
            });
        }
        if (CanBuild) RequestBuild();
    }

    /// <summary>Switches a feature of the program on or off for this tune, and builds again. After <see cref="Dispose"/>, does nothing.</summary>
    /// <exception cref="ArgumentException">The program has no such feature.</exception>
    public void SetFeature(string key, bool on) {
        if (disposed) return;
        var feature = Base.Manifest.Features.FirstOrDefault(f => f.Key == key) ?? throw new ArgumentException($"the program has no feature {key}", nameof(key));
        var features = new SortedDictionary<string, bool>(Current.Features.ToDictionary(), StringComparer.Ordinal);
        if (Saved.Features.ContainsKey(key) || on != feature.Default) {
            features[key] = on;
        } else {
            features.Remove(key);
        }
        Change(Current with { Features = features });
    }

    /// <summary>Sets an option of the program to one of its choices for this tune, and builds again. After <see cref="Dispose"/>, does nothing.</summary>
    /// <exception cref="ArgumentException">The program has no such option, or the option no such choice.</exception>
    public void SetOption(string key, string choice) {
        if (disposed) return;
        var option = Base.Manifest.Options.FirstOrDefault(o => o.Key == key) ?? throw new ArgumentException($"the program has no option {key}", nameof(key));
        if (option.Choice(choice) is null) throw new ArgumentException($"the option {key} has no choice \"{choice}\"", nameof(choice));
        var options = new SortedDictionary<string, string>(Current.Options.ToDictionary(), StringComparer.Ordinal);
        if (Saved.Options.ContainsKey(key) || choice != option.Default) {
            options[key] = choice;
        } else {
            options.Remove(key);
        }
        Change(Current with { Options = options });
    }

    /// <summary>
    /// Writes the tune to <paramref name="path"/> and makes that its file. The text goes to a
    /// temporary file first and takes the place of the file in one step. The first time a file is
    /// replaced, it is kept beside it with <see cref="RomSession.BackupSuffix"/> added; a copy already
    /// there is never overwritten. The tune takes the version number of its program, and its notes
    /// are written with plain line endings. Never throws for a file that cannot be written: the
    /// result says why, and the changes stay. After <see cref="Dispose"/>, writes nothing and raises
    /// nothing: the result is a refusal.
    /// </summary>
    public SaveResult Save(string path) {
        if (disposed) return new SaveResult.Refused(SaveProblem.Unwritable, path);
        string full;
        try {
            full = System.IO.Path.GetFullPath(path);
        } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
            return new SaveResult.Refused(SaveProblem.BadName, path);
        }
        if (Directory.Exists(full)) return new SaveResult.Refused(SaveProblem.BadName, full);

        var written = Current with {
            BaseVersion = Base.Manifest.Version,
            Notes = Current.Notes.ReplaceLineEndings("\n"),
            Overlay = OverlayOps.Sorted(Current.Overlay),
        };
        var temporary = full + ".tmp";
        string? backup = null;
        try {
            File.WriteAllText(temporary, TuneFile.Render(written), new UTF8Encoding(false));
            if (File.Exists(full)) {
                if (!File.Exists(full + RomSession.BackupSuffix)) backup = full + RomSession.BackupSuffix;
                File.Replace(temporary, full, backup, ignoreMetadataErrors: true);
            } else {
                File.Move(temporary, full);
            }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            DeleteTemporary(temporary);
            return new SaveResult.Refused(SaveProblemOf(e), full, e.Message);
        }

        Path = full;
        Saved = Current = written;
        Age = BaseAge.Same;
        if (!FirstEcuChoice) settings.RememberEcu(full, EcuId);
        TuneChanged?.Invoke();
        return new SaveResult.Saved(full, backup, ChecksumCorrected: false);
    }

    /// <summary>
    /// Writes the ROM on screen, with its checksum corrected, to <paramref name="path"/>, for the ECU
    /// picked. A file that is there is replaced and no copy of it is kept: the dialog asked. Refused
    /// when the program cannot be built for the ECU picked, and while the ROM for it is not on
    /// screen. Never throws for a file that cannot be written: the result says why.
    /// </summary>
    public ExportResult Export(string path) {
        if (Fit.State == FitState.CannotBuild) return new ExportResult.Refused(ExportProblem.CannotBuild, path);
        if (IsBuilding || Shown is not { Document: { } document } view || view.EcuId != EcuId) return new ExportResult.Refused(ExportProblem.NotReady, path);

        string full;
        try {
            full = System.IO.Path.GetFullPath(path);
        } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
            return new ExportResult.Refused(ExportProblem.BadName, path);
        }
        if (Directory.Exists(full)) return new ExportResult.Refused(ExportProblem.BadName, full);

        var temporary = full + ".tmp";
        try {
            File.WriteAllBytes(temporary, Checksum.Fix(document.Image).Bytes);
            if (File.Exists(full)) {
                // Not File.Move: over a file another program holds it says "access denied", and the
                // user would be told the folder is not theirs instead of that the file is open.
                File.Replace(temporary, full, null, ignoreMetadataErrors: true);
            } else {
                File.Move(temporary, full);
            }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            DeleteTemporary(temporary);
            var problem = SaveProblemOf(e) switch {
                SaveProblem.Denied => ExportProblem.Denied,
                SaveProblem.InUse => ExportProblem.InUse,
                _ => ExportProblem.Unwritable,
            };
            return new ExportResult.Refused(problem, full, e.Message);
        }
        return new ExportResult.Written(full, EcuId);
    }

    /// <summary>Completes when no build runs or waits; after <see cref="Dispose"/>, when the stopped build has returned.</summary>
    public Task WhenIdle() => queue.WhenIdle();

    /// <summary>
    /// Completes once the session is closed, the build it stopped has returned and the build folder
    /// is gone; null until <see cref="Dispose"/>. Never faults: a folder that cannot be deleted is left for a later start.
    /// </summary>
    public Task? Closed { get; private set; }

    /// <summary>Stops the build that runs, lets go of the build on screen and, once the build has returned, deletes the build folder. Does not wait: <see cref="Closed"/> tells when that is done.</summary>
    public void Dispose() {
        if (disposed) return;
        disposed = true;
        queue.Dispose();
        foreach (var document in followed.Keys.ToList()) Unfollow(document);
        var folder = BuildFolder;
        Closed = queue.WhenIdle().ContinueWith(_ => BuildFolders.Delete(folder), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>The build, away from the window: the folder is marked in use, then the program is built in it.</summary>
    private Task<BuildResult> Run(BuildJob job, CancellationToken cancel) {
        BuildFolders.Touch(BuildFolder);
        return Context.Build!(Base, job.Tune, job.BuildEcuId, BuildFolder, cancel);
    }

    private void RequestBuild() => queue.Request(new BuildJob(Current, EcuId, BuildEcuFor(EcuId).Id));

    private void OnBusyChanged() => BuildingChanged?.Invoke();

    /// <summary>
    /// The latest build asked for has ended. One made for another ECU, or from a tune that has
    /// changed since in what goes into the ROM, is thrown away and the tune is built again: the
    /// edits made meanwhile are in the tune, not in that build.
    /// </summary>
    private void OnFinished(BuildDone done) {
        if (disposed) return;
        if (done.Job.BuildEcuId != BuildEcuFor(EcuId).Id || !SameRom(done.Job.Tune, Current)) {
            RequestBuild();
            return;
        }
        if (done.Failure is { } failure) {
            BuildFailure = failure;
            Show(null);
            return;
        }
        var result = done.Result!;
        BuildFailure = null;
        Show(new TuneView {
            Job = done.Job,
            Result = result,
            Document = result.Image is { } image ? new RomDocument(image, Current.Notes) { IsReadOnly = Fit.State == FitState.CannotBuild } : null,
        });
    }

    /// <summary>
    /// Puts a build on screen. The document it replaces is still followed until the next one is put
    /// on screen (the end of a build, or a pick of an ECU that shows the same image): a change made in
    /// it as it went (a dialog that was open over its table, a number being typed into a cell) still
    /// reaches the tune. The documents replaced before it are let go.
    /// </summary>
    private void Show(TuneView? view) {
        foreach (var old in followed.Keys.Where(d => !ReferenceEquals(d, Shown?.Document)).ToList()) Unfollow(old);
        // The session follows the new document before anyone else hears of it, so its handlers run first.
        if (view?.Document is { } document) Follow(document, view);
        Shown = view;
        ShownChanged?.Invoke();
    }

    /// <summary>How many documents are followed into the tune: for the tests.</summary>
    internal int FollowedCount => followed.Count;

    private void Follow(RomDocument document, TuneView view) {
        var entry = new Followed(view, document.Image);
        entry.Changed = () => OnImageChanged(document, entry);
        entry.NotesChanged = () => OnNotesChanged(document);
        document.Changed += entry.Changed;
        document.NotesChanged += entry.NotesChanged;
        followed[document] = entry;
    }

    private void Unfollow(RomDocument document) {
        if (!followed.Remove(document, out var entry)) return;
        document.Changed -= entry.Changed;
        document.NotesChanged -= entry.NotesChanged;
    }

    /// <summary>
    /// A cell changed, or a change was undone or done again: the bytes it touched become edits of
    /// the tune, measured against the build of that document. A change of a document the one on
    /// screen replaced is not in the image on screen: the ROM is built again with it.
    /// </summary>
    private void OnImageChanged(RomDocument document, Followed entry) {
        var before = entry.Seen;
        entry.Seen = document.Image;
        if (entry.View.Result is not { Assembled: { } assembled, Map: { } map } result) return;
        Current = Current with { Overlay = OverlayOps.TrackChange(Current.Overlay, before, document.Image, assembled, result.Defs, map, ChecksumAt) };
        TuneChanged?.Invoke();
        if (!ReferenceEquals(document, Shown?.Document) && CanBuild) RequestBuild();
    }

    /// <summary>The notes typed on screen; a document that was replaced no longer has the notes of the tune.</summary>
    private void OnNotesChanged(RomDocument document) {
        if (!ReferenceEquals(document, Shown?.Document)) return;
        Current = Current with { Notes = document.Notes.ReplaceLineEndings("\n") };
        TuneChanged?.Invoke();
    }

    private void Change(Tune next) {
        if (next.Equals(Current)) return;
        Current = next;
        TuneChanged?.Invoke();
        if (CanBuild) RequestBuild();
    }

    /// <summary>Whether two tunes build the same ROM: the notes and the version number of the program do not go into it.</summary>
    private static bool SameRom(Tune a, Tune b) => (a with { Notes = "", BaseVersion = 0 }).Equals(b with { Notes = "", BaseVersion = 0 });

    /// <summary>
    /// Whether the image built from <paramref name="built"/>, as changed on screen since, is the ROM of
    /// <paramref name="now"/>: the program, its features and its options are the same. The changed
    /// values need not be: every change of them came from that image.
    /// </summary>
    private static bool SameProgram(Tune built, Tune now) => SameRom(built with { Overlay = now.Overlay }, now);

    /// <summary>The id when it is one of <see cref="Choices"/>; null otherwise.</summary>
    private string? Known(string? ecuId) => ecuId is not null && Choices.Any(c => c.Ecu.Id == ecuId) ? ecuId : null;

    private EcuDef EcuNamed(string ecuId) => Choices.First(c => c.Ecu.Id == ecuId).Ecu;

    private EcuDef BuildEcuFor(string ecuId) =>
        Base.Manifest.Ecus.Any(e => e.Id == ecuId) ? EcuNamed(ecuId) : EcuNamed(Base.WrittenFor.Id);

    private static List<EcuChoice> ChoicesFor(RomBase romBase, IReadOnlyList<EcuDef> ecus) {
        var listed = romBase.Manifest.Ecus.Select(e => ecus.FirstOrDefault(d => d.Id == e.Id) ?? new EcuDef(e.Id, e.Id, "", false, null, [], []));
        var others = ecus.Where(d => romBase.Manifest.Ecus.All(e => e.Id != d.Id)).DistinctBy(d => d.Id).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);
        return [.. listed.Concat(others).Select(d => new EcuChoice(d, EcuFits.Of(romBase, d).State))];
    }

    private static SaveProblem SaveProblemOf(Exception e) => e switch {
        UnauthorizedAccessException => SaveProblem.Denied,
        IOException { HResult: SharingViolation or LockViolation or UnableToRemoveReplaced } => SaveProblem.InUse,
        _ => SaveProblem.Unwritable,
    };

    private static void DeleteTemporary(string temporary) {
        try {
            File.Delete(temporary);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // The half-written copy stays behind; the file itself was not touched.
        }
    }
}
