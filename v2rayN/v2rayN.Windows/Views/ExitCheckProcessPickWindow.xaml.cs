using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace v2rayN.Views;

/// <summary>
/// Custom build: lists running programs so one can be added to the exit check.
/// </summary>
public partial class ExitCheckProcessPickWindow
{
    private List<ProcessChoice> _all = [];

    public ProcessChoice? Selected { get; private set; }

    public ExitCheckProcessPickWindow()
    {
        InitializeComponent();

        Title = CustomBuild.T("从运行中的进程选择", "Pick a running process");
        btnCancel.Content = CustomBuild.T("取消", "Cancel");
        btnOk.Content = CustomBuild.T("添加", "Add");
        HintAssist.SetHint(txtSearch, CustomBuild.T("搜索名称或路径", "Search name or path"));

        btnOk.Click += (_, _) => Accept();
        lstProcesses.MouseDoubleClick += (_, _) => Accept();
        txtSearch.TextChanged += (_, _) => ApplyFilter();

        Loaded += async (_, _) =>
        {
            try
            {
                WindowsUtils.SetDarkBorder(this, ConfigTextHandler.Config.UiItem.CurrentTheme);
            }
            catch { }
            _all = await Task.Run(LoadProcesses);
            foreach (var p in _all)
            {
                p.Icon = ExitCheckSettingView.LoadIcon(p.Path);
            }
            ApplyFilter();
            txtSearch.Focus();
        };
    }

    private void Accept()
    {
        if (lstProcesses.SelectedItem is ProcessChoice choice)
        {
            Selected = choice;
            DialogResult = true;
        }
    }

    private void ApplyFilter()
    {
        var key = txtSearch.Text?.Trim() ?? string.Empty;
        lstProcesses.ItemsSource = key.Length == 0
            ? _all
            : _all.Where(p => p.Name.Contains(key, StringComparison.OrdinalIgnoreCase)
                           || p.Detail.Contains(key, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static List<ProcessChoice> LoadProcesses()
    {
        var ownPid = Environment.ProcessId;
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var result = new Dictionary<string, ProcessChoice>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in ExitCheckProcessHelper.TakeSnapshot())
        {
            if (p.Pid <= 4 || p.Pid == ownPid || p.ExeName.IsNullOrEmpty())
            {
                continue;
            }
            var path = p.GetPath() ?? string.Empty;
            // Hide Windows system processes; they are not useful here.
            if (!path.IsNullOrEmpty() && !windowsDir.IsNullOrEmpty()
                && path.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var key = path.IsNullOrEmpty() ? p.ExeName : path;
            if (result.TryGetValue(key, out var existing))
            {
                existing.Count++;
                continue;
            }
            var name = path.IsNullOrEmpty() ? System.IO.Path.GetFileNameWithoutExtension(p.ExeName) : ExitCheckSettingView.GetDisplayName(path);
            result[key] = new ProcessChoice
            {
                Name = name,
                Path = path,
                ExeName = p.ExeName,
                Count = 1,
            };
        }
        return result.Values.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public sealed class ProcessChoice
    {
        public string Name { get; init; } = string.Empty;
        public string Path { get; init; } = string.Empty;
        public string ExeName { get; init; } = string.Empty;
        public int Count { get; set; }
        public ImageSource? Icon { get; set; }

        public string Detail => (Path.IsNullOrEmpty() ? ExeName : Path)
            + (Count > 1 ? CustomBuild.T($"  ·  {Count} 个进程", $"  ·  {Count} processes") : string.Empty);
    }
}
