namespace ServiceLib.Common;

/// <summary>
/// Markers and texts for this customized build of v2rayN (based on 2dust/v2rayN, GPL-3.0).
/// The v2rayN program itself is not updated from the official repository in this build;
/// core and rule-file updates keep working as usual.
/// </summary>
public static class CustomBuild
{
    public const bool Enabled = true;

    /// <summary>Tun mode is always on and cannot be turned off.</summary>
    public const bool AlwaysOnTun = true;

    public static string TunLockedNote => T("定制版：Tun 始终开启，不能关闭", "Custom build: Tun is always on and can't be turned off");

    public static bool IsZh
    {
        get
        {
            var lang = ConfigTextHandler.Config?.UiItem?.CurrentLanguage ?? string.Empty;
            if (lang.Length > 0)
            {
                return lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
            return System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static string T(string zh, string en) => IsZh ? zh : en;

    /// <summary>
    /// Set by the Windows app. Returns a message when switching to another node is not allowed right now
    /// (exit check: a protected app is still running), otherwise null.
    /// </summary>
    public static Func<string?>? NodeSwitchGuard { get; set; }

    public static string SelfUpdateNote => T("定制版，不在此更新 v2rayN 本身（核心和规则文件照常更新）",
        "Custom build: v2rayN itself is not updated here (cores and rule files still update)");
}
