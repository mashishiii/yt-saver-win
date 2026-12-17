using System.Text.RegularExpressions;

namespace YtSaverWin.Core;

/// <summary>URL の判定結果。</summary>
public sealed record UrlCheckResult(bool IsValid, string? NormalizedUrl, string? VideoId, string? ErrorMessage)
{
    public static UrlCheckResult Ok(string url, string id) => new(true, url, id, null);
    public static UrlCheckResult Fail(string message) => new(false, null, null, message);
}

/// <summary>YouTube の URL を判定し、https://www.youtube.com/watch?v=ID の形にそろえる。</summary>
public static partial class YouTubeUrl
{
    public const string EmptyMessage = "URL を入力してください。";
    public const string NotUrlMessage = "URL の形式になっていません。YouTube の動画 URL を貼り付けてください。";
    public const string NotYouTubeMessage = "YouTube 以外の URL には対応していません（v0.1 は YouTube のみ）。";
    public const string PlaylistMessage = "プレイリストのまとめて保存は v0.1 では未対応です。動画 1 本の URL を貼り付けてください。";
    public const string NoVideoIdMessage = "YouTube の動画 URL ではないようです（動画 ID が見つかりません）。";

    private static readonly HashSet<string> YouTubeHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com",
        "youtube-nocookie.com", "www.youtube-nocookie.com",
    };

    private static readonly HashSet<string> ShortHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtu.be", "www.youtu.be",
    };

    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9+.-]*://\S+")]
    private static partial Regex UrlInTextRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdRegex();

    /// <summary>入力（前後の空白や、共有テキストに混ざった文字があってもよい）を判定する。</summary>
    public static UrlCheckResult Check(string? input)
    {
        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0) return UrlCheckResult.Fail(EmptyMessage);

        // 共有テキストのように URL の前後に文字がある場合は、最初の URL を取り出す
        var m = UrlInTextRegex().Match(text);
        if (m.Success) text = m.Value;
        text = text.TrimEnd(')', '）', ']', '」', '。', '、', ',', '.', '>', '"', '\'');

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            // "youtu.be/xxxx" のようにスキームがない場合
            if (LooksLikeHostPath(text)) text = "https://" + text;
            else return UrlCheckResult.Fail(NotUrlMessage);
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return UrlCheckResult.Fail(NotUrlMessage);
        }

        var host = uri.Host;
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var query = ParseQuery(uri.Query);

        if (ShortHosts.Contains(host))
        {
            if (segments.Length >= 1 && IsVideoId(segments[0])) return Normalized(segments[0]);
            return UrlCheckResult.Fail(NoVideoIdMessage);
        }

        if (!YouTubeHosts.Contains(host)) return UrlCheckResult.Fail(NotYouTubeMessage);

        if (segments.Length == 0)
            return UrlCheckResult.Fail(query.ContainsKey("list") ? PlaylistMessage : NoVideoIdMessage);

        var first = segments[0].ToLowerInvariant();
        switch (first)
        {
            case "watch":
                if (query.TryGetValue("v", out var v) && IsVideoId(v)) return Normalized(v);
                if (query.ContainsKey("list")) return UrlCheckResult.Fail(PlaylistMessage);
                return UrlCheckResult.Fail(NoVideoIdMessage);

            case "shorts":
            case "live":
            case "embed":
            case "v":
                if (segments.Length >= 2 && IsVideoId(segments[1])) return Normalized(segments[1]);
                return UrlCheckResult.Fail(NoVideoIdMessage);

            case "playlist":
                return UrlCheckResult.Fail(PlaylistMessage);

            default:
                return UrlCheckResult.Fail(NoVideoIdMessage);
        }
    }

    private static UrlCheckResult Normalized(string id) =>
        UrlCheckResult.Ok("https://www.youtube.com/watch?v=" + id, id);

    private static bool IsVideoId(string s) => VideoIdRegex().IsMatch(s);

    private static bool LooksLikeHostPath(string text)
    {
        var slash = text.IndexOf('/');
        if (slash <= 0) return false;
        var host = text[..slash];
        return YouTubeHosts.Contains(host) || ShortHosts.Contains(host) || host.Contains('.');
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = eq < 0 ? part : part[..eq];
            var val = eq < 0 ? string.Empty : part[(eq + 1)..];
            key = Uri.UnescapeDataString(key);
            if (!dict.ContainsKey(key)) dict[key] = Uri.UnescapeDataString(val);
        }
        return dict;
    }
}
