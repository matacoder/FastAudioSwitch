using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    internal sealed class SettingsForm : Form
    {
        private sealed class Row
        {
            public AudioEndpoint Endpoint;
            public CheckBox Show;
            public PictureBox Preview;
            public Label System;
            public TextBox Name;
            public TextBox Badge;
            public Button ColorButton;
            public Color Chosen;
        }

        private readonly Config _config;
        private readonly List<Row> _rows = new List<Row>();
        private readonly ToolTip _tips = new ToolTip { AutoPopDelay = 12000 };
        private readonly float _dpiScale;

        // Every size in this file is written in 96 dpi units. .NET Framework
        // only auto scales WinForms when an app.config opts in, and the
        // portable build ships as a lone .exe, so the maths happens here.
        private int Px(int units)
        {
            return (int)Math.Round(units * _dpiScale);
        }

        private Label _intro;
        private Panel _devicesHost;
        private TableLayoutPanel _grid;
        private Label _headShow, _headSystem, _headName, _headBadge, _headColor;
        private CheckBox _showAll;
        private Button _refresh;
        private Label _hintMissing;
        private CheckBox _optComms, _optToast, _optHotkey, _optAutostart, _optStartMenu, _optTrayAlways;
        private HotkeyBox _hotkey;
        private Label _languageLabel;
        private ComboBox _language;
        private Label _status;
        private Button _openFolder, _cancel, _save;

        // The caller reads this back after ShowDialog returns OK.
        public Config Result { get; private set; }

        public SettingsForm(Config config)
        {
            _config = config.Clone();
            Loc.Language = _config.Language;

            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
                _dpiScale = screen.DpiX / 96f;

            BuildLayout();
            ReloadDevices();
            LoadOptions();
            ApplyTexts();
        }

        private void BuildLayout()
        {
            Font = SystemFonts.MessageBoxFont;

            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            ClientSize = new Size(Px(760), Px(620));
            MinimumSize = new Size(Px(680), Px(520));
            Padding = new Padding(Px(14));
            Icon = IconFactory.AppIcon(32);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _intro = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                MaximumSize = new Size(Px(720), 0),
                Margin = new Padding(2, 0, 2, 10),
                ForeColor = SystemColors.GrayText
            };
            root.Controls.Add(_intro, 0, 0);

            _devicesHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = SystemColors.Window,
                Margin = new Padding(0, 0, 0, 8)
            };
            _grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 6,
                Padding = new Padding(6, 6, 6, 6)
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(32)));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(168)));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(58)));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(46)));
            _devicesHost.Controls.Add(_grid);
            root.Controls.Add(_devicesHost, 0, 1);

            var filter = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, 0, 0, 10)
            };
            _showAll = new CheckBox { AutoSize = true, Margin = new Padding(2, 5, 16, 0) };
            _showAll.CheckedChanged += delegate { ReloadDevices(); };
            _refresh = new Button { AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
            _refresh.Click += delegate { ReloadDevices(); };
            _hintMissing = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(Px(720), 0),
                Margin = new Padding(2, 8, 2, 0),
                ForeColor = SystemColors.GrayText
            };
            filter.Controls.Add(_showAll);
            filter.Controls.Add(_refresh);
            filter.SetFlowBreak(_refresh, true);
            filter.Controls.Add(_hintMissing);
            root.Controls.Add(filter, 0, 2);

            var options = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Margin = new Padding(0, 0, 0, 10)
            };
            options.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            _optComms = new CheckBox { AutoSize = true, Margin = new Padding(2, 3, 8, 3) };
            options.Controls.Add(_optComms, 0, 0);
            options.SetColumnSpan(_optComms, 2);

            _optToast = new CheckBox { AutoSize = true, Margin = new Padding(2, 3, 8, 3) };
            options.Controls.Add(_optToast, 0, 1);
            options.SetColumnSpan(_optToast, 2);

            // Windows 10 hides this behind an undocumented binary blob; only
            // offer the switch where it can actually be honoured.
            _optTrayAlways = new CheckBox
            {
                AutoSize = true,
                Margin = new Padding(2, 3, 8, 3),
                Visible = SystemIntegration.TrayPromotionSupported
            };
            options.Controls.Add(_optTrayAlways, 0, 2);
            options.SetColumnSpan(_optTrayAlways, 2);

            _optStartMenu = new CheckBox { AutoSize = true, Margin = new Padding(2, 3, 8, 3) };
            options.Controls.Add(_optStartMenu, 0, 3);
            options.SetColumnSpan(_optStartMenu, 2);

            _optAutostart = new CheckBox { AutoSize = true, Margin = new Padding(2, 3, 8, 3) };
            options.Controls.Add(_optAutostart, 0, 4);
            options.SetColumnSpan(_optAutostart, 2);

            _optHotkey = new CheckBox { AutoSize = true, Margin = new Padding(2, 6, 8, 3) };
            _optHotkey.CheckedChanged += delegate { _hotkey.Enabled = _optHotkey.Checked; };
            options.Controls.Add(_optHotkey, 0, 5);

            _hotkey = new HotkeyBox { Width = Px(170), Margin = new Padding(0, 3, 8, 3) };
            options.Controls.Add(_hotkey, 1, 5);

            _languageLabel = new Label { AutoSize = true, Margin = new Padding(2, 9, 8, 3) };
            options.Controls.Add(_languageLabel, 0, 6);

            _language = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = Px(170),
                Margin = new Padding(0, 5, 8, 3)
            };
            _language.Items.AddRange(new object[] { "English", "Русский" });
            _language.SelectedIndexChanged += OnLanguageChanged;
            options.Controls.Add(_language, 1, 6);

            root.Controls.Add(options, 0, 3);

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _status = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(2, 0, 12, 0)
            };
            bottom.Controls.Add(_status, 0, 0);

            _openFolder = new Button { AutoSize = true, Margin = new Padding(0, 0, 18, 0), Padding = new Padding(6, 2, 6, 2) };
            _openFolder.Click += delegate { SystemIntegration.RevealProgramFolder(); };
            bottom.Controls.Add(_openFolder, 1, 0);

            _cancel = new Button { AutoSize = true, MinimumSize = new Size(Px(92), 0), Margin = new Padding(0, 0, 8, 0) };
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            bottom.Controls.Add(_cancel, 2, 0);

            _save = new Button { AutoSize = true, MinimumSize = new Size(Px(92), 0) };
            _save.Click += OnSaveClicked;
            bottom.Controls.Add(_save, 3, 0);

            root.Controls.Add(bottom, 0, 4);

            Controls.Add(root);
            CancelButton = _cancel;
            AcceptButton = _save;
        }

        private void ApplyTexts()
        {
            Text = Loc.T("s.title");
            _intro.Text = Loc.T("s.intro");
            _headShow.Text = Loc.T("s.colShow");
            _headSystem.Text = Loc.T("s.colSystem");
            _headName.Text = Loc.T("s.colName");
            _headBadge.Text = Loc.T("s.colBadge");
            _headColor.Text = Loc.T("s.colColor");
            _showAll.Text = Loc.T("s.showAll");
            _refresh.Text = Loc.T("s.refresh");
            _hintMissing.Text = Loc.T("s.hintMissing");
            _optComms.Text = Loc.T("s.optComms");
            _optToast.Text = Loc.T("s.optToast");
            _optHotkey.Text = Loc.T("s.optHotkey");
            _optAutostart.Text = Loc.T("s.optAutostart");
            _optStartMenu.Text = Loc.T("s.optStartMenu");
            _optTrayAlways.Text = Loc.T("s.optTrayAlways");
            _languageLabel.Text = Loc.T("s.language");
            _cancel.Text = Loc.T("s.cancel");
            _save.Text = Loc.T("s.save");
            _hotkey.UpdateText();
            _tips.SetToolTip(_hotkey, Loc.T("s.hotkeyHint"));

            _openFolder.Text = Loc.T("s.openFolder");
            _status.Text = Loc.T("s.settingsAt", Config.ShortenPath(Config.FilePath));
            _tips.SetToolTip(_status, Application.ExecutablePath + Environment.NewLine + Config.FilePath);

            foreach (Row row in _rows)
            {
                row.System.Text = DescribeEndpoint(row.Endpoint);
                // The column ellipsises long driver names; the tip shows it whole.
                _tips.SetToolTip(row.System, row.System.Text);
            }
        }

        private static string DescribeEndpoint(AudioEndpoint endpoint)
        {
            string suffix;
            switch (endpoint.State)
            {
                case DeviceState.Active: suffix = null; break;
                case DeviceState.Unplugged: suffix = Loc.T("s.stateUnplugged"); break;
                case DeviceState.Disabled: suffix = Loc.T("s.stateDisabled"); break;
                case DeviceState.NotPresent: suffix = Loc.T("s.stateAbsent"); break;
                default: suffix = Loc.T("s.stateSaved"); break;
            }
            return suffix == null ? endpoint.FriendlyName : endpoint.FriendlyName + "   · " + suffix;
        }

        private void LoadOptions()
        {
            _optComms.Checked = _config.SwitchCommunications;
            _optToast.Checked = _config.ShowToast;
            // The shortcuts on disk are the truth; the ini only records them.
            _optAutostart.Checked = SystemIntegration.HasStartupShortcut;
            _optStartMenu.Checked = SystemIntegration.HasStartMenuShortcut;
            _optTrayAlways.Checked = SystemIntegration.TrayIconPromoted ?? false;
            _optHotkey.Checked = _config.HotkeyEnabled;
            _hotkey.SetHotkey(_config.HotkeyModifiers, _config.HotkeyKey);
            _hotkey.Enabled = _optHotkey.Checked;
            _language.SelectedIndex = _config.Language == Loc.Russian ? 1 : 0;
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            _config.Language = _language.SelectedIndex == 1 ? Loc.Russian : Loc.English;
            Loc.Language = _config.Language;
            ApplyTexts();
        }

        private void ReloadDevices()
        {
            CaptureRowsIntoConfig();

            DeviceState states = _showAll != null && _showAll.Checked
                ? DeviceState.All
                : DeviceState.Active | DeviceState.Unplugged;

            List<AudioEndpoint> endpoints = AudioDevices.List(states);

            // Outputs the user already picked must stay visible even when the
            // hardware is unplugged right now, or saving would silently drop them.
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AudioEndpoint endpoint in endpoints)
                known.Add(endpoint.Id);

            var missing = new List<AudioEndpoint>();
            foreach (DeviceEntry entry in _config.Devices)
            {
                if (known.Contains(entry.Id))
                    continue;
                missing.Add(new AudioEndpoint
                {
                    Id = entry.Id,
                    FriendlyName = entry.Name,
                    ShortName = entry.Name,
                    State = 0
                });
            }
            endpoints.AddRange(missing);

            BuildRows(endpoints);
        }

        private void BuildRows(List<AudioEndpoint> endpoints)
        {
            _grid.SuspendLayout();
            foreach (Control control in new List<Control>(_grid.Controls.AsEnumerable()))
            {
                _grid.Controls.Remove(control);
                control.Dispose();
            }
            _rows.Clear();
            _grid.RowStyles.Clear();
            _grid.RowCount = endpoints.Count + 1;

            _headShow = HeaderLabel();
            _headSystem = HeaderLabel();
            _headName = HeaderLabel();
            _headBadge = HeaderLabel();
            _headColor = HeaderLabel();
            _grid.Controls.Add(_headShow, 0, 0);
            _grid.Controls.Add(_headSystem, 2, 0);
            _grid.Controls.Add(_headName, 3, 0);
            _grid.Controls.Add(_headBadge, 4, 0);
            _grid.Controls.Add(_headColor, 5, 0);

            int paletteIndex = 0;
            for (int i = 0; i < endpoints.Count; i++)
            {
                AudioEndpoint endpoint = endpoints[i];
                DeviceEntry saved = FindSaved(endpoint.Id);

                var row = new Row { Endpoint = endpoint };
                row.Chosen = saved != null
                    ? saved.Color
                    : Config.Palette[paletteIndex++ % Config.Palette.Length];

                row.Show = new CheckBox
                {
                    AutoSize = true,
                    Checked = saved != null,
                    Margin = new Padding(6, 8, 6, 8),
                    Anchor = AnchorStyles.Left
                };

                row.Preview = new PictureBox
                {
                    Size = new Size(Px(24), Px(24)),
                    SizeMode = PictureBoxSizeMode.StretchImage,
                    Margin = new Padding(0, 6, 6, 6),
                    Anchor = AnchorStyles.Left
                };

                row.System = new Label
                {
                    AutoEllipsis = true,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(2, 6, 8, 6),
                    ForeColor = endpoint.IsAvailable ? SystemColors.ControlText : SystemColors.GrayText,
                    Text = DescribeEndpoint(endpoint)
                };

                string defaultName = string.IsNullOrEmpty(endpoint.ShortName)
                    ? endpoint.FriendlyName
                    : endpoint.ShortName;

                row.Name = new TextBox
                {
                    Dock = DockStyle.Fill,
                    MaxLength = 40,
                    Margin = new Padding(2, 5, 6, 5),
                    Text = saved != null ? saved.Name : defaultName
                };

                row.Badge = new TextBox
                {
                    Dock = DockStyle.Fill,
                    MaxLength = 2,
                    TextAlign = HorizontalAlignment.Center,
                    CharacterCasing = CharacterCasing.Upper,
                    Margin = new Padding(2, 5, 6, 5),
                    Text = saved != null ? saved.Badge : IconFactory.Shorten(defaultName)
                };

                row.ColorButton = new Button
                {
                    Dock = DockStyle.Fill,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = row.Chosen,
                    Height = Px(24),
                    Margin = new Padding(2, 6, 2, 6),
                    Text = string.Empty,
                    TabStop = false
                };
                row.ColorButton.FlatAppearance.BorderSize = 0;

                Row captured = row;
                row.ColorButton.Click += delegate { CycleColor(captured); };
                row.Badge.TextChanged += delegate { UpdatePreview(captured); };
                row.Name.TextChanged += delegate { UpdatePreview(captured); };
                row.Show.CheckedChanged += delegate { UpdateRowEnabled(captured); };

                int gridRow = i + 1;
                _grid.Controls.Add(row.Show, 0, gridRow);
                _grid.Controls.Add(row.Preview, 1, gridRow);
                _grid.Controls.Add(row.System, 2, gridRow);
                _grid.Controls.Add(row.Name, 3, gridRow);
                _grid.Controls.Add(row.Badge, 4, gridRow);
                _grid.Controls.Add(row.ColorButton, 5, gridRow);

                _tips.SetToolTip(row.ColorButton, Loc.T("s.colColor"));
                _rows.Add(row);
                UpdateRowEnabled(row);
            }

            _grid.ResumeLayout(true);
            ApplyTexts();
        }

        private Label HeaderLabel()
        {
            return new Label
            {
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(4, 2, 4, 6)
            };
        }

        private void UpdateRowEnabled(Row row)
        {
            bool on = row.Show.Checked;
            row.Name.Enabled = on;
            row.Badge.Enabled = on;
            row.ColorButton.Enabled = on;
            row.Preview.Visible = on;
            UpdatePreview(row);
        }

        private void UpdatePreview(Row row)
        {
            Image old = row.Preview.Image;
            string badge = row.Badge.Text;
            if (string.IsNullOrEmpty(badge))
                badge = IconFactory.Shorten(row.Name.Text);
            row.Preview.Image = IconFactory.BadgeBitmap(badge, row.Chosen, Px(24));
            if (old != null)
                old.Dispose();
        }

        private void CycleColor(Row row)
        {
            int index = 0;
            for (int i = 0; i < Config.Palette.Length; i++)
            {
                if (Config.Palette[i].ToArgb() == row.Chosen.ToArgb())
                {
                    index = i + 1;
                    break;
                }
            }
            row.Chosen = Config.Palette[index % Config.Palette.Length];
            row.ColorButton.BackColor = row.Chosen;
            UpdatePreview(row);
        }

        private DeviceEntry FindSaved(string id)
        {
            foreach (DeviceEntry entry in _config.Devices)
                if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))
                    return entry;
            return null;
        }

        // Reads the visible rows back into _config so a refresh or a language
        // switch does not throw away half-finished edits.
        private void CaptureRowsIntoConfig()
        {
            if (_rows.Count == 0)
                return;

            var devices = new List<DeviceEntry>();
            foreach (Row row in _rows)
            {
                if (!row.Show.Checked)
                    continue;

                string name = row.Name.Text.Trim();
                if (name.Length == 0)
                    name = row.Endpoint.ShortName;

                string badge = row.Badge.Text.Trim();
                if (badge.Length == 0)
                    badge = IconFactory.Shorten(name);

                devices.Add(new DeviceEntry
                {
                    Id = row.Endpoint.Id,
                    Name = name,
                    Badge = badge,
                    Color = row.Chosen
                });
            }
            _config.Devices = devices;
        }

        private void CaptureOptionsIntoConfig()
        {
            _config.SwitchCommunications = _optComms.Checked;
            _config.ShowToast = _optToast.Checked;
            _config.StartWithWindows = _optAutostart.Checked;
            _config.ShowInStartMenu = _optStartMenu.Checked;
            _config.HotkeyEnabled = _optHotkey.Checked && _hotkey.Key != 0;
            _config.HotkeyModifiers = _hotkey.Modifiers;
            _config.HotkeyKey = _hotkey.Key;
            _config.Language = _language.SelectedIndex == 1 ? Loc.Russian : Loc.English;
        }

        private void OnSaveClicked(object sender, EventArgs e)
        {
            CaptureRowsIntoConfig();
            CaptureOptionsIntoConfig();

            if (_config.Devices.Count == 0)
            {
                MessageBox.Show(this, Loc.T("e.pickTwo"), Loc.T("app.name"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SystemIntegration.SetStartupShortcut(_config.StartWithWindows);
            SystemIntegration.SetStartMenuShortcut(_config.ShowInStartMenu);

            // On a first run the tray icon does not exist yet, so Windows has
            // no entry to promote; hand the wish to the tray to apply.
            if (_optTrayAlways.Visible && !SystemIntegration.SetTrayIconPromoted(_optTrayAlways.Checked))
                _config.PendingPromoteTrayIcon = _optTrayAlways.Checked;

            Result = _config;
            DialogResult = DialogResult.OK;
            Close();
        }

    }

    internal static class ControlCollectionExtensions
    {
        // Control.ControlCollection predates generics.
        public static IEnumerable<Control> AsEnumerable(this Control.ControlCollection collection)
        {
            foreach (Control control in collection)
                yield return control;
        }
    }
}
