#nullable disable

namespace HRE.App;

partial class MainForm {
    /// <summary>Required designer variable.</summary>
    private System.ComponentModel.IContainer components = null;

    #region Windows Form Designer generated code

    /// <summary>
    /// Required method for Designer support - do not modify
    /// the contents of this method with the code editor.
    /// </summary>
    private void InitializeComponent() {
        this.menu = new HRE.App.ThemedMenuStrip();
        this.fileMenu = new System.Windows.Forms.ToolStripMenuItem();
        this.newTuneItem = new System.Windows.Forms.ToolStripMenuItem();
        this.makeTuneItem = new System.Windows.Forms.ToolStripMenuItem();
        this.openItem = new System.Windows.Forms.ToolStripMenuItem();
        this.recentMenu = new System.Windows.Forms.ToolStripMenuItem();
        this.closeItem = new System.Windows.Forms.ToolStripMenuItem();
        this.fileSeparator1 = new System.Windows.Forms.ToolStripSeparator();
        this.saveItem = new System.Windows.Forms.ToolStripMenuItem();
        this.saveAsItem = new System.Windows.Forms.ToolStripMenuItem();
        this.exportItem = new System.Windows.Forms.ToolStripMenuItem();
        this.fileSeparator2 = new System.Windows.Forms.ToolStripSeparator();
        this.exitItem = new System.Windows.Forms.ToolStripMenuItem();
        this.editMenu = new System.Windows.Forms.ToolStripMenuItem();
        this.undoItem = new System.Windows.Forms.ToolStripMenuItem();
        this.redoItem = new System.Windows.Forms.ToolStripMenuItem();
        this.editSeparator = new System.Windows.Forms.ToolStripSeparator();
        this.changeCellsItem = new System.Windows.Forms.ToolStripMenuItem();
        this.raiseMoreItem = new System.Windows.Forms.ToolStripMenuItem();
        this.lowerMoreItem = new System.Windows.Forms.ToolStripMenuItem();
        this.interpolateSeparator = new System.Windows.Forms.ToolStripSeparator();
        this.interpolateItem = new System.Windows.Forms.ToolStripMenuItem();
        this.interpolateRowsItem = new System.Windows.Forms.ToolStripMenuItem();
        this.interpolateColumnsItem = new System.Windows.Forms.ToolStripMenuItem();
        this.smoothItem = new System.Windows.Forms.ToolStripMenuItem();
        this.viewMenu = new System.Windows.Forms.ToolStripMenuItem();
        this.notesItem = new System.Windows.Forms.ToolStripMenuItem();
        this.technicalItem = new System.Windows.Forms.ToolStripMenuItem();
        this.viewSeparator = new System.Windows.Forms.ToolStripSeparator();
        this.largerItem = new System.Windows.Forms.ToolStripMenuItem();
        this.smallerItem = new System.Windows.Forms.ToolStripMenuItem();
        this.normalItem = new System.Windows.Forms.ToolStripMenuItem();
        this.helpMenu = new System.Windows.Forms.ToolStripMenuItem();
        this.gettingStartedItem = new System.Windows.Forms.ToolStripMenuItem();
        this.supportedRomsItem = new System.Windows.Forms.ToolStripMenuItem();
        this.reportItem = new System.Windows.Forms.ToolStripMenuItem();
        this.supportItem = new System.Windows.Forms.ToolStripMenuItem();
        this.helpSeparator = new System.Windows.Forms.ToolStripSeparator();
        this.aboutItem = new System.Windows.Forms.ToolStripMenuItem();
        this.status = new HRE.App.ThemedStatusStrip();
        this.statusFile = new System.Windows.Forms.ToolStripStatusLabel();
        this.statusChanges = new System.Windows.Forms.ToolStripStatusLabel();
        this.statusKind = new System.Windows.Forms.ToolStripStatusLabel();
        this.statusChecksum = new System.Windows.Forms.ToolStripStatusLabel();
        this.split = new HRE.App.ThemedSplitContainer();
        this.tree = new HRE.App.ThemedTreeView();
        this.page = new HRE.App.PageView();
        this.tuneBar = new System.Windows.Forms.FlowLayoutPanel();
        this.tuneFileLabel = new System.Windows.Forms.Label();
        this.ecuLabel = new System.Windows.Forms.Label();
        this.ecuSelector = new HRE.App.EcuSelector();
        this.fitLabel = new HRE.App.GlyphLabel();
        this.untestedLabel = new System.Windows.Forms.Label();
        this.buildLabel = new System.Windows.Forms.Label();
        this.menu.SuspendLayout();
        this.status.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)(this.split)).BeginInit();
        this.split.Panel1.SuspendLayout();
        this.split.Panel2.SuspendLayout();
        this.split.SuspendLayout();
        this.tuneBar.SuspendLayout();
        this.SuspendLayout();
        //
        // menu
        //
        this.menu.AccessibleName = "Menu";
        this.menu.AllowClickThrough = true;
        this.menu.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.fileMenu,
            this.editMenu,
            this.viewMenu,
            this.helpMenu});
        this.menu.Location = new System.Drawing.Point(0, 0);
        this.menu.Name = "menu";
        this.menu.Padding = new System.Windows.Forms.Padding(4, 2, 0, 2);
        this.menu.Size = new System.Drawing.Size(1180, 24);
        this.menu.TabIndex = 3;
        //
        // fileMenu
        //
        this.fileMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.newTuneItem,
            this.makeTuneItem,
            this.openItem,
            this.recentMenu,
            this.closeItem,
            this.fileSeparator1,
            this.saveItem,
            this.saveAsItem,
            this.exportItem,
            this.fileSeparator2,
            this.exitItem});
        this.fileMenu.Name = "fileMenu";
        this.fileMenu.Text = "&File";
        //
        // newTuneItem
        //
        this.newTuneItem.AccessibleDescription = "Start a tune on the program that comes with Honda ROM Editor, with nothing changed";
        this.newTuneItem.Name = "newTuneItem";
        this.newTuneItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.N)));
        this.newTuneItem.Text = "&New tune";
        this.newTuneItem.Click += new System.EventHandler(this.NewTuneItem_Click);
        //
        // makeTuneItem
        //
        this.makeTuneItem.AccessibleDescription = "Start a tune that holds the tables of the ROM that is open. A page shows what carries over first";
        this.makeTuneItem.Name = "makeTuneItem";
        this.makeTuneItem.ShortcutKeys = ((System.Windows.Forms.Keys)(((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift) | System.Windows.Forms.Keys.T)));
        this.makeTuneItem.Text = "Make a &tune from this ROM";
        this.makeTuneItem.Click += new System.EventHandler(this.MakeTuneItem_Click);
        //
        // openItem
        //
        this.openItem.AccessibleDescription = "Choose a tune or a ROM file to open";
        this.openItem.Name = "openItem";
        this.openItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.O)));
        this.openItem.Text = "&Open...";
        this.openItem.Click += new System.EventHandler(this.OpenItem_Click);
        //
        // recentMenu
        //
        this.recentMenu.AccessibleDescription = "Open a file you opened lately";
        this.recentMenu.Name = "recentMenu";
        this.recentMenu.Text = "&Recent files";
        //
        // closeItem
        //
        this.closeItem.AccessibleDescription = "Close the file that is open";
        this.closeItem.Name = "closeItem";
        this.closeItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.W)));
        this.closeItem.Text = "&Close";
        this.closeItem.Click += new System.EventHandler(this.CloseItem_Click);
        //
        // fileSeparator1
        //
        this.fileSeparator1.Name = "fileSeparator1";
        //
        // saveItem
        //
        this.saveItem.AccessibleDescription = "Save the changes to the file that is open";
        this.saveItem.Name = "saveItem";
        this.saveItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.S)));
        this.saveItem.Text = "&Save";
        this.saveItem.Click += new System.EventHandler(this.SaveItem_Click);
        //
        // saveAsItem
        //
        this.saveAsItem.AccessibleDescription = "Save as another file, and go on working in that one";
        this.saveAsItem.Name = "saveAsItem";
        this.saveAsItem.ShortcutKeys = ((System.Windows.Forms.Keys)(((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift) | System.Windows.Forms.Keys.S)));
        this.saveAsItem.Text = "Save &as...";
        this.saveAsItem.Click += new System.EventHandler(this.SaveAsItem_Click);
        //
        // exportItem
        //
        this.exportItem.AccessibleDescription = "Write the ROM of this tune for the ECU that is picked, to put on a chip";
        this.exportItem.Name = "exportItem";
        this.exportItem.ShortcutKeys = ((System.Windows.Forms.Keys)(((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift) | System.Windows.Forms.Keys.E)));
        this.exportItem.Text = "&Export ROM...";
        this.exportItem.Click += new System.EventHandler(this.ExportItem_Click);
        //
        // fileSeparator2
        //
        this.fileSeparator2.Name = "fileSeparator2";
        //
        // exitItem
        //
        this.exitItem.AccessibleDescription = "Close the program";
        this.exitItem.Name = "exitItem";
        this.exitItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.F4)));
        this.exitItem.Text = "E&xit";
        this.exitItem.Click += new System.EventHandler(this.ExitItem_Click);
        //
        // editMenu
        //
        this.editMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.undoItem,
            this.redoItem,
            this.editSeparator,
            this.changeCellsItem,
            this.raiseMoreItem,
            this.lowerMoreItem,
            this.interpolateSeparator,
            this.interpolateItem,
            this.interpolateRowsItem,
            this.interpolateColumnsItem,
            this.smoothItem});
        this.editMenu.Name = "editMenu";
        this.editMenu.Text = "&Edit";
        //
        // undoItem
        //
        this.undoItem.AccessibleDescription = "Take back the last change";
        this.undoItem.Name = "undoItem";
        this.undoItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Z)));
        this.undoItem.Text = "&Undo";
        this.undoItem.Click += new System.EventHandler(this.UndoItem_Click);
        //
        // redoItem
        //
        this.redoItem.AccessibleDescription = "Make the change again that was taken back";
        this.redoItem.Name = "redoItem";
        this.redoItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Y)));
        this.redoItem.Text = "&Redo";
        this.redoItem.Click += new System.EventHandler(this.RedoItem_Click);
        //
        // editSeparator
        //
        this.editSeparator.Name = "editSeparator";
        //
        // changeCellsItem
        //
        this.changeCellsItem.AccessibleDescription = "Set the selected cells to a value, add to them, or change them by a percentage";
        this.changeCellsItem.Name = "changeCellsItem";
        this.changeCellsItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.E)));
        this.changeCellsItem.Text = "&Change selected cells...";
        this.changeCellsItem.Click += new System.EventHandler(this.ChangeCellsItem_Click);
        //
        // raiseMoreItem
        //
        this.raiseMoreItem.AccessibleDescription = "Raise the selected cells by the larger step of the table";
        this.raiseMoreItem.Name = "raiseMoreItem";
        this.raiseMoreItem.ShortcutKeyDisplayString = "Page Up";
        this.raiseMoreItem.Text = "Raise by a &larger step";
        this.raiseMoreItem.Click += new System.EventHandler(this.RaiseMoreItem_Click);
        //
        // lowerMoreItem
        //
        this.lowerMoreItem.AccessibleDescription = "Lower the selected cells by the larger step of the table";
        this.lowerMoreItem.Name = "lowerMoreItem";
        this.lowerMoreItem.ShortcutKeyDisplayString = "Page Down";
        this.lowerMoreItem.Text = "Lo&wer by a larger step";
        this.lowerMoreItem.Click += new System.EventHandler(this.LowerMoreItem_Click);
        //
        // interpolateSeparator
        //
        this.interpolateSeparator.Name = "interpolateSeparator";
        //
        // interpolateItem
        //
        this.interpolateItem.AccessibleDescription = "Fill the selected cells between the corners of the selection in straight lines";
        this.interpolateItem.Name = "interpolateItem";
        this.interpolateItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.I)));
        this.interpolateItem.Text = "&Interpolate";
        this.interpolateItem.Click += new System.EventHandler(this.InterpolateItem_Click);
        //
        // interpolateRowsItem
        //
        this.interpolateRowsItem.AccessibleDescription = "Fill each selected row between its first and its last selected cell in a straight line";
        this.interpolateRowsItem.Name = "interpolateRowsItem";
        this.interpolateRowsItem.Text = "Interpolate &along the rows";
        this.interpolateRowsItem.Click += new System.EventHandler(this.InterpolateRowsItem_Click);
        //
        // interpolateColumnsItem
        //
        this.interpolateColumnsItem.AccessibleDescription = "Fill each selected column between its first and its last selected cell in a straight line";
        this.interpolateColumnsItem.Name = "interpolateColumnsItem";
        this.interpolateColumnsItem.Text = "Interpolate along the colu&mns";
        this.interpolateColumnsItem.Click += new System.EventHandler(this.InterpolateColumnsItem_Click);
        //
        // smoothItem
        //
        this.smoothItem.AccessibleDescription = "Pull cells that stand out towards their neighbours, in the selection or the whole table";
        this.smoothItem.Name = "smoothItem";
        this.smoothItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.M)));
        this.smoothItem.Text = "&Smooth...";
        this.smoothItem.Click += new System.EventHandler(this.SmoothItem_Click);
        //
        // viewMenu
        //
        this.viewMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.notesItem,
            this.technicalItem,
            this.viewSeparator,
            this.largerItem,
            this.smallerItem,
            this.normalItem});
        this.viewMenu.Name = "viewMenu";
        this.viewMenu.Text = "&View";
        //
        // notesItem
        //
        this.notesItem.AccessibleDescription = "Show the notes kept with this ROM: what the tune is for and what was changed";
        this.notesItem.Name = "notesItem";
        this.notesItem.ShortcutKeys = ((System.Windows.Forms.Keys)(((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift) | System.Windows.Forms.Keys.N)));
        this.notesItem.Text = "N&otes";
        this.notesItem.Click += new System.EventHandler(this.NotesItem_Click);
        //
        // technicalItem
        //
        this.technicalItem.AccessibleDescription = "Show or hide addresses, hashes and other details of how things are stored";
        this.technicalItem.Name = "technicalItem";
        this.technicalItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.T)));
        this.technicalItem.Text = "&Technical details";
        this.technicalItem.Click += new System.EventHandler(this.TechnicalItem_Click);
        //
        // viewSeparator
        //
        this.viewSeparator.Name = "viewSeparator";
        //
        // largerItem
        //
        this.largerItem.AccessibleDescription = "Make the text of the window larger";
        this.largerItem.Name = "largerItem";
        this.largerItem.ShortcutKeyDisplayString = "Ctrl++";
        this.largerItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Oemplus)));
        this.largerItem.Text = "&Larger text";
        this.largerItem.Click += new System.EventHandler(this.LargerItem_Click);
        //
        // smallerItem
        //
        this.smallerItem.AccessibleDescription = "Make the text of the window smaller";
        this.smallerItem.Name = "smallerItem";
        this.smallerItem.ShortcutKeyDisplayString = "Ctrl+-";
        this.smallerItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.OemMinus)));
        this.smallerItem.Text = "&Smaller text";
        this.smallerItem.Click += new System.EventHandler(this.SmallerItem_Click);
        //
        // normalItem
        //
        this.normalItem.AccessibleDescription = "Bring the text back to its normal size";
        this.normalItem.Name = "normalItem";
        this.normalItem.ShortcutKeyDisplayString = "Ctrl+0";
        this.normalItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.D0)));
        this.normalItem.Text = "&Normal text size";
        this.normalItem.Click += new System.EventHandler(this.NormalItem_Click);
        //
        // helpMenu
        //
        this.helpMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.gettingStartedItem,
            this.supportedRomsItem,
            this.reportItem,
            this.supportItem,
            this.helpSeparator,
            this.aboutItem});
        this.helpMenu.Name = "helpMenu";
        this.helpMenu.Text = "&Help";
        //
        // gettingStartedItem
        //
        this.gettingStartedItem.AccessibleDescription = "Read how the window works, in the browser";
        this.gettingStartedItem.Name = "gettingStartedItem";
        this.gettingStartedItem.ShortcutKeys = System.Windows.Forms.Keys.F1;
        this.gettingStartedItem.Text = "&Getting started";
        this.gettingStartedItem.Click += new System.EventHandler(this.GettingStartedItem_Click);
        //
        // supportedRomsItem
        //
        this.supportedRomsItem.AccessibleDescription = "Read which ROMs this version can open, in the browser";
        this.supportedRomsItem.Name = "supportedRomsItem";
        this.supportedRomsItem.Text = "&Which ROMs can be opened";
        this.supportedRomsItem.Click += new System.EventHandler(this.SupportedRomsItem_Click);
        //
        // reportItem
        //
        this.reportItem.AccessibleDescription = "Tell the makers what went wrong, in the browser";
        this.reportItem.Name = "reportItem";
        this.reportItem.Text = "&Report a problem";
        this.reportItem.Click += new System.EventHandler(this.ReportItem_Click);
        //
        // supportItem
        //
        this.supportItem.AccessibleDescription = "Leave a tip for the makers on Ko-fi; the program stays free, in the browser";
        this.supportItem.Name = "supportItem";
        this.supportItem.Text = "&Support on Ko-fi";
        this.supportItem.Click += new System.EventHandler(this.SupportItem_Click);
        //
        // helpSeparator
        //
        this.helpSeparator.Name = "helpSeparator";
        //
        // aboutItem
        //
        this.aboutItem.AccessibleDescription = "See the version of the program";
        this.aboutItem.Name = "aboutItem";
        this.aboutItem.Text = "&About Honda ROM Editor";
        this.aboutItem.Click += new System.EventHandler(this.AboutItem_Click);
        //
        // status
        //
        this.status.AccessibleName = "Status";
        this.status.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.statusFile,
            this.statusChanges,
            this.statusKind,
            this.statusChecksum});
        this.status.Location = new System.Drawing.Point(0, 738);
        this.status.Name = "status";
        this.status.ShowItemToolTips = true;
        this.status.Size = new System.Drawing.Size(1180, 22);
        this.status.SizingGrip = false;
        this.status.TabIndex = 2;
        //
        // statusFile
        //
        this.statusFile.Name = "statusFile";
        this.statusFile.Spring = true;
        this.statusFile.Text = "No file open";
        this.statusFile.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        //
        // statusChanges
        //
        this.statusChanges.Available = false;
        this.statusChanges.Name = "statusChanges";
        this.statusChanges.Padding = new System.Windows.Forms.Padding(14, 0, 0, 0);
        this.statusChanges.Text = "Changes not saved";
        this.statusChanges.ToolTipText = "Save them with File > Save (Ctrl+S)";
        //
        // statusKind
        //
        this.statusKind.Name = "statusKind";
        this.statusKind.Padding = new System.Windows.Forms.Padding(14, 0, 0, 0);
        this.statusKind.ToolTipText = "The kind of ROM this file was recognised as";
        //
        // statusChecksum
        //
        this.statusChecksum.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
        this.statusChecksum.Name = "statusChecksum";
        this.statusChecksum.Padding = new System.Windows.Forms.Padding(14, 0, 0, 0);
        this.statusChecksum.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
        //
        // split
        //
        this.split.AccessibleName = "Divider between the list and the details";
        this.split.Dock = System.Windows.Forms.DockStyle.Fill;
        this.split.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
        this.split.Location = new System.Drawing.Point(0, 24);
        this.split.Name = "split";
        //
        // split.Panel1
        //
        this.split.Panel1.Controls.Add(this.tree);
        this.split.Panel1.Padding = new System.Windows.Forms.Padding(0, 8, 0, 0);
        //
        // split.Panel2
        //
        this.split.Panel2.Controls.Add(this.page);
        this.split.Size = new System.Drawing.Size(1180, 714);
        this.split.SplitterDistance = 280;
        this.split.TabIndex = 1;
        //
        // tree
        //
        this.tree.AccessibleName = "Tables and settings";
        this.tree.BorderStyle = System.Windows.Forms.BorderStyle.None;
        this.tree.Dock = System.Windows.Forms.DockStyle.Fill;
        this.tree.FullRowSelect = true;
        this.tree.HideSelection = false;
        this.tree.Location = new System.Drawing.Point(0, 8);
        this.tree.Name = "tree";
        this.tree.ShowLines = false;
        this.tree.ShowNodeToolTips = true;
        this.tree.ShowPlusMinus = false;
        this.tree.ShowRootLines = false;
        this.tree.Size = new System.Drawing.Size(280, 706);
        this.tree.TabIndex = 0;
        this.tree.BeforeCollapse += new System.Windows.Forms.TreeViewCancelEventHandler(this.Tree_BeforeCollapse);
        this.tree.AfterSelect += new System.Windows.Forms.TreeViewEventHandler(this.Tree_AfterSelect);
        //
        // page
        //
        this.page.Dock = System.Windows.Forms.DockStyle.Fill;
        this.page.Location = new System.Drawing.Point(0, 0);
        this.page.Name = "page";
        this.page.Size = new System.Drawing.Size(896, 714);
        this.page.TabIndex = 0;
        //
        // tuneBar
        //
        this.tuneBar.AccessibleName = "Tune";
        this.tuneBar.AccessibleRole = System.Windows.Forms.AccessibleRole.Grouping;
        this.tuneBar.AutoSize = true;
        this.tuneBar.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.tuneBar.Controls.Add(this.tuneFileLabel);
        this.tuneBar.Controls.Add(this.ecuLabel);
        this.tuneBar.Controls.Add(this.ecuSelector);
        this.tuneBar.Controls.Add(this.fitLabel);
        this.tuneBar.Controls.Add(this.untestedLabel);
        this.tuneBar.Controls.Add(this.buildLabel);
        this.tuneBar.Dock = System.Windows.Forms.DockStyle.Top;
        this.tuneBar.Location = new System.Drawing.Point(0, 24);
        this.tuneBar.Name = "tuneBar";
        this.tuneBar.Padding = new System.Windows.Forms.Padding(6, 4, 6, 4);
        this.tuneBar.Size = new System.Drawing.Size(1180, 37);
        this.tuneBar.TabIndex = 0;
        this.tuneBar.Visible = false;
        this.tuneBar.WrapContents = true;
        //
        // tuneFileLabel
        //
        this.tuneFileLabel.AccessibleName = "Tune: tune.hre";
        this.tuneFileLabel.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.tuneFileLabel.AutoSize = true;
        this.tuneFileLabel.Location = new System.Drawing.Point(9, 11);
        this.tuneFileLabel.Margin = new System.Windows.Forms.Padding(3, 3, 24, 3);
        this.tuneFileLabel.Name = "tuneFileLabel";
        this.tuneFileLabel.Size = new System.Drawing.Size(50, 15);
        this.tuneFileLabel.TabIndex = 0;
        this.tuneFileLabel.Text = "tune.hre";
        this.tuneFileLabel.UseMnemonic = false;
        //
        // ecuLabel
        //
        this.ecuLabel.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.ecuLabel.AutoSize = true;
        this.ecuLabel.Location = new System.Drawing.Point(86, 11);
        this.ecuLabel.Name = "ecuLabel";
        this.ecuLabel.Size = new System.Drawing.Size(29, 15);
        this.ecuLabel.TabIndex = 1;
        this.ecuLabel.Text = "EC&U";
        this.ecuLabel.UseMnemonic = true;
        //
        // ecuSelector
        //
        this.ecuSelector.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.ecuSelector.Location = new System.Drawing.Point(121, 7);
        this.ecuSelector.Margin = new System.Windows.Forms.Padding(3, 3, 12, 3);
        this.ecuSelector.Name = "ecuSelector";
        this.ecuSelector.Size = new System.Drawing.Size(240, 23);
        this.ecuSelector.TabIndex = 2;
        //
        // fitLabel
        //
        this.fitLabel.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.fitLabel.AutoSize = true;
        this.fitLabel.Location = new System.Drawing.Point(376, 11);
        this.fitLabel.Margin = new System.Windows.Forms.Padding(3, 3, 24, 3);
        this.fitLabel.Name = "fitLabel";
        this.fitLabel.Size = new System.Drawing.Size(25, 15);
        this.fitLabel.TabIndex = 3;
        this.fitLabel.Text = "Fits";
        this.fitLabel.UseMnemonic = false;
        //
        // untestedLabel
        //
        this.untestedLabel.AccessibleName = "Not run on a real engine computer yet";
        this.untestedLabel.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.untestedLabel.AutoSize = true;
        this.untestedLabel.Location = new System.Drawing.Point(428, 11);
        this.untestedLabel.Margin = new System.Windows.Forms.Padding(3, 3, 24, 3);
        this.untestedLabel.Name = "untestedLabel";
        this.untestedLabel.Size = new System.Drawing.Size(220, 15);
        this.untestedLabel.TabIndex = 4;
        this.untestedLabel.Text = "Not run on a real engine computer yet";
        this.untestedLabel.UseMnemonic = false;
        this.untestedLabel.Visible = false;
        //
        // buildLabel
        //
        this.buildLabel.Anchor = System.Windows.Forms.AnchorStyles.None;
        this.buildLabel.AutoSize = true;
        this.buildLabel.Location = new System.Drawing.Point(675, 11);
        this.buildLabel.Name = "buildLabel";
        this.buildLabel.Size = new System.Drawing.Size(120, 15);
        this.buildLabel.TabIndex = 5;
        this.buildLabel.Text = "Building the ROM...";
        this.buildLabel.UseMnemonic = false;
        this.buildLabel.Visible = false;
        //
        // MainForm
        //
        this.AllowDrop = true;
        this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
        this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
        this.ClientSize = new System.Drawing.Size(1180, 760);
        // Docking goes by z-order: the control added last takes its edge first.
        this.Controls.Add(this.split);
        this.Controls.Add(this.tuneBar);
        this.Controls.Add(this.status);
        this.Controls.Add(this.menu);
        this.MainMenuStrip = this.menu;
        this.MinimumSize = new System.Drawing.Size(560, 380);
        this.Name = "MainForm";
        this.Text = "Honda ROM Editor";
        this.menu.ResumeLayout(false);
        this.menu.PerformLayout();
        this.status.ResumeLayout(false);
        this.status.PerformLayout();
        this.split.Panel1.ResumeLayout(false);
        this.split.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)(this.split)).EndInit();
        this.split.ResumeLayout(false);
        this.tuneBar.ResumeLayout(false);
        this.tuneBar.PerformLayout();
        this.ResumeLayout(false);
        this.PerformLayout();
    }

    #endregion

    private ThemedMenuStrip menu;
    private System.Windows.Forms.ToolStripMenuItem fileMenu;
    private System.Windows.Forms.ToolStripMenuItem newTuneItem;
    private System.Windows.Forms.ToolStripMenuItem makeTuneItem;
    private System.Windows.Forms.ToolStripMenuItem openItem;
    private System.Windows.Forms.ToolStripMenuItem recentMenu;
    private System.Windows.Forms.ToolStripMenuItem closeItem;
    private System.Windows.Forms.ToolStripSeparator fileSeparator1;
    private System.Windows.Forms.ToolStripMenuItem saveItem;
    private System.Windows.Forms.ToolStripMenuItem saveAsItem;
    private System.Windows.Forms.ToolStripMenuItem exportItem;
    private System.Windows.Forms.ToolStripSeparator fileSeparator2;
    private System.Windows.Forms.ToolStripMenuItem exitItem;
    private System.Windows.Forms.ToolStripMenuItem editMenu;
    private System.Windows.Forms.ToolStripMenuItem undoItem;
    private System.Windows.Forms.ToolStripMenuItem redoItem;
    private System.Windows.Forms.ToolStripSeparator editSeparator;
    private System.Windows.Forms.ToolStripMenuItem changeCellsItem;
    private System.Windows.Forms.ToolStripMenuItem raiseMoreItem;
    private System.Windows.Forms.ToolStripMenuItem lowerMoreItem;
    private System.Windows.Forms.ToolStripSeparator interpolateSeparator;
    private System.Windows.Forms.ToolStripMenuItem interpolateItem;
    private System.Windows.Forms.ToolStripMenuItem interpolateRowsItem;
    private System.Windows.Forms.ToolStripMenuItem interpolateColumnsItem;
    private System.Windows.Forms.ToolStripMenuItem smoothItem;
    private System.Windows.Forms.ToolStripMenuItem viewMenu;
    private System.Windows.Forms.ToolStripMenuItem notesItem;
    private System.Windows.Forms.ToolStripMenuItem technicalItem;
    private System.Windows.Forms.ToolStripSeparator viewSeparator;
    private System.Windows.Forms.ToolStripMenuItem largerItem;
    private System.Windows.Forms.ToolStripMenuItem smallerItem;
    private System.Windows.Forms.ToolStripMenuItem normalItem;
    private System.Windows.Forms.ToolStripMenuItem helpMenu;
    private System.Windows.Forms.ToolStripMenuItem gettingStartedItem;
    private System.Windows.Forms.ToolStripMenuItem supportedRomsItem;
    private System.Windows.Forms.ToolStripMenuItem reportItem;
    private System.Windows.Forms.ToolStripMenuItem supportItem;
    private System.Windows.Forms.ToolStripSeparator helpSeparator;
    private System.Windows.Forms.ToolStripMenuItem aboutItem;
    private ThemedStatusStrip status;
    private System.Windows.Forms.ToolStripStatusLabel statusFile;
    private System.Windows.Forms.ToolStripStatusLabel statusChanges;
    private System.Windows.Forms.ToolStripStatusLabel statusKind;
    private System.Windows.Forms.ToolStripStatusLabel statusChecksum;
    private ThemedSplitContainer split;
    private ThemedTreeView tree;
    private PageView page;
    private System.Windows.Forms.FlowLayoutPanel tuneBar;
    private System.Windows.Forms.Label tuneFileLabel;
    private System.Windows.Forms.Label ecuLabel;
    private EcuSelector ecuSelector;
    private GlyphLabel fitLabel;
    private System.Windows.Forms.Label untestedLabel;
    private System.Windows.Forms.Label buildLabel;
}
