using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace DersKaydi;

/// <summary>
/// The program ships as one exe. FFmpeg, the recording library and the Visual C++ runtime are embedded in it
/// and unpacked to the user's own profile, because Windows can only load native code from real files.
/// Every file is checked against the SHA-256 recorded at build time on each start.
/// </summary>
internal static class Payload
{
    private const string Prefix = "payload/";
    private static readonly Assembly Self = Assembly.GetExecutingAssembly();
    private static string _folder = "";

    public static string RecordingLogPath => Path.Combine(Path.GetDirectoryName(_folder)!, "son-kayit.log");

    public static string FFmpegPath => Path.Combine(_folder, "ffmpeg.exe");

    public static void Install()
    {
        string manifest;
        using (var reader = new StreamReader(Open("manifest.txt")))
            manifest = reader.ReadToEnd();

        var files = manifest
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(new[] { ' ' }, 2))
            .Select(parts => new KeyValuePair<string, string>(parts[1], parts[0]))
            .ToList();

        _folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DersKaydi", "bin");
        Directory.CreateDirectory(_folder);

        foreach (var file in files)
            Extract(file.Key, file.Value);

        // Keeps native dependencies resolving from our folder and drops the current directory from the search path.
        if (!Native.SetDllDirectory(_folder))
            throw new System.ComponentModel.Win32Exception();

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
            new AssemblyName(args.Name).Name == "ScreenRecorderLib"
                ? Assembly.LoadFrom(Path.Combine(_folder, "ScreenRecorderLib.dll"))
                : null;
    }

    private static void Extract(string name, string expectedHash)
    {
        string target = Path.Combine(_folder, name);
        if (File.Exists(target) && Hash(target) == expectedHash)
            return;

        string temporary = target + ".new";
        using (var source = new GZipStream(Open(name + ".gz"), CompressionMode.Decompress))
        using (var output = File.Create(temporary))
            source.CopyTo(output);

        if (Hash(temporary) != expectedHash)
            throw new InvalidDataException($"{name} bozuk. Programı yeniden indirin.");

        File.Delete(target);
        File.Move(temporary, target);
    }

    private static Stream Open(string name) =>
        Self.GetManifestResourceStream(Prefix + name)
        ?? throw new InvalidDataException($"{name} programın içinde bulunamadı.");

    private static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
