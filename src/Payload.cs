using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static Lectsave.Texts;

// Never load a system library from the folder the exe was downloaded to.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Lectsave;

/// <summary>
/// The program ships as one exe. The sound library loads straight from it. FFmpeg is a program of its own, so it is
/// unpacked to the user's profile and checked against the SHA-256 recorded at build time on every start.
/// </summary>
internal static class Payload
{
    private static readonly Assembly Self = Assembly.GetExecutingAssembly();

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lectsave");

    public static string FFmpegPath { get; } = Path.Combine(Folder, "ffmpeg.exe");

    /// <summary>What FFmpeg said during the last recording, to find out what went wrong on a computer we cannot see.</summary>
    public static string RecordingLogPath { get; } = Path.Combine(Folder, "last-recording.log");

    /// <summary>The language the user picked.</summary>
    public static string LanguagePath { get; } = Path.Combine(Folder, "language.txt");

    public static void Install()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            using var library = Self.GetManifestResourceStream("payload/" + new AssemblyName(args.Name).Name + ".dll");
            if (library == null)
                return null;
            using var bytes = new MemoryStream();
            library.CopyTo(bytes);
            return Assembly.Load(bytes.ToArray());
        };

        MoveOldFolder();
        Directory.CreateDirectory(Folder);
        string expectedHash;
        using (var reader = new StreamReader(Open("ffmpeg.sha256")))
            expectedHash = reader.ReadToEnd().Trim();
        if (File.Exists(FFmpegPath) && Hash(FFmpegPath) == expectedHash)
            return;

        string temporary = FFmpegPath + ".new";
        using (var source = new GZipStream(Open("ffmpeg.exe.gz"), CompressionMode.Decompress))
        using (var output = File.Create(temporary))
            source.CopyTo(output);
        if (Hash(temporary) != expectedHash)
            throw new InvalidDataException(T("The program file is damaged. Download it again.", "Program dosyası bozuk. Programı yeniden indirin."));
        File.Delete(FFmpegPath);
        File.Move(temporary, FFmpegPath);
    }

    /// <summary>Up to version 1.2 the program was called Ders Kaydı. Its folder holds a large copy of FFmpeg.</summary>
    private static void MoveOldFolder()
    {
        string old = Path.Combine(Path.GetDirectoryName(Folder)!, "DersKaydi");
        if (!Directory.Exists(old) || Directory.Exists(Folder))
            return;
        try
        {
            Directory.Move(old, Folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The old version is still running. A new copy does no harm.
        }
    }

    private static Stream Open(string name) =>
        Self.GetManifestResourceStream("payload/" + name)
        ?? throw new InvalidDataException(T($"{name} is missing from the program.", $"{name} programın içinde bulunamadı."));

    private static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
