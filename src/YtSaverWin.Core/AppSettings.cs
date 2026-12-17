using System.Text.Json;
using System.Text.Json.Serialization;

namespace YtSaverWin.Core;

/// <summary>%LOCALAPPDATA%\YtSaverWin\settings.json に保存する設定。</summary>
public sealed class AppSettings
{
    [JsonPropertyName("saveDirectory")]
    public string? SaveDirectory { get; set; }

    [JsonPropertyName("quality")]
    public string? Quality { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string SettingsPath(string localAppData) =>
        Path.Combine(ToolLocator.LocalAppDataDirectory(localAppData), "settings.json");

    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }

    public VideoQuality GetQuality() =>
        Enum.TryParse<VideoQuality>(Quality, ignoreCase: true, out var q) && Enum.IsDefined(q) ? q : VideoQuality.Best;
}
