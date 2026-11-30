using System.Text;
using System.Windows.Forms;
using HRE.App;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// Notes kept with a ROM: after the image in the ROM file, or in a text file beside it; read back
/// when the file is opened; and the page they are written on.
/// </summary>
public class NotesTests {
    private static readonly DefinitionPack[] Packs = [DefinitionPackTests.Mini()];

    private const string Written = "B16A2, 310 cc injectors.\r\n12 March: rev limit 8400.";

    private static RomSession Open(string path) => Assert.IsType<OpenResult.Opened>(RomSession.Open(path, Packs)).Session;

    [Fact]
    public void NotesGoAfterTheImageAndComeBackOff() {
        var image = DefinitionPackTests.MiniRom().ToArray();
        var file = RomNotes.Join(image, "Notes, with a degree sign: 10°");
        Assert.Equal(image, file[..image.Length]);
        Assert.Equal("HRENOTES"u8.ToArray(), file[^8..]);
        var (back, notes) = RomNotes.Split(file);
        Assert.Equal(image, back);
        Assert.Equal("Notes, with a degree sign: 10°", notes);

        // No notes, no block: the file is the image alone.
        Assert.Equal(image, RomNotes.Join(image, ""));
        var (plain, none) = RomNotes.Split(image);
        Assert.Equal(image, plain);
        Assert.Null(none);
    }

    [Fact]
    public void AnEndThatOnlyLooksLikeNotesIsPartOfTheImage() {
        var image = DefinitionPackTests.MiniRom().ToArray();
        byte[] Ending(uint length, byte[] text) => [.. image, .. text, .. BitConverter.GetBytes(length), .. "HRENOTES"u8.ToArray()];

        // A length longer than what is before it, a length that leaves no image, text that is not UTF-8.
        foreach (var file in new[] { Ending(uint.MaxValue, []), Ending((uint)image.Length, []), Ending(2, [0xC3, 0x28]) }) {
            var (back, notes) = RomNotes.Split(file);
            Assert.Null(notes);
            Assert.Equal(file, back);
        }
        var (alone, none) = RomNotes.Split("HRENOTES"u8.ToArray());
        Assert.Equal("HRENOTES"u8.ToArray(), alone);
        Assert.Null(none);
    }

    [Fact]
    public void WritingNotesIsAChangeToSaveButNoStepToUndo() {
        var document = new RomDocument(DefinitionPackTests.MiniRom(), "first");
        var told = 0;
        document.NotesChanged += () => told++;
        document.Changed += () => Assert.Fail("the image did not change");
        Assert.False(document.IsDirty);

        document.SetNotes("first, then more");
        Assert.Equal((1, true, false), (told, document.IsDirty, document.CanUndo));
        document.SetNotes("first, then more");
        Assert.Equal(1, told);

        document.MarkSaved();
        Assert.False(document.IsDirty);
        document.SetNotes("first");
        Assert.True(document.IsDirty);
    }

    [Fact]
    public void NotesSavedInTheRomFileAreReadBackAndTheRomIsUntouched() => EditingTests.WithMiniFile((folder, path) => {
        var session = Open(path);
        session.Document.SetNotes(Written);
        var saved = Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.Null(saved.NotesFile);
        Assert.False(session.Document.IsDirty);

        var file = File.ReadAllBytes(path);
        Assert.Equal(session.Image.ToArray(), file[..session.Image.Length]);
        Assert.Equal(session.Image.Length + Encoding.UTF8.GetByteCount(Written) + 12, file.Length);

        var again = Open(path);
        Assert.Equal(Written, again.Document.Notes);
        Assert.Equal(session.Image.ToArray(), again.Image.ToArray());
        Assert.Equal(ChecksumState.Valid, again.Checksum);
        Assert.False(again.Document.IsDirty);

        // Notes taken away leave the ROM alone in its file.
        again.Document.SetNotes("");
        again.Save(path);
        Assert.Equal(session.Image.ToArray(), File.ReadAllBytes(path));
        Assert.Equal("", Open(path).Document.Notes);
    });

    [Fact]
    public void NotesCanBeKeptInAFileBesideTheRom() => EditingTests.WithMiniFile((folder, path) => {
        var side = path + ".notes.txt";
        var session = Open(path);
        session.Document.SetNotes(Written);
        var saved = Assert.IsType<SaveResult.Saved>(session.Save(path, notesBeside: true));
        Assert.Equal(side, saved.NotesFile);
        Assert.Contains("The notes are in mini.bin.notes.txt.", Details.Said(saved));
        Assert.Equal(Written, File.ReadAllText(side));
        Assert.Equal(session.Image.ToArray(), File.ReadAllBytes(path));

        var again = Open(path);
        Assert.Equal(Written, again.Document.Notes);

        // Back in the ROM file, the file beside it goes, so that it cannot bring old notes back.
        again.Document.SetNotes(Written + "\r\n20 March: 2 degrees less above 6000 rpm.");
        again.Save(path);
        Assert.False(File.Exists(side));
        Assert.EndsWith("6000 rpm.", Open(path).Document.Notes);

        // Kept beside, and then none left: the file beside goes too.
        var third = Open(path);
        third.Save(path, notesBeside: true);
        Assert.True(File.Exists(side));
        third.Document.SetNotes("");
        third.Save(path, notesBeside: true);
        Assert.False(File.Exists(side));
        Assert.Equal("", Open(path).Document.Notes);
        Assert.Equal(["mini.bin", "mini.bin.bak"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
    });

    [Fact]
    public void TheNotesFieldWritesIntoTheDocument() => AppShellTests.OnUiThread(() => {
        var session = AppShellTests.MiniSession();
        using var view = new PageView { Size = new System.Drawing.Size(700, 600) };
        view.Page = Details.Notes(session, beside: false);
        var box = Assert.IsType<NotesBox>(view.Notes);
        Assert.Equal("Notes", box.AccessibleName);
        Assert.True(box.Multiline && box.AcceptsReturn && !box.AcceptsTab && !box.ReadOnly);

        box.Text = Written;
        Assert.Equal(Written, session.Document.Notes);
        Assert.True(session.Document.IsDirty);

        // Notes written elsewhere with LF alone still break into lines in the field.
        session.Document.SetNotes("one\ntwo");
        Assert.Equal("one\r\ntwo", box.Text);

        bool? beside = null;
        view.NotesPlaceChanged += on => beside = on;
        Assert.False(view.NotesPlace!.Checked);
        view.NotesPlace.Checked = true;
        Assert.True(beside);

        // The page is shown again after a change to the image: the field stays, with its text.
        view.Revise(Details.Notes(session, beside: true));
        Assert.Same(box, view.Notes);
        Assert.Contains(view.Controls.OfType<Label>(), l => l.Text == Details.NotesHelp);
        Assert.Contains(view.Controls.OfType<Label>(), l => l.Text.Contains("mini.bin.notes.txt"));
    });

    [Fact]
    public void TheWindowListsTheNotesAndCountsThemAsAChange() => AppShellTests.OnUiThread(() => EditingTests.WithMiniFile((folder, path) => {
        var settings = new AppSettings();
        using var form = new MainForm(Packs, [], settings);
        // The list tells what is chosen in it only once it is a window.
        _ = form.Tree.Handle;
        form.OpenRom(path);
        Assert.Equal("Notes", form.Tree.Nodes[1].Text);
        Assert.Equal("None yet. Write some under Notes in the list.", AppShellTests.Value(form.Page.Page!, "Notes"));

        Assert.True(form.ShowNotes());
        Assert.Equal("Notes", form.Page.Page?.Title);
        Assert.Same(form.Tree.Nodes[1], form.Tree.SelectedNode);
        form.Page.Notes!.Text = Written;
        Assert.Equal("mini.bin (changes not saved) - Honda ROM Editor", form.Text);

        settings.NotesBesideRom = true;
        Assert.True(form.Save());
        Assert.Equal("mini.bin - Honda ROM Editor", form.Text);
        Assert.Equal(Written, File.ReadAllText(path + ".notes.txt"));

        form.Tree.SelectedNode = form.Tree.Nodes[0];
        Assert.Equal("B16A2, 310 cc injectors.", AppShellTests.Value(form.Page.Page!, "Notes"));
    }));
}
