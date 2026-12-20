using spotifyAutoPause.Services;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
namespace spotifyAutoPause
{
    public class MainForm : Form, IMessageFilter
    {
        // ---------------------------------------------------------- Theme
        private static readonly Color Bg = Color.FromArgb(18, 18, 18);
        private static readonly Color Card = Color.FromArgb(30, 30, 30);
        private static readonly Color StatusBg = Color.FromArgb(24, 24, 24);
        private static readonly Color TextMain = Color.FromArgb(240, 240, 240);
        private static readonly Color TextMuted = Color.FromArgb(150, 150, 150);
        private static readonly Color TextDim = Color.FromArgb(100, 100, 100);
        private static readonly Color Green = Color.FromArgb(29, 185, 84);
        private static readonly Color Amber = Color.FromArgb(245, 166, 35);
        private static readonly Color Red = Color.FromArgb(230, 80, 80);

        // ---------------------------------------------------------- Native helpers
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string appName, string? idList);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        // ---------------------------------------------------------- State
        private readonly AudioService _audio = new();
        private readonly SpotifyService _spotify = new();

        // Apps the user switched ON (case-insensitive process names)
        private readonly HashSet<string> _watched = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AppRow> _rows = new(StringComparer.OrdinalIgnoreCase);
        // Saved on/off choice for every app we've seen (name -> on?)
        private readonly Dictionary<string, bool> _prefs = new(StringComparer.OrdinalIgnoreCase);
        private string? _saveError;

        // Apps that start switched ON the first time they're seen
        private static readonly HashSet<string> _defaultOn = new(StringComparer.OrdinalIgnoreCase)
{
    "msedge", "chrome", "firefox", "brave", "opera", "vivaldi"
};

        // Apps never shown in the list
        private static readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase)
        {
            "spotify", "nvcontainer"
        };

        private readonly HashSet<string> _iconTried = new(StringComparer.OrdinalIgnoreCase);

        private readonly FlowLayoutPanel _list = new();
        private readonly Label _emptyLabel = new();
        private readonly Label _status = new();
        private readonly System.Windows.Forms.Timer _timer = new();
        private readonly NotifyIcon _tray = new();
        private bool _busy;
        private bool _exiting;
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SpotifyAutoPause";
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "spotifyAutoPause", "settings.json");

        private EventWaitHandle? _showEvent;

        //Hide app upon startup
        private bool _startHidden = Environment.GetCommandLineArgs().Contains("--tray");

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden)
            {
                value = false;                      // keep the window hidden on launch
                if (!IsHandleCreated) CreateHandle();   // but still create it so the timer and tray work
            }
            base.SetVisibleCore(value);
        }
        public MainForm()
        {

            Text = "Spotify Auto Pause";
            Font = new Font("Segoe UI", 9f);
            BackColor = Bg;
            ForeColor = TextMain;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(440, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? Icon;
            BuildUi();
            SetupTray();
            LoadSettings();


            if (!_prefs.ContainsKey("msedge")) _prefs["msedge"] = true;   // Edge is listed (and on) from the first run

            _watched.Clear();
            foreach (var (n, on) in _prefs)
                if (on) _watched.Add(n);

            // Show every saved app right away, even if it isn't running yet
            foreach (var name in _prefs.Keys.ToList())
                if (!_ignored.Contains(name))
                    EnsureRow(name);

            Application.AddMessageFilter(this);

            _timer.Interval = 1000;
            _timer.Tick += Timer_Tick;
            _timer.Start();
            StartShowListener();
            FormClosing += (_, e) =>
            {
#if !DEBUG
                // Release: X hides to tray, only "Exit" really quits
                if (!_exiting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                    return;
                }
#endif
                SaveSettings();
                Application.RemoveMessageFilter(this);
                _tray.Visible = false;
                _tray.Dispose();
                _showEvent?.Dispose();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));   // dark title bar
        }

        // ---------------------------------------------------------- UI

        private void BuildUi()
        {
            // ---- header
            var header = new Panel { Dock = DockStyle.Top, Height = 132, BackColor = Bg };

            header.Controls.Add(new Label
            {
                Text = "Spotify Auto Pause",
                Font = new Font("Segoe UI Semibold", 17f),
                ForeColor = TextMain,
                BackColor = Bg,
                AutoSize = true,
                Location = new Point(20, 16)
            });
            header.Controls.Add(new Label
            {
                Text = "Turn on a switch for each app that should pause Spotify.\n" +
                       "Apps left off (e.g. Discord calls) are ignored.",
                ForeColor = TextMuted,
                BackColor = Bg,
                AutoSize = false,
                Location = new Point(21, 54),
                Size = new Size(400, 38)
            });
            header.Controls.Add(new Label
            {
                Text = "APPS USING AUDIO",
                Font = new Font("Segoe UI Semibold", 8f),
                ForeColor = TextDim,
                BackColor = Bg,
                AutoSize = true,
                Location = new Point(21, 106)
            });

            header.Controls.Add(new Label
            {
                Text = "Start with Windows",
                ForeColor = TextMuted,
                BackColor = Bg,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(236, 100),
                Size = new Size(132, 24)
            });

            var startupToggle = new ToggleSwitch
            {
                BackdropColor = Bg,
                Location = new Point(374, 100),
                Checked = IsStartupEnabled()          // set before hooking the event
            };
            startupToggle.CheckedChanged += (_, _) =>
            {
                try { SetStartup(startupToggle.Checked); }
                catch (Exception ex) { SetStatus("●  Couldn't change startup: " + ex.Message, Red); }
            };
            header.Controls.Add(startupToggle);

            // ---- status bar
            _status.Dock = DockStyle.Bottom;
            _status.Height = 36;
            _status.BackColor = StatusBg;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Padding = new Padding(20, 0, 0, 0);
            SetStatus("●  Monitoring", Green);

            // ---- list
            _list.Dock = DockStyle.Fill;
            _list.BackColor = Bg;
            _list.FlowDirection = FlowDirection.TopDown;
            _list.WrapContents = false;
            _list.AutoScroll = true;
            _list.Padding = new Padding(20, 2, 20, 8);
            _list.ClientSizeChanged += (_, _) => ResizeRows();
            _list.HandleCreated += (_, _) => SetWindowTheme(_list.Handle, "DarkMode_Explorer", null);

            _emptyLabel.Text = "No apps are using audio right now.\nPlay something and it will show up here.";
            _emptyLabel.ForeColor = TextDim;
            _emptyLabel.BackColor = Bg;
            _emptyLabel.AutoSize = true;
            _emptyLabel.Margin = new Padding(2, 16, 0, 0);
            _list.Controls.Add(_emptyLabel);

            // Order matters for docking: Fill first, then Top/Bottom
            Controls.Add(_list);
            Controls.Add(header);
            Controls.Add(_status);
        }

        private void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.ForeColor = color;
        }

        private void ResizeRows()
        {
            int w = Math.Max(100, _list.ClientSize.Width - _list.Padding.Horizontal);
            foreach (var row in _rows.Values)
                row.Width = w;
        }

        private AppRow EnsureRow(string name)
        {
            if (_rows.TryGetValue(name, out var existing))
                return existing;

            // First time we see this app: use the saved choice, or the default
            bool isNew = !_prefs.ContainsKey(name);
            bool isOn = isNew ? _defaultOn.Contains(name) : _prefs[name];
            if (isNew)
            {
                _prefs[name] = isOn;
                if (isOn) _watched.Add(name);
                SaveSettings();
            }

            var row = new AppRow(name, isOn);
            row.Toggle.CheckedChanged += (_, _) =>
            {
                _prefs[name] = row.Toggle.Checked;
                if (row.Toggle.Checked) _watched.Add(name);
                else _watched.Remove(name);
                SaveSettings();
            };

            _rows[name] = row;
            _emptyLabel.Visible = false;
            _list.Controls.Add(row);
            ResizeRows();
            return row;
        }

        // Makes the mouse wheel scroll the list while hovering over it (even over labels/switches)
        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;

            if (m.Msg == WM_MOUSEWHEEL && Visible && ActiveForm == this && m.HWnd != _list.Handle)
            {
                var listRect = _list.RectangleToScreen(_list.ClientRectangle);
                if (listRect.Contains(Cursor.Position))
                {
                    SendMessage(_list.Handle, m.Msg, m.WParam, m.LParam);
                    return true;
                }
            }
            return false;
        }

        // ---------------------------------------------------------- Icons

        private static string? GetExePath(string processName)
        {
            foreach (var p in Process.GetProcessesByName(processName))
            {
                try
                {
                    IntPtr h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, p.Id);
                    if (h == IntPtr.Zero) continue;
                    try
                    {
                        var sb = new StringBuilder(1024);
                        int size = sb.Capacity;
                        if (QueryFullProcessImageName(h, 0, sb, ref size))
                            return sb.ToString();
                    }
                    finally { CloseHandle(h); }
                }
                catch { /* try next process */ }
                finally { p.Dispose(); }
            }
            return null;
        }

        private static Image? TryLoadIcon(string processName)
        {
            try
            {
                var path = GetExePath(processName);
                if (path == null) return null;
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                return icon?.ToBitmap();
            }
            catch { return null; }
        }

        // ---------------------------------------------------------- Loop

        private async void Timer_Tick(object? sender, EventArgs e)
        {
            if (_busy) return;   // previous tick still running
            _busy = true;

            try
            {
                // process name -> is it currently making sound?
                var activity = _audio.GetApplicationActivity();

                foreach (var (name, _) in activity)
                {
                    if (_ignored.Contains(name))
                        continue;
                    EnsureRow(name);
                }

                foreach (var (name, row) in _rows)
                {
                    if (activity.ContainsKey(name) && _iconTried.Add(name))
                    {
                        var icon = TryLoadIcon(name);
                        if (icon != null) row.SetIcon(icon);
                    }

                    if (!activity.TryGetValue(name, out bool playing))
                        row.SetState(AppState.NotRunning);
                    else
                        row.SetState(playing ? AppState.Playing : AppState.Silent);
                }

                // Do the actual pausing / resuming
                await _spotify.ManageSpotifyAsync(activity, _watched);

                if (_saveError != null)
                    SetStatus("●  Couldn't save settings: " + _saveError, Red);
                else if (_spotify.PausedByProgram)
                    SetStatus("●  Spotify paused automatically", Amber);
                else
                    SetStatus("●  Monitoring", Green);
            }
            catch (Exception ex)
            {
                SetStatus("●  Error: " + ex.Message, Red);
            }
            finally
            {
                _busy = false;
            }
        }

        // ---------------------------------------------------------- Tray

        private void SetupTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open", null, (_, _) => ShowFromTray());
            menu.Items.Add("Exit", null, (_, _) => ExitApp());

            _tray.Icon = Icon ?? SystemIcons.Application;
            _tray.Text = "Spotify Auto Pause";
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (_, _) => ShowFromTray();
            _tray.Visible = true;

            // Minimizing sends the window to the tray instead of the taskbar
            Resize += (_, _) =>
            {
                if (WindowState == FormWindowState.Minimized)
                    Hide();
            };
        }

        private void ShowFromTray()
        {
            _startHidden = false;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitApp()
        {
            _exiting = true;
            Application.Exit();
        }

        private void StartShowListener()
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);

            var listener = new Thread(() =>
            {
                try
                {
                    while (_showEvent.WaitOne())
                    {
                        try { if (IsHandleCreated) BeginInvoke(ShowFromTray); }
                        catch (InvalidOperationException) { /* window not ready, ignore */ }
                    }
                }
                catch (ObjectDisposedException) { /* app is closing */ }
            })
            { IsBackground = true };

            listener.Start();
        }

        //---------------------------------------------------------- startup

        private static bool IsStartupEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) != null;
        }

        private static void SetStartup(bool enable)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            if (enable)
                key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\" --tray");
            else
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }


        // ---------------------------------------------------------- Settings

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));

                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    // Old format: just the apps that were ON
                    foreach (var el in doc.RootElement.EnumerateArray())
                        if (el.GetString() is { } n) _prefs[n] = true;
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in doc.RootElement.EnumerateObject())
                        _prefs[p.Name] = p.Value.ValueKind == JsonValueKind.True;
                }
            }
            catch { /* unreadable file -> start with defaults */ }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                var json = JsonSerializer.Serialize(_prefs, new JsonSerializerOptions { WriteIndented = true });
                var tmp = SettingsPath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, SettingsPath, overwrite: true);
                _saveError = null;
            }
            catch (Exception ex)
            {
                _saveError = ex.Message;
            }
        }

        // ---------------------------------------------------------- Row control

        private enum AppState { Playing, Silent, NotRunning }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class AppRow : Panel
        {
            private static readonly Color[] AvatarColors =
            {
                Color.FromArgb(88, 101, 242),  // blue
                Color.FromArgb(235, 87, 87),   // red
                Color.FromArgb(155, 89, 182),  // purple
                Color.FromArgb(230, 126, 34),  // orange
                Color.FromArgb(26, 156, 160),  // teal
                Color.FromArgb(214, 90, 145),  // pink
            };

            public ToggleSwitch Toggle { get; } = new();

            private readonly Label _name = new();
            private readonly Label _stateLabel = new();
            private readonly string _initial;
            private readonly Color _avatarColor;
            private AppState _state = AppState.Silent;
            private Image? _icon;

            public AppRow(string name, bool isOn)
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                Height = 64;
                BackColor = Bg;                       // corners show the list background
                Margin = new Padding(0, 0, 0, 8);

                _initial = name.Length > 0 ? name[..1].ToUpperInvariant() : "?";
                int sum = 0;
                foreach (char c in name.ToLowerInvariant()) sum += c;
                _avatarColor = AvatarColors[sum % AvatarColors.Length];

                _name.Text = name;
                _name.Font = new Font("Segoe UI Semibold", 10.5f);
                _name.ForeColor = TextMain;
                _name.BackColor = Card;
                _name.AutoSize = true;
                _name.Location = new Point(66, 14);

                _stateLabel.Font = new Font("Segoe UI", 8.5f);
                _stateLabel.BackColor = Card;
                _stateLabel.AutoSize = true;
                _stateLabel.Location = new Point(66, 36);

                Toggle.BackdropColor = Card;
                Toggle.Checked = isOn;

                Controls.Add(_name);
                Controls.Add(_stateLabel);
                Controls.Add(Toggle);

                ApplyStateText();
                PositionToggle();
            }

            public void SetIcon(Image icon)
            {
                _icon = icon;
                Invalidate();
            }

            public void SetState(AppState state)
            {
                if (_state == state) return;
                _state = state;
                ApplyStateText();
                Invalidate();
            }

            private void ApplyStateText()
            {
                switch (_state)
                {
                    case AppState.Playing:
                        _stateLabel.Text = "Playing sound";
                        _stateLabel.ForeColor = Green;
                        break;
                    case AppState.Silent:
                        _stateLabel.Text = "Silent";
                        _stateLabel.ForeColor = TextMuted;
                        break;
                    default:
                        _stateLabel.Text = "Not running";
                        _stateLabel.ForeColor = TextDim;
                        break;
                }
            }

            private void PositionToggle() =>
                Toggle.Location = new Point(Width - Toggle.Width - 18, (Height - Toggle.Height) / 2);

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                PositionToggle();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                // card
                using (var path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 12))
                using (var brush = new SolidBrush(Card))
                    g.FillPath(brush, path);

                // avatar circle (green ring while playing)
                var avatar = new Rectangle(16, 14, 36, 36);
                Color circle = _icon != null
                    ? Color.FromArgb(52, 52, 52)
                    : (_state == AppState.NotRunning ? Color.FromArgb(60, 60, 60) : _avatarColor);
                using (var brush = new SolidBrush(circle))
                    g.FillEllipse(brush, avatar);

                if (_state == AppState.Playing)
                {
                    var ring = Rectangle.Inflate(avatar, 3, 3);
                    using var pen = new Pen(Green, 2f);
                    g.DrawEllipse(pen, ring);
                }

                if (_icon != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_icon, new Rectangle(avatar.X + 5, avatar.Y + 5, 26, 26));
                }
                else
                {
                    using var font = new Font("Segoe UI Semibold", 11f);
                    using var fmt = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString(_initial, font, Brushes.White, avatar, fmt);
                }
            }
        }
    }
}