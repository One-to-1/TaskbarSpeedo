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

        // Power: when not "always active", sampling only runs while the tray icon or bar is
        // hovered; the timer is stopped otherwise. Showing the floating bar forces it always on.
        private bool _alwaysActive;
        private int _baseInterval;
        private bool _barHovered;
        private bool _settingsOpen;
        private DateTime _lastTrayActivity;   // last tray hover movement (keep-alive anchor)
        private const int HoverKeepAliveMs = 4000;

        // Render caches so an unchanged tray icon isn't re-rendered/swapped every tick.
        private string _combinedSig, _downSig, _upSig, _lastTip;

        // Speed graph history (fed only while the graph is enabled).
        private readonly SpeedHistory _history = new SpeedHistory(16);

        // Click-triggered flyout that shows the speed graph next to the tray icon.
        private TrayPopup _popup;

        private ToolStripMenuItem _miShowBar, _miAutostart;

        public TrayAppContext()
        {
            _s = AppSettings.Load();
            _mon.Adapter = _s.Adapter;
            _iconSize = ComputeIconSize();
            _alwaysActive = _s.AlwaysActive;
            _baseInterval = AppSettings.ClampInterval(_s.IntervalMs);
            ResizeHistory();

            // Configure and prime the timer/monitor before building UI, so BuildBar may start
            // sampling straight away with the right interval and handler in place.
            _timer.Interval = _baseInterval;
            _timer.Tick += OnTick;
            _mon.Reset();
            _mon.Sample();   // prime baseline so the first real sample is clean

            BuildMenu();
            BuildTrayIcons();
            BuildBar();

            if (EffectiveAlwaysActive) StartSampling();

            // Re-derive colors live when the user switches Windows light/dark theme.
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            // Trim the working set shortly after the UI settles, when startup pages are cold.
            Native.TrimWorkingSet();
        }

        // The bar is an always-visible readout, so showing it forces continuous sampling
        // regardless of the AlwaysActive preference.
        private bool EffectiveAlwaysActive =>
            _alwaysActive || (_bar != null && !_bar.IsDisposed && _bar.Visible);

        private void ResizeHistory()
        {
            // One sample per interval across the graph window, plus a little headroom.
            int cap = (int)Math.Ceiling(_s.GraphSeconds * 1000.0 / Math.Max(1, _baseInterval)) + 2;
            if (cap != _history.Capacity) _history.Resize(cap);
        }

        // ------------------------------------------------------------------ sampling power state

        private void StartSampling()
        {
            if (_timer.Enabled) return;
            _mon.Reset();
            _mon.Sample();          // re-prime baseline at the wake moment
            _timer.Start();
        }

        private void StopSampling()
        {
            if (!_timer.Enabled) return;
            _timer.Stop();
            HidePopup();
            Native.TrimWorkingSet(); // going idle — a good moment to release pages
        }

        // Called when a tray icon is hovered/clicked: wake and refresh the keep-alive window.
        private void WakeForHover()
        {
            _lastTrayActivity = DateTime.UtcNow;
            StartSampling();
        }

        // ------------------------------------------------------------------ graph flyout

        // Left-clicking the tray icon toggles the "network monitor" flyout open/closed.
        private void TogglePopup()
        {
            if (_popup != null && _popup.Visible) { _popup.Hide(); return; }

            // If the click just closed the flyout (it deactivated on mouse-down a moment ago),
            // don't immediately reopen it — that's the same gesture toggling it shut.
            if (_popup != null && (DateTime.UtcNow - _popup.LastHiddenUtc).TotalMilliseconds < 250) return;

            StartSampling();
            if (_popup == null || _popup.IsDisposed) _popup = new TrayPopup(_s, _history);
            _popup.UpdateData(_mon.DownBps, _mon.UpBps);
            _popup.ShowAt(Cursor.Position);
        }

        private void HidePopup()
        {
            if (_popup != null && !_popup.IsDisposed && _popup.Visible) _popup.Hide();
        }

        private void UpdatePopup(double d, double u)
        {
            if (_popup != null && !_popup.IsDisposed && _popup.Visible) _popup.UpdateData(d, u);
        }

        private void OnBarHoverStart() { _barHovered = true; StartSampling(); }
        private void OnBarHoverEnd() { _barHovered = false; _lastTrayActivity = DateTime.UtcNow; }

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
            if (_s.ShowGraph) _history.Add(d, u);
            UpdateTray(d, u);
            UpdatePopup(d, u);
            _bar?.UpdateSpeeds(d, u);

            // Keep idle RAM low: trim roughly once a minute.
            if (++_trimTicks * _timer.Interval >= 60000)
            {
                _trimTicks = 0;
                Native.TrimWorkingSet();
            }

            // Hover-activated mode: once the cursor has left the tray/bar and the keep-alive
            // window elapses, stop sampling entirely so an idle tray costs nothing. Keep going
            // while the graph flyout is open.
            bool popupOpen = _popup != null && !_popup.IsDisposed && _popup.Visible;
            if (!EffectiveAlwaysActive && !_barHovered && !_settingsOpen && !popupOpen &&
                (DateTime.UtcNow - _lastTrayActivity).TotalMilliseconds > HoverKeepAliveMs)
            {
                StopSampling();
            }
        }

        private void UpdateTray(double d, double u)
        {
            string tip = "↓ " + SpeedFormatter.Full(d, _s.Unit) + "   ↑ " + SpeedFormatter.Full(u, _s.Unit);
            bool tipChanged = tip != _lastTip;

            if (_glyph != null)
            {
                // Static icon: only redraw when size or color actually changes; tooltip is live.
                string key = _iconSize + ":" + _s.TrayDownColor.ToArgb() + ":" + _s.TrayBackColor.ToArgb();
                if (key != _glyphKey)
                {
                    _glyph.SetImage(IconRenderer.RenderGlyph(_iconSize, _s.TrayDownColor, _s.TrayBackColor));
                    _glyphKey = key;
                }
                if (tipChanged) _glyph.Text = tip;
            }
            if (_combined != null)
            {
                string ds = SpeedFormatter.Short(d, _s.Unit), us = SpeedFormatter.Short(u, _s.Unit);
                string sig = _iconSize + "|" + ds + "|" + us + "|" + _s.TrayDownColor.ToArgb() + "|" +
                             _s.TrayUpColor.ToArgb() + "|" + _s.TrayBackColor.ToArgb() + "|" + _s.TrayFont;
                if (sig != _combinedSig)
                {
                    _combined.SetImage(IconRenderer.RenderCombined(
                        _iconSize, ds, us, _s.TrayDownColor, _s.TrayUpColor, _s.TrayBackColor, _s.TrayFont));
                    _combinedSig = sig;
                }
                if (tipChanged) _combined.Text = tip;
            }
            if (_iconDown != null)
            {
                string ds = SpeedFormatter.Short(d, _s.Unit);
                string sig = _iconSize + "|" + ds + "|" + _s.TrayDownColor.ToArgb() + "|" + _s.TrayBackColor.ToArgb() + "|" + _s.TrayFont;
                if (sig != _downSig)
                {
                    _iconDown.SetImage(IconRenderer.RenderDirectional(
                        _iconSize, true, ds, _s.TrayDownColor, _s.TrayBackColor, _s.TrayFont));
                    _downSig = sig;
                }
                if (tipChanged) _iconDown.Text = tip;
            }
            if (_iconUp != null)
            {
                string us = SpeedFormatter.Short(u, _s.Unit);
                string sig = _iconSize + "|" + us + "|" + _s.TrayUpColor.ToArgb() + "|" + _s.TrayBackColor.ToArgb() + "|" + _s.TrayFont;
                if (sig != _upSig)
                {
                    _iconUp.SetImage(IconRenderer.RenderDirectional(
                        _iconSize, false, us, _s.TrayUpColor, _s.TrayBackColor, _s.TrayFont));
                    _upSig = sig;
                }
                if (tipChanged) _iconUp.Text = tip;
            }

            _lastTip = tip;
        }

        // ------------------------------------------------------------------ build

        private void BuildMenu()
        {
            _menu = new ContextMenuStrip();
            _menu.Opening += (o, e) => HidePopup();   // don't overlap the popup with the menu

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
            _glyphKey = _combinedSig = _downSig = _upSig = null;

            switch (_s.TrayMode)
            {
                case TrayMode.Glyph:
                    _glyph = new ManagedNotifyIcon(_menu);
                    _glyph.Raw.DoubleClick += (o, e) => OpenSettings();
                    HookHover(_glyph);
                    _glyph.Visible = true;
                    break;
                case TrayMode.Combined:
                    _combined = new ManagedNotifyIcon(_menu);
                    _combined.Raw.DoubleClick += (o, e) => OpenSettings();
                    HookHover(_combined);
                    _combined.Visible = true;
                    break;
                case TrayMode.Dual:
                    _iconDown = new ManagedNotifyIcon(_menu);
                    _iconUp = new ManagedNotifyIcon(_menu);
                    _iconDown.Raw.DoubleClick += (o, e) => OpenSettings();
                    _iconUp.Raw.DoubleClick += (o, e) => OpenSettings();
                    HookHover(_iconDown);
                    HookHover(_iconUp);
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

        // Any pointer movement or press over a tray icon wakes sampling (hover-activated mode);
        // a left-click toggles the graph flyout when the graph is enabled.
        private void HookHover(ManagedNotifyIcon icon)
        {
            icon.Raw.MouseMove += (o, e) => WakeForHover();
            icon.Raw.MouseDown += (o, e) => WakeForHover();
            icon.Raw.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left && _s.ShowGraph) TogglePopup(); };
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
                    _bar = new FloatingBar(_s, () => _s.Save(), _menu, _history, OnBarHoverStart, OnBarHoverEnd);
                    _bar.UpdateSpeeds(_mon.DownBps, _mon.UpBps);
                    _bar.Show();
                }
                else
                {
                    _bar.ApplySettings();
                    _bar.Visible = true;
                }
                // The bar is an always-visible readout, so it must keep sampling continuously.
                StartSampling();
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
            _settingsOpen = true;
            HidePopup();
            StartSampling();   // keep a live preview updating while the dialog is open
            try
            {
                using (var dlg = new SettingsForm(_s, ApplyChanges))
                    dlg.ShowDialog();
            }
            finally
            {
                _settingsOpen = false;
                _lastTrayActivity = DateTime.UtcNow;   // let it sleep after the usual keep-alive
            }
        }

        private void ApplyChanges()
        {
            _mon.Adapter = _s.Adapter;
            _mon.Reset();
            _alwaysActive = _s.AlwaysActive;
            _baseInterval = AppSettings.ClampInterval(_s.IntervalMs);
            _timer.Interval = _baseInterval;
            _iconSize = ComputeIconSize();
            ResizeHistory();
            if (!_s.ShowGraph) { _history.Clear(); HidePopup(); }

            BuildTrayIcons();
            if (_bar != null && !_bar.IsDisposed) _bar.ApplySettings();
            BuildBar();

            // Apply the current power preference immediately.
            if (EffectiveAlwaysActive) StartSampling();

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
            if (_popup != null) { _popup.Close(); _popup.Dispose(); _popup = null; }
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
