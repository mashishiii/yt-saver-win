using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YtSaverWin.Core;

namespace YtSaverWin.App;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly string _localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private readonly string _userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly string _appDirectory = AppContext.BaseDirectory;
    private readonly string _settingsPath;

    private AppSettings _settings;
    private string _saveDirectory;
    private VideoMetadata? _metadata;
    private string? _currentUrl;
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _fetchCts;
    private bool _busy;

    // ダウンロード中の進捗状態（映像と音声で 2 回流れることがある）
    private int _streamIndex;
    private bool _lastStreamFinished;

    public MainWindow()
    {
        InitializeComponent();
        _settingsPath = AppSettings.SettingsPath(_localAppData);
        _settings = AppSettings.Load(_settingsPath);
        _saveDirectory = SavePaths.ResolveSaveDirectory(_settings.SaveDirectory, _userProfile);
        SaveDirText.Text = _saveDirectory;
        SaveDirText.ToolTip = _saveDirectory;

        var version = typeof(MainWindow).Assembly.GetName().Version;
        AppVersionText.Text = version is null ? "" : $"v{version.Major}.{version.Minor}.{version.Build}";

        BuildQualityList(_settings.GetQuality());
        Loaded += async (_, _) =>
        {
            UrlBox.Focus();
            await RefreshYtDlpVersionAsync();
        };
        Closing += (_, _) =>
        {
            _downloadCts?.Cancel();
            SaveSettings();
        };
    }

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("YtSaverWin/0.1");
        return c;
    }

    // ---------- ダークなタイトルバー（Windows 11） ----------

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int on = 1;
            const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        }
        catch
        {
            // 古い Windows では無視
        }
    }

    // ---------- 画質 ----------

    private sealed record QualityItem(VideoQuality Quality, string Text)
    {
        public override string ToString() => Text;
    }

    private void BuildQualityList(VideoQuality selected)
    {
        QualityBox.Items.Clear();
        QualityBox.Items.Add(new QualityItem(VideoQuality.Best, "最高画質 (Best MP4)"));
        QualityBox.Items.Add(new QualityItem(VideoQuality.P1080, "1080p"));
        QualityBox.Items.Add(new QualityItem(VideoQuality.P720, "720p"));
        QualityBox.Items.Add(new QualityItem(VideoQuality.P480, "480p"));
        var idx = 0;
        for (var i = 0; i < QualityBox.Items.Count; i++)
            if (((QualityItem)QualityBox.Items[i]).Quality == selected) idx = i;
        QualityBox.SelectedIndex = idx;
    }

    private VideoQuality SelectedQuality =>
        QualityBox.SelectedItem is QualityItem qi ? qi.Quality : VideoQuality.Best;

    private void QualityBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateQualityNote();
        if (IsLoaded) SaveSettings();
    }

    private void UpdateQualityNote()
    {
        if (_metadata?.MaxHeight is not int max)
        {
            QualityNoteText.Text = "";
            return;
        }
        var q = SelectedQuality;
        var limit = q.MaxHeight();
        if (limit is null)
            QualityNoteText.Text = $"この動画の最大: {max}p";
        else if (limit > max)
            QualityNoteText.Text = $"この動画の最大は {max}p です（{max}p で保存されます）";
        else
            QualityNoteText.Text = $"{limit}p 以下で保存（この動画の最大: {max}p）";
    }

    // ---------- ツールの場所 ----------

    private ToolLocation FindYtDlp() => ToolLocator.Find(
        ToolLocator.YtDlpExe, _appDirectory, _localAppData, Environment.GetEnvironmentVariable("PATH"));

    private ToolLocation FindFfmpeg() => ToolLocator.Find(
        ToolLocator.FfmpegExe, _appDirectory, _localAppData, Environment.GetEnvironmentVariable("PATH"));

    private ToolLocation FindDeno() => ToolLocator.Find(
        ToolLocator.DenoExe, _appDirectory, _localAppData, Environment.GetEnvironmentVariable("PATH"));

    private async Task<string?> RefreshYtDlpVersionAsync()
    {
        var tool = FindYtDlp();
        if (!tool.Found)
        {
            YtDlpVersionText.Text = "yt-dlp: 見つかりません";
            YtDlpVersionText.Foreground = (Brush)FindResource("RedBrush");
            UpdateButton.Content = "yt-dlp を取得";
            return null;
        }
        try
        {
            var r = await ProcessRunner.RunAsync(tool.Path!, YtDlpArguments.Version());
            var v = r.StdOut.Trim().Split('\n').LastOrDefault()?.Trim();
            if (r.ExitCode == 0 && !string.IsNullOrEmpty(v))
            {
                YtDlpVersionText.Text = "yt-dlp " + v;
                YtDlpVersionText.Foreground = (Brush)FindResource("SubTextBrush");
                UpdateButton.Content = "yt-dlp を更新";
                return v;
            }
            YtDlpVersionText.Text = "yt-dlp: バージョンを読めません";
            return null;
        }
        catch (Exception ex)
        {
            AppendLog("yt-dlp の起動に失敗: " + ex.Message);
            YtDlpVersionText.Text = "yt-dlp: 起動できません";
            return null;
        }
    }

    // ---------- URL ----------

    private void UrlBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && FetchButton.IsEnabled)
        {
            e.Handled = true;
            _ = FetchInfoAsync();
        }
    }

    private void PasteButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                UrlBox.Text = Clipboard.GetText().Trim();
                UrlBox.CaretIndex = UrlBox.Text.Length;
                HideUrlError();
            }
        }
        catch (Exception ex)
        {
            AppendLog("クリップボードを読めませんでした: " + ex.Message);
        }
    }

    private void FetchButton_Click(object sender, RoutedEventArgs e) => _ = FetchInfoAsync();

    private void ShowUrlError(string message)
    {
        UrlErrorText.Text = message;
        UrlErrorText.Visibility = Visibility.Visible;
    }

    private void HideUrlError() => UrlErrorText.Visibility = Visibility.Collapsed;

    private async Task FetchInfoAsync()
    {
        if (_busy) return;
        HideUrlError();
        var check = YouTubeUrl.Check(UrlBox.Text);
        if (!check.IsValid)
        {
            ShowUrlError(check.ErrorMessage ?? YouTubeUrl.NotUrlMessage);
            return;
        }

        var tool = FindYtDlp();
        if (!tool.Found)
        {
            ShowUrlError("yt-dlp.exe が見つかりません。右上の「yt-dlp を取得」を押すか、tools フォルダに置いてください。");
            return;
        }

        _fetchCts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        SetBusy(true, fetching: true);
        SetStatus("動画の情報を取得中…", indeterminate: true);
        AppendLog("> yt-dlp --dump-single-json " + check.NormalizedUrl + (FindDeno().Found ? " (deno あり)" : " (deno なし)"));
        try
        {
            var r = await ProcessRunner.RunAsync(tool.Path!, YtDlpArguments.Metadata(check.NormalizedUrl!, FindDeno().Path),
                onStdErrLine: l => Dispatcher.Invoke(() => AppendLog(l)),
                cancellationToken: _fetchCts.Token);

            if (r.Canceled)
            {
                SetStatus("情報の取得がタイムアウトしました。", indeterminate: false);
                return;
            }
            if (r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.StdOut))
            {
                AppendLog(r.StdErr);
                var msg = ProgressParser.ExplainError(r.StdErr);
                ShowUrlError(msg);
                SetStatus("情報を取得できませんでした。", indeterminate: false);
                return;
            }

            _metadata = MetadataParser.Parse(r.StdOut);
            _currentUrl = check.NormalizedUrl;
            TitleText.Text = _metadata.Title;
            ChannelText.Text = _metadata.Channel;
            DurationText.Text = "長さ " + _metadata.DurationText;
            MaxHeightText.Text = _metadata.MaxHeight is int mh ? $"最大画質 {mh}p" : "";
            UpdateQualityNote();
            DownloadButton.IsEnabled = true;
            SetStatus("情報を取得しました。画質を選んで「ダウンロード」を押してください。", indeterminate: false);
            Progress.Value = 0;
            PercentText.Text = "";
            _ = LoadThumbnailAsync(_metadata.ThumbnailUrl);
        }
        catch (Exception ex)
        {
            AppendLog("情報取得エラー: " + ex);
            ShowUrlError("情報を取得できませんでした: " + ex.Message);
            SetStatus("情報を取得できませんでした。", indeterminate: false);
        }
        finally
        {
            _fetchCts?.Dispose();
            _fetchCts = null;
            SetBusy(false);
        }
    }

    private async Task LoadThumbnailAsync(string? url)
    {
        ThumbnailImage.Source = null;
        ThumbnailPlaceholder.Visibility = Visibility.Visible;
        if (string.IsNullOrEmpty(url)) return;
        try
        {
            var bytes = await Http.GetByteArrayAsync(url);
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(bytes);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.DecodePixelWidth = 480;
            bmp.EndInit();
            bmp.Freeze();
            ThumbnailImage.Source = bmp;
            ThumbnailPlaceholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            AppendLog("サムネイルを読めませんでした: " + ex.Message);
        }
    }

    // ---------- 保存先 ----------

    private void ChangeFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "保存先フォルダを選ぶ",
            InitialDirectory = Directory.Exists(_saveDirectory) ? _saveDirectory : _userProfile,
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            _saveDirectory = dlg.FolderName;
            SaveDirText.Text = _saveDirectory;
            SaveDirText.ToolTip = _saveDirectory;
            SaveSettings();
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var err = SavePaths.EnsureDirectory(_saveDirectory);
        if (err is not null)
        {
            SetStatus(err, indeterminate: false);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_saveDirectory}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog("フォルダを開けませんでした: " + ex.Message);
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settings.SaveDirectory = _saveDirectory;
            _settings.Quality = SelectedQuality.ToString();
            _settings.Save(_settingsPath);
        }
        catch (Exception ex)
        {
            AppendLog("設定を保存できませんでした: " + ex.Message);
        }
    }

    // ---------- ダウンロード ----------

    private async void DownloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _metadata is null || _currentUrl is null) return;

        var tool = FindYtDlp();
        if (!tool.Found)
        {
            SetStatus("yt-dlp.exe が見つかりません。右上の「yt-dlp を取得」を押してください。", indeterminate: false);
            return;
        }
        var err = SavePaths.EnsureDirectory(_saveDirectory);
        if (err is not null)
        {
            SetStatus(err, indeterminate: false);
            return;
        }

        var ffmpeg = FindFfmpeg();
        if (!ffmpeg.Found) AppendLog("注意: ffmpeg.exe が見つかりません。映像と音声をまとめられない場合があります。");

        var quality = SelectedQuality;
        var deno = FindDeno();
        if (!deno.Found) AppendLog("注意: deno.exe が見つかりません。PC にある Node で代わりに試します。");
        var args = YtDlpArguments.Download(_currentUrl, quality, _saveDirectory, ToolLocator.FfmpegLocationArgument(ffmpeg), deno.Path);
        AppendLog("> yt-dlp " + string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)));

        _downloadCts = new CancellationTokenSource();
        _streamIndex = 0;
        _lastStreamFinished = false;
        SetBusy(true);
        DownloadButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        Progress.Value = 0;
        PercentText.Text = "0%";
        SetStatus($"ダウンロード中… ({quality.Label()})", indeterminate: false);

        var log = new StringBuilder();
        try
        {
            var r = await ProcessRunner.RunAsync(tool.Path!, args,
                onStdOutLine: l => Dispatcher.BeginInvoke(() => OnDownloadLine(l, log)),
                onStdErrLine: l => Dispatcher.BeginInvoke(() => OnDownloadLine(l, log)),
                cancellationToken: _downloadCts.Token);

            if (r.Canceled)
            {
                SetStatus("キャンセルしました。", indeterminate: false);
                PercentText.Text = "";
                Progress.IsIndeterminate = false;
                AppendLog("キャンセルしました（yt-dlp と ffmpeg を停止）。");
            }
            else if (r.ExitCode == 0)
            {
                Progress.IsIndeterminate = false;
                Progress.Value = 100;
                PercentText.Text = "100%";
                var file = FindSavedFile(log.ToString());
                SetStatus(file is null ? "完了しました。保存先フォルダを確認してください。" : "完了: " + Path.GetFileName(file), indeterminate: false);
            }
            else
            {
                Progress.IsIndeterminate = false;
                PercentText.Text = "";
                SetStatus(ProgressParser.ExplainError(log.ToString()), indeterminate: false);
                StatusText.Foreground = (Brush)FindResource("RedBrush");
            }
        }
        catch (Exception ex)
        {
            AppendLog("ダウンロードエラー: " + ex);
            SetStatus("ダウンロードに失敗しました: " + ex.Message, indeterminate: false);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            CancelButton.IsEnabled = false;
            SetBusy(false);
            DownloadButton.IsEnabled = _metadata is not null;
        }
    }

    private void OnDownloadLine(string line, StringBuilder log)
    {
        log.AppendLine(line);
        var update = ProgressParser.Parse(line);
        if (update is null || update.Phase is DownloadPhase.Downloading or DownloadPhase.FinishedStream)
            AppendLog(line);
        if (update is null) return;

        switch (update.Phase)
        {
            case DownloadPhase.Downloading:
            case DownloadPhase.FinishedStream:
                if (_lastStreamFinished && update.Phase == DownloadPhase.Downloading)
                {
                    _streamIndex++;
                    _lastStreamFinished = false;
                }
                if (update.Phase == DownloadPhase.FinishedStream) _lastStreamFinished = true;

                Progress.IsIndeterminate = false;
                if (update.Percent is double pct)
                {
                    Progress.Value = pct;
                    PercentText.Text = $"{pct:0.0}%";
                }
                var part = _streamIndex == 0 ? "" : "（音声）";
                var detail = update.Phase == DownloadPhase.FinishedStream
                    ? ""
                    : $"  {update.SpeedText}  残り {update.EtaText}";
                SetStatus($"ダウンロード中{part}{detail}", indeterminate: false);
                break;

            case DownloadPhase.Merging:
                AppendLog(line);
                SetStatus("映像と音声を結合中…", indeterminate: true);
                PercentText.Text = "";
                break;

            case DownloadPhase.PostProcessing:
                AppendLog(line);
                SetStatus("仕上げ処理中…", indeterminate: true);
                break;

            case DownloadPhase.Error:
                AppendLog(line);
                break;
        }
    }

    /// <summary>ログから保存したファイルのパスを拾う（表示用）。</summary>
    private string? FindSavedFile(string log)
    {
        string? found = null;
        foreach (var raw in log.Split('\n'))
        {
            var l = raw.Trim();
            const string merged = "Merging formats into \"";
            var i = l.IndexOf(merged, StringComparison.Ordinal);
            if (i >= 0)
            {
                var rest = l[(i + merged.Length)..];
                var end = rest.LastIndexOf('"');
                if (end > 0) found = rest[..end];
                continue;
            }
            const string dest = "[download] Destination: ";
            if (l.StartsWith(dest, StringComparison.Ordinal)) found = l[dest.Length..].Trim();
            const string already = " has already been downloaded";
            if (l.StartsWith("[download] ", StringComparison.Ordinal) && l.EndsWith(already, StringComparison.Ordinal))
                found = l["[download] ".Length..^already.Length].Trim();
        }
        if (found is null) return null;
        if (!Path.IsPathRooted(found)) found = Path.Combine(_saveDirectory, found);
        return found;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadCts is null) return;
        CancelButton.IsEnabled = false;
        SetStatus("キャンセルしています…", indeterminate: false);
        _downloadCts.Cancel();
    }

    // ---------- yt-dlp の更新 / 取得 ----------

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var tool = FindYtDlp();
        SetBusy(true, fetching: true);
        try
        {
            if (!tool.Found)
            {
                await DownloadYtDlpAsync();
            }
            else
            {
                SetStatus("yt-dlp を更新中…", indeterminate: true);
                AppendLog("> yt-dlp -U");
                var r = await ProcessRunner.RunAsync(tool.Path!, YtDlpArguments.Update(),
                    onStdOutLine: l => Dispatcher.Invoke(() => AppendLog(l)),
                    onStdErrLine: l => Dispatcher.Invoke(() => AppendLog(l)));
                var output = r.StdOut + r.StdErr;
                if (r.ExitCode != 0)
                {
                    AppendLog(output);
                    SetStatus("yt-dlp を更新できませんでした。ログを確認してください。", indeterminate: false);
                }
                else if (output.Contains("up to date", StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus("yt-dlp は最新です。", indeterminate: false);
                }
                else
                {
                    SetStatus("yt-dlp を更新しました。", indeterminate: false);
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog("更新エラー: " + ex);
            SetStatus("yt-dlp を更新できませんでした: " + ex.Message, indeterminate: false);
        }
        finally
        {
            Progress.IsIndeterminate = false;
            SetBusy(false);
            await RefreshYtDlpVersionAsync();
        }
    }

    private async Task DownloadYtDlpAsync()
    {
        const string url = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
        var dir = ToolLocator.ChooseInstallDirectory(_appDirectory, _localAppData);
        var target = Path.Combine(dir, ToolLocator.YtDlpExe);
        SetStatus("yt-dlp.exe を GitHub から取得中…", indeterminate: true);
        AppendLog($"yt-dlp.exe をダウンロード: {url} → {target}");
        Directory.CreateDirectory(dir);
        var tmp = target + ".download";
        using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(tmp);
            await src.CopyToAsync(dst);
        }
        File.Move(tmp, target, overwrite: true);
        AppendLog("yt-dlp.exe を保存しました: " + target);
        SetStatus("yt-dlp.exe を取得しました。", indeterminate: false);
    }

    // ---------- 表示の補助 ----------

    private void SetBusy(bool busy, bool fetching = false)
    {
        _busy = busy;
        FetchButton.IsEnabled = !busy;
        PasteButton.IsEnabled = !busy;
        UpdateButton.IsEnabled = !busy;
        ChangeFolderButton.IsEnabled = !busy;
        QualityBox.IsEnabled = !busy;
        UrlBox.IsEnabled = !busy;
        if (busy) DownloadButton.IsEnabled = false;
        else DownloadButton.IsEnabled = _metadata is not null;
    }

    private void SetStatus(string text, bool indeterminate)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource("TextBrush");
        Progress.IsIndeterminate = indeterminate;
    }

    private const int MaxLogChars = 200_000;

    private void AppendLog(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        if (LogBox.Text.Length > MaxLogChars) LogBox.Text = LogBox.Text[^ (MaxLogChars / 2)..];
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {line.TrimEnd()}\n");
    }

    private void LogBox_TextChanged(object sender, TextChangedEventArgs e) => LogBox.ScrollToEnd();
}
