using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Text.Json;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using Microsoft.Win32;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using System.Windows.Shapes;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Cursors = System.Windows.Input.Cursors;
using Path = System.IO.Path;

namespace GHOSTWing
{
    public partial class MainWindow : Window
    {
        const uint INPUT_MOUSE = 0;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        const int VK_LBUTTON = 0x01;
        const int VK_RBUTTON = 0x02;
        public const string AppVersion = "1.2.0";
        const string UpdateJsonUrl = "https://raw.githubusercontent.com/punisher-303/GHOSTWing/refs/heads/main/version.json";
        private string downloadUrl = "https://github.com/punisher-303/GHOSTWing/releases";

        private bool recoilActive = false;
        private int _recoilGeneration = 0;
        private Thread? recoilThread;
        private PresetManager presetManager = new PresetManager();
        private SettingsManager settingsManager = new SettingsManager();
        private string listeningFor = ""; // "", "Toggle", "Preset", calibration keys

        private enum ActivationMode
        {
            RightAndLeft,
            LeftOnly
        }
        private ActivationMode currentActivationMode = ActivationMode.RightAndLeft;

        private NotifyIcon? _notifyIcon;

        private Dictionary<string, string> hotkeyPresetMap = new Dictionary<string, string>();

        // Sub-pixel accumulation for precise recoil
        private double accumulatedX = 0;
        private double accumulatedY = 0;

        // Cached slider values to avoid expensive Dispatcher.Invoke in background thread
        private double _cachedVertical = 0;
        private double _cachedHorizontal = 0;
        private int _cachedDelay = 5;

        private StatsOverlayWindow? statsOverlayWindow;
        private CrosshairWindow? crosshairWindow;

        // IPC Server for Game Bar Plugin
        private Thread? _ipcThread;
        private bool _ipcRunning = false;
        private NamedPipeServerStream? _ipcServer;
        private readonly object _ipcLock = new object();
        private string _lastIpcMessage = "";
        private bool _ipcDirty = false;
        private string _currentIpcToast = "";
        private long _currentIpcToastId = 0;

        // ADS Hide feature
        private bool _isInitializing = true;
        private bool _adsHideEnabled = false;
        private Thread? _adsWatchThread;
        private bool _adsWatchRunning = false;
        private bool _adsIsHidingCrosshair = false;

        private bool isCursorVisible = true;

        private Thread? _stateThread;
        private bool _stateRunning = false;

        // Engine runtime state for the status bar
        private bool _currentlyFiring = false;
        private DispatcherTimer? _telemetryTimer;

        [DllImport("user32.dll")]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint timeEndPeriod(uint uPeriod);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        static extern bool GetCursorInfo(out CURSORINFO pci);

        [StructLayout(LayoutKind.Sequential)]
        struct CURSORINFO
        {
            public Int32 cbSize;
            public Int32 flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public Int32 x;
            public Int32 y;
        }

        const Int32 CURSOR_SHOWING = 0x00000001;

        const uint WDA_NONE = 0x00000000;
        const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        public MainWindow()
        {
            InitializeComponent();

            // Load persisted data BEFORE hooking UI events so saved values are not overwritten
            settingsManager.Load();
            presetManager.Load();
            RefreshPresetCombo();
            ApplyTheme(settingsManager.Settings.Theme);

            sliderVertical.Value = 0;
            sliderHorizontal.Value = 0;

            sliderVertical.ValueChanged += (s, e) =>
            {
                _cachedVertical = sliderVertical.Value;
                if (statsOverlayWindow != null) statsOverlayWindow.UpdateStats(_cachedVertical, _cachedHorizontal, _cachedDelay, recoilActive);
                if (!_isInitializing && settingsManager != null) { settingsManager.Settings.LastVertical = _cachedVertical; settingsManager.Save(); }
            };
            sliderHorizontal.ValueChanged += (s, e) =>
            {
                _cachedHorizontal = sliderHorizontal.Value;
                if (statsOverlayWindow != null) statsOverlayWindow.UpdateStats(_cachedVertical, _cachedHorizontal, _cachedDelay, recoilActive);
                if (!_isInitializing && settingsManager != null) { settingsManager.Settings.LastHorizontal = _cachedHorizontal; settingsManager.Save(); }
            };
            sliderDelay.ValueChanged += (s, e) =>
            {
                _cachedDelay = (int)sliderDelay.Value;
                if (statsOverlayWindow != null) statsOverlayWindow.UpdateStats(_cachedVertical, _cachedHorizontal, _cachedDelay, recoilActive);
                if (!_isInitializing && settingsManager != null) { settingsManager.Settings.LastDelay = _cachedDelay; settingsManager.Save(); }
            };

            _stateRunning = true;
            _stateThread = new Thread(StateWatchLoop) { IsBackground = true };
            _stateThread.Start();

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            SourceInitialized += MainWindow_SourceInitialized;
            StateChanged += MainWindow_StateChanged;
        }

        private void MainWindow_SourceInitialized(object? sender, EventArgs e)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int round = 2; // DWMWCP_ROUND (Windows 11 rounded corners)
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
                int dark = 0; // DWMWA_USE_IMMERSIVE_DARK_MODE off (light window)
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            bool max = WindowState == WindowState.Maximized;
            if (MaxIcon != null) MaxIcon.Visibility = max ? Visibility.Collapsed : Visibility.Visible;
            if (RestoreIcon != null) RestoreIcon.Visibility = max ? Visibility.Visible : Visibility.Collapsed;
        }

        private void chkDarkMode_Click(object sender, RoutedEventArgs e)
        {
            bool dark = chkDarkMode.IsChecked == true;
            string theme = dark ? "Dark" : "Light";
            settingsManager.Settings.Theme = theme;
            settingsManager.Save();
            ApplyTheme(theme);
            ShowNotification(dark ? "Dark theme on" : "Light theme on");
        }

        private void ApplyTheme(string? theme)
        {
            bool dark = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase);
            var res = this.Resources;

            // Matte grain surfaces
            res["WindowBgBrush"] = MakeGrainBrush(dark ? "#131315" : "#F2ECDF", 101);
            res["ContentBgBrush"] = MakeGrainBrush(dark ? "#0F0F11" : "#EFE8DA", 102);
            res["SurfaceBg"] = MakeGrainBrush(dark ? "#1A1A1C" : "#F9F5EC", 103);
            res["SurfaceAltBrush"] = MakeGrainBrush(dark ? "#222225" : "#EFE9DC", 104);

            // Text and lines
            res["TextPrimaryBrush"] = MakeSolid(dark ? "#F0ECE5" : "#26231E");
            res["TextSecondaryBrush"] = MakeSolid(dark ? "#C8C3BA" : "#514B42");
            res["TextMutedBrush"] = MakeSolid(dark ? "#918C83" : "#7C756A");
            res["BorderBrush"] = MakeSolid(dark ? "#2B2B2F" : "#D9D0BF");
            res["BorderStrongBrush"] = MakeSolid(dark ? "#3B3B40" : "#C4B9A6");
            res["BorderHoverBrush"] = MakeSolid(dark ? "#55555C" : "#A99C86");

            // Accent adapts to theme
            res["AccentBrush"] = MakeSolid(dark ? "#5C8DF0" : "#2563EB");
            res["AccentHiBrush"] = MakeSolid(dark ? "#7EA6F5" : "#1D4ED8");
            res["AccentSoftBrush"] = MakeSolid(dark ? "#1C2940" : "#E4ECFB");
            res["OnAccentBrush"] = MakeSolid("#FFFFFF");

            // Status colors
            res["SuccessBrush"] = MakeSolid(dark ? "#34D399" : "#047857");
            res["WarningBrush"] = MakeSolid(dark ? "#FBBF24" : "#B45309");
            res["DangerBrush"] = MakeSolid(dark ? "#F87171" : "#B91C1C");
            res["DangerBgBrush"] = MakeSolid(dark ? "#B93A34" : "#C43A31");

            // Controls
            res["HoverBgBrush"] = MakeSolid(dark ? "#26262A" : "#E8E0D1");
            res["ToggleOffBrush"] = MakeSolid(dark ? "#4A4A50" : "#C9BFAE");
            res["TrackBgBrush"] = MakeSolid(dark ? "#34343A" : "#DDD4C4");
            res["ScrollThumbBrush"] = MakeSolid(dark ? "#46464D" : "#C4B9A6");
            res["ScrollThumbHoverBrush"] = MakeSolid(dark ? "#62626B" : "#A99C86");
            res["ToggleKnobBrush"] = MakeSolid(dark ? "#F5F2EC" : "#FFFFFF");

            // Overlay preview and modal scrim
            res["PreviewBgBrush"] = MakeSolid(dark ? "#0B0B0D" : "#14161A");
            res["PreviewTextBrush"] = MakeSolid(dark ? "#8E8A82" : "#A39E94");
            res["OverlayBrush"] = MakeSolid(dark ? "#99101012" : "#661A1712");

            // Toast is always inverted for strong contrast in both themes
            res["ToastBgBrush"] = MakeSolid(dark ? "#F2EFE9" : "#26231E");
            res["ToastTextBrush"] = MakeSolid(dark ? "#26231E" : "#F5F1E8");
            res["ToastSuccessBrush"] = MakeSolid(dark ? "#047857" : "#34D399");
            res["ToastWarningBrush"] = MakeSolid(dark ? "#B45309" : "#FBBF24");
            res["ToastAccentBrush"] = MakeSolid(dark ? "#1D4ED8" : "#8AB4FF");
        }

        private static SolidColorBrush MakeSolid(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private static ImageBrush MakeGrainBrush(string hex, int seed)
        {
            Color baseColor = (Color)ColorConverter.ConvertFromString(hex);
            const int size = 160;
            var rnd = new Random(seed);
            var pixels = new byte[size * size * 4];

            for (int i = 0; i < size * size; i++)
            {
                double noise = (rnd.NextDouble() - 0.5) * 9.0;
                if (rnd.NextDouble() < 0.035) noise += (rnd.NextDouble() - 0.5) * 20.0;
                pixels[i * 4] = ClampByte(baseColor.B + noise * 0.96);
                pixels[i * 4 + 1] = ClampByte(baseColor.G + noise);
                pixels[i * 4 + 2] = ClampByte(baseColor.R + noise);
                pixels[i * 4 + 3] = 255;
            }

            var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
            bitmap.Freeze();
            var brush = new ImageBrush(bitmap)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, size, size),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None
            };
            brush.Freeze();
            return brush;
        }

        private static byte ClampByte(double value)
        {
            if (value < 0) return 0;
            if (value > 255) return 255;
            return (byte)value;
        }

        private void UpdateFooterStatus()
        {
            if (txtFooterStatus == null || FooterStatusDot == null) return;
            if (recoilActive && _currentlyFiring)
            {
                txtFooterStatus.Text = "Engine: active";
                FooterStatusDot.Fill = ThemeBrush("SuccessBrush");
            }
            else if (recoilActive)
            {
                txtFooterStatus.Text = "Engine: armed";
                FooterStatusDot.Fill = ThemeBrush("AccentBrush");
            }
            else
            {
                txtFooterStatus.Text = "Engine: offline";
                FooterStatusDot.Fill = ThemeBrush("TextMutedBrush");
            }
        }

        private System.Windows.Media.Brush ThemeBrush(string key)
        {
            return this.Resources[key] as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;
        }

        private void InitializeTrayIcon()
        {
            _notifyIcon = new NotifyIcon();
            try
            {
                var streamInfo = System.Windows.Application.GetResourceStream(new Uri("assets/icon.ico", UriKind.Relative));
                if (streamInfo != null)
                {
                    using (var stream = streamInfo.Stream)
                    {
                        _notifyIcon.Icon = new System.Drawing.Icon(stream);
                        _notifyIcon.Visible = true;
                    }
                }
            }
            catch
            {
                _notifyIcon.Visible = false;
            }
            _notifyIcon.Text = "GHOSTWing";
            _notifyIcon.DoubleClick += (s, e) => ShowAndRestore();

            var menuStrip = new System.Windows.Forms.ContextMenuStrip();
            var openItem = new System.Windows.Forms.ToolStripMenuItem("Open GHOSTWing");
            openItem.Click += (s, e) => ShowAndRestore();
            var engineItem = new System.Windows.Forms.ToolStripMenuItem("Toggle Engine");
            engineItem.Click += (s, e) => Dispatcher.BeginInvoke(() =>
            {
                if (recoilActive) StopRecoil(); else StartRecoil();
            });
            var exitItem = new System.Windows.Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) =>
            {
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
                Environment.Exit(0);
            };

            menuStrip.Items.Add(openItem);
            menuStrip.Items.Add(engineItem);
            menuStrip.Items.Add(exitItem);
            _notifyIcon.ContextMenuStrip = menuStrip;
        }

        private void ShowAndRestore()
        {
            this.Show();
            this.WindowState = WindowState.Normal;
            this.Activate();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            string debugPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GHOSTWing", "startup_debug.txt");
            try { File.WriteAllText(debugPath, "STARTUP BEGUN at " + DateTime.Now.ToString() + "\n"); } catch { }

            try
            {
                InitializeTrayIcon();
                try { File.AppendAllText(debugPath, "Tray OK\n"); } catch { }

                var s = settingsManager.Settings;

                // Initial UI Setup
                txtAppVersion.Text = AppVersion;
                txtBadgeVersion.Text = "v" + AppVersion;
                txtSettingsVersion.Text = AppVersion;
                txtOSVersion.Text = GetFriendlyOSName();
                txtRuntimeVersion.Text = RuntimeInformation.FrameworkDescription;
                txtToggleShortcut.Text = string.IsNullOrEmpty(s.ToggleShortcut) ? "None" : s.ToggleShortcut;

                // Sync Toggle Buttons in Settings
                if (chkRunOnStartup != null) chkRunOnStartup.IsChecked = s.RunOnStartup;
                if (chkMinimizeToTray != null) chkMinimizeToTray.IsChecked = s.MinimizeToTray;
                if (chkStartMinimized != null) chkStartMinimized.IsChecked = s.StartMinimized;
                if (chkPauseRecoil != null) chkPauseRecoil.IsChecked = s.PauseRecoilWhenCursorVisible;
                if (comboPriority != null) comboPriority.Text = s.PriorityClass;
                if (chkDarkMode != null) chkDarkMode.IsChecked = string.Equals(s.Theme, "Dark", StringComparison.OrdinalIgnoreCase);

                if (settingsManager.Settings.UseGameBarOverlay) rbOverlayGameBar.IsChecked = true;
                else rbOverlayDesktop.IsChecked = true;

                sliderOpacity.Value = settingsManager.Settings.AppOpacity;
                this.Opacity = settingsManager.Settings.AppOpacity;
                try { File.AppendAllText(debugPath, "UI Setup OK\n"); } catch { }

                btnStreamerMode.IsChecked = settingsManager.Settings.IsStreamerMode;
                UpdateStreamerMode(settingsManager.Settings.IsStreamerMode);
                this.ShowInTaskbar = !settingsManager.Settings.IsStreamerMode;

                if (s.ActivationMode == "LeftOnly")
                {
                    rbModeLeftOnly.IsChecked = true;
                    currentActivationMode = ActivationMode.LeftOnly;
                }
                else
                {
                    rbModeRightLeft.IsChecked = true;
                    currentActivationMode = ActivationMode.RightAndLeft;
                }

                // Restore Last Selected Preset
                RefreshPresetHotkeys();
                if (!string.IsNullOrEmpty(s.LastSelectedPreset))
                {
                    bool found = false;
                    foreach (var item in comboPresets.Items)
                    {
                        if (item.ToString() == s.LastSelectedPreset)
                        {
                            comboPresets.SelectedItem = item;
                            found = true;
                            break;
                        }
                    }
                    if (!found && comboPresets.Items.Count > 0) comboPresets.SelectedIndex = 0;
                }
                else if (comboPresets.Items.Count > 0)
                {
                    comboPresets.SelectedIndex = 0;
                }

                // Restore exact slider cached values (manual tweaks win over preset)
                if (s.LastDelay > 0)
                {
                    sliderVertical.Value = s.LastVertical;
                    sliderHorizontal.Value = s.LastHorizontal;
                    sliderDelay.Value = s.LastDelay;
                }
                try { File.AppendAllText(debugPath, "Presets OK\n"); } catch { }

                // Restore Performance & Tray Settings
                UpdateProcessPriority();
                UpdateStartupRegistration();
                if (s.StartMinimized)
                {
                    if (s.MinimizeToTray) this.Hide();
                    else this.WindowState = WindowState.Minimized;
                }

                // Restore Crosshair and Overlays
                RestoreCrosshairSettings();
                RestoreStatsOverlaySettings();
                try { File.AppendAllText(debugPath, "Crosshair OK\n"); } catch { }

                // Status bar timer
                _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _telemetryTimer.Tick += (ts, te) => UpdateFooterStatus();
                _telemetryTimer.Start();
                UpdateFooterStatus();

                // Final startup
                GlobalInputHook.OnShortcutPressed += GlobalInputHook_OnShortcutPressed;
                GlobalInputHook.Start();
                try { File.AppendAllText(debugPath, "Hooks OK\n"); } catch { }

                _cachedVertical = sliderVertical.Value;
                _cachedHorizontal = sliderHorizontal.Value;
                _cachedDelay = (int)sliderDelay.Value;

                StartIPCServer();
                _ = CheckForUpdates();

                if (MainTabControl != null) MainTabControl.SelectedIndex = 0;
                Dispatcher.BeginInvoke(new Action(() => _isInitializing = false), DispatcherPriority.ContextIdle);

                try { File.AppendAllText(debugPath, "FINISHED\n"); } catch { }
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(debugPath, "CRASH: " + ex.ToString() + "\n"); } catch { }
                System.Windows.MessageBox.Show("Startup Error: " + ex.Message);
            }
        }

        private void RestoreCrosshairSettings()
        {
            var s = settingsManager.Settings;

            if (comboCrosshairShape != null) comboCrosshairShape.SelectedIndex = s.CrosshairShapeIndex;
            if (comboCrosshairColor != null) comboCrosshairColor.SelectedIndex = s.CrosshairColorIndex;
            if (sliderCrosshairSize != null) sliderCrosshairSize.Value = s.CrosshairSize;
            if (sliderCrosshairThickness != null) sliderCrosshairThickness.Value = s.CrosshairThickness;
            if (sliderCrosshairGap != null) sliderCrosshairGap.Value = s.CrosshairGap;
            if (sliderCrosshairOpacity != null) sliderCrosshairOpacity.Value = s.CrosshairOpacity;
            if (chkCrosshairDot != null) chkCrosshairDot.IsChecked = s.CrosshairDot;
            if (chkCrosshairOutline != null) chkCrosshairOutline.IsChecked = s.CrosshairOutline;
            if (chkHideOnADS != null) chkHideOnADS.IsChecked = s.HideOnADS;
            if (chkFovCircle != null) chkFovCircle.IsChecked = s.FovCircleEnabled;
            if (sliderFovSize != null) sliderFovSize.Value = s.FovCircleSize;

            _adsHideEnabled = s.HideOnADS;

            if (s.CrosshairEnabled)
            {
                btnCrosshairEnable.IsChecked = true;
                if (!s.UseGameBarOverlay)
                {
                    EnsureCrosshairWindow();
                    crosshairWindow?.Show();
                }
            }

            UpdateCrosshairOverlay();
            RestoreCalibrationSettings();

            if (s.CrosshairEnabled && s.HideOnADS && !s.UseGameBarOverlay) StartAdsWatch();
        }

        private void RestoreCalibrationSettings()
        {
            var s = settingsManager.Settings;
            if (sliderCrouchMult != null) sliderCrouchMult.Value = s.CrouchMultiplier;
            if (sliderCalibStep != null) sliderCalibStep.Value = s.CalibStepSize;
            if (sliderGlobalMult != null) sliderGlobalMult.Value = s.GlobalRecoilMultiplier;
            if (chkCalibNotifications != null) chkCalibNotifications.IsChecked = s.ShowCalibNotifications;
            if (chkCalibEnabled != null) chkCalibEnabled.IsChecked = s.CalibEnabled;

            UpdateHotkeyButtonText(btnCalibCrouchKey, s.StanceCrouchKey);
            UpdateHotkeyButtonText(btnCalibUpKey, s.CalibUpKey);
            UpdateHotkeyButtonText(btnCalibDownKey, s.CalibDownKey);
        }

        private void UpdateHotkeyButtonText(System.Windows.Controls.Button? btn, string key)
        {
            if (btn != null) btn.Content = string.IsNullOrEmpty(key) ? "Record Key" : key.ToUpper();
        }

        private void SaveCrosshairSettings()
        {
            if (_isInitializing || settingsManager == null || comboCrosshairShape == null) return;

            var s = settingsManager.Settings;
            s.CrosshairEnabled = btnCrosshairEnable.IsChecked == true;
            s.CrosshairShapeIndex = comboCrosshairShape.SelectedIndex;
            s.CrosshairColorIndex = comboCrosshairColor.SelectedIndex;
            s.CrosshairSize = sliderCrosshairSize.Value;
            s.CrosshairThickness = sliderCrosshairThickness.Value;
            s.CrosshairGap = sliderCrosshairGap.Value;
            s.CrosshairOpacity = sliderCrosshairOpacity.Value;
            s.CrosshairDot = chkCrosshairDot.IsChecked == true;
            s.CrosshairOutline = chkCrosshairOutline.IsChecked == true;
            s.HideOnADS = chkHideOnADS.IsChecked == true;
            s.FovCircleEnabled = chkFovCircle.IsChecked == true;
            s.FovCircleSize = sliderFovSize.Value;

            settingsManager.Save();
        }

        private void btnDownloadNow_Click(object sender, RoutedEventArgs e)
        {
            OpenDownloadLink();
            HideUpdateModal();
        }

        private void btnLater_Click(object sender, RoutedEventArgs e)
        {
            HideUpdateModal();
        }

        private void HideUpdateModal()
        {
            var sb = (System.Windows.Media.Animation.Storyboard)this.Resources["HideUpdateModalAnim"];
            sb.Begin();
        }

        private async void CheckUpdate_Click(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (btnUpdateStatusTitle.Text.Contains("UPDATE NOW"))
                {
                    OpenDownloadLink();
                    return;
                }

                if (btnUpdateStatusTitle.Text.Contains("LATEST"))
                {
                    ShowNotification("You are using the latest version!", "Success");
                    return;
                }

                await CheckForUpdates(false);
            }
            catch { }
        }

        private async Task CheckForUpdates(bool isStartup = true)
        {
            try
            {
                btnUpdateStatusTitle.Text = "CHECKING...";
                btnUpdateStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

                await Task.Delay(600);

                using (var client = new System.Net.Http.HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    client.DefaultRequestHeaders.Add("User-Agent", "GHOSTWing-App");
                    string json = await client.GetStringAsync(UpdateJsonUrl);

                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        string latestVersion = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() ?? AppVersion : AppVersion;
                        string remoteDownload = doc.RootElement.TryGetProperty("download_url", out var d) ? d.GetString() ?? "" : "";
                        if (IsAllowedDownloadUrl(remoteDownload)) downloadUrl = remoteDownload;

                        string footerText = doc.RootElement.TryGetProperty("footer_text", out var f) ? f.GetString() ?? "" : "";
                        string footerColor = doc.RootElement.TryGetProperty("footer_color", out var fc) ? fc.GetString() ?? "" : "";

                        if (!string.IsNullOrEmpty(footerText))
                        {
                            txtMarquee.Text = footerText;
                        }

                        if (!string.IsNullOrEmpty(footerColor))
                        {
                            try
                            {
                                string colorHex = footerColor.ToLower();
                                if (colorHex == "red") colorHex = "#DC2626";
                                else if (colorHex == "green") colorHex = "#059669";
                                else if (colorHex == "cyan") colorHex = "#2563EB";

                                txtMarquee.Foreground = (System.Windows.Media.Brush?)new BrushConverter().ConvertFrom(colorHex) ?? txtMarquee.Foreground;
                            }
                            catch { }
                        }

                        if (IsNewerVersion(latestVersion, AppVersion))
                        {
                            btnUpdateStatusTitle.Text = "📥 UPDATE NOW";
                            btnUpdateStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
                            txtUpdateStatus.Text = "New version available for download";
                            txtUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
                            txtBadgeVersion.Text = "v" + latestVersion + " ↓";
                            txtBadgeVersion.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
                            txtBadgeArrow.Visibility = Visibility.Collapsed;

                            if (isStartup)
                            {
                                txtCurrentVersionModal.Text = "v" + AppVersion;
                                txtLatestVersionModal.Text = "v" + latestVersion;
                                var sb = (System.Windows.Media.Animation.Storyboard)this.Resources["ShowUpdateModalAnim"];
                                sb.Begin();
                            }
                        }
                        else
                        {
                            btnUpdateStatusTitle.Text = "LATEST";
                            btnUpdateStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
                            btnUpdateStatusTitle.Cursor = Cursors.Arrow;
                            txtUpdateStatus.Text = "Using latest version";
                        }
                    }
                }
            }
            catch
            {
                btnUpdateStatusTitle.Text = "CHECK UPDATE";
                btnUpdateStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                txtUpdateStatus.Text = "Check failed";
            }
        }

        private static bool IsAllowedDownloadUrl(string url)
        {
            return !string.IsNullOrEmpty(url)
                && url.StartsWith("https://github.com/punisher-303/GHOSTWing/", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsNewerVersion(string latest, string current)
        {
            Version? vLatest;
            Version? vCurrent;
            if (!Version.TryParse(latest, out vLatest) || !Version.TryParse(current, out vCurrent))
            {
                return false;
            }
            return vLatest > vCurrent;
        }

        private void OpenDownloadLink()
        {
            try
            {
                Process.Start(new ProcessStartInfo(downloadUrl) { UseShellExecute = true });
            }
            catch { }
        }

        private void btnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = presetManager.GetFolderPath();
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                Process.Start("explorer.exe", path);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Could not open folder: " + ex.Message);
            }
        }

        private void btnImportPreset_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog();
                openFileDialog.Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*";

                if (openFileDialog.ShowDialog() == true)
                {
                    string json = File.ReadAllText(openFileDialog.FileName);

                    List<RecoilPreset>? imported = null;
                    try
                    {
                        imported = JsonSerializer.Deserialize<List<RecoilPreset>>(json);
                    }
                    catch
                    {
                        var single = JsonSerializer.Deserialize<RecoilPreset>(json);
                        if (single != null) imported = new List<RecoilPreset> { single };
                    }

                    if (imported != null)
                    {
                        int count = 0;
                        foreach (var p in imported)
                        {
                            if (string.IsNullOrEmpty(p.Name)) continue;
                            presetManager.AddOrUpdatePreset(p);
                            count++;
                        }

                        RefreshPresetCombo();
                        RefreshPresetHotkeys();
                        ShowNotification($"Imported {count} presets successfully!");
                    }
                    else
                    {
                        ShowNotification("Invalid preset file format.", "Error");
                    }
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Error importing: " + ex.Message, "Error");
            }
        }

        private void btnExportPreset_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (presetManager.Presets.Count == 0)
                {
                    ShowNotification("No presets to export.", "Warning");
                    return;
                }

                Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
                dialog.Filter = "JSON Files (*.json)|*.json";
                dialog.FileName = "GHOSTWing_Presets.json";

                if (dialog.ShowDialog() == true)
                {
                    string json = JsonSerializer.Serialize(presetManager.Presets, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(dialog.FileName, json);
                    ShowNotification($"Exported {presetManager.Presets.Count} presets!");
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Error exporting: " + ex.Message, "Error");
            }
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (settingsManager.Settings.MinimizeToTray)
            {
                e.Cancel = true;
                this.Hide();
                return;
            }

            ShutdownRuntime();
        }

        private void ShutdownRuntime()
        {
            recoilActive = false;
            _adsWatchRunning = false;
            _stateRunning = false;
            _ipcRunning = false;

            try { GlobalInputHook.Stop(); GlobalInputHook.OnShortcutPressed -= GlobalInputHook_OnShortcutPressed; } catch { }
            try { _telemetryTimer?.Stop(); } catch { }

            try
            {
                if (crosshairWindow != null) { crosshairWindow.Close(); crosshairWindow = null; }
                if (statsOverlayWindow != null) { statsOverlayWindow.Close(); statsOverlayWindow = null; }
                if (_hud != null) { _hud.Close(); _hud = null; }
                _ipcServer?.Dispose();
            }
            catch { }

            try
            {
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                    _notifyIcon = null;
                }
            }
            catch { }

            Environment.Exit(0);
        }

        private void RefreshPresetHotkeys()
        {
            hotkeyPresetMap.Clear();
            foreach (var preset in presetManager.Presets)
            {
                if (!string.IsNullOrEmpty(preset.ShortcutKey))
                {
                    hotkeyPresetMap[preset.ShortcutKey] = preset.Name;
                }
            }
        }

        private void GlobalInputHook_OnShortcutPressed(string shortcut)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!string.IsNullOrEmpty(listeningFor))
                {
                    AssignShortcut(shortcut);
                    return;
                }

                // Toggle shortcut
                if (!string.IsNullOrEmpty(settingsManager.Settings.ToggleShortcut) && shortcut == settingsManager.Settings.ToggleShortcut)
                {
                    string keyInfo = !string.IsNullOrEmpty(shortcut) ? $" [{shortcut}]" : "";
                    if (recoilActive) { StopRecoil(); ShowHUD($"ENGINE: OFF{keyInfo}"); }
                    else { StartRecoil(); ShowHUD($"ENGINE: ON{keyInfo}"); }
                    return;
                }

                // Preset shortcut
                if (hotkeyPresetMap.TryGetValue(shortcut, out string? foundName) && foundName != null)
                {
                    var preset = presetManager.Presets.Find(p => p.Name == foundName);
                    if (preset != null)
                    {
                        sliderVertical.Value = Math.Max(sliderVertical.Minimum, Math.Min(sliderVertical.Maximum, preset.Vertical));
                        sliderHorizontal.Value = Math.Max(sliderHorizontal.Minimum, Math.Min(sliderHorizontal.Maximum, preset.Horizontal));
                        sliderDelay.Value = Math.Max(sliderDelay.Minimum, Math.Min(sliderDelay.Maximum, preset.Delay));
                        txtPresetName.Text = preset.Name;
                        txtShortcutKey.Text = preset.ShortcutKey;
                        comboPresets.SelectedItem = preset.Name;
                        ShowHUD($"PRESET: {preset.Name}");
                    }
                }

                // Calibration nudges
                var s_cal = settingsManager.Settings;
                if (!s_cal.CalibEnabled) return;

                if (!string.IsNullOrEmpty(s_cal.CalibUpKey) && shortcut == s_cal.CalibUpKey)
                {
                    sliderVertical.Value = Math.Round(Math.Min(sliderVertical.Maximum, sliderVertical.Value + s_cal.CalibStepSize), 2);
                    ShowCalibrationFeedback("Vertical", sliderVertical.Value);
                }
                else if (!string.IsNullOrEmpty(s_cal.CalibDownKey) && shortcut == s_cal.CalibDownKey)
                {
                    sliderVertical.Value = Math.Round(Math.Max(sliderVertical.Minimum, sliderVertical.Value - s_cal.CalibStepSize), 2);
                    ShowCalibrationFeedback("Vertical", sliderVertical.Value);
                }
            });
        }

        private void RefreshPresetCombo()
        {
            comboPresets.Items.Clear();
            foreach (var p in presetManager.Presets)
                comboPresets.Items.Add(p.Name);
        }

        private void btnSavePreset_Click(object? sender, RoutedEventArgs? e)
        {
            if (!string.IsNullOrWhiteSpace(txtPresetName.Text))
            {
                var preset = new RecoilPreset
                {
                    Name = txtPresetName.Text.Trim(),
                    Vertical = (float)sliderVertical.Value,
                    Horizontal = (float)sliderHorizontal.Value,
                    Delay = (int)sliderDelay.Value,
                    ShortcutKey = txtShortcutKey.Text == "LISTENING..." ? "" : txtShortcutKey.Text
                };

                presetManager.AddOrUpdatePreset(preset);
                RefreshPresetCombo();
                comboPresets.SelectedItem = preset.Name;
                RefreshPresetHotkeys();
                ShowNotification($"Preset '{preset.Name}' saved!");
            }
            else
            {
                ShowNotification("Enter a preset name first.", "Warning");
            }
        }

        private void comboPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (comboPresets.SelectedItem != null)
            {
                string? selectedName = comboPresets.SelectedItem.ToString();
                var preset = presetManager.Presets.Find(p => p.Name == selectedName);
                if (preset != null)
                {
                    sliderVertical.Value = preset.Vertical;
                    sliderHorizontal.Value = preset.Horizontal;
                    sliderDelay.Value = preset.Delay;
                    txtPresetName.Text = preset.Name;
                    txtShortcutKey.Text = preset.ShortcutKey ?? "";

                    if (!_isInitializing && settingsManager != null)
                    {
                        settingsManager.Settings.LastSelectedPreset = selectedName ?? "";
                        settingsManager.Save();
                    }
                }
            }
        }

        private void btnDeletePreset_Click(object? sender, RoutedEventArgs? e)
        {
            if (comboPresets.SelectedItem != null)
            {
                string? selectedName = comboPresets.SelectedItem.ToString();
                if (selectedName != null)
                {
                    presetManager.DeletePreset(selectedName);
                    RefreshPresetCombo();
                    txtPresetName.Clear();
                    txtShortcutKey.Clear();
                    RefreshPresetHotkeys();
                    ShowNotification($"Preset '{selectedName}' deleted.", "Warning");
                }
            }
        }

        private void AssignShortcut(string shortcut)
        {
            if (listeningFor == "Toggle")
            {
                settingsManager.Settings.ToggleShortcut = shortcut;
                txtToggleShortcut.Text = shortcut;
            }
            else if (listeningFor == "StanceCrouchKey")
            {
                settingsManager.Settings.StanceCrouchKey = shortcut;
                UpdateHotkeyButtonText(btnCalibCrouchKey, shortcut);
            }
            else if (listeningFor == "CalibUpKey")
            {
                settingsManager.Settings.CalibUpKey = shortcut;
                UpdateHotkeyButtonText(btnCalibUpKey, shortcut);
            }
            else if (listeningFor == "CalibDownKey")
            {
                settingsManager.Settings.CalibDownKey = shortcut;
                UpdateHotkeyButtonText(btnCalibDownKey, shortcut);
            }
            else
            {
                txtShortcutKey.Text = shortcut;
            }

            listeningFor = "";
            settingsManager.Save();
        }

        private void btnDeleteShortcut_Click(object? sender, RoutedEventArgs? e)
        {
            if (!string.IsNullOrWhiteSpace(txtPresetName.Text))
            {
                var preset = presetManager.Presets.Find(p => p.Name == txtPresetName.Text.Trim());
                if (preset != null)
                {
                    preset.ShortcutKey = "";
                    txtShortcutKey.Text = "";
                    presetManager.AddOrUpdatePreset(preset);
                    RefreshPresetHotkeys();

                    ShowNotification($"Shortcut cleared for '{preset.Name}'", "Warning");
                }
            }
        }

        private void btnDeleteAllShortcuts_Click(object? sender, RoutedEventArgs? e)
        {
            if (presetManager.Presets.Count == 0)
            {
                ShowNotification("No presets found to clear.", "Error");
                return;
            }

            var result = System.Windows.MessageBox.Show(
                "This will clear the shortcut key for ALL presets. Continue?",
                "Clear All Shortcuts",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;

            foreach (var preset in presetManager.Presets)
            {
                preset.ShortcutKey = string.Empty;
            }

            presetManager.Save();
            txtShortcutKey.Text = string.Empty;
            RefreshPresetHotkeys();

            ShowNotification("All shortcuts cleared.", "Warning");
        }

        private void btnSetShortcut_Click(object? sender, RoutedEventArgs? e)
        {
            listeningFor = "Preset";
            txtShortcutKey.Text = "LISTENING...";
        }

        private void btnSetToggleShortcut_Click(object sender, RoutedEventArgs e)
        {
            listeningFor = "Toggle";
            txtToggleShortcut.Text = "PRESS ANY KEY...";
        }

        private void btnRecordKey_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn)
            {
                btn.Content = "WAITING...";
                listeningFor = btn.Tag?.ToString() ?? "";
            }
        }

        private void btnClearToggleShortcut_Click(object? sender, RoutedEventArgs? e)
        {
            settingsManager.Settings.ToggleShortcut = "";
            settingsManager.Save();
            txtToggleShortcut.Text = "None";
            ShowNotification("Toggle hotkey cleared.", "Warning");
        }

        private void btnRecoilStatus_Click(object sender, RoutedEventArgs e)
        {
            if (btnRecoilStatus.IsChecked == true)
            {
                StartRecoil();
            }
            else
            {
                StopRecoil();
            }
        }

        private void StartRecoil()
        {
            if (!recoilActive)
            {
                recoilActive = true;
                int gen = ++_recoilGeneration;
                _currentlyFiring = false;
                recoilThread = new Thread(() => AutoRecoilLoop(gen)) { IsBackground = true, Priority = ThreadPriority.Highest };
                recoilThread.Start();

                btnRecoilStatus.IsChecked = true;
                txtEngineStatus.Text = "RUNNING";
                txtEngineStatus.Foreground = ThemeBrush("SuccessBrush");

                ShowHUD("RECOIL ENGINE: ON");
                UpdateFooterStatus();
            }
        }

        private void StopRecoil()
        {
            recoilActive = false;
            _recoilGeneration++;
            _currentlyFiring = false;
            btnRecoilStatus.IsChecked = false;
            txtEngineStatus.Text = "STOPPED";
            txtEngineStatus.Foreground = ThemeBrush("DangerBrush");

            ShowHUD("RECOIL ENGINE: OFF");
            UpdateFooterStatus();
        }

        private void rbModeRightLeft_Checked(object sender, RoutedEventArgs e)
        {
            currentActivationMode = ActivationMode.RightAndLeft;
            if (!_isInitializing && settingsManager != null)
            {
                settingsManager.Settings.ActivationMode = "RightAndLeft";
                settingsManager.Save();
            }
            UpdateFooterStatus();
        }

        private void rbModeLeftOnly_Checked(object sender, RoutedEventArgs e)
        {
            currentActivationMode = ActivationMode.LeftOnly;
            if (!_isInitializing && settingsManager != null)
            {
                settingsManager.Settings.ActivationMode = "LeftOnly";
                settingsManager.Save();
            }
            UpdateFooterStatus();
        }

        private void NavRecoil_Checked(object sender, RoutedEventArgs e)
        {
            if (MainTabControl != null) MainTabControl.SelectedIndex = 0;
        }

        private void NavCrosshair_Checked(object sender, RoutedEventArgs e)
        {
            if (MainTabControl != null)
            {
                MainTabControl.SelectedIndex = 1;
                UpdateCrosshairPreview();
            }
        }

        private void NavCalibration_Checked(object sender, RoutedEventArgs e)
        {
            if (MainTabControl != null) MainTabControl.SelectedIndex = 2;
        }

        private void NavStatsOverlay_Checked(object sender, RoutedEventArgs e)
        {
            if (MainTabControl != null) MainTabControl.SelectedIndex = 3;
        }

        private void NavSettings_Checked(object sender, RoutedEventArgs e)
        {
            if (MainTabControl != null) MainTabControl.SelectedIndex = 4;
        }

        private void sliderCrouchMult_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing || settingsManager == null) return;
            settingsManager.Settings.CrouchMultiplier = e.NewValue;
            settingsManager.Save();
        }

        private void sliderCalibStep_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing || settingsManager == null) return;
            settingsManager.Settings.CalibStepSize = e.NewValue;
            settingsManager.Save();
        }

        private void sliderGlobalMult_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing || settingsManager == null) return;
            settingsManager.Settings.GlobalRecoilMultiplier = e.NewValue;
            settingsManager.Save();
        }

        private void chkCalibNotifications_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || settingsManager == null) return;
            settingsManager.Settings.ShowCalibNotifications = (chkCalibNotifications.IsChecked == true);
            settingsManager.Save();
        }

        private void chkCalibEnabled_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || settingsManager == null || chkCalibEnabled == null) return;
            settingsManager.Settings.CalibEnabled = (chkCalibEnabled.IsChecked == true);
            settingsManager.Save();
        }

        private void EnsureCrosshairWindow()
        {
            if (crosshairWindow == null)
            {
                crosshairWindow = new CrosshairWindow();
                UpdateStreamerMode(settingsManager.Settings.IsStreamerMode);
            }
        }

        private void btnCrosshairEnable_Click(object sender, RoutedEventArgs e)
        {
            SaveCrosshairSettings();
            UpdateOverlays();

            if (btnCrosshairEnable.IsChecked == true)
            {
                if (_adsHideEnabled && !settingsManager.Settings.UseGameBarOverlay) StartAdsWatch();
            }
            else
            {
                StopAdsWatch();
            }
        }

        private void UpdateOverlays()
        {
            var s = settingsManager.Settings;
            bool crosshairEnabled = btnCrosshairEnable.IsChecked == true;
            BroadcastOverlayData();

            if (crosshairEnabled && !s.UseGameBarOverlay)
            {
                EnsureCrosshairWindow();
                crosshairWindow?.Show();
                UpdateCrosshairOverlay();
                if (_adsHideEnabled) StartAdsWatch();
            }
            else
            {
                StopAdsWatch();
                if (crosshairWindow != null)
                {
                    crosshairWindow.Hide();
                }
            }
        }

        private void chkHideOnADS_Click(object sender, RoutedEventArgs e)
        {
            _adsHideEnabled = chkHideOnADS.IsChecked == true;
            SaveCrosshairSettings();
            if (_adsHideEnabled && btnCrosshairEnable.IsChecked == true && !settingsManager.Settings.UseGameBarOverlay)
                StartAdsWatch();
            else
                StopAdsWatch();
        }

        private void chkFovCircle_Click(object sender, RoutedEventArgs e)
        {
            SaveCrosshairSettings();
            UpdateCrosshairOverlay();
        }

        private void StartAdsWatch()
        {
            if (_adsWatchRunning) return;
            _adsWatchRunning = true;
            _adsWatchThread = new Thread(() =>
            {
                bool wasHidden = false;
                while (_adsWatchRunning)
                {
                    bool rightHeld = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
                    if (rightHeld && !wasHidden)
                    {
                        wasHidden = true;
                        _adsIsHidingCrosshair = true;
                        Dispatcher.Invoke(() =>
                        {
                            crosshairWindow?.Hide();
                            if (settingsManager != null && settingsManager.Settings.UseGameBarOverlay) BroadcastOverlayData();
                        });
                    }
                    else if (!rightHeld && wasHidden)
                    {
                        wasHidden = false;
                        _adsIsHidingCrosshair = false;
                        Dispatcher.Invoke(() =>
                        {
                            if (btnCrosshairEnable.IsChecked == true)
                            {
                                crosshairWindow?.Show();
                                if (settingsManager != null && settingsManager.Settings.UseGameBarOverlay) BroadcastOverlayData();
                            }
                        });
                    }
                    Thread.Sleep(8);
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _adsWatchThread.Start();
        }

        private void StopAdsWatch()
        {
            _adsWatchRunning = false;
            _adsIsHidingCrosshair = false;
        }

        private void CrosshairSetting_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdateCrosshairOverlay();
            SaveCrosshairSettings();
        }

        private void CrosshairSetting_Changed(object sender, RoutedEventArgs e)
        {
            UpdateCrosshairOverlay();
            SaveCrosshairSettings();
        }

        private void UpdateCrosshairOverlay()
        {
            UpdateCrosshairPreview();

            if (crosshairWindow == null || comboCrosshairShape == null ||
                sliderCrosshairSize == null || sliderCrosshairThickness == null ||
                sliderCrosshairGap == null || sliderCrosshairOpacity == null) return;

            if (btnCrosshairEnable.IsChecked == true)
            {
                string shape = (comboCrosshairShape.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Cross";
                Color color = GetSelectedCrosshairColor();

                crosshairWindow.UpdateCrosshair(
                    shape,
                    color,
                    sliderCrosshairSize.Value,
                    sliderCrosshairThickness.Value,
                    sliderCrosshairGap.Value,
                    sliderCrosshairOpacity.Value,
                    chkCrosshairDot.IsChecked == true,
                    chkCrosshairOutline.IsChecked == true
                );
                crosshairWindow.UpdateFovCircle(chkFovCircle.IsChecked == true, sliderFovSize.Value);
            }
        }

        private Color GetSelectedCrosshairColor()
        {
            if (comboCrosshairColor == null) return Colors.Lime;
            string colorName = (comboCrosshairColor.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Green";
            switch (colorName)
            {
                case "Red": return Color.FromRgb(0xF8, 0x71, 0x71);
                case "Cyan": return Color.FromRgb(0x22, 0xD3, 0xEE);
                case "White": return Colors.White;
                case "Yellow": return Color.FromRgb(0xFA, 0xCC, 0x15);
                default: return Color.FromRgb(0x4A, 0xDE, 0x80);
            }
        }

        private void UpdateCrosshairPreview()
        {
            if (CrosshairPreview == null || comboCrosshairShape == null || comboCrosshairColor == null ||
                sliderCrosshairSize == null || sliderCrosshairThickness == null ||
                sliderCrosshairGap == null || sliderCrosshairOpacity == null ||
                chkCrosshairDot == null || chkCrosshairOutline == null) return;

            CrosshairPreview.Children.Clear();
            string shape = (comboCrosshairShape.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Cross";
            Color color = GetSelectedCrosshairColor();

            DrawCrosshairOnCanvas(
                CrosshairPreview,
                shape,
                color,
                sliderCrosshairSize.Value,
                sliderCrosshairThickness.Value,
                sliderCrosshairGap.Value,
                sliderCrosshairOpacity.Value,
                chkCrosshairDot.IsChecked == true,
                chkCrosshairOutline.IsChecked == true
            );
        }

        private void SettingChanged_Click(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || settingsManager == null) return;
            var s = settingsManager.Settings;

            if (chkRunOnStartup != null) s.RunOnStartup = chkRunOnStartup.IsChecked == true;
            if (chkMinimizeToTray != null) s.MinimizeToTray = chkMinimizeToTray.IsChecked == true;
            if (chkStartMinimized != null) s.StartMinimized = chkStartMinimized.IsChecked == true;
            if (chkPauseRecoil != null) s.PauseRecoilWhenCursorVisible = chkPauseRecoil.IsChecked == true;

            if (rbOverlayDesktop != null && rbOverlayGameBar != null)
            {
                s.UseGameBarOverlay = rbOverlayGameBar.IsChecked == true;
            }

            if (comboPriority != null && comboPriority.SelectedItem is ComboBoxItem prioItem && prioItem.Content != null)
            {
                s.PriorityClass = prioItem.Content.ToString() ?? "High";
                UpdateProcessPriority();
            }

            if (chkStatsOverlayEnabled != null)
            {
                s.StatsOverlayEnabled = chkStatsOverlayEnabled.IsChecked == true;
                if (comboStatsOverlayColor != null && comboStatsOverlayColor.SelectedIndex >= 0)
                    s.StatsOverlayColorIndex = comboStatsOverlayColor.SelectedIndex;
                UpdateStatsOverlayWindow();
            }

            UpdateStartupRegistration();
            UpdateOverlays();
            BroadcastOverlayData();

            settingsManager.Save();
        }

        private void sliderStatsOverlay_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing || settingsManager == null) return;
            var s = settingsManager.Settings;
            s.StatsOverlaySize = sliderStatsOverlaySize.Value;
            s.StatsOverlayX = (int)sliderStatsOverlayX.Value;
            s.StatsOverlayY = (int)sliderStatsOverlayY.Value;
            UpdateStatsOverlayWindow();
            settingsManager.Save();
        }

        private void RestoreStatsOverlaySettings()
        {
            var s = settingsManager.Settings;
            chkStatsOverlayEnabled.IsChecked = s.StatsOverlayEnabled;
            comboStatsOverlayColor.SelectedIndex = Math.Max(0, Math.Min(s.StatsOverlayColorIndex, comboStatsOverlayColor.Items.Count - 1));
            sliderStatsOverlaySize.Value = s.StatsOverlaySize;
            sliderStatsOverlayX.Value = s.StatsOverlayX;
            sliderStatsOverlayY.Value = s.StatsOverlayY;
            UpdateStatsOverlayWindow();
        }

        private void UpdateStatsOverlayWindow()
        {
            var s = settingsManager.Settings;
            BroadcastOverlayData();

            if (s.StatsOverlayEnabled && !s.UseGameBarOverlay)
            {
                if (statsOverlayWindow == null)
                {
                    statsOverlayWindow = new StatsOverlayWindow();
                }

                Color[] colors = { Colors.White, Color.FromRgb(0xFF, 0x3B, 0x5C), Color.FromRgb(0xB6, 0xFF, 0x3B), Colors.DodgerBlue, Colors.Yellow, Color.FromRgb(0x00, 0xE5, 0xFF), Colors.Magenta };
                Color color = colors[Math.Max(0, Math.Min(s.StatsOverlayColorIndex, colors.Length - 1))];

                statsOverlayWindow.UpdateSettings(color, s.StatsOverlaySize, s.StatsOverlayX, s.StatsOverlayY);
                statsOverlayWindow.UpdateStats(sliderVertical.Value, sliderHorizontal.Value, (int)sliderDelay.Value, recoilActive);
                statsOverlayWindow.Show();
                UpdateStreamerMode(s.IsStreamerMode);
            }
            else
            {
                if (statsOverlayWindow != null)
                {
                    statsOverlayWindow.Hide();
                    statsOverlayWindow.Close();
                    statsOverlayWindow = null;
                }
            }
        }

        private void DrawCrosshairOnCanvas(Canvas canvas, string shape, Color color, double size, double thickness, double gap, double opacity, bool dot, bool outline)
        {
            canvas.Opacity = opacity / 100.0;

            double cx = canvas.Width / 2;
            double cy = canvas.Height / 2;

            if (outline)
            {
                DrawShapeOnCanvas(canvas, shape, Colors.Black, size, thickness + 2, gap, true, cx, cy);
            }
            DrawShapeOnCanvas(canvas, shape, color, size, thickness, gap, false, cx, cy);

            if (dot && shape != "Dot")
            {
                if (outline)
                {
                    Ellipse dotOutline = new Ellipse
                    {
                        Width = thickness + 3,
                        Height = thickness + 3,
                        Fill = System.Windows.Media.Brushes.Black
                    };
                    Canvas.SetLeft(dotOutline, cx - dotOutline.Width / 2);
                    Canvas.SetTop(dotOutline, cy - dotOutline.Height / 2);
                    canvas.Children.Add(dotOutline);
                }

                Ellipse dotShape = new Ellipse
                {
                    Width = thickness + 1,
                    Height = thickness + 1,
                    Fill = new SolidColorBrush(color)
                };
                Canvas.SetLeft(dotShape, cx - dotShape.Width / 2);
                Canvas.SetTop(dotShape, cy - dotShape.Height / 2);
                canvas.Children.Add(dotShape);
            }
        }

        private void DrawShapeOnCanvas(Canvas canvas, string shape, Color color, double size, double thickness, double gap, bool isOutline, double cx, double cy)
        {
            System.Windows.Media.Brush brush = new SolidColorBrush(color);

            if (shape.Contains("Cross"))
            {
                AddLineToCanvas(canvas, cx, cy - gap, cx, cy - gap - size, brush, thickness);
                AddLineToCanvas(canvas, cx, cy + gap, cx, cy + gap + size, brush, thickness);
                AddLineToCanvas(canvas, cx - gap, cy, cx - gap - size, cy, brush, thickness);
                AddLineToCanvas(canvas, cx + gap, cy, cx + gap + size, cy, brush, thickness);
            }

            if (shape.Contains("Circle"))
            {
                Ellipse circle = new Ellipse
                {
                    Width = size * 2,
                    Height = size * 2,
                    Stroke = brush,
                    StrokeThickness = thickness
                };
                Canvas.SetLeft(circle, cx - size);
                Canvas.SetTop(circle, cy - size);
                canvas.Children.Add(circle);
            }

            if (shape == "Dot")
            {
                double dotSize = Math.Max(thickness + 1, 3);
                if (isOutline) dotSize += 2;

                Ellipse dot = new Ellipse
                {
                    Width = dotSize,
                    Height = dotSize,
                    Fill = brush
                };
                Canvas.SetLeft(dot, cx - dotSize / 2);
                Canvas.SetTop(dot, cy - dotSize / 2);
                canvas.Children.Add(dot);
            }
        }

        private void AddLineToCanvas(Canvas canvas, double x1, double y1, double x2, double y2, System.Windows.Media.Brush brush, double thickness)
        {
            Line line = new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = brush,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            canvas.Children.Add(line);
        }

        private void btnHide_Click(object? sender, RoutedEventArgs? e)
        {
            this.Hide();
            _notifyIcon?.ShowBalloonTip(2000, "GHOSTWing", "Running in the background. Double-click the tray icon to restore.", System.Windows.Forms.ToolTipIcon.Info);
        }

        private void btnStreamerMode_Click(object sender, RoutedEventArgs e)
        {
            bool isEnabled = btnStreamerMode.IsChecked ?? false;
            settingsManager.Settings.IsStreamerMode = isEnabled;
            settingsManager.Save();

            UpdateStreamerMode(isEnabled);
            this.ShowInTaskbar = !isEnabled;
        }

        private void ShowNotification(string message, string type = "Success")
        {
            Dispatcher.BeginInvoke(() =>
            {
                txtNotificationMessage.Text = message;

                NotificationBorder.Background = ThemeBrush("ToastBgBrush");
                txtNotificationMessage.Foreground = ThemeBrush("ToastTextBrush");
                if (type == "Success")
                {
                    NotificationBorder.BorderBrush = ThemeBrush("ToastSuccessBrush");
                    txtNotificationIcon.Foreground = ThemeBrush("ToastSuccessBrush");
                    txtNotificationIcon.Text = "✓";
                }
                else if (type == "Warning")
                {
                    NotificationBorder.BorderBrush = ThemeBrush("ToastWarningBrush");
                    txtNotificationIcon.Foreground = ThemeBrush("ToastWarningBrush");
                    txtNotificationIcon.Text = "⚠";
                }
                else
                {
                    NotificationBorder.BorderBrush = ThemeBrush("ToastAccentBrush");
                    txtNotificationIcon.Foreground = ThemeBrush("ToastAccentBrush");
                    txtNotificationIcon.Text = "ℹ";
                }

                _currentIpcToast = message;
                _currentIpcToastId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                BroadcastOverlayData();

                var sb = (System.Windows.Media.Animation.Storyboard)this.Resources["ShowNotificationAnim"];
                sb.Begin();
            });
        }

        private void ShowCalibrationFeedback(string type, double value)
        {
            if (settingsManager.Settings.ShowCalibNotifications)
            {
                ShowHUD($"{type} Calibrated: {value:F2}");
            }
        }

        private bool IsHotkeyDown(string keyName)
        {
            if (string.IsNullOrEmpty(keyName) || keyName == "None" || keyName.Contains("+")) return false;
            try
            {
                if (keyName == "LControl" || keyName == "Control") return (GetAsyncKeyState(0x11) & 0x8000) != 0;
                if (keyName == "LShift" || keyName == "Shift") return (GetAsyncKeyState(0x10) & 0x8000) != 0;
                if (keyName == "LAlt" || keyName == "Alt") return (GetAsyncKeyState(0x12) & 0x8000) != 0;

                if (Enum.TryParse(typeof(Key), keyName, out var parsed) && parsed is Key key)
                {
                    int vk = KeyInterop.VirtualKeyFromKey(key);
                    return (GetAsyncKeyState(vk) & 0x8000) != 0;
                }
                return false;
            }
            catch { return false; }
        }

        private string GetFriendlyOSName()
        {
            string desc = RuntimeInformation.OSDescription;
            if (desc.Contains("Windows 10") || desc.Contains("Windows 10.0"))
            {
                try
                {
                    string[] parts = desc.Split('.');
                    if (parts.Length >= 3)
                    {
                        if (int.TryParse(parts[2], out int build) && build >= 22000)
                        {
                            return desc.Replace("Windows 10", "Windows 11").Replace("10.0", "11.0");
                        }
                    }
                }
                catch { }
            }
            return desc;
        }

        private HUDWindow? _hud;

        private void ShowHUD(string message)
        {
            if (settingsManager != null && !settingsManager.Settings.ShowCalibNotifications) return;

            if (!System.Windows.Application.Current.Dispatcher.CheckAccess())
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() => ShowHUD(message));
                return;
            }

            if (settingsManager != null && settingsManager.Settings.UseGameBarOverlay)
            {
                _currentIpcToast = message;
                _currentIpcToastId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                BroadcastOverlayData();
                return;
            }

            if (_hud == null)
            {
                _hud = new HUDWindow();
            }

            _hud.ShowMessage(message);
            if (settingsManager != null) UpdateStreamerMode(settingsManager.Settings.IsStreamerMode);
        }

        private void AutoRecoilLoop(int generation)
        {
            timeBeginPeriod(1);

            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.mouseData = 0;
            inputs[0].mi.time = 0;
            inputs[0].mi.dwExtraInfo = IntPtr.Zero;
            inputs[0].mi.dwFlags = MOUSEEVENTF_MOVE;
            int inputSize = Marshal.SizeOf(typeof(INPUT));

            try
            {
                Stopwatch sw = new Stopwatch();

                while (recoilActive && generation == _recoilGeneration)
                {
                    sw.Restart();
                    int targetDelay = _cachedDelay;
                    if (targetDelay < 1) targetDelay = 1;

                    bool leftPressed = GlobalInputHook.IsLeftButtonPressed;
                    bool rightPressed = GlobalInputHook.IsRightButtonPressed;

                    bool shouldActivate = currentActivationMode == ActivationMode.RightAndLeft
                        ? leftPressed && rightPressed
                        : leftPressed;

                    bool pauseRecoil = settingsManager.Settings.PauseRecoilWhenCursorVisible;
                    bool firing = shouldActivate && (!pauseRecoil || !isCursorVisible);

                    if (firing)
                    {
                        _currentlyFiring = true;

                        var s = settingsManager.Settings;
                        double vertical = _cachedVertical;
                        double horizontal = _cachedHorizontal;

                        // Calibration multipliers
                        if (s.CalibEnabled)
                        {
                            vertical *= s.GlobalRecoilMultiplier;
                            horizontal *= s.GlobalRecoilMultiplier;

                            if (IsHotkeyDown(s.StanceCrouchKey))
                            {
                                vertical *= s.CrouchMultiplier;
                                horizontal *= s.CrouchMultiplier;
                            }
                        }

                        // Keep the fractional part between ticks so no movement is lost
                        accumulatedX += horizontal;
                        accumulatedY += vertical;

                        int moveX = (int)accumulatedX;
                        int moveY = (int)accumulatedY;

                        accumulatedX -= moveX;
                        accumulatedY -= moveY;

                        if (moveX != 0 || moveY != 0)
                        {
                            inputs[0].mi.dx = moveX;
                            inputs[0].mi.dy = moveY;
                            SendInput(1, inputs, inputSize);
                        }
                    }
                    else
                    {
                        _currentlyFiring = false;
                        accumulatedX = 0;
                        accumulatedY = 0;
                    }

                    // Exact wait: sleep while far from the deadline, spin for the last 1 ms
                    double remaining = targetDelay - sw.Elapsed.TotalMilliseconds;
                    if (remaining > 2.0)
                    {
                        Thread.Sleep((int)(remaining - 1.0));
                    }

                    while (recoilActive && generation == _recoilGeneration)
                    {
                        remaining = targetDelay - sw.Elapsed.TotalMilliseconds;
                        if (remaining <= 0.0) break;
                        if (remaining > 1.0) Thread.Yield();
                        else Thread.SpinWait(10);
                    }
                }
            }
            finally
            {
                _currentlyFiring = false;
                accumulatedX = 0;
                accumulatedY = 0;
                timeEndPeriod(1);
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public MOUSEINPUT mi;
            [FieldOffset(8)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private void sliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing || settingsManager == null) return;
            this.Opacity = e.NewValue;
            settingsManager.Settings.AppOpacity = e.NewValue;
            settingsManager.Save();
        }

        private void btnResetSettings_Click(object sender, RoutedEventArgs e)
        {
            var result = System.Windows.MessageBox.Show("Are you sure you want to reset all settings to default?", "GHOSTWing Reset", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
            {
                settingsManager.Settings = new AppSettings();
                settingsManager.Save();
                System.Windows.MessageBox.Show("Settings reset. Please restart the application for all changes to take effect.", "GHOSTWing", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void UpdateStartupRegistration()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true)!)
                {
                    if (settingsManager.Settings.RunOnStartup)
                    {
                        string? exe = Process.GetCurrentProcess().MainModule?.FileName;
                        if (!string.IsNullOrEmpty(exe)) key.SetValue("GHOSTWing", $"\"{exe}\"");
                    }
                    else
                    {
                        if (key.GetValue("GHOSTWing") != null) key.DeleteValue("GHOSTWing");
                    }
                }
            }
            catch { }
        }

        private void UpdateProcessPriority()
        {
            try
            {
                var priority = settingsManager.Settings.PriorityClass;
                var proc = Process.GetCurrentProcess();
                switch (priority)
                {
                    case "Normal": proc.PriorityClass = ProcessPriorityClass.Normal; break;
                    case "Above Normal": proc.PriorityClass = ProcessPriorityClass.AboveNormal; break;
                    case "High": proc.PriorityClass = ProcessPriorityClass.High; break;
                    case "Realtime (Not Recommended)": proc.PriorityClass = ProcessPriorityClass.RealTime; break;
                    default: proc.PriorityClass = ProcessPriorityClass.High; break;
                }
            }
            catch { }
        }

        private void btnMinimize_Click(object sender, RoutedEventArgs e)
        {
            this.WindowState = WindowState.Minimized;
        }

        private void btnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (this.WindowState == WindowState.Maximized)
                this.WindowState = WindowState.Normal;
            else
                this.WindowState = WindowState.Maximized;
        }

        private void btnClose_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void StateWatchLoop()
        {
            while (_stateRunning)
            {
                try
                {
                    CURSORINFO ci = new CURSORINFO();
                    ci.cbSize = Marshal.SizeOf(ci);
                    if (GetCursorInfo(out ci))
                    {
                        this.isCursorVisible = (ci.flags & CURSOR_SHOWING) != 0;
                    }
                }
                catch { }
                Thread.Sleep(100);
            }
        }

        private void UpdateStreamerMode(bool enabled)
        {
            try
            {
                uint affinity = enabled ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE;

                var mainHelper = new WindowInteropHelper(this);
                if (mainHelper.Handle != IntPtr.Zero)
                    SetWindowDisplayAffinity(mainHelper.Handle, affinity);

                if (crosshairWindow != null)
                {
                    var crosshairHelper = new WindowInteropHelper(crosshairWindow);
                    if (crosshairHelper.Handle != IntPtr.Zero)
                        SetWindowDisplayAffinity(crosshairHelper.Handle, affinity);
                }

                if (_hud != null)
                {
                    var hudHelper = new WindowInteropHelper(_hud);
                    if (hudHelper.Handle != IntPtr.Zero)
                        SetWindowDisplayAffinity(hudHelper.Handle, affinity);
                }

                if (statsOverlayWindow != null)
                {
                    var statsHelper = new WindowInteropHelper(statsOverlayWindow);
                    if (statsHelper.Handle != IntPtr.Zero)
                        SetWindowDisplayAffinity(statsHelper.Handle, affinity);
                }
            }
            catch { }
        }

        private void StartIPCServer()
        {
            _ipcRunning = true;
            _ipcThread = new Thread(() =>
            {
                while (_ipcRunning)
                {
                    try
                    {
                        if (_ipcServer == null)
                        {
                            var pipeSecurity = new System.IO.Pipes.PipeSecurity();
                            var currentUser = System.Security.Principal.WindowsIdentity.GetCurrent().User;
                            if (currentUser != null)
                            {
                                pipeSecurity.AddAccessRule(new System.IO.Pipes.PipeAccessRule(currentUser, System.IO.Pipes.PipeAccessRights.Read, System.Security.AccessControl.AccessControlType.Allow));
                            }
                            pipeSecurity.AddAccessRule(new System.IO.Pipes.PipeAccessRule(new System.Security.Principal.SecurityIdentifier("S-1-15-2-1"), System.IO.Pipes.PipeAccessRights.Read, System.Security.AccessControl.AccessControlType.Allow));

                            _ipcServer = System.IO.Pipes.NamedPipeServerStreamAcl.Create("GHOSTWingOverlayPipe", PipeDirection.Out, 1, PipeTransmissionMode.Message, PipeOptions.Asynchronous, 4096, 4096, pipeSecurity);
                        }

                        if (!_ipcServer.IsConnected)
                        {
                            _ipcServer.WaitForConnection();
                        }

                        while (_ipcServer.IsConnected && _ipcRunning)
                        {
                            bool send = false;
                            string msg = "";
                            lock (_ipcLock)
                            {
                                if (_ipcDirty)
                                {
                                    msg = _lastIpcMessage;
                                    _ipcDirty = false;
                                    send = true;
                                }
                            }

                            if (send && !string.IsNullOrEmpty(msg))
                            {
                                byte[] buffer = System.Text.Encoding.UTF8.GetBytes(msg + "\n");
                                _ipcServer.Write(buffer, 0, buffer.Length);
                                _ipcServer.Flush();
                            }
                            else
                            {
                                Thread.Sleep(30);
                            }
                        }
                    }
                    catch (IOException)
                    {
                        try
                        {
                            if (_ipcServer != null)
                            {
                                _ipcServer.Dispose();
                                _ipcServer = null;
                            }
                        }
                        catch { }
                    }
                    catch (Exception)
                    {
                        Thread.Sleep(1000);
                    }
                }
            }) { IsBackground = true };
            _ipcThread.Start();
        }

        private void BroadcastOverlayData()
        {
            if (settingsManager == null) return;
            var s = settingsManager.Settings;

            var payload = new Dictionary<string, object>
            {
                ["VerticalPull"] = _cachedVertical,
                ["HorizontalPull"] = _cachedHorizontal,
                ["CycleDelay"] = _cachedDelay,
                ["EngineActive"] = recoilActive && _currentlyFiring,
                ["UseGameBarOverlay"] = s.UseGameBarOverlay,
                ["StatsEnabled"] = s.StatsOverlayEnabled,
                ["StatsColorIndex"] = s.StatsOverlayColorIndex,
                ["StatsSize"] = s.StatsOverlaySize,
                ["StatsX"] = s.StatsOverlayX,
                ["StatsY"] = s.StatsOverlayY,
                ["CrosshairEnabled"] = s.CrosshairEnabled && !_adsIsHidingCrosshair,
                ["CrosshairShapeIndex"] = s.CrosshairShapeIndex,
                ["CrosshairColorIndex"] = s.CrosshairColorIndex,
                ["CrosshairSize"] = s.CrosshairSize,
                ["CrosshairThickness"] = s.CrosshairThickness,
                ["CrosshairGap"] = s.CrosshairGap,
                ["CrosshairOpacity"] = s.CrosshairOpacity,
                ["CrosshairDot"] = s.CrosshairDot,
                ["CrosshairOutline"] = s.CrosshairOutline,
                ["ToastMessage"] = _currentIpcToast,
                ["ToastId"] = _currentIpcToastId
            };

            string json = JsonSerializer.Serialize(payload) + "\n";
            lock (_ipcLock)
            {
                if (_lastIpcMessage != json)
                {
                    _lastIpcMessage = json;
                    _ipcDirty = true;
                }
            }
        }
    }

    public class RecoilPreset
    {
        public string Name { get; set; } = "";
        public float Vertical { get; set; }
        public float Horizontal { get; set; }
        public int Delay { get; set; } = 5;
        public string ShortcutKey { get; set; } = "";
    }
}
