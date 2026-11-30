#nullable disable

namespace HRE.App;

partial class ChangeCellsForm {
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
        this.now = new System.Windows.Forms.Label();
        this.modes = new System.Windows.Forms.FlowLayoutPanel();
        this.setMode = new System.Windows.Forms.RadioButton();
        this.addMode = new System.Windows.Forms.RadioButton();
        this.percentMode = new System.Windows.Forms.RadioButton();
        this.amountRow = new System.Windows.Forms.FlowLayoutPanel();
        this.amountLabel = new System.Windows.Forms.Label();
        this.amount = new System.Windows.Forms.TextBox();
        this.unit = new System.Windows.Forms.Label();
        this.hint = new System.Windows.Forms.Label();
        this.problem = new System.Windows.Forms.Label();
        this.buttons = new System.Windows.Forms.FlowLayoutPanel();
        this.change = new HRE.App.ThemedButton();
        this.cancel = new HRE.App.ThemedButton();
        this.column.SuspendLayout();
        this.modes.SuspendLayout();
        this.amountRow.SuspendLayout();
        this.buttons.SuspendLayout();
        this.SuspendLayout();
        //
        // column
        //
        this.column.AutoSize = true;
        this.column.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.column.Controls.Add(this.heading);
        this.column.Controls.Add(this.now);
        this.column.Controls.Add(this.modes);
        this.column.Controls.Add(this.amountRow);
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
        this.heading.Text = "Change 12 cells of Fuel Map (Low Cam)";
        this.heading.UseMnemonic = false;
        //
        // now
        //
        this.now.AutoSize = true;
        this.now.Margin = new System.Windows.Forms.Padding(0, 6, 3, 0);
        this.now.Name = "now";
        this.now.TabIndex = 1;
        this.now.Text = "They show 10 to 14.5 now.";
        this.now.UseMnemonic = false;
        //
        // modes
        //
        this.modes.AccessibleName = "How to change them";
        this.modes.AccessibleRole = System.Windows.Forms.AccessibleRole.Grouping;
        this.modes.AutoSize = true;
        this.modes.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.modes.Controls.Add(this.setMode);
        this.modes.Controls.Add(this.addMode);
        this.modes.Controls.Add(this.percentMode);
        this.modes.FlowDirection = System.Windows.Forms.FlowDirection.TopDown;
        this.modes.Margin = new System.Windows.Forms.Padding(0, 14, 0, 0);
        this.modes.Name = "modes";
        this.modes.TabIndex = 2;
        this.modes.WrapContents = false;
        //
        // setMode
        //
        this.setMode.AccessibleDescription = "Every selected cell gets the value you type";
        this.setMode.AutoSize = true;
        this.setMode.Name = "setMode";
        this.setMode.TabIndex = 0;
        this.setMode.Text = "&Set them to a value";
        this.setMode.CheckedChanged += new System.EventHandler(this.Mode_CheckedChanged);
        //
        // addMode
        //
        this.addMode.AccessibleDescription = "The amount you type is added to every selected cell; a negative amount takes away";
        this.addMode.AutoSize = true;
        this.addMode.Name = "addMode";
        this.addMode.TabIndex = 1;
        this.addMode.Text = "&Add an amount";
        this.addMode.CheckedChanged += new System.EventHandler(this.Mode_CheckedChanged);
        //
        // percentMode
        //
        this.percentMode.AccessibleDescription = "Every selected cell changes by the percentage you type; a negative percentage takes away";
        this.percentMode.AutoSize = true;
        this.percentMode.Checked = true;
        this.percentMode.Name = "percentMode";
        this.percentMode.TabIndex = 2;
        this.percentMode.TabStop = true;
        this.percentMode.Text = "Change by a &percentage";
        this.percentMode.CheckedChanged += new System.EventHandler(this.Mode_CheckedChanged);
        //
        // amountRow
        //
        this.amountRow.AutoSize = true;
        this.amountRow.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.amountRow.Controls.Add(this.amountLabel);
        this.amountRow.Controls.Add(this.amount);
        this.amountRow.Controls.Add(this.unit);
        this.amountRow.Margin = new System.Windows.Forms.Padding(0, 14, 0, 0);
        this.amountRow.Name = "amountRow";
        this.amountRow.TabIndex = 3;
        this.amountRow.WrapContents = false;
        //
        // amountLabel
        //
        this.amountLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.amountLabel.AutoSize = true;
        this.amountLabel.Name = "amountLabel";
        this.amountLabel.TabIndex = 0;
        this.amountLabel.Text = "A&mount:";
        //
        // amount
        //
        this.amount.AccessibleName = "Amount";
        this.amount.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.amount.Name = "amount";
        this.amount.Size = new System.Drawing.Size(100, 23);
        this.amount.TabIndex = 1;
        this.amount.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
        this.amount.TextChanged += new System.EventHandler(this.Amount_TextChanged);
        //
        // unit
        //
        this.unit.Anchor = System.Windows.Forms.AnchorStyles.Left;
        this.unit.AutoSize = true;
        this.unit.Name = "unit";
        this.unit.TabIndex = 2;
        this.unit.Text = "percent";
        this.unit.UseMnemonic = false;
        //
        // hint
        //
        this.hint.AutoSize = true;
        this.hint.Margin = new System.Windows.Forms.Padding(0, 8, 3, 0);
        this.hint.Name = "hint";
        this.hint.TabIndex = 4;
        this.hint.Text = "Type 4 for 4 percent more, -3 for 3 percent less. Fractions such as 2.5 work too.";
        this.hint.UseMnemonic = false;
        //
        // problem
        //
        this.problem.AutoSize = true;
        this.problem.Margin = new System.Windows.Forms.Padding(0, 8, 3, 0);
        this.problem.Name = "problem";
        this.problem.TabIndex = 5;
        this.problem.UseMnemonic = false;
        this.problem.Visible = false;
        //
        // buttons
        //
        this.buttons.AutoSize = true;
        this.buttons.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.buttons.Controls.Add(this.change);
        this.buttons.Controls.Add(this.cancel);
        this.buttons.Margin = new System.Windows.Forms.Padding(0, 16, 0, 0);
        this.buttons.Name = "buttons";
        this.buttons.TabIndex = 6;
        //
        // change
        //
        this.change.AccessibleDescription = "Changes the selected cells; Undo takes it back";
        this.change.AutoSize = true;
        this.change.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.change.Name = "change";
        this.change.Primary = true;
        this.change.TabIndex = 0;
        this.change.Text = "&Change";
        this.change.Click += new System.EventHandler(this.Change_Click);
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
        // ChangeCellsForm
        //
        this.AcceptButton = this.change;
        this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
        this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
        this.AutoSize = true;
        this.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
        this.CancelButton = this.cancel;
        this.Controls.Add(this.column);
        this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        this.MaximizeBox = false;
        this.MinimizeBox = false;
        this.Name = "ChangeCellsForm";
        this.Padding = new System.Windows.Forms.Padding(20);
        this.ShowInTaskbar = false;
        this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
        this.Text = "Change selected cells";
        this.column.ResumeLayout(false);
        this.column.PerformLayout();
        this.modes.ResumeLayout(false);
        this.modes.PerformLayout();
        this.amountRow.ResumeLayout(false);
        this.amountRow.PerformLayout();
        this.buttons.ResumeLayout(false);
        this.buttons.PerformLayout();
        this.ResumeLayout(false);
        this.PerformLayout();
    }

    #endregion

    private System.Windows.Forms.FlowLayoutPanel column;
    private System.Windows.Forms.Label heading;
    private System.Windows.Forms.Label now;
    private System.Windows.Forms.FlowLayoutPanel modes;
    private System.Windows.Forms.RadioButton setMode;
    private System.Windows.Forms.RadioButton addMode;
    private System.Windows.Forms.RadioButton percentMode;
    private System.Windows.Forms.FlowLayoutPanel amountRow;
    private System.Windows.Forms.Label amountLabel;
    private System.Windows.Forms.TextBox amount;
    private System.Windows.Forms.Label unit;
    private System.Windows.Forms.Label hint;
    private System.Windows.Forms.Label problem;
    private System.Windows.Forms.FlowLayoutPanel buttons;
    private ThemedButton change;
    private ThemedButton cancel;
}
