using System;
using System.Drawing;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Programmatic settings dialog covering every tunable. On Apply/OK it writes back into the
    /// shared <see cref="AppSettings"/> and calls <paramref name="onApply"/> so changes take effect live.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        private readonly AppSettings _s;
        private readonly Action _onApply;
        private readonly float _sc;   // DPI scale (1.0 @96dpi, 2.0 @192dpi)

        private int S(float v) => (int)Math.Round(v * _sc);

        private ComboBox _adapter, _unit, _trayMode, _trayFont, _barFont;
        private NumericUpDown _interval, _barSize, _opacity;
        private CheckBox _showBar, _clickThrough, _locked, _autostart, _autoTheme;
        private Button _trayDown, _trayUp, _barDown, _barUp, _barBack;

        public SettingsForm(AppSettings s, Action onApply)
        {
            _s = s;
            _onApply = onApply;

            // WinForms 4.8 won't auto-scale a runtime-built dialog under code-set PerMonitorV2,
            // so we scale fonts and absolute dimensions ourselves by the current DPI.
            _sc = Native.SystemDpi() / 96f;

            Text = "TaskbarSpeedo — Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f * _sc);
            ClientSize = new Size(S(380), S(560));

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                AutoSize = true,
                Padding = new Padding(S(12)),
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(150)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _adapter = Combo(NetworkMonitor.ListAdapters().ToArray(), _s.Adapter);
            AddRow(table, "Adapter", _adapter);

            _interval = Spin(250, 10000, _s.IntervalMs, 50);
            AddRow(table, "Update interval (ms)", _interval);

            _unit = EnumCombo(typeof(SpeedUnit), _s.Unit.ToString());
            AddRow(table, "Units", _unit);

            _trayMode = EnumCombo(typeof(TrayMode), _s.TrayMode.ToString());
            AddRow(table, "Tray icon mode", _trayMode);

            _trayFont = FontCombo(_s.TrayFont);
            AddRow(table, "Tray font", _trayFont);

            _autoTheme = Check(_s.AutoTheme);
            AddRow(table, "Match Windows theme", _autoTheme);

            _trayDown = ColorButton(_s.TrayDownColor);
            AddRow(table, "Tray download color", _trayDown);
            _trayUp = ColorButton(_s.TrayUpColor);
            AddRow(table, "Tray upload color", _trayUp);

            _showBar = Check(_s.ShowFloatingBar);
            AddRow(table, "Show floating bar", _showBar);
            _barFont = FontCombo(_s.BarFont);
            AddRow(table, "Bar font", _barFont);
            _barSize = Spin(6, 24, (int)_s.BarFontSize, 1);
            AddRow(table, "Bar font size", _barSize);
            _barDown = ColorButton(_s.BarDownColor);
            AddRow(table, "Bar download color", _barDown);
            _barUp = ColorButton(_s.BarUpColor);
            AddRow(table, "Bar upload color", _barUp);
            _barBack = ColorButton(_s.BarBackColor);
            AddRow(table, "Bar background", _barBack);
            _opacity = Spin(10, 100, _s.BarOpacity, 5);
            AddRow(table, "Bar opacity (%)", _opacity);
            _clickThrough = Check(_s.BarClickThrough);
            AddRow(table, "Bar click-through", _clickThrough);
            _locked = Check(_s.BarLocked);
            AddRow(table, "Lock bar position", _locked);

            _autostart = Check(Autostart.IsEnabled());
            AddRow(table, "Start with Windows", _autostart);

            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = S(80) };
            var apply = new Button { Text = "Apply", Width = S(80) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = S(80) };
            ok.Click += (o, e) => Commit();
            apply.Click += (o, e) => Commit();
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(S(12)),
                Height = S(48)
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(apply);
            buttons.Controls.Add(ok);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            scroll.Controls.Add(table);
            Controls.Add(scroll);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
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

            _s.AutoTheme = _autoTheme.Checked;
            if (_s.AutoTheme)
            {
                _s.ApplyTheme(); // neutral colors from the current Windows theme
            }
            else
            {
                _s.TrayDownColor = _trayDown.BackColor;
                _s.TrayUpColor = _trayUp.BackColor;
                _s.BarDownColor = _barDown.BackColor;
                _s.BarUpColor = _barUp.BackColor;
                _s.BarBackColor = _barBack.BackColor;
            }
            _s.BarClickThrough = _clickThrough.Checked;
            _s.BarLocked = _locked.Checked;
            _s.StartWithWindows = _autostart.Checked;

            Autostart.Set(_s.StartWithWindows);
            _s.Save();
            _onApply?.Invoke();
        }

        // --- small control factories ---
        private static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) };
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c.Margin = new Padding(3, 3, 3, 3);
            int row = t.RowCount;
            t.RowCount = row + 1;
            t.Controls.Add(lbl, 0, row);
            t.Controls.Add(c, 1, row);
        }

        private static ComboBox Combo(string[] items, string selected)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedItem = selected;
            if (c.SelectedIndex < 0 && c.Items.Count > 0) c.SelectedIndex = 0;
            return c;
        }

        private static ComboBox EnumCombo(Type enumType, string selected) =>
            Combo(Enum.GetNames(enumType), selected);

        private static ComboBox FontCombo(string selected)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var f in System.Drawing.FontFamily.Families) names.Add(f.Name);
            return Combo(names.ToArray(), selected);
        }

        private static NumericUpDown Spin(int min, int max, int val, int step)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Increment = step };
            n.Value = Math.Max(min, Math.Min(max, val));
            return n;
        }

        private static CheckBox Check(bool val) => new CheckBox { Checked = val, AutoSize = true };

        private Button ColorButton(Color c)
        {
            var b = new Button { BackColor = c, Text = "", Height = S(24), FlatStyle = FlatStyle.Flat };
            b.Click += (o, e) =>
            {
                using (var dlg = new ColorDialog { Color = b.BackColor, FullOpen = true, AnyColor = true })
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        b.BackColor = dlg.Color;
                        _autoTheme.Checked = false; // a custom color means we're no longer auto-theming
                    }
            };
            return b;
        }
    }
}
