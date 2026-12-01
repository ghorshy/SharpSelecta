using System.Text;

namespace SharpSelecta.Core.Library;

public static class M3uPlaylistFile
{
    private static readonly char[] EntrySeparators = ['/', '\\'];

    public static IReadOnlyList<string> Extensions { get; } = [".m3u", ".m3u8"];

    public static IReadOnlyList<string> ParsePaths(string content, string baseDirectoryForRelativePaths)
    {
        var paths = new List<string>();
        foreach (var range in content.AsSpan().Split('\n'))
        {
            var line = content.AsSpan(range).Trim();
            if (line.IsEmpty || line[0] == '#')
            {
                continue;
            }

            paths.Add(Path.IsPathRooted(line)
                ? line.ToString()
                : Path.Combine([baseDirectoryForRelativePaths, .. line.ToString().Split(EntrySeparators, StringSplitOptions.RemoveEmptyEntries)]));
        }

        return paths;
    }

    public static string Write(IReadOnlyList<(string FilePath, TimeSpan Duration, string Artist, string Title)> tracks)
    {
        var builder = new StringBuilder();
        builder.AppendLine("#EXTM3U");
        foreach (var (filePath, duration, artist, title) in tracks)
        {
            builder.AppendLine($"#EXTINF:{(int)duration.TotalSeconds},{artist} - {title}");
            builder.AppendLine(filePath);
        }

        return builder.ToString();
    }
}
