using System.Globalization;

namespace YtSaverWin.Core;

public enum DownloadPhase
{
    Unknown,
    Downloading,
    FinishedStream,
    Merging,
    PostProcessing,
    Finished,
    Error,
}

/// <summary>yt-dlp の出力 1 行を解析した結果。</summary>
public sealed record ProgressUpdate(
    DownloadPhase Phase,
    double? Percent,
    double? SpeedBytesPerSec,
    double? EtaSeconds,
    string RawLine)
{
    public string SpeedText => ProgressParser.FormatSpeed(SpeedBytesPerSec);
    public string EtaText => ProgressParser.FormatEta(EtaSeconds);
}

public static class ProgressParser
{
    /// <summary>解析できない行は null。</summary>
    public static ProgressUpdate? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var s = line.Trim();

        if (s.StartsWith(YtDlpArguments.PostProcessPrefix, StringComparison.Ordinal))
        {
            var parts = s.Split('|');
            var status = parts.Length > 1 ? parts[1] : "";
            var pp = parts.Length > 2 ? parts[2] : "";
            var merging = pp.Contains("Merger", StringComparison.OrdinalIgnoreCase) ||
                          pp.Contains("Remux", StringComparison.OrdinalIgnoreCase);
            var phase = status == "finished" && !merging ? DownloadPhase.PostProcessing
                : merging ? DownloadPhase.Merging
                : DownloadPhase.PostProcessing;
            return new ProgressUpdate(phase, null, null, null, s);
        }

        if (s.StartsWith(YtDlpArguments.ProgressPrefix, StringComparison.Ordinal))
        {
            // YTSAVER|status|downloaded|total|estimate|speed|eta
            var p = s.Split('|');
            string At(int i) => p.Length > i ? p[i].Trim() : "";
            var status = At(1);
            var downloaded = Num(At(2));
            var total = Num(At(3)) ?? Num(At(4));
            var speed = Num(At(5));
            var eta = Num(At(6));
            double? pct = null;
            if (downloaded is not null && total is > 0)
                pct = Math.Clamp(downloaded.Value / total.Value * 100.0, 0, 100);
            var phase = status switch
            {
                "finished" => DownloadPhase.FinishedStream,
                "downloading" => DownloadPhase.Downloading,
                "error" => DownloadPhase.Error,
                _ => DownloadPhase.Downloading,
            };
            if (phase == DownloadPhase.FinishedStream) pct = 100;
            return new ProgressUpdate(phase, pct, speed, eta, s);
        }

        if (s.StartsWith("[Merger]", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Merging formats", StringComparison.OrdinalIgnoreCase))
            return new ProgressUpdate(DownloadPhase.Merging, null, null, null, s);

        if (s.StartsWith("[VideoRemuxer]", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("[VideoConvertor]", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("[Fixup", StringComparison.OrdinalIgnoreCase))
            return new ProgressUpdate(DownloadPhase.PostProcessing, null, null, null, s);

        if (s.StartsWith("ERROR:", StringComparison.Ordinal))
            return new ProgressUpdate(DownloadPhase.Error, null, null, null, s);

        // 既定の進捗表示 "[download]  45.2% of 10.00MiB at 1.20MiB/s ETA 00:05" にも一応対応
        if (s.StartsWith("[download]", StringComparison.Ordinal))
        {
            var pctMatch = System.Text.RegularExpressions.Regex.Match(s, @"(\d+(?:\.\d+)?)%");
            if (pctMatch.Success && double.TryParse(pctMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            {
                double? speed = null;
                var sm = System.Text.RegularExpressions.Regex.Match(s, @"at\s+([\d.]+)\s*([KMGT]?i?B)/s");
                if (sm.Success) speed = ParseSize(sm.Groups[1].Value, sm.Groups[2].Value);
                double? eta = null;
                var em = System.Text.RegularExpressions.Regex.Match(s, @"ETA\s+(\d+):(\d+)(?::(\d+))?");
                if (em.Success)
                {
                    var a = int.Parse(em.Groups[1].Value, CultureInfo.InvariantCulture);
                    var b = int.Parse(em.Groups[2].Value, CultureInfo.InvariantCulture);
                    eta = em.Groups[3].Success ? a * 3600 + b * 60 + int.Parse(em.Groups[3].Value, CultureInfo.InvariantCulture) : a * 60 + b;
                }
                return new ProgressUpdate(pct >= 100 ? DownloadPhase.FinishedStream : DownloadPhase.Downloading, pct, speed, eta, s);
            }
        }

        return null;
    }

    private static double? Num(string s)
    {
        if (string.IsNullOrEmpty(s) || s is "NA" or "None" or "Unknown" or "N/A") return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) ? v : null;
    }

    private static double? ParseSize(string num, string unit)
    {
        if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        var mult = unit switch
        {
            "KiB" or "KB" => 1024d,
            "MiB" or "MB" => 1024d * 1024,
            "GiB" or "GB" => 1024d * 1024 * 1024,
            "TiB" => 1024d * 1024 * 1024 * 1024,
            _ => 1d,
        };
        return v * mult;
    }

    public static string FormatSpeed(double? bytesPerSec)
    {
        if (bytesPerSec is null || bytesPerSec < 0) return "--";
        var v = bytesPerSec.Value;
        if (v >= 1024 * 1024) return (v / (1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture) + " MiB/s";
        if (v >= 1024) return (v / 1024).ToString("0", CultureInfo.InvariantCulture) + " KiB/s";
        return v.ToString("0", CultureInfo.InvariantCulture) + " B/s";
    }

    public static string FormatEta(double? seconds)
    {
        if (seconds is null || seconds < 0 || double.IsInfinity(seconds.Value)) return "--:--";
        return MetadataParser.FormatDuration(seconds);
    }

    /// <summary>yt-dlp のエラー行を、よくある原因ごとに日本語の説明にする。</summary>
    public static string ExplainError(string? stderrOrLog)
    {
        var s = stderrOrLog ?? string.Empty;
        if (s.Contains("JavaScript runtime", StringComparison.OrdinalIgnoreCase) &&
            s.Contains("403", StringComparison.Ordinal))
            return "YouTube 側の確認処理に失敗しました。tools フォルダに deno.exe があるか確認し、yt-dlp を更新してからもう一度試してください。";
        if (s.Contains("HTTP Error 403", StringComparison.OrdinalIgnoreCase))
            return "YouTube にダウンロードを拒否されました（403）。yt-dlp を更新してから、もう一度試してください。";
        if (s.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("not a bot", StringComparison.OrdinalIgnoreCase))
            return "YouTube 側で確認（ボット判定）が求められました。yt-dlp を更新してから、もう一度試してください。";
        if (s.Contains("Private video", StringComparison.OrdinalIgnoreCase))
            return "この動画は非公開です。";
        if (s.Contains("Video unavailable", StringComparison.OrdinalIgnoreCase))
            return "この動画は視聴できません（削除・地域制限などの可能性）。";
        if (s.Contains("members-only", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Join this channel", StringComparison.OrdinalIgnoreCase))
            return "この動画はメンバー限定です。";
        if (s.Contains("ffmpeg", StringComparison.OrdinalIgnoreCase) &&
            s.Contains("not installed", StringComparison.OrdinalIgnoreCase))
            return "ffmpeg が見つかりません。tools フォルダに ffmpeg.exe があるか確認してください。";
        if (s.Contains("Requested format is not available", StringComparison.OrdinalIgnoreCase))
            return "選んだ画質の形式が見つかりませんでした。別の画質を試してください。";
        if (s.Contains("Unable to download", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("getaddrinfo", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("urlopen error", StringComparison.OrdinalIgnoreCase))
            return "通信に失敗しました。インターネット接続を確認してください。";
        var errLine = s.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR:", StringComparison.Ordinal));
        return errLine is null ? "ダウンロードに失敗しました。ログを確認してください。" : "ダウンロードに失敗しました: " + errLine[6..].Trim();
    }
}
