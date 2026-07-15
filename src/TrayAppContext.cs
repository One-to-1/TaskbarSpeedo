using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TaskbarSpeedo
{
    /// <summary>
    /// The running app. Owns the single timer, the network monitor, the tray icon(s), the
    /// optional floating bar, and the shared context menu. Everything updates off one tick.
    /// </summary>
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppSettings _s;
        private readonly NetworkMonitor _mon = new NetworkMonitor();
        private readonly Timer _timer = new Timer();
        private ContextMenuStrip _menu;

        private ManagedNotifyIcon _glyph;      // Glyph mode (static arrows + tooltip)
        private ManagedNotifyIcon _combined;   // Combined mode
        private ManagedNotifyIcon _iconDown;   // Dual mode
        private ManagedNotifyIcon _iconUp;     // Dual mode
        private TrayMode _builtMode = TrayMode.Off;
        private string _glyphKey;              // cache so the static glyph is only redrawn on change

        private FloatingBar _bar;
        private int _iconSize;
        private int _trimTicks;

        private ToolStripMenuItem _miShowBar, _miAutostart;

        public TrayAppContext()
        {
            _s = AppSettings.Load();
            _mon.Adapter = _s.Adapter;
            _iconSize = ComputeIconSize();

            BuildMenu();
            BuildTrayIcons();
            BuildBar();

            _timer.Interval = _s.IntervalMs;
            _timer.Tick += OnTick;
            _timer.Start();

            // Re-derive colors live when the user switches Windows light/dark theme.
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            // Trim the working set shortly after the UI settles, when startup pages are cold.
            Native.TrimWorkingSet();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (!_s.AutoTheme) return;
            if (e.Category == UserPreferenceCategory.General ||
                e.Category == UserPreferenceCategory.VisualStyle ||
                e.Category == UserPreferenceCategory.Color)
            {
                _s.ApplyTheme();
                if (_bar != null && !_bar.IsDisposed) _bar.ApplySettings();
                UpdateTray(_mon.DownBps, _mon.UpBps);
            }
        }

        // Size the tray icon from the taskbar's CURRENT DPI so it stays crisp at any scale
        // (16px @100%, 24px @150%, 32px @200%) and tracks live DPI changes.
        private static int ComputeIconSize()
        {
            int s = Native.Scale(16, Native.TaskbarDpi());
            return s < 16 ? 16 : (s > 64 ? 64 : s);
        }

        // ------------------------------------------------------------------ tick

        private void OnTick(object sender, EventArgs e)
        {
            _mon.Sample();
            double d = _mon.DownBps, u = _mon.UpBps;

            _iconSize = ComputeIconSize();   // cheap; tracks live DPI/scale changes
            UpdateTray(d, u);
            _bar?.UpdateSpeeds(d, u);

            // Keep idle RAM low: trim roughly once a minute.
            if (++_trimTicks * _timer.Interval >= 60000)
            {
                _trimTicks = 0;
                Native.TrimWorkingSet();
            }
        }

        private void UpdateTray(double d, double u)
        {
            string tip = "↓ " + SpeedFormatter.Full(d, _s.Unit) + "   ↑ " + SpeedFormatter.Full(u, _s.Unit);

            if (_glyph != null)
            {
                // Static icon: only redraw when size or color actually changes; tooltip is live.
                string key = _iconSize + ":" + _s.TrayDownColor.ToArgb() + ":" + _s.TrayBackColor.ToArgb();
                if (key != _glyphKey)
                {
                    _glyph.SetImage(IconRenderer.RenderGlyph(_iconSize, _s.TrayDownColor, _s.TrayBackColor));
                    _glyphKey = key;
                }
                _glyph.Text = tip;
            }
            if (_combined != null)
            {
                var bmp = IconRenderer.RenderCombined(
                    _iconSize,
                    SpeedFormatter.Short(d, _s.Unit),
                    SpeedFormatter.Short(u, _s.Unit),
                    _s.TrayDownColor, _s.TrayUpColor, _s.TrayBackColor, _s.TrayFont);
                _combined.SetImage(bmp);
                _combined.Text = tip;
            }
            if (_iconDown != null)
            {
                _iconDown.SetImage(IconRenderer.RenderDirectional(
                    _iconSize, true, SpeedFormatter.Short(d, _s.Unit), _s.TrayDownColor, _s.TrayBackColor, _s.TrayFont));
                _iconDown.Text = tip;
            }
            if (_iconUp != null)
            {
                _iconUp.SetImage(IconRenderer.RenderDirectional(
                    _iconSize, false, SpeedFormatter.Short(u, _s.Unit), _s.TrayUpColor, _s.TrayBackColor, _s.TrayFont));
                _iconUp.Text = tip;
            }
        }

        // ------------------------------------------------------------------ build

        private void BuildMenu()
        {
            _menu = new ContextMenuStrip();

            var settings = new ToolStripMenuItem("Settings…");
            settings.Click += (o, e) => OpenSettings();

            _miShowBar = new ToolStripMenuItem("Show floating bar") { CheckOnClick = true, Checked = _s.ShowFloatingBar };
            _miShowBar.Click += (o, e) => { _s.ShowFloatingBar = _miShowBar.Checked; _s.Save(); BuildBar(); };

            var units = new ToolStripMenuItem("Units");
            foreach (SpeedUnit unit in Enum.GetValues(typeof(SpeedUnit)))
            {
                var mi = new ToolStripMenuItem(unit.ToString()) { CheckOnClick = true, Checked = _s.Unit == unit, Tag = unit };
                mi.Click += (o, e) =>
                {
                    _s.Unit = (SpeedUnit)((ToolStripMenuItem)o).Tag;
                    foreach (ToolStripMenuItem it in units.DropDownItems) it.Checked = it.Tag is SpeedUnit su && su == _s.Unit;
                    _s.Save();
                };
                units.DropDownItems.Add(mi);
            }

            _miAutostart = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = Autostart.IsEnabled() };
            _miAutostart.Click += (o, e) => { Autostart.Set(_miAutostart.Checked); _s.StartWithWindows = _miAutostart.Checked; _s.Save(); };

            var about = new ToolStripMenuItem("About");
            about.Click += (o, e) => MessageBox.Show(
                "TaskbarSpeedo\nLightweight taskbar network monitor.\n\nPortable • .NET Framework • no install required.",
                "About TaskbarSpeedo", MessageBoxButtons.OK, MessageBoxIcon.Information);

            var exit = new ToolStripMenuItem("Exit");
            exit.Click += (o, e) => ExitApp();

            _menu.Items.Add(settings);
            _menu.Items.Add(_miShowBar);
            _menu.Items.Add(units);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miAutostart);
            _menu.Items.Add(about);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exit);
        }

        private void BuildTrayIcons()
        {
            if (_builtMode == _s.TrayMode && HasIconsForMode()) return;

            DisposeTrayIcons();
            _builtMode = _s.TrayMode;
            _glyphKey = null;

            switch (_s.TrayMode)
            {
                case TrayMode.Glyph:
                    _glyph = new ManagedNotifyIcon(_menu);
                    _glyph.Raw.DoubleClick += (o, e) => OpenSettings();
                    _glyph.Visible = true;
                    break;
                case TrayMode.Combined:
                    _combined = new ManagedNotifyIcon(_menu);
                    _combined.Raw.DoubleClick += (o, e) => OpenSettings();
                    _combined.Visible = true;
                    break;
                case TrayMode.Dual:
                    _iconDown = new ManagedNotifyIcon(_menu);
                    _iconUp = new ManagedNotifyIcon(_menu);
                    _iconDown.Raw.DoubleClick += (o, e) => OpenSettings();
                    _iconUp.Raw.DoubleClick += (o, e) => OpenSettings();
                    _iconDown.Visible = true;
                    _iconUp.Visible = true;
                    break;
                case TrayMode.Off:
                    // No tray icon — the floating bar is expected to carry the display.
                    break;
            }
            // Paint immediately so icons aren't blank until the first tick.
            UpdateTray(_mon.DownBps, _mon.UpBps);
        }

        private bool HasIconsForMode()
        {
            switch (_s.TrayMode)
            {
                case TrayMode.Glyph: return _glyph != null;
                case TrayMode.Combined: return _combined != null;
                case TrayMode.Dual: return _iconDown != null && _iconUp != null;
                default: return true;
            }
        }

        private void BuildBar()
        {
            if (_s.ShowFloatingBar)
            {
                if (_bar == null || _bar.IsDisposed)
                {
                    _bar = new FloatingBar(_s, () => _s.Save(), _menu);
                    _bar.UpdateSpeeds(_mon.DownBps, _mon.UpBps);
                    _bar.Show();
                }
                else
                {
                    _bar.ApplySettings();
                    _bar.Visible = true;
                }
            }
            else if (_bar != null)
            {
                _bar.Close();
                _bar.Dispose();
                _bar = null;
            }
            if (_miShowBar != null) _miShowBar.Checked = _s.ShowFloatingBar;
        }

        // ------------------------------------------------------------------ settings

        private void OpenSettings()
        {
            using (var dlg = new SettingsForm(_s, ApplyChanges))
                dlg.ShowDialog();
        }

        private void ApplyChanges()
        {
            _mon.Adapter = _s.Adapter;
            _mon.Reset();
            _timer.Interval = AppSettings.ClampInterval(_s.IntervalMs);
            _iconSize = ComputeIconSize();

            BuildTrayIcons();
            if (_bar != null && !_bar.IsDisposed) _bar.ApplySettings();
            BuildBar();

            if (_miAutostart != null) _miAutostart.Checked = Autostart.IsEnabled();
            UpdateTray(_mon.DownBps, _mon.UpBps);
        }

        // ------------------------------------------------------------------ teardown

        private void DisposeTrayIcons()
        {
            _glyph?.Dispose(); _glyph = null;
            _combined?.Dispose(); _combined = null;
            _iconDown?.Dispose(); _iconDown = null;
            _iconUp?.Dispose(); _iconUp = null;
        }

        private void ExitApp()
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _timer.Stop();
            _timer.Dispose();
            DisposeTrayIcons();
            if (_bar != null) { _bar.Close(); _bar.Dispose(); _bar = null; }
            _menu?.Dispose();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeTrayIcons(); _menu?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
