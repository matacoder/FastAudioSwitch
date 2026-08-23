using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    internal sealed class TrayApp : ApplicationContext
    {
        private const int WmHotkey = 0x0312;
        private const int HotkeyId = 0xBEEF;

        private Config _config;
        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly MessageWindow _window;
        private readonly SynchronizationContext _ui;

        private IMMDeviceEnumerator _enumerator;
        private EndpointWatcher _watcher;

        private Icon _trayIcon;
        private Icon _fallbackIcon;
        private string _activeId;
        private bool _hotkeyRegistered;
        private SettingsForm _settings;
        private Font _boldMenuFont;

        public static readonly uint ShowSettingsMessage =
            RegisterWindowMessage("FastAudioSwitch_ShowSettings_9E1C");

        // Posted by a second instance started with --toggle.
        public static readonly uint ToggleMessage =
            RegisterWindowMessage("FastAudioSwitch_Toggle_9E1C");

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        public TrayApp(Config config)
        {
            _config = config;

            _window = new MessageWindow(OnWindowMessage);

            _tray.ContextMenuStrip = new ContextMenuStrip();
            _tray.ContextMenuStrip.Opening += OnMenuOpening;
            _tray.MouseUp += OnTrayMouseUp;
            _tray.Visible = true;

            // Captured once the tray window exists, so device notifications
            // arriving on a COM worker thread have somewhere to marshal to.
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            RegisterHotkey();
            StartWatchingDevices();
            RefreshActiveDevice();
            ApplyPendingTrayPromotion();
        }

        // ---- tray icon -----------------------------------------------------

        private void RefreshActiveDevice()
        {
            _activeId = AudioDevices.GetDefaultId(ERole.Console);

            DeviceEntry active = FindEntry(_activeId);
            int size = IconFactory.TrayIconSize;

            // Badge icons come from a cache and outlive this call; the fallback
            // icon is generated fresh, so the previous one is released here.
            Icon stale = _fallbackIcon;
            _fallbackIcon = null;

            if (active != null)
            {
                _trayIcon = IconFactory.Badge(active.Badge, active.Color, size);
            }
            else
            {
                _fallbackIcon = IconFactory.AppIcon(size);
                _trayIcon = _fallbackIcon;
            }

            _tray.Icon = _trayIcon;
            if (stale != null)
                stale.Dispose();

            string caption = active != null
                ? Loc.T("tray.active", active.Name)
                : Loc.T("tray.unknown");
            string text = Loc.T("app.name") + " — " + caption;
            _tray.Text = text.Length > 62 ? text.Substring(0, 62) : text;
        }

        // Explorer only creates the registry entry for an icon once that icon
        // has actually appeared, so a wish expressed on a first run - before any
        // tray icon existed - has to wait a moment and then be applied.
        private void ApplyPendingTrayPromotion()
        {
            if (!_config.PendingPromoteTrayIcon.HasValue)
                return;

            var timer = new System.Windows.Forms.Timer { Interval = 1500 };
            timer.Tick += delegate
            {
                timer.Stop();
                timer.Dispose();

                if (_config.PendingPromoteTrayIcon.HasValue)
                {
                    SystemIntegration.SetTrayIconPromoted(_config.PendingPromoteTrayIcon.Value);
                    _config.PendingPromoteTrayIcon = null;
                }
            };
            timer.Start();
        }

        private DeviceEntry FindEntry(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            foreach (DeviceEntry entry in _config.Devices)
                if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))
                    return entry;
            return null;
        }

        // ---- menu ----------------------------------------------------------

        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = false;
            BuildMenu();
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = _tray.ContextMenuStrip;

            // Disposing a ToolStripItem removes it from its owner's Items, so
            // the old items are detached first and only then thrown away -
            // disposing them in place mutates the collection being walked.
            var stale = new ToolStripItem[menu.Items.Count];
            menu.Items.CopyTo(stale, 0);
            menu.Items.Clear();

            foreach (ToolStripItem item in stale)
            {
                // ToolStripItem.Dispose leaves the assigned Image alone.
                if (item.Image != null)
                    item.Image.Dispose();
                item.Dispose();
            }

            if (_boldMenuFont == null)
                _boldMenuFont = new Font(menu.Font, FontStyle.Bold);

            _activeId = AudioDevices.GetDefaultId(ERole.Console);
            HashSet<string> available = Switcher.AvailableIds();

            if (_config.Devices.Count == 0)
            {
                var empty = new ToolStripMenuItem(Loc.T("menu.empty")) { Enabled = false };
                menu.Items.Add(empty);
            }

            foreach (DeviceEntry entry in _config.Devices)
            {
                bool connected = available.Contains(entry.Id);
                string label = connected
                    ? entry.Name
                    : entry.Name + "   (" + Loc.T("menu.unavailable") + ")";

                var item = new ToolStripMenuItem(label)
                {
                    Image = IconFactory.BadgeBitmap(entry.Badge, entry.Color, 16),
                    Checked = string.Equals(entry.Id, _activeId, StringComparison.OrdinalIgnoreCase),
                    Enabled = connected,
                    Font = string.Equals(entry.Id, _activeId, StringComparison.OrdinalIgnoreCase)
                        ? _boldMenuFont
                        : menu.Font
                };

                DeviceEntry captured = entry;
                item.Click += delegate { SwitchTo(captured); };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());

            var settings = new ToolStripMenuItem(Loc.T("menu.settings"));
            settings.Click += delegate { ShowSettings(); };
            menu.Items.Add(settings);

            var exit = new ToolStripMenuItem(Loc.T("menu.exit"));
            exit.Click += delegate { Shutdown(); };
            menu.Items.Add(exit);
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle)
                SwitchToNext();
        }

        // ---- switching -----------------------------------------------------

        public void SwitchToNext()
        {
            SwitchResult result;
            DeviceEntry target = Switcher.Next(_config, out result);

            switch (result)
            {
                case SwitchResult.Switched:
                    Announce(target);
                    break;

                case SwitchResult.NothingConfigured:
                    ShowSettings();
                    break;

                case SwitchResult.NoneAvailable:
                    Toast.Show(Loc.T("menu.empty"), "!", Color.FromArgb(0x64, 0x74, 0x8B));
                    break;

                default:
                    MessageBox.Show(Loc.T("e.switchFailed", target.Name), Loc.T("app.name"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    break;
            }
        }

        private void SwitchTo(DeviceEntry entry)
        {
            if (!Switcher.AvailableIds().Contains(entry.Id))
            {
                MessageBox.Show(Loc.T("e.deviceGone", entry.Name), Loc.T("app.name"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!AudioDevices.SetDefault(entry.Id, _config.SwitchCommunications))
            {
                MessageBox.Show(Loc.T("e.switchFailed", entry.Name), Loc.T("app.name"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Announce(entry);
        }

        private void Announce(DeviceEntry entry)
        {
            RefreshActiveDevice();
            if (_config.ShowToast)
                Toast.Show(entry.Name, entry.Badge, entry.Color);
        }

        // ---- settings ------------------------------------------------------

        public void ShowSettings()
        {
            if (_settings != null && !_settings.IsDisposed)
            {
                _settings.Activate();
                return;
            }

            UnregisterHotkey();
            _settings = new SettingsForm(_config);
            try
            {
                DialogResult result = _settings.ShowDialog();

                if (result == DialogResult.OK && _settings.Result != null)
                {
                    _config = _settings.Result;
                    Loc.Language = _config.Language;
                    _config.Save();
                }
                else
                {
                    Loc.Language = _config.Language;
                }
            }
            finally
            {
                if (_settings != null)
                {
                    _settings.Dispose();
                    _settings = null;
                }
            }

            RegisterHotkey();
            RefreshActiveDevice();
            ApplyPendingTrayPromotion();
        }

        // ---- hotkey and window messages -------------------------------------

        private void RegisterHotkey()
        {
            if (!_config.HotkeyEnabled || _config.HotkeyKey == 0)
                return;

            _hotkeyRegistered = RegisterHotKey(_window.Handle, HotkeyId,
                _config.HotkeyModifiers | HotkeyBox.ModNoRepeat, _config.HotkeyKey);

            if (!_hotkeyRegistered)
            {
                MessageBox.Show(
                    Loc.T("s.hotkeyBusy", HotkeyBox.Describe(_config.HotkeyModifiers, _config.HotkeyKey)),
                    Loc.T("app.name"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void UnregisterHotkey()
        {
            if (!_hotkeyRegistered)
                return;
            UnregisterHotKey(_window.Handle, HotkeyId);
            _hotkeyRegistered = false;
        }

        private void OnWindowMessage(ref Message message)
        {
            if (message.Msg == WmHotkey && message.WParam.ToInt32() == HotkeyId)
            {
                SwitchToNext();
                return;
            }

            if (message.Msg == (int)ToggleMessage)
            {
                SwitchToNext();
                return;
            }

            if (message.Msg == (int)ShowSettingsMessage)
                ShowSettings();
        }

        // ---- device change notifications ------------------------------------

        private void StartWatchingDevices()
        {
            try
            {
                _enumerator = AudioDevices.CreateEnumerator();
                _watcher = new EndpointWatcher(OnEndpointsChanged);
                _enumerator.RegisterEndpointNotificationCallback(_watcher);
            }
            catch (Exception)
            {
                // Without notifications the menu still refreshes when opened.
            }
        }

        private void OnEndpointsChanged()
        {
            // Callbacks arrive on a COM worker thread.
            _ui.Post(delegate { RefreshActiveDevice(); }, null);
        }

        // ---- teardown --------------------------------------------------------

        private void Shutdown()
        {
            UnregisterHotkey();

            try
            {
                if (_enumerator != null && _watcher != null)
                    _enumerator.UnregisterEndpointNotificationCallback(_watcher);
            }
            catch (Exception)
            {
            }

            Toast.CloseCurrent();
            _tray.Visible = false;
            _tray.Dispose();
            _window.Release();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tray.Dispose();
            }
            base.Dispose(disposing);
        }

        // An invisible top level window: it owns the hotkey registration and
        // receives the broadcast a second instance sends.
        private sealed class MessageWindow : NativeWindow
        {
            public delegate void MessageHandler(ref Message message);

            private readonly MessageHandler _handler;

            public MessageWindow(MessageHandler handler)
            {
                _handler = handler;
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message message)
            {
                if (_handler != null)
                    _handler(ref message);
                base.WndProc(ref message);
            }

            public void Release()
            {
                DestroyHandle();
            }
        }

        // Core Audio pushes endpoint changes here; every callback collapses into
        // one "something changed" signal.
        [ComVisible(true)]
        private sealed class EndpointWatcher : IMMNotificationClient
        {
            private readonly Action _changed;

            public EndpointWatcher(Action changed)
            {
                _changed = changed;
            }

            public void OnDeviceStateChanged(string deviceId, uint newState) { _changed(); }
            public void OnDeviceAdded(string deviceId) { _changed(); }
            public void OnDeviceRemoved(string deviceId) { _changed(); }
            public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string deviceId)
            {
                if (flow == EDataFlow.Render)
                    _changed();
            }
            public void OnPropertyValueChanged(string deviceId, PropertyKey key) { }
        }
    }
}
