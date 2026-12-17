using YtSaverWin.Core;

namespace YtSaverWin.Tests;

public class YouTubeUrlTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("http://m.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&feature=share")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?t=42")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://youtube.com/shorts/dQw4w9WgXcQ?feature=share")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLabc&index=2")]
    [InlineData("  https://www.youtube.com/watch?v=dQw4w9WgXcQ  ")]
    [InlineData("youtu.be/dQw4w9WgXcQ")]
    [InlineData("www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("この動画すごい https://youtu.be/dQw4w9WgXcQ 見て")]
    public void AcceptsYouTubeVideoUrls(string input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.True(r.IsValid, r.ErrorMessage);
        Assert.Equal("dQw4w9WgXcQ", r.VideoId);
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", r.NormalizedUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsEmpty(string? input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.False(r.IsValid);
        Assert.Equal(YouTubeUrl.EmptyMessage, r.ErrorMessage);
    }

    [Theory]
    [InlineData("https://vimeo.com/12345678")]
    [InlineData("https://www.nicovideo.jp/watch/sm9")]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com.evil.example/watch?v=dQw4w9WgXcQ")]
    public void RejectsNonYouTube(string input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.False(r.IsValid);
        Assert.Equal(YouTubeUrl.NotYouTubeMessage, r.ErrorMessage);
    }

    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLabcdefghijk")]
    [InlineData("https://www.youtube.com/watch?list=PLabcdefghijk")]
    public void RejectsPlaylistOnly(string input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.False(r.IsValid);
        Assert.Equal(YouTubeUrl.PlaylistMessage, r.ErrorMessage);
    }

    [Theory]
    [InlineData("https://www.youtube.com/")]
    [InlineData("https://www.youtube.com/watch?v=short")]
    [InlineData("https://www.youtube.com/@somechannel")]
    [InlineData("https://youtu.be/")]
    public void RejectsYouTubeWithoutVideoId(string input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.False(r.IsValid);
        Assert.Equal(YouTubeUrl.NoVideoIdMessage, r.ErrorMessage);
    }

    [Theory]
    [InlineData("ただの文字列")]
    [InlineData("ftp://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    public void RejectsNonUrl(string input)
    {
        var r = YouTubeUrl.Check(input);
        Assert.False(r.IsValid);
        Assert.Equal(YouTubeUrl.NotUrlMessage, r.ErrorMessage);
    }
}

public class MetadataParserTests
{
    private const string Sample = """
    {
      "id": "dQw4w9WgXcQ",
      "title": "テスト動画 & タイトル",
      "uploader": "アップローダー",
      "channel": "テストチャンネル",
      "duration": 213,
      "thumbnail": "https://i.ytimg.com/vi/dQw4w9WgXcQ/maxresdefault.jpg",
      "formats": [
        {"format_id": "251", "vcodec": "none", "acodec": "opus"},
        {"format_id": "160", "vcodec": "avc1.4d400c", "height": 144},
        {"format_id": "18", "vcodec": "avc1.42001E", "height": 360},
        {"format_id": "136", "vcodec": "avc1.4d401f", "height": 720},
        {"format_id": "137", "vcodec": "avc1.640028", "height": 1080},
        {"format_id": "248", "vcodec": "vp9", "height": 1080},
        {"format_id": "271", "vcodec": "vp9", "height": 1440},
        {"format_id": "315", "vcodec": "vp9", "height": 2160}
      ]
    }
    """;

    [Fact]
    public void ParsesBasicFields()
    {
        var m = MetadataParser.Parse(Sample);
        Assert.Equal("dQw4w9WgXcQ", m.Id);
        Assert.Equal("テスト動画 & タイトル", m.Title);
        Assert.Equal("テストチャンネル", m.Channel);
        Assert.Equal(213, m.DurationSeconds);
        Assert.Equal("03:33", m.DurationText);
        Assert.Equal("https://i.ytimg.com/vi/dQw4w9WgXcQ/maxresdefault.jpg", m.ThumbnailUrl);
    }

    [Fact]
    public void ListsHeightsDescendingWithoutDuplicates()
    {
        var m = MetadataParser.Parse(Sample);
        Assert.Equal(new[] { 2160, 1440, 1080, 720, 360, 144 }, m.AvailableHeights);
        Assert.Equal(2160, m.MaxHeight);
    }

    [Fact]
    public void FallsBackToUploaderAndThumbnails()
    {
        var json = """
        {"id":"x","title":"t","uploader":"アップローダー","thumbnails":[{"url":"https://a/small.jpg"},{"url":"https://a/big.jpg"}],"height":720}
        """;
        var m = MetadataParser.Parse(json);
        Assert.Equal("アップローダー", m.Channel);
        Assert.Equal("https://a/big.jpg", m.ThumbnailUrl);
        Assert.Equal(new[] { 720 }, m.AvailableHeights);
        Assert.Equal("--:--", m.DurationText);
    }

    [Fact]
    public void PrefersJpegThumbnailOverWebp()
    {
        var json = """
        {"id":"abc","thumbnail":"https://i.ytimg.com/vi_webp/abc/maxresdefault.webp",
         "thumbnails":[
           {"url":"https://i.ytimg.com/vi/abc/hqdefault.jpg","width":480,"height":360},
           {"url":"https://i.ytimg.com/vi/abc/maxresdefault.jpg","width":1280,"height":720},
           {"url":"https://i.ytimg.com/vi_webp/abc/maxresdefault.webp","width":1280,"height":720}]}
        """;
        Assert.Equal("https://i.ytimg.com/vi/abc/maxresdefault.jpg", MetadataParser.Parse(json).ThumbnailUrl);
    }

    [Fact]
    public void FallsBackToJpegWhenOnlyWebpThumbnailField()
    {
        var json = """{"id":"abc","thumbnail":"https://i.ytimg.com/vi_webp/abc/maxresdefault.webp"}""";
        Assert.Equal("https://i.ytimg.com/vi/abc/hqdefault.jpg", MetadataParser.Parse(json).ThumbnailUrl);
    }

    [Fact]
    public void UsesFirstEntryOfPlaylist()
    {
        var json = """{"_type":"playlist","entries":[{"id":"a","title":"first","duration":5}]}""";
        var m = MetadataParser.Parse(json);
        Assert.Equal("first", m.Title);
    }

    [Fact]
    public void SkipsLeadingNoise()
    {
        var m = MetadataParser.Parse("WARNING: something\n{\"id\":\"a\",\"title\":\"x\"}");
        Assert.Equal("x", m.Title);
    }

    [Fact]
    public void ThrowsWhenNoJson()
    {
        Assert.Throws<FormatException>(() => MetadataParser.Parse("ERROR: nope"));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(5, "00:05")]
    [InlineData(65, "01:05")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3723, "1:02:03")]
    [InlineData(36000, "10:00:00")]
    public void FormatsDuration(double seconds, string expected)
    {
        Assert.Equal(expected, MetadataParser.FormatDuration(seconds));
    }

    [Fact]
    public void FormatsUnknownDuration()
    {
        Assert.Equal("--:--", MetadataParser.FormatDuration(null));
    }
}

public class YtDlpArgumentsTests
{
    private const string Url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";

    [Fact]
    public void MetadataArgs()
    {
        var a = YtDlpArguments.Metadata(Url);
        Assert.Contains("--dump-single-json", a);
        Assert.Contains("--no-playlist", a);
        Assert.Contains("--no-warnings", a);
        Assert.Equal(Url, a[^1]);
        Assert.Equal("--", a[^2]);
    }

    [Fact]
    public void BestPrefersMp4H264Aac()
    {
        var f = YtDlpArguments.FormatSelector(VideoQuality.Best);
        Assert.StartsWith("bv*[ext=mp4][vcodec^=avc1]+ba[ext=m4a]", f);
        Assert.EndsWith("bv*+ba/b", f);
        Assert.DoesNotContain("height<=", f);
    }

    [Theory]
    [InlineData(VideoQuality.P1080, 1080)]
    [InlineData(VideoQuality.P720, 720)]
    [InlineData(VideoQuality.P480, 480)]
    public void LimitedQualityFiltersHeight(VideoQuality q, int h)
    {
        var f = YtDlpArguments.FormatSelector(q);
        Assert.StartsWith($"bv*[height<={h}][ext=mp4][vcodec^=avc1]+ba[ext=m4a]", f);
        Assert.Contains($"b[height<={h}][ext=mp4]", f);
        // 最後の保険: 指定以下がなければ一番低いものでも保存する
        Assert.EndsWith("bv*+ba/b", f);
    }

    [Fact]
    public void DownloadArgsContainRequiredOptions()
    {
        var a = YtDlpArguments.Download(Url, VideoQuality.P720, @"C:\Users\me\Downloads\YTDL", @"C:\app\tools").ToList();
        Assert.Contains("--no-playlist", a);
        Assert.Contains("--newline", a);
        Assert.Contains("--merge-output-format", a);
        Assert.Equal("mp4", a[a.IndexOf("--merge-output-format") + 1]);
        Assert.Contains("--windows-filenames", a);
        Assert.Equal(YtDlpArguments.FormatSelector(VideoQuality.P720), a[a.IndexOf("-f") + 1]);
        Assert.Equal(@"C:\app\tools", a[a.IndexOf("--ffmpeg-location") + 1]);
        Assert.Equal(@"C:\Users\me\Downloads\YTDL", a[a.IndexOf("-P") + 1]);
        Assert.Equal(YtDlpArguments.OutputTemplate, a[a.IndexOf("-o") + 1]);

        var templates = a.Select((v, i) => (v, i)).Where(x => x.v == "--progress-template").Select(x => a[x.i + 1]).ToList();
        Assert.Equal(2, templates.Count);
        Assert.Contains(YtDlpArguments.DownloadProgressTemplate, templates);
        Assert.Contains(YtDlpArguments.PostProcessProgressTemplate, templates);
        Assert.StartsWith("download:YTSAVER|", YtDlpArguments.DownloadProgressTemplate);

        Assert.Equal(Url, a[^1]);
        Assert.Equal("--", a[^2]);
    }

    [Fact]
    public void DownloadArgsOmitFfmpegLocationWhenMissing()
    {
        var a = YtDlpArguments.Download(Url, VideoQuality.Best, "out", null);
        Assert.DoesNotContain("--ffmpeg-location", a);
    }

    [Fact]
    public void JsRuntimeUsesBundledDenoOrNode()
    {
        Assert.Equal(new[] { "--js-runtimes", @"deno:C:\app\tools\deno.exe" }, YtDlpArguments.JsRuntimeArgs(@"C:\app\tools\deno.exe"));
        Assert.Equal(new[] { "--js-runtimes", "node" }, YtDlpArguments.JsRuntimeArgs(null));

        var m = YtDlpArguments.Metadata(Url, @"C:\tools\deno.exe").ToList();
        Assert.Equal(@"deno:C:\tools\deno.exe", m[m.IndexOf("--js-runtimes") + 1]);

        var d = YtDlpArguments.Download(Url, VideoQuality.Best, "out", null, @"C:\tools\deno.exe").ToList();
        Assert.Equal(@"deno:C:\tools\deno.exe", d[d.IndexOf("--js-runtimes") + 1]);
        var d2 = YtDlpArguments.Download(Url, VideoQuality.Best, "out", null).ToList();
        Assert.Equal("node", d2[d2.IndexOf("--js-runtimes") + 1]);
    }

    [Fact]
    public void UpdateAndVersionArgs()
    {
        Assert.Equal(new[] { "-U" }, YtDlpArguments.Update());
        Assert.Equal(new[] { "--version" }, YtDlpArguments.Version());
    }

    [Theory]
    [InlineData(VideoQuality.Best, "最高画質")]
    [InlineData(VideoQuality.P1080, "1080p")]
    [InlineData(VideoQuality.P720, "720p")]
    [InlineData(VideoQuality.P480, "480p")]
    public void QualityLabels(VideoQuality q, string label) => Assert.Equal(label, q.Label());
}

public class ProgressParserTests
{
    [Fact]
    public void ParsesTemplateDownloading()
    {
        var u = ProgressParser.Parse("YTSAVER|downloading|5242880|10485760|NA|1572864.5|3");
        Assert.NotNull(u);
        Assert.Equal(DownloadPhase.Downloading, u!.Phase);
        Assert.Equal(50.0, u.Percent!.Value, 3);
        Assert.Equal(1572864.5, u.SpeedBytesPerSec!.Value, 1);
        Assert.Equal(3, u.EtaSeconds);
        Assert.Equal("1.5 MiB/s", u.SpeedText);
        Assert.Equal("00:03", u.EtaText);
    }

    [Fact]
    public void UsesEstimateWhenTotalMissing()
    {
        var u = ProgressParser.Parse("YTSAVER|downloading|250|NA|1000|NA|NA");
        Assert.Equal(25.0, u!.Percent!.Value, 3);
        Assert.Null(u.SpeedBytesPerSec);
        Assert.Null(u.EtaSeconds);
        Assert.Equal("--", u.SpeedText);
        Assert.Equal("--:--", u.EtaText);
    }

    [Fact]
    public void FinishedStreamIs100Percent()
    {
        var u = ProgressParser.Parse("YTSAVER|finished|10485760|10485760|NA|2000000|0");
        Assert.Equal(DownloadPhase.FinishedStream, u!.Phase);
        Assert.Equal(100, u.Percent);
    }

    [Fact]
    public void PercentIsClamped()
    {
        var u = ProgressParser.Parse("YTSAVER|downloading|2000|1000|NA|1|1");
        Assert.Equal(100, u!.Percent);
    }

    [Theory]
    [InlineData("YTSAVERPP|started|Merger")]
    [InlineData("YTSAVERPP|processing|Merger")]
    [InlineData("YTSAVERPP|started|VideoRemuxer")]
    [InlineData("[Merger] Merging formats into \"C:\\dl\\video.mp4\"")]
    public void DetectsMerging(string line)
    {
        Assert.Equal(DownloadPhase.Merging, ProgressParser.Parse(line)!.Phase);
    }

    [Theory]
    [InlineData("YTSAVERPP|started|MoveFiles")]
    [InlineData("[FixupM4a] Correcting container of ...")]
    public void DetectsPostProcessing(string line)
    {
        Assert.Equal(DownloadPhase.PostProcessing, ProgressParser.Parse(line)!.Phase);
    }

    [Fact]
    public void ParsesDefaultProgressLine()
    {
        var u = ProgressParser.Parse("[download]  45.2% of   10.00MiB at    1.20MiB/s ETA 00:05");
        Assert.Equal(DownloadPhase.Downloading, u!.Phase);
        Assert.Equal(45.2, u.Percent!.Value, 3);
        Assert.Equal(1.2 * 1024 * 1024, u.SpeedBytesPerSec!.Value, 0);
        Assert.Equal(5, u.EtaSeconds);
    }

    [Fact]
    public void ParsesDefaultEtaWithHours()
    {
        var u = ProgressParser.Parse("[download]   1.0% of 2.00GiB at 500.00KiB/s ETA 01:02:03");
        Assert.Equal(3723, u!.EtaSeconds);
    }

    [Fact]
    public void DetectsError()
    {
        Assert.Equal(DownloadPhase.Error, ProgressParser.Parse("ERROR: [youtube] abc: Video unavailable")!.Phase);
    }

    [Theory]
    [InlineData("[youtube] Extracting URL: https://www.youtube.com/watch?v=x")]
    [InlineData("[info] dQw4w9WgXcQ: Downloading 1 format(s): 137+140")]
    [InlineData("")]
    [InlineData(null)]
    public void IgnoresOtherLines(string? line)
    {
        Assert.Null(ProgressParser.Parse(line));
    }

    [Theory]
    [InlineData(null, "--")]
    [InlineData(512.0, "512 B/s")]
    [InlineData(2048.0, "2 KiB/s")]
    [InlineData(3.5 * 1024 * 1024, "3.5 MiB/s")]
    public void FormatsSpeed(double? bps, string expected) => Assert.Equal(expected, ProgressParser.FormatSpeed(bps));

    [Theory]
    [InlineData(null, "--:--")]
    [InlineData(9.0, "00:09")]
    [InlineData(75.0, "01:15")]
    [InlineData(3675.0, "1:01:15")]
    public void FormatsEta(double? s, string expected) => Assert.Equal(expected, ProgressParser.FormatEta(s));

    [Fact]
    public void ExplainsCommonErrors()
    {
        Assert.Contains("非公開", ProgressParser.ExplainError("ERROR: [youtube] x: Private video"));
        Assert.Contains("視聴できません", ProgressParser.ExplainError("ERROR: [youtube] x: Video unavailable"));
        Assert.Contains("ffmpeg", ProgressParser.ExplainError("ERROR: You have requested merging of multiple formats but ffmpeg is not installed."));
        Assert.Contains("更新", ProgressParser.ExplainError("ERROR: [youtube] x: Sign in to confirm you’re not a bot."));
        Assert.Contains("boom", ProgressParser.ExplainError("WARNING: a\nERROR: boom"));
        Assert.Contains("ログ", ProgressParser.ExplainError(""));
    }
}

public class PathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ytsaverwin-tests-" + Guid.NewGuid().ToString("N"));

    public PathTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Touch(params string[] parts)
    {
        var p = Path.Combine(new[] { _root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "");
        return p;
    }

    [Fact]
    public void PrefersBundledTools()
    {
        var app = Path.Combine(_root, "app");
        var local = Path.Combine(_root, "local");
        var pathDir = Path.Combine(_root, "bin");
        var bundled = Touch("app", "tools", "yt-dlp.exe");
        Touch("local", "YtSaverWin", "tools", "yt-dlp.exe");
        Touch("bin", "yt-dlp.exe");

        var r = ToolLocator.Find("yt-dlp.exe", app, local, pathDir);
        Assert.Equal(bundled, r.Path);
        Assert.Equal(ToolSource.Bundled, r.Source);
    }

    [Fact]
    public void FallsBackToLocalAppDataThenPath()
    {
        var app = Path.Combine(_root, "app");
        var local = Path.Combine(_root, "local");
        var pathDir = Path.Combine(_root, "bin");
        var inLocal = Touch("local", "YtSaverWin", "tools", "ffmpeg.exe");
        var inPath = Touch("bin", "ffmpeg.exe");

        var r = ToolLocator.Find("ffmpeg.exe", app, local, string.Join(Path.PathSeparator, Path.Combine(_root, "nope"), pathDir));
        Assert.Equal(inLocal, r.Path);
        Assert.Equal(ToolSource.LocalAppData, r.Source);

        File.Delete(inLocal);
        r = ToolLocator.Find("ffmpeg.exe", app, local, string.Join(Path.PathSeparator, Path.Combine(_root, "nope"), pathDir));
        Assert.Equal(inPath, r.Path);
        Assert.Equal(ToolSource.Path, r.Source);
    }

    [Fact]
    public void FindsToolBesideExe()
    {
        var app = Path.Combine(_root, "app");
        var beside = Touch("app", "yt-dlp.exe");
        var r = ToolLocator.Find("yt-dlp.exe", app, null, null);
        Assert.Equal(beside, r.Path);
    }

    [Fact]
    public void NotFound()
    {
        var r = ToolLocator.Find("yt-dlp.exe", Path.Combine(_root, "app"), Path.Combine(_root, "local"), "");
        Assert.False(r.Found);
        Assert.Equal(ToolSource.NotFound, r.Source);
        Assert.Null(ToolLocator.FfmpegLocationArgument(r));
    }

    [Fact]
    public void FfmpegLocationIsDirectory()
    {
        var f = Touch("app", "tools", "ffmpeg.exe");
        var r = ToolLocator.Find("ffmpeg.exe", Path.Combine(_root, "app"), null, null);
        Assert.Equal(Path.GetDirectoryName(f), ToolLocator.FfmpegLocationArgument(r));
    }

    [Fact]
    public void InstallDirectoryPrefersWritableBundled()
    {
        var app = Path.Combine(_root, "app");
        var local = Path.Combine(_root, "local");
        Assert.Equal(Path.Combine(app, "tools"), ToolLocator.ChooseInstallDirectory(app, local, _ => true));
        Assert.Equal(Path.Combine(local, "YtSaverWin", "tools"), ToolLocator.ChooseInstallDirectory(app, local, _ => false));
    }

    [Fact]
    public void DefaultSaveDirectory()
    {
        var profile = Path.Combine(_root, "Users", "me");
        Assert.Equal(Path.Combine(profile, "Downloads", "YTDL"), SavePaths.DefaultSaveDirectory(profile));
        Assert.Equal(Path.Combine(profile, "Downloads", "YTDL"), SavePaths.ResolveSaveDirectory("  ", profile));
        Assert.Equal(Path.Combine(profile, "Downloads", "YTDL"), SavePaths.ResolveSaveDirectory(null, profile));
        var custom = Path.Combine(_root, "Videos");
        Assert.Equal(custom, SavePaths.ResolveSaveDirectory(custom, profile));
    }

    [Fact]
    public void EnsureDirectoryCreates()
    {
        var dir = Path.Combine(_root, "Downloads", "YTDL");
        Assert.Null(SavePaths.EnsureDirectory(dir));
        Assert.True(Directory.Exists(dir));
        Assert.Null(SavePaths.EnsureDirectory(dir)); // すでにあっても OK
    }

    [Theory]
    [InlineData("普通のタイトル", "普通のタイトル")]
    [InlineData("a/b\\c:d*e?f\"g<h>i|j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("  ends with dots... ", "ends with dots")]
    [InlineData("", "video")]
    [InlineData("CON", "_CON")]
    [InlineData("tab	here", "tab_here")]
    public void SanitizesFileNames(string input, string expected)
    {
        Assert.Equal(expected, SavePaths.SanitizeFileName(input));
    }

    [Fact]
    public void SanitizesLongNames()
    {
        var s = SavePaths.SanitizeFileName(new string('あ', 300));
        Assert.Equal(150, s.Length);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var path = AppSettings.SettingsPath(Path.Combine(_root, "local"));
        var s = new AppSettings { SaveDirectory = Path.Combine(_root, "保存先"), Quality = "P720" };
        s.Save(path);
        Assert.True(File.Exists(path));
        var loaded = AppSettings.Load(path);
        Assert.Equal(s.SaveDirectory, loaded.SaveDirectory);
        Assert.Equal(VideoQuality.P720, loaded.GetQuality());
    }

    [Fact]
    public void SettingsMissingOrBrokenReturnsDefaults()
    {
        var path = Path.Combine(_root, "missing.json");
        Assert.Null(AppSettings.Load(path).SaveDirectory);
        Assert.Equal(VideoQuality.Best, AppSettings.Load(path).GetQuality());
        File.WriteAllText(path, "{ broken");
        Assert.Equal(VideoQuality.Best, AppSettings.Load(path).GetQuality());
    }
}
