namespace YtSaverWin.Core;

/// <summary>保存する画質。</summary>
public enum VideoQuality
{
    /// <summary>最高画質（Best MP4）</summary>
    Best,
    P1080,
    P720,
    P480,
}

public static class VideoQualityExtensions
{
    public static string Label(this VideoQuality q) => q switch
    {
        VideoQuality.Best => "最高画質",
        VideoQuality.P1080 => "1080p",
        VideoQuality.P720 => "720p",
        VideoQuality.P480 => "480p",
        _ => q.ToString(),
    };

    /// <summary>上限の高さ。最高画質は null。</summary>
    public static int? MaxHeight(this VideoQuality q) => q switch
    {
        VideoQuality.P1080 => 1080,
        VideoQuality.P720 => 720,
        VideoQuality.P480 => 480,
        _ => null,
    };
}
