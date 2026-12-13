using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace v2rayN.Views;

/// <summary>
/// Custom build: shown when exiting from the tray menu while "exit check" is enabled.
/// Exit is only allowed after every process of the protected apps has exited.
/// </summary>
public partial class ExitCheckWindow
{
    private static bool _isOpen;

    private readonly ExitCheckItem _item;
    private readonly DispatcherTimer _checkTimer;
    private readonly DispatcherTimer _countdownTimer;
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private bool _checking;
    private bool _allClear;
    private int _countdownMs;
    private const int CountdownTotalMs = 3000;

    /// <summary>
    /// Returns true when v2rayN may exit now.
    /// </summary>
    public static bool ConfirmExit()
    {
        var item = ConfigTextHandler.Config?.ExitCheckItem;
        if (item == null || !item.Enabled || item.Apps == null || item.Apps.Count == 0)
        {
            return true;
        }
        if (_isOpen)
        {
            return false;
        }

        _isOpen = true;
        try
        {
            var win = new ExitCheckWindow(item);
            return win.ShowDialog() == true;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("ExitCheckWindow", ex);
            // Never let a bug in the check trap the user: fall back to the normal exit.
            return true;
        }
        finally
        {
            _isOpen = false;
        }
    }

    public ExitCheckWindow(ExitCheckItem item)
    {
        InitializeComponent();
        _item = item;

        Title = CustomBuild.T("v2rayN · 退出检查", "v2rayN · Exit check");
        btnCancel.Content = CustomBuild.T("取消", "Cancel");
        btnRecheck.Content = CustomBuild.T("重新检查", "Check again");

        btnCancel.Click += (_, _) => { DialogResult = false; };
        btnRecheck.Click += async (_, _) => await RunCheckAsync();
        btnExit.Click += (_, _) =>
        {
            if (_allClear)
            {
                DialogResult = true;
            }
        };

        _checkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _checkTimer.Tick += async (_, _) => await RunCheckAsync();

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _countdownTimer.Tick += CountdownTick;

        Loaded += async (_, _) =>
        {
            try
            {
                WindowsUtils.SetDarkBorder(this, ConfigTextHandler.Config.UiItem.CurrentTheme);
            }
            catch { }
            Activate();
            await RunCheckAsync();
            _checkTimer.Start();
        };
        Closed += (_, _) =>
        {
            _checkTimer.Stop();
            _countdownTimer.Stop();
        };
    }

    private async Task RunCheckAsync()
    {
        if (_checking)
        {
            return;
        }
        _checking = true;
        try
        {
            var apps = _item.Apps.ToList();
            var includeChildren = _item.IncludeChildProcesses;
            var results = await Task.Run(() =>
            {
                var snapshot = ExitCheckProcessHelper.TakeSnapshot();
                return apps.Select(a => (App: a, Pids: ExitCheckProcessHelper.FindAppProcesses(snapshot, a, includeChildren))).ToList();
            });
            ApplyResults(results);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("ExitCheckWindow.RunCheck", ex);
        }
        finally
        {
            _checking = false;
        }
    }

    private void ApplyResults(List<(ExitCheckAppItem App, List<int> Pids)> results)
    {
        var dark = IsDarkTheme();
        var runningBrush = Frozen(dark ? Color.FromRgb(0xF5, 0xB4, 0x54) : Color.FromRgb(0x9A, 0x4A, 0x00));
        var okBrush = Frozen(dark ? Color.FromRgb(0x5D, 0xD3, 0x9E) : Color.FromRgb(0x16, 0x79, 0x4A));
        var runningRowBg = Frozen(dark ? Color.FromArgb(0x26, 0xF5, 0xB4, 0x54) : Color.FromRgb(0xFF, 0xFA, 0xF2));

        var rows = new List<ExitCheckRow>();
        for (var i = 0; i < results.Count; i++)
        {
            var (app, pids) = results[i];
            var running = pids.Count > 0;
            rows.Add(new ExitCheckRow
            {
                Name = app.Name.IsNullOrEmpty() ? ExitCheckProcessHelper.GetExeFileName(app) : app.Name,
                Icon = GetIcon(app.Path),
                IsRunning = running,
                Pids = pids,
                StatusText = running
                    ? CustomBuild.T($"运行中 · {pids.Count} 个进程", $"Running · {pids.Count} process(es)")
                    : CustomBuild.T("已退出", "Exited"),
                StatusIcon = running ? PackIconKind.ClockOutline : PackIconKind.Check,
                StatusBrush = running ? runningBrush : okBrush,
                RowBackground = running ? runningRowBg : Brushes.Transparent,
                RowBorder = new Thickness(0, i == 0 ? 0 : 1, 0, 0),
                SwitchText = CustomBuild.T("切换到该应用", "Switch to app"),
            });
        }
        lstApps.ItemsSource = rows;

        var runningCount = rows.Count(r => r.IsRunning);
        var wasClear = _allClear;
        _allClear = runningCount == 0;

        if (_allClear)
        {
            bdHeaderIcon.Background = Frozen(dark ? Color.FromArgb(0x33, 0x5D, 0xD3, 0x9E) : Color.FromRgb(0xE7, 0xF4, 0xEC));
            iconHeader.Kind = PackIconKind.Check;
            iconHeader.Foreground = okBrush;
            txtTitle.Text = CustomBuild.T("可以退出了", "Ready to exit");
            txtSubtitle.Text = CustomBuild.T("受保护的应用都已关闭，v2rayN 可以安全退出。", "All protected apps are closed. v2rayN can exit safely.");
            txtFooterHint.Text = CustomBuild.T("按 Esc 取消", "Press Esc to cancel");
            btnRecheck.Visibility = Visibility.Collapsed;
            btnExit.IsEnabled = true;
            btnExit.Content = CustomBuild.T("立即退出", "Exit now");
            iconStatus.Kind = PackIconKind.CheckCircleOutline;

            if (_item.AutoExitWhenClear)
            {
                if (!wasClear)
                {
                    _countdownMs = CountdownTotalMs;
                    pbCountdown.Visibility = Visibility.Visible;
                    _countdownTimer.Start();
                }
                UpdateCountdownText();
            }
            else
            {
                txtStatus.Text = CustomBuild.T("全部应用已退出", "All apps have exited");
            }
            if (!wasClear)
            {
                btnExit.Focus();
            }
        }
        else
        {
            _countdownTimer.Stop();
            pbCountdown.Visibility = Visibility.Collapsed;

            bdHeaderIcon.Background = Frozen(dark ? Color.FromArgb(0x33, 0xF5, 0xB4, 0x54) : Color.FromRgb(0xFD, 0xF0, 0xDC));
            iconHeader.Kind = PackIconKind.LockOutline;
            iconHeader.Foreground = runningBrush;
            txtTitle.Text = CustomBuild.T("还不能退出 v2rayN", "v2rayN can't exit yet");
            txtSubtitle.Text = CustomBuild.T("下面的应用还在运行。请先关闭它们，这个窗口会自动重新检查。",
                "The apps below are still running. Close them first; this window checks again automatically.");
            txtFooterHint.Text = CustomBuild.T("全部关闭后才能退出", "Close all of them to exit");
            btnRecheck.Visibility = Visibility.Visible;
            btnExit.IsEnabled = false;
            btnExit.Content = CustomBuild.T("退出", "Exit");
            iconStatus.Kind = PackIconKind.Refresh;
            txtStatus.Text = CustomBuild.T($"每 2 秒自动检查 · {rows.Count - runningCount} / {rows.Count} 个应用已退出",
                $"Checking every 2 s · {rows.Count - runningCount} / {rows.Count} apps exited");
        }
    }

    private void CountdownTick(object? sender, EventArgs e)
    {
        if (!_allClear)
        {
            _countdownTimer.Stop();
            return;
        }
        _countdownMs -= 100;
        UpdateCountdownText();
        if (_countdownMs <= 0)
        {
            _countdownTimer.Stop();
            DialogResult = true;
        }
    }

    private void UpdateCountdownText()
    {
        var seconds = Math.Max(0, (int)Math.Ceiling(_countdownMs / 1000.0));
        txtStatus.Text = CustomBuild.T($"{seconds} 秒后自动退出…", $"Exiting in {seconds} s…");
        pbCountdown.Value = 100.0 * (CountdownTotalMs - _countdownMs) / CountdownTotalMs;
    }

    private void BtnSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExitCheckRow row })
        {
            if (!ExitCheckProcessHelper.ActivateAnyWindow(row.Pids))
            {
                txtStatus.Text = CustomBuild.T($"{row.Name} 没有可切换的窗口（可能在托盘里），请在它自己的托盘图标上退出。",
                    $"{row.Name} has no window to switch to (it may be in the tray). Exit it from its own tray icon.");
            }
        }
    }

    private ImageSource? GetIcon(string path)
    {
        if (path.IsNullOrEmpty())
        {
            return null;
        }
        if (_iconCache.TryGetValue(path, out var cached))
        {
            return cached;
        }
        ImageSource? src = null;
        try
        {
            if (File.Exists(path))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    src = WindowsUtils.IconToImageSource(icon);
                    src.Freeze();
                }
            }
        }
        catch { }
        _iconCache[path] = src;
        return src;
    }

    internal static bool IsDarkTheme()
    {
        try
        {
            if (Application.Current?.TryFindResource("MaterialDesignPaper") is SolidColorBrush b)
            {
                var c = b.Color;
                var lum = ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / 255.0;
                return lum < 0.5;
            }
        }
        catch { }
        return false;
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public sealed class ExitCheckRow
    {
        public string Name { get; init; } = string.Empty;
        public ImageSource? Icon { get; init; }
        public bool IsRunning { get; init; }
        public List<int> Pids { get; init; } = [];
        public string StatusText { get; init; } = string.Empty;
        public PackIconKind StatusIcon { get; init; }
        public Brush StatusBrush { get; init; } = Brushes.Gray;
        public Brush RowBackground { get; init; } = Brushes.Transparent;
        public Thickness RowBorder { get; init; }
        public string SwitchText { get; init; } = string.Empty;
    }
}
