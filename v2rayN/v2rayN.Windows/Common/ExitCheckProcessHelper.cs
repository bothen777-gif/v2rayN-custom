namespace v2rayN.Common;

/// <summary>
/// Custom build: process lookups for the "exit check" feature.
/// Uses a Toolhelp32 snapshot (pid, parent pid, exe name) and queries full paths lazily.
/// </summary>
internal static class ExitCheckProcessHelper
{
    internal sealed class ProcEntry
    {
        public int Pid { get; init; }
        public int ParentPid { get; init; }
        public string ExeName { get; init; } = string.Empty;

        private bool _pathQueried;
        private string? _path;
        private bool _timeQueried;
        private long? _createTime;

        public string? GetPath()
        {
            if (!_pathQueried)
            {
                _pathQueried = true;
                _path = QueryPath(Pid);
            }
            return _path;
        }

        public long? GetCreateTime()
        {
            if (!_timeQueried)
            {
                _timeQueried = true;
                _createTime = QueryCreateTime(Pid);
            }
            return _createTime;
        }
    }

    public const string ModeFolder = "Folder";
    public const string ModeFullPath = "FullPath";
    public const string ModeName = "Name";

    /// <summary>
    /// The match mode actually used for an app. Entries from the first build (MatchFullPath only)
    /// use the folder mode, because many apps start through a launcher (e.g. Gemini: Gemini.exe ->
    /// app-1.27.4\Gemini.exe) and the launcher itself exits right away.
    /// </summary>
    public static string ResolveMode(ExitCheckAppItem app)
    {
        if (!Path.IsPathRooted(app.Path ?? string.Empty))
        {
            return ModeName;
        }
        var mode = app.MatchMode;
        if (mode.IsNullOrEmpty())
        {
            mode = app.MatchFullPath ? ModeFolder : ModeName;
        }
        if (mode == ModeFolder && GetSafeFolder(app.Path) == null)
        {
            return ModeFullPath;
        }
        return mode is ModeFolder or ModeFullPath or ModeName ? mode : ModeFolder;
    }

    /// <summary>
    /// The folder of the exe, or null when that folder is too broad to watch as a whole
    /// (a drive root, Windows, Program Files, AppData, Desktop, Downloads, ...).
    /// </summary>
    public static string? GetSafeFolder(string exePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(exePath.Trim('"')));
            if (dir.IsNullOrEmpty())
            {
                return null;
            }
            dir = dir.TrimEnd('\\');
            // Versioned folders of auto-updating apps (e.g. ...\Gemini\app-1.27.4): watch the parent,
            // so the check keeps working after the app updates itself.
            if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir), @"^app-\d+(\.\d+)*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                dir = Path.GetDirectoryName(dir) ?? dir;
            }
            if (Path.GetPathRoot(dir)?.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase) == true)
            {
                return null;
            }
            foreach (var broad in GetBroadFolders())
            {
                // Too broad if it is one of these folders or contains one of them.
                if (broad.Equals(dir, StringComparison.OrdinalIgnoreCase)
                    || broad.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
            }
            return dir;
        }
        catch
        {
            return null;
        }
    }

    private static List<string> GetBroadFolders()
    {
        var list = new List<string>();
        void Add(string? p)
        {
            if (!p.IsNullOrEmpty())
            {
                list.Add(p.TrimEnd('\\'));
            }
        }
        foreach (var f in new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
        })
        {
            Add(Environment.GetFolderPath(f));
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!profile.IsNullOrEmpty())
        {
            Add(Path.Combine(profile, "Downloads"));
            Add(Path.Combine(profile, "AppData"));
            Add(Path.Combine(profile, "AppData", "LocalLow"));
            Add(Path.Combine(profile, "AppData", "Local", "Programs"));
        }
        Add(Path.GetTempPath());
        return list;
    }

    /// <summary>
    /// Node lock: returns a message when a protected app is running (so the node must not change), else null.
    /// </summary>
    public static string? CheckNodeSwitch()
    {
        try
        {
            var item = ConfigTextHandler.Config?.ExitCheckItem;
            if (item == null || !item.Enabled || !item.LockNodeWhileRunning || item.Apps == null || item.Apps.Count == 0)
            {
                return null;
            }
            var snapshot = TakeSnapshot();
            var running = item.Apps
                .Where(a => FindAppProcesses(snapshot, a, item.IncludeChildProcesses).Count > 0)
                .Select(a => a.Name.IsNullOrEmpty() ? GetExeFileName(a) : a.Name)
                .ToList();
            if (running.Count == 0)
            {
                Logging.SaveLog("NodeLock: no protected app running, switch allowed");
                return null;
            }
            var names = string.Join(CustomBuild.T("、", ", "), running);
            Logging.SaveLog($"NodeLock: switch blocked, running: {string.Join(", ", running)}");
            var msg = CustomBuild.T($"不能切换节点：{names} 还在运行。请先关闭它，再切换节点（设置 → 退出检查）。",
                $"Can't switch nodes: {names} is still running. Close it first (Settings → Exit check).");
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var owner = System.Windows.Application.Current?.MainWindow;
                if (owner is { IsVisible: true })
                {
                    System.Windows.MessageBox.Show(owner, msg, "v2rayN", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                }
                else
                {
                    System.Windows.MessageBox.Show(msg, "v2rayN", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                }
            });
            return msg;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("ExitCheck.CheckNodeSwitch", ex);
            return null;
        }
    }

    private static readonly System.Text.RegularExpressions.Regex PackageFolderRegex = new(
        @"^(?<name>.+?)_(?<ver>\d+(\.\d+){1,3})_(?<arch>[^_]*)_(?<res>[^_]*)_(?<pub>[a-z0-9]{13})$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// For a Microsoft Store (MSIX) app under ...\WindowsApps\Name_Version_Arch__PublisherId\..., returns
    /// "Name|PublisherId", which stays the same when the app updates itself into a new version folder.
    /// </summary>
    public static string? GetPackageKey(string? path)
    {
        if (path.IsNullOrEmpty())
        {
            return null;
        }
        var parts = path.Split('\\', '/');
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (!parts[i].Equals("WindowsApps", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var m = PackageFolderRegex.Match(parts[i + 1]);
            if (m.Success)
            {
                return $"{m.Groups["name"].Value}|{m.Groups["pub"].Value}".ToLowerInvariant();
            }
        }
        return null;
    }

    /// <summary>Returns the pids that belong to the given app (empty list = not running).</summary>
    public static List<int> FindAppProcesses(List<ProcEntry> snapshot, ExitCheckAppItem app, bool includeChildren)
    {
        var result = new List<int>();
        var mode = ResolveMode(app);
        var exeFile = GetExeFileName(app);
        var packageKey = mode is ModeFolder or ModeFullPath ? GetPackageKey(app.Path) : null;
        var folder = mode == ModeFolder && packageKey == null ? GetSafeFolder(app.Path) : null;
        if (exeFile.IsNullOrEmpty() && folder == null && packageKey == null)
        {
            return result;
        }

        var ownPid = Environment.ProcessId;
        var roots = new List<ProcEntry>();
        foreach (var p in snapshot)
        {
            if (p.Pid <= 4 || p.Pid == ownPid)
            {
                continue;
            }
            if (packageKey != null)
            {
                // Store app: any process of the same package, whatever version folder it runs from.
                var path = p.GetPath();
                if (path != null && GetPackageKey(path) == packageKey
                    && (mode == ModeFolder || string.Equals(p.ExeName, exeFile, StringComparison.OrdinalIgnoreCase)))
                {
                    roots.Add(p);
                }
                continue;
            }
            if (folder != null)
            {
                // Any program inside the app's folder (including versioned sub-folders) counts.
                var path = p.GetPath();
                if (path != null && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    roots.Add(p);
                }
                continue;
            }
            if (!string.Equals(p.ExeName, exeFile, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (mode == ModeFullPath)
            {
                var path = p.GetPath();
                // If the path cannot be read (e.g. an elevated process), count it as a match to stay on the safe side.
                if (path != null && !PathEquals(path, app.Path))
                {
                    continue;
                }
            }
            roots.Add(p);
        }

        var found = new Dictionary<int, ProcEntry>();
        foreach (var r in roots)
        {
            found[r.Pid] = r;
        }

        if (includeChildren && found.Count > 0)
        {
            var byParent = snapshot.Where(p => p.Pid > 4 && p.Pid != ownPid)
                                   .GroupBy(p => p.ParentPid)
                                   .ToDictionary(g => g.Key, g => g.ToList());
            var queue = new Queue<ProcEntry>(found.Values);
            while (queue.Count > 0)
            {
                var parent = queue.Dequeue();
                if (!byParent.TryGetValue(parent.Pid, out var kids))
                {
                    continue;
                }
                foreach (var kid in kids)
                {
                    if (found.ContainsKey(kid.Pid))
                    {
                        continue;
                    }
                    // A child must start after its parent; otherwise the parent pid was reused.
                    var pt = parent.GetCreateTime();
                    var kt = kid.GetCreateTime();
                    if (pt != null && kt != null && kt < pt)
                    {
                        continue;
                    }
                    found[kid.Pid] = kid;
                    queue.Enqueue(kid);
                }
            }
        }

        result.AddRange(found.Keys.OrderBy(k => k));
        return result;
    }

    public static string GetExeFileName(ExitCheckAppItem app)
    {
        var src = app.Path.IsNullOrEmpty() ? app.Name : app.Path;
        if (src.IsNullOrEmpty())
        {
            return string.Empty;
        }
        var file = Path.GetFileName(src.Trim().Trim('"'));
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            file += ".exe";
        }
        return file;
    }

    public static bool PathEquals(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a.Trim('"')), Path.GetFullPath(b.Trim('"')), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static List<ProcEntry> TakeSnapshot()
    {
        var list = new List<ProcEntry>();
        var snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == INVALID_HANDLE_VALUE)
        {
            return list;
        }
        try
        {
            var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            if (!Process32FirstW(snap, ref entry))
            {
                return list;
            }
            do
            {
                list.Add(new ProcEntry
                {
                    Pid = unchecked((int)entry.th32ProcessID),
                    ParentPid = unchecked((int)entry.th32ParentProcessID),
                    ExeName = entry.szExeFile ?? string.Empty,
                });
                entry.dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>();
            } while (Process32NextW(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
        return list;
    }

    /// <summary>Brings a visible top-level window of one of the pids to the foreground.</summary>
    public static bool ActivateAnyWindow(IReadOnlyCollection<int> pids)
    {
        if (pids.Count == 0)
        {
            return false;
        }
        var set = new HashSet<int>(pids);
        var target = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd) || GetWindow(hWnd, GW_OWNER) != IntPtr.Zero)
            {
                return true;
            }
            if (GetWindowTextLengthW(hWnd) == 0)
            {
                return true;
            }
            GetWindowThreadProcessId(hWnd, out var pid);
            if (set.Contains(unchecked((int)pid)))
            {
                target = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (target == IntPtr.Zero)
        {
            return false;
        }
        if (IsIconic(target))
        {
            ShowWindow(target, SW_RESTORE);
        }
        return SetForegroundWindow(target);
    }

    private static string? QueryPath(int pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, unchecked((uint)pid));
        if (h == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var sb = new StringBuilder(1024);
            var size = (uint)sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, (int)size) : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static long? QueryCreateTime(int pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, unchecked((uint)pid));
        if (h == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            return GetProcessTimes(h, out var creation, out _, out _, out _) ? creation : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    #region Win32

    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint GW_OWNER = 4;
    private const int SW_RESTORE = 9;
    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr hProcess, out long lpCreationTime, out long lpExitTime, out long lpKernelTime, out long lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    #endregion Win32
}
