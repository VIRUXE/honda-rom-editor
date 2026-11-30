#nullable disable

namespace HRE.App;

partial class SmoothForm {
    /// <summary>Required designer variable.</summary>
    private System.ComponentModel.IContainer components = null;

    #region Windows Form Designer generated code

    /// <summary>
    /// Required method for Designer support - do not modify
    /// the contents of this method with the code editor.
    /// </summary>
    private void InitializeComponent() {
        this.column = new System.Windows.Forms.FlowLayoutPanel();
        this.heading = new System.Windows.Forms.Label();
        this.advice = new System.Windows.Forms.Label();
        this.scopes = new System.Windows.Forms.FlowLayoutPanel();
        this.selectionScope = new ThemedRadioButton();
        this.tableScope = new ThemedRadioButton();
        this.ways = new System.Windows.Forms.FlowLayoutPanel();
        this.aroundWay = new ThemedRadioButton();
        this.rowsWay = new ThemedRadioButton();
        this.thresholdRow = new System.Windows.Forms.FlowLayoutPanel();
        this.thresholdLabel = new System.Windows.Forms.Label();
        this.threshold = new System.Windows.Forms.TextBox();
        this.unit = new System.Windows.Forms.Label();
        this.hint = new System.Windows.Forms.Label();
        this.problem = new System.Windows.Forms.Label();
        this.buttons = new System.Windows.Forms.FlowLayoutPanel();
        this.smooth = new HRE.App.ThemedButton();
        this.cancel = new HRE.App.ThemedButton();
        this.column.SuspendLayout();
        this.scopes.SuspendLayout();
        this.ways.SuspendLayout();
        this.thresholdRow.SuspendLayout();
        this.buttons.SuspendLayout();
        this.SuspendLayout();
        //
        // column
        //
        this.column.AutoSize = true;
        this.column.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.column.Controls.Add(this.heading);
        this.column.Controls.Add(this.advice);
        this.column.Controls.Add(this.scopes);
        this.column.Controls.Add(this.ways);
        this.column.Controls.Add(this.thresholdRow);
        this.column.Controls.Add(this.hint);
        this.column.Controls.Add(this.problem);
        this.column.Controls.Add(this.buttons);
        this.column.Dock = System.Windows.Forms.DockStyle.Fill;
        this.column.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
        this.column.Location = new System.Drawing.Point(20, 20);
        this.column.Name = "column";
        this.column.TabIndex = 0;
        this.column.WrapContents = false;
        //
        // heading
        //
        this.heading.AutoSize = true;
        this.heading.Margin = new System.Windows.Forms.Padding(0, 0, 3, 0);
        this.heading.Name = "heading";
        this.heading.TabIndex = 0;
        this.heading.Text = "Smooth Fuel Map (Low Cam)";
        this.heading.UseMnemonic = false;
        //
        // advice
        //
        this.advice.AutoSize = true;
        this.advice.Margin = new System.Windows.Forms.Padding(0, 6, 3, 0);
        this.advice.Name = "advice";
        this.advice.TabIndex = 1;
        this.advice.Text = "Cells that stand out are pulled halfway towards their neighbours. Look at the graph afterwards; Undo takes it back.";
        this.advice.UseMnemonic = false;
        //
        // scopes
        //
        this.scopes.AccessibleName = "What to smooth";
        this.scopes.AccessibleRole = System.Windows.Forms.AccessibleRole.Grouping;
        this.scopes.AutoSize = true;
        this.scopes.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.scopes.Controls.Add(this.selectionScope);
        this.scopes.Controls.Add(this.tableScope);
        this.scopes.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
        this.scopes.Margin = new System.Windows.Forms.Padding(0, 14, 0, 0);
        this.scopes.Name = "scopes";
        this.scopes.TabIndex = 2;
        this.scopes.WrapContents = false;
        //
        // selectionScope
        //
        this.selectionScope.AccessibleDescription = "Only the selected cells change; the cells around them are read, not changed";
        this.selectionScope.AutoSize = true;
        this.selectionScope.Checked = true;
        this.selectionScope.Name = "selectionScope";
        this.selectionScope.TabIndex = 0;
        this.selectionScope.TabStop = true;
        this.selectionScope.Text = "The &selected cells (9)";
        //
        // tableScope
        //
        this.tableScope.AccessibleDescription = "Every cell of the table may change, also cells that were right";
        this.tableScope.AutoSize = true;
        this.tableScope.Name = "tableScope";
        this.tableScope.TabIndex = 1;
        this.tableScope.Text = "The &whole table (300 cells)";
        //
        // ways
        //
        this.ways.AccessibleName = "Which neighbours";
        this.ways.AccessibleRole = System.Windows.Forms.AccessibleRole.Grouping;
        this.ways.AutoSize = true;
        this.ways.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.ways.Controls.Add(this.aroundWay);
        this.ways.Controls.Add(this.rowsWay);
        this.ways.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
        this.ways.Margin = new System.Windows.Forms.Padding(0, 14, 0, 0);
        this.ways.Name = "ways";
        this.ways.TabIndex = 3;
        this.ways.WrapContents = false;
        //
        // aroundWay
        //
        this.aroundWay.AccessibleDescription = "Each cell is pulled towards the cells beside it, above and below it, and across its corners";
        this.aroundWay.AutoSize = true;
        this.aroundWay.Checked = true;
        this.aroundWay.Name = "aroundWay";
        this.aroundWay.TabIndex = 0;
        this.aroundWay.TabStop = true;
        this.aroundWay.Text = "Towards the cells all &around each one";
        //
        // rowsWay
        //
        this.rowsWay.AccessibleDescription = "Each cell is pulled towards the cells beside it in its row only";
        this.rowsWay.AutoSize = true;
        this.rowsWay.Name = "rowsWay";
        this.rowsWay.TabIndex = 1;
        this.rowsWay.Text = "Along the &rows only, towards the cells beside each one";
        //
        // thresholdRow
        //
        this.thresholdRow.AutoSize = true;
        this.thresholdRow.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.thresholdRow.Controls.Add(this.thresholdLabel);
        this.thresholdRow.Controls.Add(this.threshold);
        this.thresholdRow.Controls.Add(this.unit);
        this.thresholdRow.Margin = new System.Windows.Forms.Padding(0, 14, 0, 0);
        this.thresholdRow.Name = "thresholdRow";
        this.thresholdRow.TabIndex = 4;
        this.thresholdRow.WrapContents = false;
        //
        // thresholdLabel
        //
        this.thresholdLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.thresholdLabel.AutoSize = true;
        this.thresholdLabel.Name = "thresholdLabel";
        this.thresholdLabel.TabIndex = 0;
        this.thresholdLabel.Text = "&Leave alone cells less than";
        //
        // threshold
        //
        this.threshold.AccessibleName = "Leave alone cells less than this far from their neighbours";
        this.threshold.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.threshold.Name = "threshold";
        this.threshold.Size = new System.Drawing.Size(100, 23);
        this.threshold.TabIndex = 1;
        this.threshold.Text = "0";
        this.threshold.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
        this.threshold.TextChanged += new System.EventHandler(this.Threshold_TextChanged);
        //
        // unit
        //
        this.unit.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.unit.AutoSize = true;
        this.unit.Name = "unit";
        this.unit.TabIndex = 2;
        this.unit.Text = "percent from their neighbours";
        this.unit.UseMnemonic = false;
        //
        // hint
        //
        this.hint.AutoSize = true;
        this.hint.Margin = new System.Windows.Forms.Padding(0, 8, 3, 0);
        this.hint.Name = "hint";
        this.hint.TabIndex = 5;
        this.hint.Text = "0 smooths every cell that stands out. The program remembers what you type here.";
        this.hint.UseMnemonic = false;
        //
        // problem
        //
        this.problem.AutoSize = true;
        this.problem.Margin = new System.Windows.Forms.Padding(0, 8, 3, 0);
        this.problem.Name = "problem";
        this.problem.TabIndex = 6;
        this.problem.UseMnemonic = false;
        this.problem.Visible = false;
        //
        // buttons
        //
        this.buttons.AutoSize = true;
        this.buttons.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.buttons.Controls.Add(this.smooth);
        this.buttons.Controls.Add(this.cancel);
        this.buttons.Margin = new System.Windows.Forms.Padding(0, 16, 0, 0);
        this.buttons.Name = "buttons";
        this.buttons.TabIndex = 7;
        //
        // smooth
        //
        this.smooth.AccessibleDescription = "Smooths the cells; Undo takes it back";
        this.smooth.AutoSize = true;
        this.smooth.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.smooth.Name = "smooth";
        this.smooth.Primary = true;
        this.smooth.TabIndex = 0;
        this.smooth.Text = "S&mooth";
        this.smooth.Click += new System.EventHandler(this.Smooth_Click);
        //
        // cancel
        //
        this.cancel.AccessibleDescription = "Closes this window and leaves the cells as they are";
        this.cancel.AutoSize = true;
        this.cancel.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.cancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
        this.cancel.Name = "cancel";
        this.cancel.TabIndex = 1;
        this.cancel.Text = "Cancel";
        //
        // SmoothForm
        //
        this.AcceptButton = this.smooth;
        this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
        this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
        this.AutoSize = true;
        this.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.CancelButton = this.cancel;
        this.Controls.Add(this.column);
        this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        this.MaximizeBox = false;
        this.MinimizeBox = false;
        this.Name = "SmoothForm";
        this.Padding = new System.Windows.Forms.Padding(20);
        this.ShowInTaskbar = false;
        this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
        this.Text = "Smooth";
        this.column.ResumeLayout(false);
        this.column.PerformLayout();
        this.scopes.ResumeLayout(false);
        this.scopes.PerformLayout();
        this.ways.ResumeLayout(false);
        this.ways.PerformLayout();
        this.thresholdRow.ResumeLayout(false);
        this.thresholdRow.PerformLayout();
        this.buttons.ResumeLayout(false);
        this.buttons.PerformLayout();
        this.ResumeLayout(false);
        this.PerformLayout();
    }

    #endregion

    private System.Windows.Forms.FlowLayoutPanel column;
    private System.Windows.Forms.Label heading;
    private System.Windows.Forms.Label advice;
    private System.Windows.Forms.FlowLayoutPanel scopes;
    private ThemedRadioButton selectionScope;
    private ThemedRadioButton tableScope;
    private System.Windows.Forms.FlowLayoutPanel ways;
    private ThemedRadioButton aroundWay;
    private ThemedRadioButton rowsWay;
    private System.Windows.Forms.FlowLayoutPanel thresholdRow;
    private System.Windows.Forms.Label thresholdLabel;
    private System.Windows.Forms.TextBox threshold;
    private System.Windows.Forms.Label unit;
    private System.Windows.Forms.Label hint;
    private System.Windows.Forms.Label problem;
    private System.Windows.Forms.FlowLayoutPanel buttons;
    private ThemedButton smooth;
    private ThemedButton cancel;
}
