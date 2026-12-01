using System.Collections.Frozen;
using System.IO.Enumeration;
using AtlTrack = ATL.Track;

namespace SharpSelecta.Core.Library;

// A file found by a scan, with the timestamp and size the enumeration already read.
internal readonly record struct ScannedAudioFile(string FilePath, DateTime LastWriteTimeUtc, long FileSizeBytes);

public static class MusicLibraryScanner
{
    public static IReadOnlyList<string> SupportedExtensions { get; } = [".mp3", ".flac", ".wav", ".m4a", ".ogg", ".aiff", ".aif"];

    // M4a is a placeholder: its codec is read from the file itself.
    private static readonly FrozenDictionary<string, AudioFileType> TypeByExtension =
        new Dictionary<string, AudioFileType>
        {
            [".mp3"] = AudioFileType.Mp3,
            [".flac"] = AudioFileType.Flac,
            [".wav"] = AudioFileType.Wav,
            [".m4a"] = AudioFileType.M4a,
            [".ogg"] = AudioFileType.Ogg,
            [".aiff"] = AudioFileType.Aiff,
            [".aif"] = AudioFileType.Aiff,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, AudioFileType>.AlternateLookup<ReadOnlySpan<char>> TypeByExtensionSpan =
        TypeByExtension.GetAlternateLookup<ReadOnlySpan<char>>();

    // What Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories) visits.
    private static readonly EnumerationOptions RecursiveOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
    };

    public static IEnumerable<string> FindAudioFiles(string folderPath)
    {
        var paths = Scan(folderPath, static (ref entry) => entry.ToFullPath());
        paths.Sort(ComparePaths);
        return paths;
    }

    // Stat-ing in parallel beats reading timestamps during the (sequential) enumeration on Linux.
    // A file deleted in between is left out, as if the scan had run a moment later.
    internal static List<ScannedAudioFile> ScanAudioFiles(string folderPath)
    {
        var paths = Scan(folderPath, static (ref entry) => entry.ToFullPath());
        paths.Sort(ComparePaths);

        var scanned = new ScannedAudioFile?[paths.Count];
        Parallel.For(0, paths.Count, i =>
        {
            var info = new FileInfo(paths[i]);
            if (info.Exists)
                scanned[i] = new ScannedAudioFile(paths[i], info.LastWriteTimeUtc, info.Length);
        });

        var files = new List<ScannedAudioFile>(scanned.Length);
        foreach (var file in scanned)
        {
            if (file is { } existing)
                files.Add(existing);
        }

        return files;
    }

    public static bool IsAudioFile(string path) => IsAudioFile(path.AsSpan());

    public static bool IsAudioFile(ReadOnlySpan<char> path) => TypeByExtensionSpan.ContainsKey(Path.GetExtension(path));

    // Case-insensitive like before; the ordinal tie-break keeps "a.mp3" and "A.mp3" in a fixed order.
    internal static int ComparePaths(string a, string b)
    {
        var byIgnoreCase = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        return byIgnoreCase != 0 ? byIgnoreCase : string.CompareOrdinal(a, b);
    }

    private static List<T> Scan<T>(string folderPath, FileSystemEnumerable<T>.FindTransform transform) =>
    [
        .. new FileSystemEnumerable<T>(folderPath, transform, RecursiveOptions)
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory && IsAudioFile(entry.FileName),
        },
    ];

    internal static Track ReadTrack(string path)
    {
        AtlConfiguration.Ensure();
        var fileName = Path.GetFileName(path);
        var fileType = FileTypeOf(path);

        try
        {
            var atlTrack = new AtlTrack(path);
            var title = TagText.NullIfBlank(atlTrack.Title);
            var displayName = title ?? Path.GetFileNameWithoutExtension(path);

            return new Track(path, displayName)
            {
                // ATL.NET reports these as 0, not null, when a file has no such tag.
                TrackNumber = atlTrack.TrackNumber is > 0 ? atlTrack.TrackNumber : null,
                DiscNumber = atlTrack.DiscNumber is > 0 ? atlTrack.DiscNumber : null,
                Title = title,
                Artist = TagText.NullIfBlank(atlTrack.Artist),
                Album = TagText.NullIfBlank(atlTrack.Album),
                AlbumArtist = TagText.NullIfBlank(atlTrack.AlbumArtist),
                Genre = TagText.NullIfBlank(atlTrack.Genre),
                Comment = TagText.NullIfBlank(atlTrack.Comment),
                Year = atlTrack.Year is > 0 ? atlTrack.Year : null,
                Duration = TimeSpan.FromSeconds(atlTrack.Duration),
                SampleRate = (int)atlTrack.SampleRate,
                BitDepth = atlTrack.BitDepth,
                Bitrate = atlTrack.Bitrate,
                FileType = fileType,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Track(path, fileName) { FileType = fileType };
        }
    }

    private static AudioFileType FileTypeOf(string path) =>
        TypeByExtensionSpan.TryGetValue(Path.GetExtension(path.AsSpan()), out var type)
            ? type == AudioFileType.M4a ? M4aTypeOf(path) : type
            : AudioFileType.Unknown;

    private static AudioFileType M4aTypeOf(string path) => Mp4File.ReadAudioCodec(path) switch
    {
        Mp4File.Alac => AudioFileType.M4aAlac,
        Mp4File.Aac => AudioFileType.M4aAac,
        _ => AudioFileType.M4a,
    };

    public static Track? ReadTrackIfExists(string filePath) => File.Exists(filePath) ? ReadTrack(filePath) : null;

    public sealed record ArtworkResult(byte[] Bytes, bool IsSeparateFile);

    public static byte[]? LoadArtwork(string filePath) => LoadArtworkWithSource(filePath)?.Bytes;

    // Embedded art wins; a cover file in the track's folder is the fallback.
    public static ArtworkResult? LoadArtworkWithSource(string filePath)
    {
        AtlConfiguration.Ensure();

        try
        {
            var embedded = new AtlTrack(filePath).EmbeddedPictures.FirstOrDefault()?.PictureData;
            if (embedded is { Length: > 0 })
            {
                return new ArtworkResult(embedded, IsSeparateFile: false);
            }

            return CoverFile.Find(filePath) is { } coverPath
                ? new ArtworkResult(File.ReadAllBytes(coverPath), IsSeparateFile: true)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool HasCoverFile(string trackFilePath) => CoverFile.Find(trackFilePath) is not null;
}
