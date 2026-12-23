using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DersKaydi;

internal sealed class VideoInfo
{
    public bool IsH265;
    public TimeSpan Duration;
}

/// <summary>Runs the embedded FFmpeg on files the user recorded or picked.</summary>
internal static class VideoTools
{
    public static async Task<VideoInfo> InspectAsync(string path)
    {
        // FFmpeg exits with an error when no output is given, but it prints the details first.
        var (_, log) = await RunAsync($"-i {Quote(path)}", null, CancellationToken.None);
        var duration = Regex.Match(log, @"Duration: (\d+):(\d+):(\d+\.\d+)");
        var codec = Regex.Match(log, @"Stream #.*Video: (\w+)");
        if (!codec.Success || !duration.Success)
            throw new InvalidDataException("Bu dosya okunabilir bir video değil.");

        return new VideoInfo
        {
            IsH265 = codec.Groups[1].Value == "hevc",
            Duration = TimeSpan.FromHours(Number(duration.Groups[1].Value))
                       + TimeSpan.FromMinutes(Number(duration.Groups[2].Value))
                       + TimeSpan.FromSeconds(Number(duration.Groups[3].Value)),
        };
    }

    /// <summary>Turns the crash-safe recording into an ordinary MP4 without touching picture or sound quality.</summary>
    public static async Task FinishAsync(string recording, string output)
    {
        var info = await InspectAsync(recording);
        await WriteAsync(recording, $"-c copy{Tag(info.IsH265)}", output, null, CancellationToken.None);
    }

    public static Task ConvertAsync(string input, bool toH265, string output, TimeSpan duration,
        IProgress<double> progress, CancellationToken cancel)
    {
        string video = toH265
            ? "-c:v libx265 -preset fast -crf 22"
            : "-c:v libx264 -preset veryfast -crf 19";
        return WriteAsync(input, $"{video} -pix_fmt yuv420p{Tag(toH265)} -c:a copy", output,
            position => progress.Report(Math.Min(1, position.TotalSeconds / Math.Max(1, duration.TotalSeconds))), cancel);
    }

    // Without this tag, Apple devices refuse to play H.265 in an MP4 file.
    private static string Tag(bool isH265) => isH265 ? " -tag:v hvc1" : "";

    private static async Task WriteAsync(string input, string codecs, string output,
        Action<TimeSpan>? onProgress, CancellationToken cancel)
    {
        // Written under a temporary name so that a half-finished file never looks like a finished one.
        string temporary = output + ".tmp";
        try
        {
            var (exitCode, log) = await RunAsync(
                $"-y -i {Quote(input)} -map 0:v:0 -map 0:a? {codecs} -movflags +faststart " +
                $"-progress pipe:1 -f mp4 {Quote(temporary)}", onProgress, cancel);
            cancel.ThrowIfCancellationRequested();
            if (exitCode != 0)
                throw new IOException(LastLine(log));
            File.Move(temporary, output);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async Task<(int ExitCode, string Log)> RunAsync(string arguments,
        Action<TimeSpan>? onProgress, CancellationToken cancel)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(Payload.FFmpegPath,
                "-hide_banner -nostdin -nostats -protocol_whitelist file,pipe " + arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            },
        };
        process.Start();
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (InvalidOperationException)
        {
            // It already finished.
        }

        using var registration = cancel.Register(() =>
        {
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
                // It already finished.
            }
        });

        Task<string> log = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync() is { } line)
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                && long.TryParse(line.Substring(12), out long microseconds))
                onProgress?.Invoke(TimeSpan.FromTicks(microseconds * 10));

        string text = await log;
        await Task.Run(process.WaitForExit);
        return (process.ExitCode, text);
    }

    // Windows file names cannot contain a quotation mark, so wrapping a full path is enough.
    private static string Quote(string path) => "\"" + Path.GetFullPath(path) + "\"";

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static string LastLine(string log)
    {
        string[] lines = log.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? "FFmpeg çalışmadı." : lines[lines.Length - 1];
    }
}
