using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;

namespace v2rayN.Views;

/// <summary>
/// Custom build: the "Exit check" tab of the settings window.
/// Edits a working copy; changes are written to the config only when the settings window is saved.
/// </summary>
public partial class ExitCheckSettingView
{
    private readonly ObservableCollection<AppRow> _rows = [];
    private readonly DispatcherTimer _statusTimer;
    private bool _refreshing;

    public ExitCheckSettingView()
    {
        InitializeComponent();

        txtEnableTitle.Text = CustomBuild.T("启用退出检查", "Enable exit check");
        txtEnableDesc.Text = CustomBuild.T(
            "从托盘图标右键退出 v2rayN 时，先确认下面这些应用的所有进程都已关闭；只要有一个还在运行，就不允许退出。",
            "When exiting v2rayN from the tray menu, first make sure every process of the apps below has exited. If any is still running, exit is not allowed.");
        txtListTitle.Text = CustomBuild.T("受保护的应用", "Protected apps");
        txtPickProcess.Text = CustomBuild.T("从运行中的进程选择", "Pick a running process");
        txtAddApp.Text = CustomBuild.T("添加应用…", "Add app…");
        hdrApp.Text = CustomBuild.T("应用", "App");
        hdrMatch.Text = CustomBuild.T("匹配方式", "Match by");
        hdrStatus.Text = CustomBuild.T("当前状态", "Status");
        hdrAction.Text = CustomBuild.T("操作", "Action");
        txtEmpty.Text = CustomBuild.T("还没有添加应用。点“添加应用…”选择一个程序，或从正在运行的进程中选择。",
            "No apps yet. Click \"Add app…\" to choose a program, or pick one from the running processes.");
        txtIncludeChildren.Text = CustomBuild.T("同时检查这些应用启动的子进程（例如浏览器的渲染进程）",
            "Also check child processes started by these apps (e.g. browser helper processes)");
        txtLockNode.Text = CustomBuild.T("这些应用运行时，锁定当前节点（不允许切换到其他节点）",
            "While these apps are running, lock the current node (no switching to other nodes)");
        txtAutoExit.Text = CustomBuild.T("检查通过后，3 秒倒计时自动退出 v2rayN",
            "When the check passes, exit v2rayN automatically after a 3-second countdown");
        txtNote.Text = CustomBuild.T(
            "匹配方式：“安装文件夹”= 该程序所在文件夹（含子文件夹）里任何程序在运行都算，适合带启动器或会自动更新的应用（如 Gemini）；“完整路径”= 只认这一个 exe；“仅进程名”= 任何同名进程都算。\n只有从托盘菜单点“退出”时才会检查；Windows 关机或注销时不拦截。",
            "Match by: \"Install folder\" = any program in that folder (and sub-folders) counts, good for apps with a launcher or auto-update (e.g. Gemini); \"Full path\" = only this exe; \"Process name\" = any process with the same name.\nOnly the tray menu \"Exit\" is checked; Windows shutdown or sign-out is never blocked.");
        txtDisabledWarn.Text = CustomBuild.T("退出检查未启用：列表里的应用不会被检查。请打开上面的开关，再点“确定”保存。",
            "Exit check is off: the apps below are not checked. Turn on the switch above, then click OK to save.");
        togEnabled.Click += (_, _) => UpdateListState();

        var item = ConfigTextHandler.Config.ExitCheckItem ?? new ExitCheckItem();
        togEnabled.IsChecked = item.Enabled;
        chkIncludeChildren.IsChecked = item.IncludeChildProcesses;
        chkAutoExit.IsChecked = item.AutoExitWhenClear;
        chkLockNode.IsChecked = item.LockNodeWhileRunning;
        foreach (var app in item.Apps ?? [])
        {
            _rows.Add(new AppRow(app.Name, app.Path, ExitCheckProcessHelper.ResolveMode(app)));
        }
        lstApps.ItemsSource = _rows;
        _rows.CollectionChanged += (_, _) => UpdateListState();
        UpdateListState();

        btnAddApp.Click += BtnAddApp_Click;
        btnPickProcess.Click += BtnPickProcess_Click;
        chkIncludeChildren.Click += async (_, _) => await RefreshStatusAsync();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statusTimer.Tick += async (_, _) => await RefreshStatusAsync();
        Loaded += async (_, _) =>
        {
            await RefreshStatusAsync();
            _statusTimer.Start();
        };
        Unloaded += (_, _) => _statusTimer.Stop();
    }

    /// <summary>Writes the edited values into the config (called right before the settings are saved).</summary>
    public void ApplyToConfig()
    {
        var config = ConfigTextHandler.Config;
        config.ExitCheckItem ??= new ExitCheckItem();
        config.ExitCheckItem.Enabled = togEnabled.IsChecked == true;
        config.ExitCheckItem.IncludeChildProcesses = chkIncludeChildren.IsChecked == true;
        config.ExitCheckItem.AutoExitWhenClear = chkAutoExit.IsChecked == true;
        config.ExitCheckItem.LockNodeWhileRunning = chkLockNode.IsChecked == true;
        config.ExitCheckItem.Apps = _rows.Select(r => r.ToItem()).ToList();
    }

    private void UpdateListState()
    {
        txtListCount.Text = CustomBuild.T($"{_rows.Count} 个", $"{_rows.Count}");
        txtEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var showWarn = _rows.Count > 0 && togEnabled.IsChecked != true;
        bdDisabledWarn.Visibility = showWarn ? Visibility.Visible : Visibility.Collapsed;
        if (showWarn)
        {
            var dark = ExitCheckWindow.IsDarkTheme();
            var fg = new SolidColorBrush(dark ? Color.FromRgb(0xF5, 0xB4, 0x54) : Color.FromRgb(0x9A, 0x4A, 0x00));
            bdDisabledWarn.Background = new SolidColorBrush(dark ? Color.FromArgb(0x26, 0xF5, 0xB4, 0x54) : Color.FromRgb(0xFD, 0xF0, 0xDC));
            txtDisabledWarn.Foreground = fg;
            iconDisabledWarn.Foreground = fg;
        }
    }

    private void BtnAddApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = CustomBuild.T("选择要保护的应用程序", "Choose the program to protect"),
            Filter = CustomBuild.T("应用程序 (*.exe)|*.exe", "Programs (*.exe)|*.exe"),
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }
        AddApp(GetDisplayName(dlg.FileName), dlg.FileName);
    }

    private void BtnPickProcess_Click(object sender, RoutedEventArgs e)
    {
        var win = new ExitCheckProcessPickWindow { Owner = Window.GetWindow(this) };
        if (win.ShowDialog() == true && win.Selected != null)
        {
            var s = win.Selected;
            AddApp(s.Name, s.Path.IsNullOrEmpty() ? s.ExeName : s.Path);
        }
    }

    private void AddApp(string name, string path)
    {
        var rooted = System.IO.Path.IsPathRooted(path);
        var exists = _rows.FirstOrDefault(r => rooted && System.IO.Path.IsPathRooted(r.Path)
            ? ExitCheckProcessHelper.PathEquals(r.Path, path)
            : string.Equals(System.IO.Path.GetFileName(r.Path), System.IO.Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
        if (exists != null)
        {
            NoticeManager.Instance.Enqueue(CustomBuild.T($"{exists.Name} 已在列表中", $"{exists.Name} is already in the list"));
            return;
        }
        var mode = !rooted ? ExitCheckProcessHelper.ModeName
            : ExitCheckProcessHelper.GetSafeFolder(path) != null ? ExitCheckProcessHelper.ModeFolder
            : ExitCheckProcessHelper.ModeFullPath;
        _rows.Add(new AppRow(name, path, mode));

        // Adding the first app turns the feature on, so it is not left off by accident.
        if (_rows.Count == 1 && togEnabled.IsChecked != true)
        {
            togEnabled.IsChecked = true;
            NoticeManager.Instance.Enqueue(CustomBuild.T("已自动打开“启用退出检查”，点“确定”保存后生效",
                "Exit check was turned on; click OK to save"));
        }
        UpdateListState();
        _ = RefreshStatusAsync();
    }

    private void BtnRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AppRow row })
        {
            _rows.Remove(row);
        }
    }

    private async Task RefreshStatusAsync()
    {
        if (_refreshing || _rows.Count == 0)
        {
            return;
        }
        _refreshing = true;
        try
        {
            var includeChildren = chkIncludeChildren.IsChecked == true;
            var items = _rows.Select(r => (Row: r, Item: r.ToItem())).ToList();
            var counts = await Task.Run(() =>
            {
                var snapshot = ExitCheckProcessHelper.TakeSnapshot();
                return items.Select(x => ExitCheckProcessHelper.FindAppProcesses(snapshot, x.Item, includeChildren).Count).ToList();
            });
            var dark = ExitCheckWindow.IsDarkTheme();
            for (var i = 0; i < items.Count; i++)
            {
                items[i].Row.SetStatus(counts[i], dark);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("ExitCheckSettingView.RefreshStatus", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    internal static string GetDisplayName(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var name = info.FileDescription;
            if (name.IsNullOrEmpty())
            {
                name = info.ProductName;
            }
            if (!name.IsNullOrEmpty())
            {
                return name.Trim();
            }
        }
        catch { }
        return System.IO.Path.GetFileNameWithoutExtension(path);
    }

    internal static ImageSource? LoadIcon(string path)
    {
        try
        {
            if (!path.IsNullOrEmpty() && System.IO.Path.IsPathRooted(path) && File.Exists(path))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    var src = WindowsUtils.IconToImageSource(icon);
                    src.Freeze();
                    return src;
                }
            }
        }
        catch { }
        return null;
    }

    public sealed class AppRow : INotifyPropertyChanged
    {
        private readonly List<string> _modes = [];
        private int _matchIndex;
        private string _statusText = "…";
        private PackIconKind _statusIcon = PackIconKind.TimerSand;
        private Brush _statusBrush = Brushes.Gray;

        public AppRow(string name, string path, string mode)
        {
            Name = name.IsNullOrEmpty() ? System.IO.Path.GetFileNameWithoutExtension(path) : name;
            Path = path;
            HasFullPath = System.IO.Path.IsPathRooted(path);
            if (HasFullPath && ExitCheckProcessHelper.GetSafeFolder(path) != null)
            {
                _modes.Add(ExitCheckProcessHelper.ModeFolder);
            }
            if (HasFullPath)
            {
                _modes.Add(ExitCheckProcessHelper.ModeFullPath);
            }
            _modes.Add(ExitCheckProcessHelper.ModeName);
            _matchIndex = Math.Max(0, _modes.IndexOf(mode));
            Icon = LoadIcon(path);
            MatchOptions = _modes.Select(m => m switch
            {
                ExitCheckProcessHelper.ModeFolder => CustomBuild.T("安装文件夹", "Install folder"),
                ExitCheckProcessHelper.ModeFullPath => CustomBuild.T("完整路径", "Full path"),
                _ => CustomBuild.T("仅进程名", "Process name"),
            }).ToList();
            MatchLabel = CustomBuild.T($"{Name} 的匹配方式", $"Match mode for {Name}");
            RemoveLabel = CustomBuild.T($"移除 {Name}", $"Remove {Name}");
        }

        public string Name { get; }
        public string Path { get; }
        public bool HasFullPath { get; }
        public ImageSource? Icon { get; }
        public List<string> MatchOptions { get; }
        public string MatchLabel { get; }
        public string RemoveLabel { get; }

        public int MatchIndex
        {
            get => _matchIndex;
            set { if (_matchIndex != value) { _matchIndex = value; OnChanged(); } }
        }

        public string StatusText { get => _statusText; private set { _statusText = value; OnChanged(); } }
        public PackIconKind StatusIcon { get => _statusIcon; private set { _statusIcon = value; OnChanged(); } }
        public Brush StatusBrush { get => _statusBrush; private set { _statusBrush = value; OnChanged(); } }

        public ExitCheckAppItem ToItem()
        {
            var mode = _modes[Math.Clamp(MatchIndex, 0, _modes.Count - 1)];
            return new()
            {
                Name = Name,
                Path = Path,
                MatchMode = mode,
                MatchFullPath = mode != ExitCheckProcessHelper.ModeName,
            };
        }

        public void SetStatus(int count, bool dark)
        {
            if (count > 0)
            {
                StatusText = CustomBuild.T($"运行中 · {count} 个进程", $"Running · {count}");
                StatusIcon = PackIconKind.ClockOutline;
                StatusBrush = Frozen(dark ? Color.FromRgb(0xF5, 0xB4, 0x54) : Color.FromRgb(0x9A, 0x4A, 0x00));
            }
            else
            {
                StatusText = CustomBuild.T("未运行", "Not running");
                StatusIcon = PackIconKind.Check;
                StatusBrush = Frozen(dark ? Color.FromRgb(0x5D, 0xD3, 0x9E) : Color.FromRgb(0x16, 0x79, 0x4A));
            }
        }

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
