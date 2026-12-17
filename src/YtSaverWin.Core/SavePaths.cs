using System.Text;

namespace YtSaverWin.Core;

/// <summary>保存先フォルダとファイル名の扱い。</summary>
public static class SavePaths
{
    public const string DefaultSubFolder = "YTDL";

    /// <summary>既定の保存先: %USERPROFILE%\Downloads\YTDL</summary>
    public static string DefaultSaveDirectory(string userProfile) =>
        Path.Combine(userProfile, "Downloads", DefaultSubFolder);

    /// <summary>設定値が空なら既定の保存先を返す。</summary>
    public static string ResolveSaveDirectory(string? configured, string userProfile)
    {
        var dir = configured?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(dir)) return DefaultSaveDirectory(userProfile);
        if (dir.StartsWith("~", StringComparison.Ordinal))
            dir = Path.Combine(userProfile, dir[1..].TrimStart('\\', '/'));
        return dir;
    }

    /// <summary>フォルダがなければ作る。作れたら null、失敗したらエラーメッセージ。</summary>
    public static string? EnsureDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "保存先フォルダを作れませんでした: " + ex.Message;
        }
    }

    private static readonly char[] InvalidChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Windows で使えない文字を置き換えて、安全なファイル名にする。</summary>
    public static string SanitizeFileName(string? name, int maxLength = 150)
    {
        var sb = new StringBuilder();
        foreach (var c in name ?? string.Empty)
        {
            if (c < 32 || Array.IndexOf(InvalidChars, c) >= 0) sb.Append('_');
            else sb.Append(c);
        }
        var s = sb.ToString().Trim().TrimEnd('.', ' ');
        if (s.Length > maxLength) s = s[..maxLength].TrimEnd('.', ' ');
        if (s.Length == 0) return "video";
        var stem = s.Split('.')[0];
        if (ReservedNames.Contains(stem)) s = "_" + s;
        return s;
    }
}
