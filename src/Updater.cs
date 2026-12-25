using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using static Lectsave.Texts;

namespace Lectsave;

/// <summary>
/// Replaces the program with a newer release when the user asks for it.
///
/// Where an update comes from is not enough to trust it. Each release has a file update.txt with its version and the
/// SHA-256 of the programs, signed with a key that is not on GitHub (see build/release.sh). Only newer versions are
/// accepted, so nobody can bring back an old one with a known hole.
/// </summary>
internal sealed class Updater
{
    /// <summary>Tells the new version that it replaces one that is just closing.</summary>
    public const string JustUpdated = "--updated";

    private const string FileInRelease = "Lectsave.exe";
    private const long LargestProgram = 300L * 1024 * 1024;
    private const string FolderPrefix = ".lectsave-update-";

    private static readonly Assembly Self = Assembly.GetExecutingAssembly();
    private static readonly string Releases = Self.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "Releases").Value;
    private static readonly HttpClient Web = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly string _hash;

    private Updater(string version, string hash)
    {
        Version = version;
        _hash = hash;
    }

    public static string CurrentVersion { get; } = Self.GetName().Version.ToString(3);

    public string Version { get; }

    /// <summary>Returns null if this version is the newest.</summary>
    public static async Task<Updater?> FindAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var answer = await Web.GetAsync(Releases + "/latest/download/update.txt", HttpCompletionOption.ResponseHeadersRead, limit.Token);
        answer.EnsureSuccessStatusCode();
        using var text = new MemoryStream();
        await CopyAsync(answer, text, 64 * 1024, null, limit.Token);
        return Read(Encoding.UTF8.GetString(text.ToArray()));
    }

    private static Updater? Read(string text)
    {
        const string mark = "\nsignature ";
        int end = text.IndexOf(mark, StringComparison.Ordinal);
        if (end < 0)
            throw new InvalidDataException("update.txt has no signature.");
        string body = text.Substring(0, end + 1);
        using (var certificate = new X509Certificate2(ReadCertificate()))
        using (var key = certificate.GetRSAPublicKey())
        {
            if (!key.VerifyData(Encoding.UTF8.GetBytes(body), System.Convert.FromBase64String(text.Substring(end + mark.Length).Trim()),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new InvalidDataException("update.txt has a wrong signature.");
        }

        string[][] lines = body.Trim().Split('\n').Select(line => line.Split(' ')).ToArray();
        if (lines.Any(line => line.Length != 2) || lines[0][0] != "Lectsave" || !System.Version.TryParse(lines[0][1], out var version))
            throw new InvalidDataException("update.txt cannot be read.");
        if (version <= System.Version.Parse(CurrentVersion))
            return null;
        return new Updater(lines[0][1], lines.Skip(1).First(line => line[1] == FileInRelease)[0]);
    }

    private static byte[] ReadCertificate()
    {
        using var stream = Self.GetManifestResourceStream("update.cer");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// Puts the new version in the place of this one and starts it. If anything fails, the old one stays. The caller
    /// closes the program afterwards.
    /// </summary>
    public async Task InstallAsync(IProgress<double> progress, CancellationToken cancel)
    {
        string target = Self.Location;
        // In the same folder, because only there is a move one single step.
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(target)!, FolderPrefix + Path.GetRandomFileName()));
        folder.Attributes |= FileAttributes.Hidden;
        string fresh = Path.Combine(folder.FullName, FileInRelease), old = Path.Combine(folder.FullName, "old.exe");
        try
        {
            using (var answer = await Web.GetAsync($"{Releases}/download/v{Version}/{FileInRelease}", HttpCompletionOption.ResponseHeadersRead, cancel))
            using (var file = File.Create(fresh))
            {
                answer.EnsureSuccessStatusCode();
                await CopyAsync(answer, file, LargestProgram, progress, cancel);
            }
            await Task.Run(() => CheckProgram(fresh), cancel);
            // Windows cannot overwrite a running program, but it can move it.
            File.Move(target, old);
            try
            {
                File.Move(fresh, target);
                Process.Start(new ProcessStartInfo(target, JustUpdated) { UseShellExecute = false })!.Dispose();
            }
            catch
            {
                if (File.Exists(target))
                    File.Move(target, fresh);
                File.Move(old, target);
                throw;
            }
        }
        catch
        {
            // Never while it holds the only copy of this program.
            if (File.Exists(target))
                TryDelete(folder.FullName);
            throw;
        }
    }

    private void CheckProgram(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
        {
            if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != _hash)
                throw new InvalidDataException(T("The download is damaged.", "İndirilen dosya bozuk."));
        }
        // Shows that it can run here, before it replaces a program that does.
        using var process = Process.Start(new ProcessStartInfo(path, "--version") { UseShellExecute = false, RedirectStandardOutput = true })!;
        var answer = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(60_000)) // a virus scanner may look first
            process.Kill();
        else if (answer.Result.Trim() == Version)
            return;
        throw new InvalidDataException(T("The new version does not run on this computer.", "Yeni sürüm bu bilgisayarda çalışmıyor."));
    }

    private static async Task CopyAsync(HttpResponseMessage answer, Stream to, long largest, IProgress<double>? progress, CancellationToken cancel)
    {
        using var from = await answer.Content.ReadAsStreamAsync();
        // A read that waits for the network does not look at the token by itself.
        using var stop = cancel.Register(from.Dispose);
        double length = answer.Content.Headers.ContentLength ?? 0;
        var buffer = new byte[81920];
        long total = 0;
        try
        {
            for (int count; (count = await from.ReadAsync(buffer, 0, buffer.Length, cancel)) > 0;)
            {
                total += count;
                if (total > largest)
                    throw new InvalidDataException("The download is too large.");
                await to.WriteAsync(buffer, 0, count, cancel);
                if (length > 0)
                    progress?.Report(total / length);
            }
        }
        catch when (cancel.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancel);
        }
    }

    /// <summary>Deletes what an update left behind. The old version may need a moment to end.</summary>
    public static async Task RemoveOldVersionAsync()
    {
        foreach (string folder in Directory.GetDirectories(Path.GetDirectoryName(Self.Location)!, FolderPrefix + "*"))
        {
            for (int i = 0; i < 20 && !TryDelete(folder); i++)
                await Task.Delay(500);
        }
    }

    private static bool TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
