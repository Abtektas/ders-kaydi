using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DersKaydi;

/// <summary>
/// Holds a recording while it is being made, as parts numbered 1.mp4, 2.mp4 and so on. A pause starts a new part.
/// The folder disappears once the parts are joined, so one that is still there belongs to an interrupted lesson.
/// </summary>
internal sealed class RecordingFolder
{
    public const string ListName = "parts.txt";
    private const string Suffix = " (tamamlanmadı)";

    private readonly string _path;

    private RecordingFolder(string path) => _path = path;

    public static RecordingFolder Create(string videos)
    {
        var folder = new RecordingFolder(Path.Combine(videos, $"Ders {DateTime.Now:yyyy-MM-dd HH.mm.ss}{Suffix}"));
        Directory.CreateDirectory(folder._path);
        return folder;
    }

    public static IEnumerable<RecordingFolder> Interrupted(string videos) =>
        Directory.Exists(videos)
            ? Directory.GetDirectories(videos, "Ders *" + Suffix).Select(path => new RecordingFolder(path))
            : Enumerable.Empty<RecordingFolder>();

    public string PartPath(int number) => Path.Combine(_path, number + ".mp4");

    /// <summary>Makes the finished video next to the folder and returns its path.</summary>
    public async Task<string> FinishAsync()
    {
        string output = FreeName(_path.Substring(0, _path.Length - Suffix.Length));
        await FFmpeg.JoinAsync(_path, PartNumbers().Select(n => n + ".mp4").ToList(), output);
        Delete();
        return output;
    }

    /// <summary>Removes only the files this program made. Anything else in the folder keeps it alive.</summary>
    public void Delete()
    {
        foreach (int number in PartNumbers())
            File.Delete(PartPath(number));
        File.Delete(Path.Combine(_path, ListName));
        if (!Directory.EnumerateFileSystemEntries(_path).Any())
            Directory.Delete(_path);
    }

    /// <summary>Adds a number when a file with this name already exists.</summary>
    public static string FreeName(string pathWithoutExtension)
    {
        string path = pathWithoutExtension + ".mp4";
        for (int i = 2; File.Exists(path); i++)
            path = $"{pathWithoutExtension} ({i}).mp4";
        return path;
    }

    /// <summary>
    /// Gives a finished video the name the user typed and returns its new path. Characters that Windows does not allow
    /// become "-", an empty name changes nothing, and an existing file is never overwritten.
    /// </summary>
    public static string Rename(string path, string name)
    {
        name = name.Trim();
        if (name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            name = name.Substring(0, name.Length - 4);
        name = string.Join("-", name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        if (name.Length == 0)
            return path;

        string target = Path.Combine(Path.GetDirectoryName(path)!, name);
        // The file itself does not count as taken when only capital letters change.
        target = string.Equals(target + ".mp4", path, StringComparison.OrdinalIgnoreCase) ? target + ".mp4" : FreeName(target);
        File.Move(path, target);
        return target;
    }

    private List<int> PartNumbers() =>
        Directory.GetFiles(_path, "*.mp4")
            .Select(file => int.TryParse(Path.GetFileNameWithoutExtension(file), out int number) ? number : 0)
            .Where(number => number > 0)
            .OrderBy(number => number)
            .ToList();
}
