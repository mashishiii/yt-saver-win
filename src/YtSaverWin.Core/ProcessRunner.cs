using System.Diagnostics;
using System.Text;

namespace YtSaverWin.Core;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool Canceled);

/// <summary>外部ツール（yt-dlp.exe）を起動して、出力を 1 行ずつ受け取る。</summary>
public static class ProcessRunner
{
    public static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> args, string? workingDirectory = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        if (!string.IsNullOrEmpty(workingDirectory)) psi.WorkingDirectory = workingDirectory;
        foreach (var a in args) psi.ArgumentList.Add(a);
        // PyInstaller 版 yt-dlp の出力を UTF-8 にする
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        return psi;
    }

    /// <summary>
    /// 実行して終了を待つ。キャンセルされたらプロセスツリーごと止める（子の ffmpeg.exe を残さない）。
    /// </summary>
    public static async Task<ProcessResult> RunAsync(
        string exe,
        IEnumerable<string> args,
        Action<string>? onStdOutLine = null,
        Action<string>? onStdErrLine = null,
        CancellationToken cancellationToken = default,
        string? workingDirectory = null)
    {
        using var process = new Process { StartInfo = CreateStartInfo(exe, args, workingDirectory), EnableRaisingEvents = true };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) stdout.AppendLine(e.Data);
            onStdOutLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) stderr.AppendLine(e.Data);
            onStdErrLine?.Invoke(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try { process.StandardInput.Close(); } catch { /* 入力は使わない */ }

        var canceled = false;
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
            KillTree(process);
            try { await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
        }

        // 非同期読み取りの残りを流し切る
        try { process.WaitForExit(); } catch { }

        string outText, errText;
        lock (stdout) outText = stdout.ToString();
        lock (stderr) errText = stderr.ToString();
        var code = canceled ? -1 : process.ExitCode;
        return new ProcessResult(code, outText, errText, canceled);
    }

    public static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // すでに終了している場合など
        }
    }
}
