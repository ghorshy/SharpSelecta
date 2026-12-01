using System.Text;

namespace SharpSelecta.Core.Library;

public static class FuzzySearch
{
    public static int? Score(string? candidate, string query)
    {
        if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(query))
            return null;

        var exactIndex = candidate.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (exactIndex >= 0)
        {
            var atWordStart = exactIndex == 0 || !char.IsLetterOrDigit(candidate[exactIndex - 1]);
            return 1000 - exactIndex + (atWordStart ? 100 : 0);
        }

        var gapPenalty = Ascii.IsValid(candidate)
            ? AsciiSubsequenceGap(candidate, query)
            : SubsequenceGap(candidate, query);
        return gapPenalty is { } gap ? 500 - gap : null;
    }

    public static int? Score(Track track, string query)
    {
        var best = Weighted(Score(track.Title ?? track.DisplayName, query), 30);
        best = Max(best, Weighted(Score(track.Artist, query), 15));
        return Max(best, Score(track.Album, query));
    }

    private static int? Weighted(int? score, int weight) => score + weight;

    private static int? Max(int? a, int? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    // Total gap between greedily matched query characters, or null when the query isn't a subsequence.
    private static int? SubsequenceGap(ReadOnlySpan<char> candidate, ReadOnlySpan<char> query)
    {
        var qi = 0;
        var lastMatch = -1;
        var gapPenalty = 0;
        var wanted = char.ToUpperInvariant(query[0]);
        for (var ci = 0; ci < candidate.Length; ci++)
        {
            if (char.ToUpperInvariant(candidate[ci]) != wanted)
                continue;

            if (lastMatch >= 0)
                gapPenalty += ci - lastMatch - 1;

            lastMatch = ci;
            if (++qi == query.Length)
                return gapPenalty;

            wanted = char.ToUpperInvariant(query[qi]);
        }

        return null;
    }

    // Same result as SubsequenceGap for an all-ASCII candidate, skipping ahead with a vectorized search.
    private static int? AsciiSubsequenceGap(ReadOnlySpan<char> candidate, ReadOnlySpan<char> query)
    {
        var lastMatch = -1;
        var gapPenalty = 0;
        foreach (var queryChar in query)
        {
            // An ASCII character only ever upper-cases to ASCII, so a non-ASCII target can't match.
            var upper = char.ToUpperInvariant(queryChar);
            if (!char.IsAscii(upper))
                return null;

            var rest = candidate[(lastMatch + 1)..];
            var offset = char.IsAsciiLetterUpper(upper)
                ? rest.IndexOfAny(upper, (char)(upper | 0x20))
                : rest.IndexOf(upper);
            if (offset < 0)
                return null;

            if (lastMatch >= 0)
                gapPenalty += offset;

            lastMatch += offset + 1;
        }

        return gapPenalty;
    }
}
