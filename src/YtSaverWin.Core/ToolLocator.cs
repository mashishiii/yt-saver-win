namespace YtSaverWin.Core;

public enum ToolSource { Bundled, LocalAppData, Path, NotFound }

public sealed record ToolLocation(string? Path, ToolSource Source)
{
    public bool Found => Path is not null;
}

/// <summary>
/// yt-dlp.exe / ffmpeg.exe / deno.exe の場所を探す。
/// 順番: exe の隣の tools → %LOCALAPPDATA%\YtSaverWin\tools → PATH。
/// </summary>
public static class ToolLocator
{
    public const string YtDlpExe = "yt-dlp.exe";
    public const string FfmpegExe = "ffmpeg.exe";
    public const string DenoExe = "deno.exe";
    public const string AppFolderName = "YtSaverWin";

    public static string BundledToolsDirectory(string appDirectory) => Path.Combine(appDirectory, "tools");

    public static string LocalAppDataDirectory(string localAppData) => Path.Combine(localAppData, AppFolderName);

    public static string LocalAppDataToolsDirectory(string localAppData) =>
        Path.Combine(LocalAppDataDirectory(localAppData), "tools");

    public static ToolLocation Find(
        string exeName,
        string appDirectory,
        string? localAppData,
        string? pathEnvironment,
        Func<string, bool>? fileExists = null)
    {
        var exists = fileExists ?? File.Exists;

        var bundled = Path.Combine(BundledToolsDirectory(appDirectory), exeName);
        if (exists(bundled)) return new ToolLocation(bundled, ToolSource.Bundled);

        // tools フォルダなしで exe の隣に直接置いた場合も拾う
        var beside = Path.Combine(appDirectory, exeName);
        if (exists(beside)) return new ToolLocation(beside, ToolSource.Bundled);

        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            var local = Path.Combine(LocalAppDataToolsDirectory(localAppData), exeName);
            if (exists(local)) return new ToolLocation(local, ToolSource.LocalAppData);
        }

        if (!string.IsNullOrWhiteSpace(pathEnvironment))
        {
            foreach (var dir in pathEnvironment.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var d = dir.Trim().Trim('"');
                if (d.Length == 0) continue;
                string candidate;
                try { candidate = Path.Combine(d, exeName); }
                catch (ArgumentException) { continue; }
                if (exists(candidate)) return new ToolLocation(candidate, ToolSource.Path);
            }
        }

        return new ToolLocation(null, ToolSource.NotFound);
    }

    /// <summary>
    /// yt-dlp.exe を新しく置く場所。exe の隣の tools に書ければそこ、無理なら %LOCALAPPDATA%\YtSaverWin\tools。
    /// </summary>
    public static string ChooseInstallDirectory(string appDirectory, string localAppData, Func<string, bool>? isWritable = null)
    {
        var writable = isWritable ?? IsDirectoryWritable;
        var bundled = BundledToolsDirectory(appDirectory);
        return writable(bundled) ? bundled : LocalAppDataToolsDirectory(localAppData);
    }

    public static bool IsDirectoryWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>--ffmpeg-location に渡す値（ffmpeg.exe のあるフォルダ）。</summary>
    public static string? FfmpegLocationArgument(ToolLocation ffmpeg) =>
        ffmpeg.Path is null ? null : (Path.GetDirectoryName(ffmpeg.Path) ?? ffmpeg.Path);
}
