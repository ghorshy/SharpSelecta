using System.IO.Enumeration;

namespace SharpSelecta.Core.Library;

internal static class CoverFile
{
    private static readonly string[] BaseNames = ["cover", "folder", "front"];
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png"];

    // What Directory.EnumerateFiles(directory) visits, hidden files included.
    private static readonly EnumerationOptions TopLevelOptions = new() { IgnoreInaccessible = false, AttributesToSkip = 0 };

    // BaseNames order is the priority order when a folder has several.
    public static string? Find(string trackFilePath) =>
        EnumerateAll(trackFilePath).FirstOrDefault();

    public static IEnumerable<string> EnumerateAll(string trackFilePath)
    {
        var directory = Path.GetDirectoryName(trackFilePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return [];
        }

        // Names are checked on the entry's span, so a big folder's other files cost no allocations.
        var covers = new FileSystemEnumerable<(int Priority, string Path)>(
            directory,
            static (ref entry) => (Priority(entry.FileName), entry.ToFullPath()),
            TopLevelOptions)
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory && Priority(entry.FileName) >= 0,
        }.ToList();

        covers.Sort(static (a, b) => a.Priority != b.Priority
            ? a.Priority.CompareTo(b.Priority)
            : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));
        return covers.Select(cover => cover.Path);
    }

    // Index into BaseNames, or -1 when the file isn't a cover image.
    private static int Priority(ReadOnlySpan<char> fileName)
    {
        var extension = Path.GetExtension(fileName);
        var isImage = false;
        foreach (var candidate in Extensions)
        {
            isImage |= extension.Equals(candidate, StringComparison.OrdinalIgnoreCase);
        }

        if (!isImage)
            return -1;

        var baseName = Path.GetFileNameWithoutExtension(fileName);
        for (var i = 0; i < BaseNames.Length; i++)
        {
            if (baseName.Equals(BaseNames[i], StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    // The extension is chosen from the image's magic bytes, not from wherever it came from.
    public static bool TryGetExtension(byte[] imageBytes, out string extension)
    {
        extension = imageBytes switch
        {
            [0xFF, 0xD8, ..] => ".jpg",
            [0x89, 0x50, 0x4E, 0x47, ..] => ".png",
            _ => "",
        };
        return extension.Length > 0;
    }

    public static string ExtensionFor(byte[] imageBytes) => TryGetExtension(imageBytes, out var extension)
        ? extension
        : throw new ArgumentException("Cover art must be a JPEG or PNG image.", nameof(imageBytes));
}
