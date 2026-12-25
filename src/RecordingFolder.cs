using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using static Lectsave.Texts;

namespace Lectsave;

/// <summary>
/// Holds a recording while it is being made, as parts numbered 1.mp4, 2.mp4 and so on. A pause starts a new part.
/// The folder disappears once the parts are joined, so one that is still there belongs to an interrupted lesson.
/// </summary>
internal sealed class RecordingFolder
{
    public const string ListName = "parts.txt";

    private readonly string _path;

    private RecordingFolder(string path) => _path = path;

    private static string InVideos(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), name);

    private static string[] Places => new[] { InVideos("Lesson Recordings"), InVideos("Ders Kayıtları") };

    // Marks the folder of a recording that is not finished. Both languages are known, whichever one it was made in.
    private static readonly string[] Suffixes = { " (unfinished)", " (tamamlanmadı)" };

    /// <summary>
    /// Where the finished videos go. The folder is named in the language of the interface, but a folder that is already
    /// there in the other language stays in use, so that changing the language does not split the videos.
    /// </summary>
    public static string Videos
    {
        get
        {
            string wanted = T(Places[0], Places[1]), other = T(Places[1], Places[0]);
            return !Directory.Exists(wanted) && Directory.Exists(other) ? other : wanted;
        }
    }

    public static RecordingFolder Create(string videos)
    {
        var folder = new RecordingFolder(Path.Combine(videos, $"{T("Lesson", "Ders")} {DateTime.Now:yyyy-MM-dd HH.mm.ss}{T(Suffixes[0], Suffixes[1])}"));
        Directory.CreateDirectory(folder._path);
        return folder;
    }

    public static IEnumerable<RecordingFolder> Interrupted() =>
        from place in Places
        where Directory.Exists(place)
        from path in Directory.GetDirectories(place)
        where Suffixes.Any(path.EndsWith)
        select new RecordingFolder(path);

    public string PartPath(int number) => Path.Combine(_path, number + ".mp4");

    /// <summary>Makes the finished video next to the folder and returns its path.</summary>
    public async Task<string> FinishAsync()
    {
        string output = FreeName(_path.Substring(0, _path.Length - Suffixes.First(_path.EndsWith).Length));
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
        if (name.Length == 0 || name == Path.GetFileNameWithoutExtension(path))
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
