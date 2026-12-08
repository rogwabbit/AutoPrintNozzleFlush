namespace AutoPrintNozzleFlush;

/// <summary>Asks for the paper size and ink coverage of the nozzle flush picture.</summary>
internal sealed class NozzlePatternDialog : Form
{
    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ComboBox _coverage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };

    public PaperChoice Paper => (PaperChoice)_paper.SelectedItem!;
    public InkCoverage Coverage => (InkCoverage)_coverage.SelectedIndex;

    public NozzlePatternDialog()
    {
        Text = "Create Nozzle Flush Picture";
        Font = SystemFonts.MessageBoxFont ?? Font;
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(10);

        _paper.Items.AddRange(PaperChoice.All);
        _paper.SelectedIndex = 0;
        _coverage.Items.AddRange(["Light - uses the least ink", "Normal", "Heavy - for a stubborn clog"]);
        _coverage.SelectedIndex = 1;

        var ok = new Button { Text = "Create...", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        var intro = new Label
        {
            Text = "The picture has solid bands of cyan, magenta, yellow and black,\nmixed colours, gradients and fine lines to exercise every nozzle.",
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 10),
        };
        table.Controls.Add(intro, 0, 0);
        table.SetColumnSpan(intro, 2);
        table.Controls.Add(new Label { Text = "Paper size:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        table.Controls.Add(_paper, 1, 1);
        table.Controls.Add(new Label { Text = "Ink coverage:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        table.Controls.Add(_coverage, 1, 2);
        table.Controls.Add(buttons, 0, 3);
        table.SetColumnSpan(buttons, 2);
        Controls.Add(table);

        AcceptButton = ok;
        CancelButton = cancel;
    }
}
