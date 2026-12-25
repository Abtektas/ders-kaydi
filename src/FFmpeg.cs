using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static DersKaydi.Texts;

namespace DersKaydi;

internal sealed class VideoInfo
{
    public bool IsH265;
    public TimeSpan Duration;
}

/// <summary>Runs the embedded FFmpeg.</summary>
internal static class FFmpeg
{
    public static Process Start(string arguments)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(Payload.FFmpegPath,
                "-hide_banner -nostats -protocol_whitelist file,pipe " + arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            },
        };
        process.Start();
        Native.EndWithThisProgram(process);
        return process;
    }

    public static async Task<(int ExitCode, string Log)> RunAsync(string arguments,
        Action<TimeSpan>? onProgress, CancellationToken cancel)
    {
        using var process = Start("-nostdin " + arguments);
        using var registration = cancel.Register(() => Kill(process));
        Task<string> log = process.StandardError.ReadToEndAsync();
        await FollowProgressAsync(process, onProgress);
        string text = await log;
        await Task.Run(process.WaitForExit);
        return (process.ExitCode, text);
    }

    /// <summary>Reports the position in the video each time FFmpeg prints it, until FFmpeg ends.</summary>
    public static async Task FollowProgressAsync(Process process, Action<TimeSpan>? onProgress)
    {
        const string key = "out_time_us=";
        while (await process.StandardOutput.ReadLineAsync() is { } line)
            if (line.StartsWith(key, StringComparison.Ordinal)
                && long.TryParse(line.Substring(key.Length), out long microseconds))
                onProgress?.Invoke(TimeSpan.FromTicks(microseconds * 10));
    }

    public static void Kill(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // It already ended.
        }
    }

    public static async Task<VideoInfo?> InspectAsync(string path)
    {
        // FFmpeg exits with an error when no output is given, but it prints the details first.
        var (_, log) = await RunAsync($"-i {Quote(path)}", null, CancellationToken.None);
        var duration = Regex.Match(log, @"Duration: (\d+):(\d+):(\d+\.\d+)");
        var codec = Regex.Match(log, @"Stream #.*Video: (\w+)");
        if (!codec.Success || !duration.Success)
            return null;

        return new VideoInfo
        {
            IsH265 = codec.Groups[1].Value == "hevc",
            Duration = TimeSpan.FromHours(Number(duration.Groups[1].Value))
                       + TimeSpan.FromMinutes(Number(duration.Groups[2].Value))
                       + TimeSpan.FromSeconds(Number(duration.Groups[3].Value)),
        };
    }

    /// <summary>Joins the parts of a recording into one ordinary MP4 without touching picture or sound quality.</summary>
    /// <param name="partNames">Names of files inside the folder, in order.</param>
    public static async Task JoinAsync(string folder, IReadOnlyList<string> partNames, string output)
    {
        var usable = new List<string>();
        bool isH265 = false;
        foreach (string name in partNames)
        {
            // A part can be empty if the computer went down just as it began.
            if (await InspectAsync(Path.Combine(folder, name)) is not { } info)
                continue;
            isH265 = info.IsH265;
            usable.Add(name);
        }
        if (usable.Count == 0)
            throw new InvalidDataException(T("The recording has no picture.", "Kayıtta görüntü yok."));

        string list = Path.Combine(folder, RecordingFolder.ListName);
        File.WriteAllLines(list, usable.Select(name => $"file '{name}'"));
        await WriteAsync($"-f concat -i {Quote(list)}", $"-c copy{Tag(isH265)}", output, null, CancellationToken.None);
    }

    public static Task ConvertAsync(string input, bool toH265, string output, TimeSpan duration,
        IProgress<double> progress, CancellationToken cancel)
    {
        string video = toH265
            ? "-c:v libx265 -preset fast -crf 22"
            : "-c:v libx264 -preset veryfast -crf 19";
        return WriteAsync($"-i {Quote(input)}", $"{video} -pix_fmt yuv420p{Tag(toH265)} -c:a copy", output,
            position => progress.Report(Math.Min(1, position.TotalSeconds / Math.Max(1, duration.TotalSeconds))), cancel);
    }

    // Without this tag, Apple devices refuse to play H.265 in an MP4 file.
    public static string Tag(bool isH265) => isH265 ? " -tag:v hvc1" : "";

    // Windows file names cannot contain a quotation mark, so wrapping a full path is enough.
    public static string Quote(string path) => "\"" + Path.GetFullPath(path) + "\"";

    private static async Task WriteAsync(string input, string codecs, string output,
        Action<TimeSpan>? onProgress, CancellationToken cancel)
    {
        // Written under a temporary name so that a half-finished file never looks like a finished one.
        string temporary = output + ".tmp";
        try
        {
            var (exitCode, log) = await RunAsync(
                $"-y {input} -map 0:v:0 -map 0:a? {codecs} -movflags +faststart " +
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

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    public static string LastLine(string log) =>
        log.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? T("FFmpeg did not run.", "FFmpeg çalışmadı.");
}
