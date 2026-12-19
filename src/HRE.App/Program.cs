using HRE.Build;
using HRE.Definitions;

namespace HRE.App;

/// <summary>How the application sets itself up before its first window. The picture tool starts the same way.</summary>
public static class AppStartup {
    /// <summary>Dark colour mode, the current look of the standard controls, per-monitor scaling.</summary>
    public static void Configure() {
        Application.SetColorMode(SystemColorMode.Dark);
        Application.SetDefaultVisualStylesMode(VisualStylesMode.Net11);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
    }

    /// <summary>The definition packs that ship next to the program.</summary>
    public static (IReadOnlyList<DefinitionPack> Packs, IReadOnlyList<ProjectException> Errors) LoadPacks() =>
        DefinitionPacks.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "packs"));

    /// <summary>The bases and ECUs that ship next to the program, and what is needed to build a tune.</summary>
    public static TuneContext LoadTunes(string? programFolder = null) {
        var folder = programFolder ?? AppContext.BaseDirectory;
        var (bases, baseErrors) = RomBases.LoadDirectory(Path.Combine(folder, "bases"));
        var (ecus, ecuErrors) = Ecus.LoadDirectory(Path.Combine(folder, "ecus"));
        return new TuneContext(bases, ecus, BuildFolders.DefaultRoot) {
            Build = Rasm66kTool.Locate() is { } assembler ? TuneContext.With(assembler) : null,
            AssemblerPlaces = Rasm66kTool.Candidates(),
            Errors = [.. baseErrors, .. ecuErrors],
        };
    }
}

internal static class Program {
    /// <summary>How long the program waits, once its window has closed, for the build of the tune it let go of to end and its folder to go.</summary>
    private static readonly TimeSpan ClosingPatience = TimeSpan.FromSeconds(5);

    /// <summary>Starts the editor. A tune or a ROM file given on the command line is opened.</summary>
    [STAThread]
    private static void Main(string[] args) {
        AppStartup.Configure();
        var (packs, errors) = AppStartup.LoadPacks();
        var settingsPath = SettingsFile.DefaultPath;
        var settings = SettingsFile.Load(settingsPath);
        // Folders left by builds of a copy that did not close, a day old or more.
        BuildFolders.CleanUp(BuildFolders.DefaultRoot, DateTime.UtcNow.AddDays(-1));
        using var form = new MainForm(packs, errors, settings, AppStartup.LoadTunes());
        // A fault in a command is told in the window, which stays up: nothing here can damage a file.
        Application.ThreadException += (_, e) => form.ReportFault(e.Exception);
        if (args is [{ Length: > 0 } path, ..]) form.OpenFile(path);
        Application.Run(form);
        SettingsFile.Save(settingsPath, settings);
        // The window has closed and let go of its tune: the build it stopped and the deletion of its
        // folder run elsewhere, and the end of the process would cut them short. A moment is given
        // them; nothing is waited for when nothing was building.
        form.WhenTunesClosed().Wait(ClosingPatience);
    }
}
