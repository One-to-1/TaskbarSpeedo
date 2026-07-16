using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Settings dialog covering every tunable, grouped into sections. Built in code and
    /// DPI-scaled manually (WinForms 4.8 won't auto-scale a runtime-built dialog under the
    /// code-set Per-Monitor-V2 mode). On Apply/OK it writes back into the shared
    /// <see cref="AppSettings"/> and calls <paramref name="onApply"/> so changes take effect live.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        private readonly AppSettings _s;
        private readonly Action _onApply;
        private readonly float _sc;   // DPI scale (1.0 @96dpi, 2.0 @192dpi)
        private int S(float v) => (int)Math.Round(v * _sc);

        private ComboBox _adapter, _unit, _trayMode, _trayFont, _barFont;
        private NumericUpDown _interval, _barSize, _opacity, _graphSeconds;
        private CheckBox _showBar, _clickThrough, _locked, _autostart, _autoTheme, _alwaysActive, _showGraph;
        private Button _trayDown, _trayUp, _barDown, _barUp, _barBack;
        private readonly List<Button> _colorButtons = new List<Button>();

        private TableLayoutPanel _table;

        public SettingsForm(AppSettings s, Action onApply)
        {
            _s = s;
            _onApply = onApply;
            // Use the current monitor scale (taskbar DPI), not the login-time system DPI — the
            // user may have changed scale after signing in, so GetDpiForSystem can be stale.
            _sc = Native.TaskbarDpi() / 96f;

            Text = "TaskbarSpeedo — Settings";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9.5f * _sc);
            ClientSize = new Size(S(440), S(560));
            MinimumSize = new Size(S(380), S(360));

            _table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(16), S(12), S(16), S(12)),
                GrowStyle = TableLayoutPanelGrowStyle.AddRows
            };
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // --- General ---
            Section("General");
            _adapter = Combo(NetworkMonitor.ListAdapters().ToArray(), _s.Adapter);
            Row("Adapter", _adapter);
            _interval = Spin(250, 10000, _s.IntervalMs, 50);
            Row("Update interval (ms)", _interval);
            _unit = EnumCombo(typeof(SpeedUnit), _s.Unit.ToString());
            Row("Units", _unit);
            _autostart = Check(Autostart.IsEnabled());
            Row("Start with Windows", _autostart);
            _alwaysActive = Check(_s.AlwaysActive);
            Row("Always active", _alwaysActive);
            Hint("Off (default): updates only while you hover a tray icon — an idle tray uses almost no CPU. On: keeps updating continuously. (The floating bar always updates while it's shown.)");

            // --- Tray icon ---
            Section("Tray icon");
            _trayMode = EnumCombo(typeof(TrayMode), _s.TrayMode.ToString());
            Row("Mode", _trayMode);
            _trayFont = FontCombo(_s.TrayFont);
            Row("Font", _trayFont);
            Hint("Glyph: a static ↓↑ icon with the live speed on hover (most legible). Combined/Dual show numbers in the tray — small by design. For large, always-on text, enable the floating bar below.");

            // --- Appearance ---
            Section("Appearance");
            _autoTheme = Check(_s.AutoTheme);
            _autoTheme.CheckedChanged += (o, e) => UpdateColorEnabled();
            Row("Match Windows theme", _autoTheme);
            _trayDown = ColorButton(_s.TrayDownColor);
            Row("Tray download color", _trayDown);
            _trayUp = ColorButton(_s.TrayUpColor);
            Row("Tray upload color", _trayUp);

            // --- Floating bar ---
            Section("Floating bar");
            _showBar = Check(_s.ShowFloatingBar);
            Row("Show floating bar", _showBar);
            _barFont = FontCombo(_s.BarFont);
            Row("Font", _barFont);
            _barSize = Spin(6, 24, (int)_s.BarFontSize, 1);
            Row("Font size", _barSize);
            _opacity = Spin(10, 100, _s.BarOpacity, 5);
            Row("Opacity (%)", _opacity);
            _barDown = ColorButton(_s.BarDownColor);
            Row("Download color", _barDown);
            _barUp = ColorButton(_s.BarUpColor);
            Row("Upload color", _barUp);
            _barBack = ColorButton(_s.BarBackColor);
            Row("Background color", _barBack);
            _clickThrough = Check(_s.BarClickThrough);
            Row("Click-through", _clickThrough);
            _locked = Check(_s.BarLocked);
            Row("Lock position", _locked);
            _showGraph = Check(_s.ShowGraph);
            Row("Show speed graph", _showGraph);
            _graphSeconds = Spin(3, 120, _s.GraphSeconds, 1);
            Row("Graph window (s)", _graphSeconds);
            Hint("Left-click the tray icon to open a graph flyout of the last few seconds (download filled, upload line). It's also drawn in the floating bar when the bar is shown.");

            // --- buttons ---
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, Padding = new Padding(S(10), S(4), S(10), S(4)), Margin = new Padding(S(4), 0, 0, 0), MinimumSize = new Size(S(84), S(30)) };
            var apply = new Button { Text = "Apply", AutoSize = true, Padding = new Padding(S(10), S(4), S(10), S(4)), Margin = new Padding(S(4), 0, 0, 0), MinimumSize = new Size(S(84), S(30)) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, Padding = new Padding(S(10), S(4), S(10), S(4)), Margin = new Padding(S(4), 0, 0, 0), MinimumSize = new Size(S(84), S(30)) };
            ok.Click += (o, e) => Commit();
            apply.Click += (o, e) => Commit();

            var buttonBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(16), S(8), S(16), S(10)),
                WrapContents = false
            };
            buttonBar.Controls.Add(ok);
            buttonBar.Controls.Add(apply);
            buttonBar.Controls.Add(cancel);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            scroll.Controls.Add(_table);

            Controls.Add(scroll);
            Controls.Add(buttonBar);
            AcceptButton = ok;
            CancelButton = cancel;

            UpdateColorEnabled();
        }

        private void UpdateColorEnabled()
        {
            bool custom = !_autoTheme.Checked;
            foreach (var b in _colorButtons) b.Enabled = custom;
        }

        private void Commit()
        {
            _s.Adapter = _adapter.SelectedItem?.ToString() ?? "Auto";
            _s.IntervalMs = AppSettings.ClampInterval((int)_interval.Value);
            _s.Unit = (SpeedUnit)Enum.Parse(typeof(SpeedUnit), _unit.SelectedItem.ToString());
            _s.TrayMode = (TrayMode)Enum.Parse(typeof(TrayMode), _trayMode.SelectedItem.ToString());
            _s.TrayFont = _trayFont.SelectedItem?.ToString() ?? "Segoe UI";
            _s.ShowFloatingBar = _showBar.Checked;
            _s.BarFont = _barFont.SelectedItem?.ToString() ?? "Segoe UI";
            _s.BarFontSize = (float)_barSize.Value;
            _s.BarOpacity = (int)_opacity.Value;
            _s.BarClickThrough = _clickThrough.Checked;
            _s.BarLocked = _locked.Checked;
            _s.ShowGraph = _showGraph.Checked;
            _s.GraphSeconds = AppSettings.ClampGraphSeconds((int)_graphSeconds.Value);
            _s.StartWithWindows = _autostart.Checked;
            _s.AlwaysActive = _alwaysActive.Checked;

            _s.AutoTheme = _autoTheme.Checked;
            if (_s.AutoTheme)
            {
                _s.ApplyTheme(); // neutral colors from the current Windows theme
                SyncColorButtons();
            }
            else
            {
                _s.TrayDownColor = _trayDown.BackColor;
                _s.TrayUpColor = _trayUp.BackColor;
                _s.BarDownColor = _barDown.BackColor;
                _s.BarUpColor = _barUp.BackColor;
                _s.BarBackColor = _barBack.BackColor;
            }

            Autostart.Set(_s.StartWithWindows);
            _s.Save();
            _onApply?.Invoke();
        }

        private void SyncColorButtons()
        {
            _trayDown.BackColor = _s.TrayDownColor;
            _trayUp.BackColor = _s.TrayUpColor;
            _barDown.BackColor = _s.BarDownColor;
            _barUp.BackColor = _s.BarUpColor;
            _barBack.BackColor = _s.BarBackColor;
        }

        // --- layout helpers ---
        private void Section(string title)
        {
            var lbl = new Label
            {
                Text = title,
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = SystemColors.Highlight,
                Margin = new Padding(0, S(14), 0, S(4))
            };
            int row = _table.RowCount;
            _table.RowCount = row + 1;
            _table.SetColumnSpan(lbl, 2);
            _table.Controls.Add(lbl, 0, row);
        }

        private void Row(string label, Control c)
        {
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, S(6), S(16), S(6)),
                MaximumSize = new Size(0, 0) // never wrap
            };
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c.Margin = new Padding(0, S(3), 0, S(3));
            int row = _table.RowCount;
            _table.RowCount = row + 1;
            _table.Controls.Add(lbl, 0, row);
            _table.Controls.Add(c, 1, row);
        }

        private void Hint(string text)
        {
            var lbl = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(0, S(2), 0, S(4)),
                MaximumSize = new Size(S(400), 0)
            };
            int row = _table.RowCount;
            _table.RowCount = row + 1;
            _table.SetColumnSpan(lbl, 2);
            _table.Controls.Add(lbl, 0, row);
        }

        // --- control factories ---
        private ComboBox Combo(string[] items, string selected)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedItem = selected;
            if (c.SelectedIndex < 0 && c.Items.Count > 0) c.SelectedIndex = 0;
            return c;
        }

        private ComboBox EnumCombo(Type enumType, string selected) =>
            Combo(Enum.GetNames(enumType), selected);

        private ComboBox FontCombo(string selected)
        {
            var names = new List<string>();
            foreach (var f in FontFamily.Families) names.Add(f.Name);
            return Combo(names.ToArray(), selected);
        }

        private NumericUpDown Spin(int min, int max, int val, int step)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Increment = step };
            n.Value = Math.Max(min, Math.Min(max, val));
            return n;
        }

        private CheckBox Check(bool val) => new CheckBox { Checked = val, AutoSize = true, Margin = new Padding(0, S(4), 0, S(4)) };

        private Button ColorButton(Color c)
        {
            var b = new Button
            {
                BackColor = c,
                Text = "",
                FlatStyle = FlatStyle.Flat,
                Anchor = AnchorStyles.Left,
                Width = S(64),
                Height = S(26),
                Margin = new Padding(0, S(3), 0, S(3))
            };
            b.FlatAppearance.BorderColor = SystemColors.ControlDark;
            b.Click += (o, e) =>
            {
                using (var dlg = new ColorDialog { Color = b.BackColor, FullOpen = true, AnyColor = true })
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        b.BackColor = dlg.Color;
                        _autoTheme.Checked = false; // a custom color means we're no longer auto-theming
                    }
            };
            _colorButtons.Add(b);
            return b;
        }
    }
}
