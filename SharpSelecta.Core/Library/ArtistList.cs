namespace SharpSelecta.Core.Library;

// ATL joins multiple artists with its display separator and splits them back into native values on save.
public static class ArtistList
{
    public static IReadOnlyList<string> Split(string? artist)
    {
        if (string.IsNullOrWhiteSpace(artist))
            return [];

        var separator = ATL.Settings.DisplayValueSeparator;
        if (!artist.Contains(separator))
            return [artist.Trim()];

        var span = artist.AsSpan();
        var result = new List<string>();
        foreach (var range in span.Split(separator))
        {
            var part = span[range].Trim();
            if (!part.IsEmpty && !ContainsIgnoreCase(result, part))
                result.Add(part.ToString());
        }

        return result;
    }

    // The artists every track of an album shares (tracks with no artist are ignored), in the order the
    // first such track lists them - what an album with guests on some tracks is "by".
    public static IReadOnlyList<string> Common(IEnumerable<string?> artistValues)
    {
        List<string>? common = null;
        foreach (var value in artistValues)
        {
            var artists = Split(value);
            if (artists.Count == 0)
                continue;

            if (common is null)
                common = [.. artists];
            else
                common.RemoveAll(artist => !ContainsIgnoreCase(artists, artist));

            if (common.Count == 0)
                break;
        }

        return common ?? [];
    }

    // Null for an empty list, matching how the rest of the tag fields represent "no value".
    public static string? Join(IEnumerable<string> artists)
    {
        var normalized = Split(string.Join(ATL.Settings.DisplayValueSeparator, artists));
        return normalized.Count == 0 ? null : string.Join(ATL.Settings.DisplayValueSeparator, normalized);
    }

    private static bool ContainsIgnoreCase(IReadOnlyList<string> list, ReadOnlySpan<char> value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (value.Equals(list[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
