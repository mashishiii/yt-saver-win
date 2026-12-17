using System.Globalization;
using System.Text.Json;

namespace YtSaverWin.Core;

/// <summary>yt-dlp の --dump-single-json から取り出した動画情報。</summary>
public sealed record VideoMetadata(
    string Id,
    string Title,
    string Channel,
    double? DurationSeconds,
    string DurationText,
    string? ThumbnailUrl,
    IReadOnlyList<int> AvailableHeights)
{
    public int? MaxHeight => AvailableHeights.Count > 0 ? AvailableHeights[0] : null;
}

public static class MetadataParser
{
    public static VideoMetadata Parse(string json)
    {
        // 念のため、JSON の前に余計な行があれば最初の '{' から読む
        var start = json.IndexOf('{');
        if (start < 0) throw new FormatException("動画情報の JSON が見つかりませんでした。");
        using var doc = JsonDocument.Parse(json[start..]);
        var root = doc.RootElement;

        // プレイリストが返ってきた場合は最初の項目を使う
        if (root.TryGetProperty("_type", out var type) && type.ValueKind == JsonValueKind.String &&
            type.GetString() == "playlist" &&
            root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array &&
            entries.GetArrayLength() > 0)
        {
            root = entries[0];
        }

        var id = GetString(root, "id") ?? string.Empty;
        var title = GetString(root, "title") ?? GetString(root, "fulltitle") ?? "(タイトルなし)";
        var channel = GetString(root, "channel") ?? GetString(root, "uploader") ?? GetString(root, "uploader_id") ?? "(チャンネル不明)";

        double? duration = null;
        if (root.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetDouble(out var dv))
            duration = dv;

        var thumb = PickThumbnail(root);

        var heights = new SortedSet<int>();
        if (root.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in formats.EnumerateArray())
            {
                var vcodec = GetString(f, "vcodec");
                if (vcodec == "none") continue; // 音声のみ
                if (f.TryGetProperty("height", out var hEl) && hEl.ValueKind == JsonValueKind.Number &&
                    hEl.TryGetInt32(out var h) && h > 0)
                {
                    heights.Add(h);
                }
            }
        }
        if (heights.Count == 0 &&
            root.TryGetProperty("height", out var rh) && rh.ValueKind == JsonValueKind.Number &&
            rh.TryGetInt32(out var rhv) && rhv > 0)
        {
            heights.Add(rhv);
        }

        return new VideoMetadata(
            id,
            title,
            channel,
            duration,
            FormatDuration(duration),
            thumb,
            heights.Reverse().ToList());
    }

    /// <summary>
    /// サムネイル URL を選ぶ。WPF は WebP を表示できない環境があるので、JPEG/PNG を優先し、
    /// その中でいちばん大きいものを選ぶ。なければ thumbnail フィールドを使う。
    /// </summary>
    private static string? PickThumbnail(JsonElement root)
    {
        string? best = null;
        long bestArea = -1;
        if (root.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in thumbs.EnumerateArray())
            {
                var u = GetString(t, "url");
                if (string.IsNullOrEmpty(u)) continue;
                var path = u.Split('?')[0];
                var isRaster = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
                if (!isRaster) continue;
                long area = 0;
                if (t.TryGetProperty("width", out var w) && w.ValueKind == JsonValueKind.Number &&
                    t.TryGetProperty("height", out var h) && h.ValueKind == JsonValueKind.Number)
                    area = (long)w.GetDouble() * (long)h.GetDouble();
                if (area >= bestArea) // 後ろほど大きいことが多いので同点は後ろを採用
                {
                    bestArea = area;
                    best = u;
                }
            }
        }
        if (best is not null) return best;

        var fallback = GetString(root, "thumbnail");
        if (fallback is not null && fallback.Contains(".webp", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(GetString(root, "id")))
        {
            return "https://i.ytimg.com/vi/" + GetString(root, "id") + "/hqdefault.jpg";
        }
        return fallback;
    }

    /// <summary>秒を mm:ss または hh:mm:ss にする。不明なら "--:--"。</summary>
    public static string FormatDuration(double? seconds)
    {
        if (seconds is null || double.IsNaN(seconds.Value) || seconds < 0) return "--:--";
        var t = TimeSpan.FromSeconds(Math.Round(seconds.Value));
        return t.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", t.Minutes, t.Seconds);
    }

    private static string? GetString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}
