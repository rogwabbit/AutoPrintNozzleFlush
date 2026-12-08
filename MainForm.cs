using System.Drawing.Printing;
using System.Globalization;

namespace AutoPrintNozzleFlush;

internal sealed class MainForm : Form
{
    private const string AppTitle = "AutoPrintNozzleFlush";

    // Printer
    private readonly ComboBox _printer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Button _refreshPrinters = MakeButton("Refresh");
    private readonly Button _driverSettings = MakeButton("Printer Driver Settings...");
    private readonly Label _devModeSummary = new() { AutoSize = false, Dock = DockStyle.Fill, Height = 34, UseMnemonic = false };

    // Document
    private readonly TextBox _document = new() { Dock = DockStyle.Fill };
    private readonly Button _browse = MakeButton("Browse...");
    private readonly Button _createPattern = MakeButton("Create Nozzle Flush Picture...");
    private readonly ComboBox _scale = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _autoRotate = new() { Text = "Rotate automatically to match the paper", AutoSize = true };
    private readonly CheckBox _skipOffline = new() { Text = "Do not print (report an error) if the printer is offline or has a problem", AutoSize = true };
    private readonly TextBox _jobName = new() { Width = 260 };

    // Settings file / run
    private readonly Label _filePath = new() { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, Height = 20, UseMnemonic = false, Margin = new Padding(3, 6, 3, 6) };
    private readonly Button _new = MakeButton("New");
    private readonly Button _open = MakeButton("Open...");
    private readonly Button _save = MakeButton("Save");
    private readonly Button _saveAs = MakeButton("Save As...");
    private readonly TextBox _commandLine = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly Button _copyCommand = MakeButton("Copy");
    private readonly Button _printNow = MakeButton("Print Now (test)");

    // Schedule
    private readonly ComboBox _frequency = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly NumericUpDown _interval = new() { Minimum = 1, Maximum = 365, Value = 3, Width = 55 };
    private readonly Label _intervalUnit = new() { AutoSize = true, Margin = new Padding(0, 7, 3, 0) };
    private readonly DateTimePicker _time = new() { Format = DateTimePickerFormat.Custom, ShowUpDown = true, Width = 95 };
    private readonly CheckBox[] _days = new CheckBox[7];
    private readonly TextBox _taskName = new() { Width = 220, Text = "Nozzle Flush" };
    private readonly Button _schedule = MakeButton("Create / Update Scheduled Task");
    private readonly Button _unschedule = MakeButton("Remove Scheduled Task");

    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TableLayoutPanel _root = new() { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
    private readonly StatusStrip _statusStrip = new() { SizingGrip = false };

    private byte[]? _devMode;
    private string? _settingsPath;
    private bool _dirty;
    private bool _loading;

    public MainForm(string? settingsFile)
    {
        Text = AppTitle;
        Font = SystemFonts.MessageBoxFont ?? Font;
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(LogicalToDeviceUnits(700), LogicalToDeviceUnits(600));

        BuildLayout();
        WireEvents();

        _loading = true;
        LoadPrinters(null);
        ApplyToUi(new JobSettings());
        _loading = false;
        UpdateState();

        if (settingsFile != null)
            Shown += (_, _) => OpenFile(settingsFile);
    }

    // ---------------------------------------------------------------- layout

    private static Button MakeButton(string text) =>
        new() { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };

    private static Label Caption(string text) =>
        new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 0, 6, 0) };

    private TableLayoutPanel AddGroup(string title, int columns, int stretchColumn)
    {
        var group = new GroupBox { Text = title, Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 4, 8, 6) };
        var table = new TableLayoutPanel { ColumnCount = columns, Dock = DockStyle.Top, AutoSize = true };
        for (int i = 0; i < columns; i++)
            table.ColumnStyles.Add(i == stretchColumn ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        group.Controls.Add(table);
        _root.Controls.Add(group);
        return table;
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Dock = DockStyle.Fill };
        flow.Controls.AddRange(controls);
        return flow;
    }

    private void BuildLayout()
    {
        SuspendLayout();
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // 1. Printer
        TableLayoutPanel printer = AddGroup("1.  Printer", 3, 1);
        printer.Controls.Add(Caption("Printer:"), 0, 0);
        printer.Controls.Add(_printer, 1, 0);
        printer.Controls.Add(_refreshPrinters, 2, 0);
        printer.Controls.Add(_driverSettings, 1, 1);
        printer.Controls.Add(_devModeSummary, 1, 2);
        printer.SetColumnSpan(_devModeSummary, 2);

        // 2. Document
        TableLayoutPanel doc = AddGroup("2.  File to print", 3, 1);
        doc.Controls.Add(Caption("File:"), 0, 0);
        doc.Controls.Add(_document, 1, 0);
        doc.Controls.Add(_browse, 2, 0);
        doc.Controls.Add(_createPattern, 1, 1);
        doc.Controls.Add(Caption("Scaling:"), 0, 2);
        doc.Controls.Add(_scale, 1, 2);
        doc.Controls.Add(_autoRotate, 1, 3);
        doc.Controls.Add(_skipOffline, 1, 4);
        doc.SetColumnSpan(_skipOffline, 2);
        doc.Controls.Add(Caption("Job name:"), 0, 5);
        doc.Controls.Add(_jobName, 1, 5);
        _scale.Items.AddRange(["Fit to page (keep proportions)", "Fill page (edges may be cropped)", "Actual size"]);

        // 3. Settings file
        TableLayoutPanel file = AddGroup("3.  Settings file", 3, 1);
        FlowLayoutPanel fileButtons = Flow(_new, _open, _save, _saveAs);
        file.Controls.Add(fileButtons, 0, 0);
        file.SetColumnSpan(fileButtons, 3);
        file.Controls.Add(_filePath, 0, 1);
        file.SetColumnSpan(_filePath, 3);
        file.Controls.Add(Caption("Command line:"), 0, 2);
        file.Controls.Add(_commandLine, 1, 2);
        file.Controls.Add(_copyCommand, 2, 2);
        file.Controls.Add(_printNow, 1, 3);

        // 4. Schedule
        TableLayoutPanel schedule = AddGroup("4.  Schedule with Windows Task Scheduler (optional)", 2, 1);
        _frequency.Items.AddRange(["Daily", "Weekly"]);
        _time.CustomFormat = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern;
        _time.Value = DateTime.Today.AddHours(9);
        schedule.Controls.Add(Caption("Run:"), 0, 0);
        schedule.Controls.Add(Flow(_frequency,
            new Label { Text = "every", AutoSize = true, Margin = new Padding(6, 7, 3, 0) }, _interval, _intervalUnit,
            new Label { Text = "at", AutoSize = true, Margin = new Padding(6, 7, 3, 0) }, _time), 1, 0);

        string[] dayNames = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames;
        for (int i = 0; i < 7; i++)
            _days[i] = new CheckBox { Text = dayNames[i], AutoSize = true, Tag = (DayOfWeek)i, Margin = new Padding(3, 3, 8, 3) };
        _days[(int)DayOfWeek.Monday].Checked = true;
        schedule.Controls.Add(Caption("On:"), 0, 1);
        schedule.Controls.Add(Flow(_days), 1, 1);
        schedule.Controls.Add(Caption("Task name:"), 0, 2);
        schedule.Controls.Add(_taskName, 1, 2);
        schedule.Controls.Add(Flow(_schedule, _unschedule), 1, 3);

        _statusStrip.Items.Add(_status);
        Controls.Add(_root);
        Controls.Add(_statusStrip);
        ResumeLayout(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        int height = _root.GetPreferredSize(new Size(ClientSize.Width, 0)).Height + _statusStrip.Height + 4;
        ClientSize = new Size(ClientSize.Width, height);
        CenterToScreen();
    }

    private void WireEvents()
    {
        _refreshPrinters.Click += (_, _) => LoadPrinters(_printer.SelectedItem as string);
        _driverSettings.Click += (_, _) => CaptureDriverSettings();
        _printer.SelectedIndexChanged += (_, _) => PrinterChanged();

        _browse.Click += (_, _) => BrowseDocument();
        _createPattern.Click += (_, _) => CreatePattern();

        _new.Click += (_, _) => NewFile();
        _open.Click += (_, _) => OpenFileDialog();
        _save.Click += (_, _) => SaveFile(false);
        _saveAs.Click += (_, _) => SaveFile(true);
        _copyCommand.Click += (_, _) => CopyCommandLine();
        _printNow.Click += async (_, _) => await PrintNowAsync();

        _schedule.Click += (_, _) => CreateSchedule();
        _unschedule.Click += (_, _) => RemoveSchedule();
        _frequency.SelectedIndexChanged += (_, _) => UpdateState();
        _frequency.SelectedIndex = 0;

        EventHandler changed = (_, _) => MarkDirty();
        _document.TextChanged += changed;
        _scale.SelectedIndexChanged += changed;
        _autoRotate.CheckedChanged += changed;
        _skipOffline.CheckedChanged += changed;
        _jobName.TextChanged += changed;

        FormClosing += (_, e) => e.Cancel = !ConfirmDiscardChanges();
    }

    // ---------------------------------------------------------------- state

    private void MarkDirty()
    {
        if (_loading) return;
        _dirty = true;
        UpdateState();
    }

    private void UpdateState()
    {
        string name = _settingsPath == null ? "Untitled" : Path.GetFileName(_settingsPath);
        Text = $"{name}{(_dirty ? "*" : "")} - {AppTitle}";

        bool hasPrinter = _printer.SelectedItem != null;
        _driverSettings.Enabled = hasPrinter;

        if (!hasPrinter)
        {
            _devModeSummary.ForeColor = Color.Firebrick;
            _devModeSummary.Text = _printer.Items.Count == 0
                ? "No printers are installed on this computer. Install a printer, then click Refresh."
                : "Choose a printer.";
        }
        else if (_devMode == null)
        {
            _devModeSummary.ForeColor = Color.Firebrick;
            _devModeSummary.Text = "Driver settings not captured yet. Click \"Printer Driver Settings...\", choose your settings and click OK.";
        }
        else
        {
            _devModeSummary.ForeColor = Color.DarkGreen;
            _devModeSummary.Text = "Captured: " + DevModeHelper.Describe(_devMode);
        }

        _filePath.Text = _settingsPath == null
            ? "Not saved yet. Save the settings to a file to use them from the command line."
            : (_dirty ? "Unsaved changes - " : "Saved - ") + _settingsPath;
        _commandLine.Text = _settingsPath == null
            ? "(save the settings file first)"
            : $"\"{Environment.ProcessPath}\" -settings=\"{_settingsPath}\"";
        _copyCommand.Enabled = _settingsPath != null;

        bool weekly = _frequency.SelectedIndex == 1;
        _intervalUnit.Text = weekly ? "week(s)" : "day(s)";
        foreach (CheckBox day in _days) day.Enabled = weekly;
    }

    private void SetStatus(string text) => _status.Text = text;

    private void LoadPrinters(string? select)
    {
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            _printer.Items.Clear();
            foreach (string name in PrinterSettings.InstalledPrinters) _printer.Items.Add(name);

            select ??= new PrinterSettings().PrinterName;
            int index = _printer.FindStringExact(select);
            _printer.SelectedIndex = index >= 0 ? index : (_printer.Items.Count > 0 ? 0 : -1);
        }
        catch (Exception ex)
        {
            Warn("The list of printers could not be read. Check that the Windows Print Spooler service is running.\n\n" + ex.Message);
        }
        finally
        {
            _loading = wasLoading;
        }
        UpdateState();
    }

    private void PrinterChanged()
    {
        if (_loading) return;
        if (_devMode != null)
        {
            // Driver settings belong to one specific printer driver.
            _devMode = null;
            SetStatus("Printer changed - capture the driver settings for the new printer.");
        }
        MarkDirty();
    }

    private JobSettings CollectFromUi() => new()
    {
        PrinterName = _printer.SelectedItem as string ?? "",
        DevModeBase64 = _devMode == null ? "" : Convert.ToBase64String(_devMode),
        DocumentPath = _document.Text.Trim().Trim('"'),
        ScaleMode = (ScaleMode)Math.Max(0, _scale.SelectedIndex),
        AutoRotate = _autoRotate.Checked,
        SkipIfPrinterOffline = _skipOffline.Checked,
        JobName = string.IsNullOrWhiteSpace(_jobName.Text) ? AppTitle : _jobName.Text.Trim(),
    };

    private void ApplyToUi(JobSettings settings)
    {
        _document.Text = settings.DocumentPath;
        _scale.SelectedIndex = (int)settings.ScaleMode;
        _autoRotate.Checked = settings.AutoRotate;
        _skipOffline.Checked = settings.SkipIfPrinterOffline;
        _jobName.Text = settings.JobName;
    }

    /// <summary>Checks the settings are complete; shows a friendly message and returns null if not.</summary>
    private JobSettings? ValidateForUse(string action)
    {
        JobSettings settings = CollectFromUi();
        if (settings.PrinterName.Length == 0)
        {
            Warn($"Choose a printer before you {action}.");
            _printer.Focus();
            return null;
        }
        if (_devMode == null)
        {
            Warn($"The printer driver settings have not been captured yet.\n\nClick \"Printer Driver Settings...\", choose the settings you want and click OK. Then you can {action}.");
            _driverSettings.Focus();
            return null;
        }
        if (settings.DocumentPath.Length == 0)
        {
            Warn($"Choose a file to print before you {action}.\n\nClick \"Browse...\" to pick a PDF or picture, or \"Create Nozzle Flush Picture...\" to make one.");
            _browse.Focus();
            return null;
        }
        if (!PageSource.IsSupported(settings.DocumentPath))
        {
            Warn("That type of file cannot be printed.\n\nChoose a PDF document or a picture (PNG, JPG, BMP, GIF, TIFF).");
            _document.Focus();
            return null;
        }
        return settings;
    }

    // ---------------------------------------------------------------- actions

    private void CaptureDriverSettings()
    {
        if (_printer.SelectedItem is not string printer) return;
        try
        {
            byte[]? captured = DevModeHelper.ShowDriverDialog(Handle, printer, _devMode);
            if (captured == null)
            {
                SetStatus("Printer driver settings were not changed.");
                return;
            }
            _devMode = captured;
            SetStatus("Printer driver settings captured.");
            MarkDirty();
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
        }
    }

    private void BrowseDocument()
    {
        using var dialog = new OpenFileDialog { Title = "Choose the file to print", Filter = PageSource.OpenFilter };
        string current = _document.Text.Trim();
        if (current.Length > 0 && Directory.Exists(Path.GetDirectoryName(current)))
            dialog.InitialDirectory = Path.GetDirectoryName(current);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _document.Text = dialog.FileName;
    }

    private void CreatePattern()
    {
        using var options = new NozzlePatternDialog();
        if (options.ShowDialog(this) != DialogResult.OK) return;

        using var dialog = new SaveFileDialog
        {
            Title = "Save the nozzle flush picture",
            Filter = "PNG picture (*.png)|*.png",
            FileName = "NozzleFlush.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            UseWaitCursor = true;
            NozzleTestPattern.Create(dialog.FileName, options.Paper, options.Coverage);
            _document.Text = dialog.FileName;
            SetStatus("Nozzle flush picture created and selected as the file to print.");
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private bool ConfirmDiscardChanges()
    {
        if (!_dirty) return true;
        DialogResult answer = MessageBox.Show(this, "Do you want to save your changes to the settings file?", AppTitle,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return answer switch
        {
            DialogResult.Yes => SaveFile(false),
            DialogResult.No => true,
            _ => false,
        };
    }

    private void NewFile()
    {
        if (!ConfirmDiscardChanges()) return;
        _loading = true;
        _devMode = null;
        _settingsPath = null;
        ApplyToUi(new JobSettings());
        _loading = false;
        _dirty = false;
        UpdateState();
        SetStatus("New settings.");
    }

    private void OpenFileDialog()
    {
        if (!ConfirmDiscardChanges()) return;
        using var dialog = new OpenFileDialog { Title = "Open settings file", Filter = JobSettings.FileFilter };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName);
    }

    private void OpenFile(string path)
    {
        JobSettings settings;
        try
        {
            path = Path.GetFullPath(path);
            settings = JobSettings.Load(path);
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
            return;
        }

        _loading = true;
        LoadPrinters(settings.PrinterName);
        bool printerFound = string.Equals(_printer.SelectedItem as string, settings.PrinterName, StringComparison.OrdinalIgnoreCase);
        byte[]? devMode = settings.GetDevMode();
        _devMode = printerFound && DevModeHelper.IsValid(devMode) ? devMode : null;
        ApplyToUi(settings);
        _settingsPath = path;
        _loading = false;
        _dirty = false;
        UpdateState();
        SetStatus("Opened " + path);

        if (!printerFound && settings.PrinterName.Length > 0)
            Warn($"The printer \"{settings.PrinterName}\" from this settings file is not installed on this computer.\n\nChoose another printer and capture its driver settings, or install the original printer.");
    }

    private bool SaveFile(bool saveAs)
    {
        JobSettings? settings = ValidateForUse("save the settings");
        if (settings == null) return false;

        if (!File.Exists(settings.DocumentPath) &&
            MessageBox.Show(this, $"The file to print does not exist:\n{settings.DocumentPath}\n\nSave the settings anyway?", AppTitle,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return false;

        string? path = _settingsPath;
        if (saveAs || path == null)
        {
            using var dialog = new SaveFileDialog
            {
                Title = "Save settings file",
                Filter = JobSettings.FileFilter,
                DefaultExt = JobSettings.FileExtension.TrimStart('.'),
                FileName = path == null ? "NozzleFlush" + JobSettings.FileExtension : Path.GetFileName(path),
            };
            if (path != null) dialog.InitialDirectory = Path.GetDirectoryName(path);
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            path = dialog.FileName;
        }

        try
        {
            settings.Save(path);
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
            return false;
        }

        _settingsPath = path;
        _dirty = false;
        UpdateState();
        SetStatus("Saved " + path);
        return true;
    }

    private void CopyCommandLine()
    {
        try
        {
            Clipboard.SetText(_commandLine.Text);
            SetStatus("Command line copied to the clipboard.");
        }
        catch (Exception)
        {
            Warn("The clipboard is busy. Select the command line text and press Ctrl+C instead.");
        }
    }

    private async Task PrintNowAsync()
    {
        JobSettings? settings = ValidateForUse("print");
        if (settings == null) return;

        if (MessageBox.Show(this, $"Print this file now?\n\n{settings.DocumentPath}\n\nPrinter: {settings.PrinterName}", AppTitle,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;

        var warnings = new List<string>();
        string? baseDir = _settingsPath == null ? null : Path.GetDirectoryName(_settingsPath);
        _root.Enabled = false;
        UseWaitCursor = true;
        SetStatus("Printing...");
        try
        {
            int pages = await Task.Run(() => PrintEngine.Print(settings, baseDir, null, message =>
            {
                Logger.Log(message);
                lock (warnings) warnings.Add(message);
            }));
            SetStatus($"Sent {pages} page(s) to {settings.PrinterName}.");
            if (warnings.Count > 0)
                MessageBox.Show(this, "The job was sent, but:\n\n" + string.Join("\n\n", warnings), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (AppException ex)
        {
            Logger.Log("Print Now failed: " + ex.Message.Replace("\n", " "));
            SetStatus("Printing failed.");
            Warn(ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
            _root.Enabled = true;
        }
    }

    private void CreateSchedule()
    {
        string taskName = _taskName.Text.Trim();
        string? nameProblem = TaskSchedulerHelper.ValidateTaskName(taskName);
        if (nameProblem != null)
        {
            Warn(nameProblem);
            _taskName.Focus();
            return;
        }

        bool weekly = _frequency.SelectedIndex == 1;
        DayOfWeek[] days = _days.Where(d => d.Checked).Select(d => (DayOfWeek)d.Tag!).ToArray();
        if (weekly && days.Length == 0)
        {
            Warn("Tick at least one day of the week for the weekly schedule.");
            return;
        }

        // The task runs the saved file, so it must exist and match what is on screen.
        if (_settingsPath == null || _dirty)
        {
            if (MessageBox.Show(this, "The settings need to be saved to a file before they can be scheduled.\n\nSave now?", AppTitle,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return;
            if (!SaveFile(false)) return;
        }
        else if (ValidateForUse("schedule the job") == null)
        {
            return;
        }

        try
        {
            var spec = new ScheduleSpec(weekly, (int)_interval.Value, days, _time.Value.TimeOfDay);
            TaskSchedulerHelper.CreateOrUpdate(taskName, Environment.ProcessPath!, _settingsPath!, spec);
            string when = weekly
                ? $"every {spec.Interval} week(s) on {string.Join(", ", days.Select(d => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d)))}"
                : $"every {spec.Interval} day(s)";
            SetStatus($"Scheduled task \"{taskName}\" saved.");
            MessageBox.Show(this,
                $"The scheduled task \"{TaskSchedulerHelper.FullTaskName(taskName)}\" will print {when} at {_time.Value.ToShortTimeString()}.\n\n" +
                "It runs while you are signed in. If the computer is off at that time it runs the next time you sign in.\n" +
                "Do not move or rename this app or the settings file, or the task will stop working.",
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
        }
    }

    private void RemoveSchedule()
    {
        string taskName = _taskName.Text.Trim();
        string? nameProblem = TaskSchedulerHelper.ValidateTaskName(taskName);
        if (nameProblem != null)
        {
            Warn(nameProblem);
            return;
        }
        if (!TaskSchedulerHelper.Exists(taskName))
        {
            Warn($"There is no scheduled task named \"{taskName}\" to remove.");
            return;
        }
        if (MessageBox.Show(this, $"Remove the scheduled task \"{taskName}\"?", AppTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;
        try
        {
            TaskSchedulerHelper.Delete(taskName);
            SetStatus($"Scheduled task \"{taskName}\" removed.");
        }
        catch (AppException ex)
        {
            Warn(ex.Message);
        }
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
