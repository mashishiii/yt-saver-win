namespace YtSaverWin.Core;

/// <summary>yt-dlp に渡す引数を組み立てる。</summary>
public static class YtDlpArguments
{
    /// <summary>進捗行の目印。ProgressParser がこれを見て解析する。</summary>
    public const string ProgressPrefix = "YTSAVER|";
    public const string PostProcessPrefix = "YTSAVERPP|";

    public const string DownloadProgressTemplate =
        "download:YTSAVER|%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s";

    public const string PostProcessProgressTemplate =
        "postprocess:YTSAVERPP|%(progress.status)s|%(progress.postprocessor)s";

    /// <summary>出力ファイル名。「タイトル [ID] [高さp].mp4」</summary>
    public const string OutputTemplate = "%(title).150B [%(id)s] [%(height)sp].%(ext)s";

    /// <summary>
    /// YouTube の JS チャレンジを解くためのランタイム指定。denoPath があればそれを使い、
    /// なければ PC にある Node（22 以上）も使えるようにする。
    /// </summary>
    public static IReadOnlyList<string> JsRuntimeArgs(string? denoPath)
    {
        if (!string.IsNullOrWhiteSpace(denoPath)) return new[] { "--js-runtimes", "deno:" + denoPath };
        return new[] { "--js-runtimes", "node" };
    }

    public static IReadOnlyList<string> Metadata(string url, string? denoPath = null)
    {
        var args = new List<string> { "--dump-single-json", "--no-playlist", "--no-warnings", "--encoding", "utf-8" };
        args.AddRange(JsRuntimeArgs(denoPath));
        args.Add("--");
        args.Add(url);
        return args;
    }

    /// <summary>
    /// 画質ごとの形式指定。Windows Media Player やエクスプローラーで再生しやすいよう、
    /// MP4（H.264 + AAC）を優先し、なければ bestvideo + bestaudio を MP4 にまとめる。
    /// </summary>
    public static string FormatSelector(VideoQuality quality)
    {
        var h = quality.MaxHeight();
        if (h is null)
        {
            return "bv*[ext=mp4][vcodec^=avc1]+ba[ext=m4a]/bv*[ext=mp4]+ba[ext=m4a]/b[ext=mp4]/bv*+ba/b";
        }
        return $"bv*[height<={h}][ext=mp4][vcodec^=avc1]+ba[ext=m4a]/" +
               $"bv*[height<={h}][ext=mp4]+ba[ext=m4a]/" +
               $"b[height<={h}][ext=mp4]/" +
               $"bv*[height<={h}]+ba/b[height<={h}]/" +
               "bv*+ba/b";
    }

    public static IReadOnlyList<string> Download(
        string url,
        VideoQuality quality,
        string outputDirectory,
        string? ffmpegLocation,
        string? denoPath = null)
    {
        var args = new List<string>
        {
            "--no-playlist",
            "--newline",
            "--progress",
            "--progress-delta", "0.5",
            "--progress-template", DownloadProgressTemplate,
            "--progress-template", PostProcessProgressTemplate,
            "--encoding", "utf-8",
            "-f", FormatSelector(quality),
            "--merge-output-format", "mp4",
            "--remux-video", "mp4",
            "--windows-filenames",
            "-P", outputDirectory,
            "-o", OutputTemplate,
            "--no-mtime",
        };
        if (!string.IsNullOrWhiteSpace(ffmpegLocation))
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegLocation);
        }
        args.AddRange(JsRuntimeArgs(denoPath));
        args.Add("--");
        args.Add(url);
        return args;
    }

    public static IReadOnlyList<string> Version() => new[] { "--version" };

    public static IReadOnlyList<string> Update() => new[] { "-U" };
}
