namespace ServiceLib.Common;

/// <summary>
/// Markers and texts for this customized build of v2rayN (based on 2dust/v2rayN, GPL-3.0).
/// The v2rayN program itself is not updated from the official repository in this build;
/// core and rule-file updates keep working as usual.
/// </summary>
public static class CustomBuild
{
    public const bool Enabled = true;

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

    public static string SelfUpdateNote => T("定制版，不在此更新 v2rayN 本身（核心和规则文件照常更新）",
        "Custom build: v2rayN itself is not updated here (cores and rule files still update)");
}
