using System.Buffers;
using System.Collections.Concurrent;

namespace SharpSelecta.Core.Library;

public static class FuzzySearch
{
    private static readonly ConcurrentDictionary<char, SearchValues<char>> SameUpperCase = new();
    private static readonly Lazy<char[]> UpperCaseOf = new(BuildUpperCaseTable);

    [ThreadStatic]
    private static PreparedQuery? _lastQuery;

    public static int? Score(string? candidate, string query) =>
        string.IsNullOrEmpty(query) ? null : Score(candidate, Prepare(query));

    public static int? Score(Track track, string query)
    {
        if (string.IsNullOrEmpty(query))
            return null;

        var prepared = Prepare(query);
        var best = Weighted(Score(track.Title ?? track.DisplayName, prepared), 30);
        best = Max(best, Weighted(Score(track.Artist, prepared), 15));
        return Max(best, Score(track.Album, prepared));
    }

    private static int? Score(string? candidate, PreparedQuery query)
    {
        if (string.IsNullOrEmpty(candidate))
            return null;

        var exactIndex = candidate.IndexOf(query.Text, StringComparison.OrdinalIgnoreCase);
        if (exactIndex >= 0)
        {
            var atWordStart = exactIndex == 0 || !char.IsLetterOrDigit(candidate[exactIndex - 1]);
            return 1000 - exactIndex + (atWordStart ? 100 : 0);
        }

        return SubsequenceGap(candidate, query.Characters) is { } gap ? 500 - gap : null;
    }

    private static int? Weighted(int? score, int weight) => score + weight;

    private static int? Max(int? a, int? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private static int? SubsequenceGap(ReadOnlySpan<char> candidate, SearchValues<char>[] queryCharacters)
    {
        var lastMatch = -1;
        var gapPenalty = 0;
        foreach (var wanted in queryCharacters)
        {
            var offset = candidate[(lastMatch + 1)..].IndexOfAny(wanted);
            if (offset < 0)
                return null;

            if (lastMatch >= 0)
                gapPenalty += offset;

            lastMatch += offset + 1;
        }

        return gapPenalty;
    }

    private static PreparedQuery Prepare(string query)
    {
        if (_lastQuery is { } last && string.Equals(last.Text, query, StringComparison.Ordinal))
            return last;

        var characters = new SearchValues<char>[query.Length];
        for (var i = 0; i < query.Length; i++)
            characters[i] = SameUpperCase.GetOrAdd(char.ToUpperInvariant(query[i]), CharactersUpperCasingTo);

        return _lastQuery = new PreparedQuery(query, characters);
    }

    private static SearchValues<char> CharactersUpperCasingTo(char upper)
    {
        var table = UpperCaseOf.Value;
        var matching = new List<char>();
        for (var c = 0; c < table.Length; c++)
        {
            if (table[c] == upper)
                matching.Add((char)c);
        }

        return SearchValues.Create([.. matching]);
    }

    private static char[] BuildUpperCaseTable()
    {
        var characters = new char[char.MaxValue + 1];
        for (var c = 0; c < characters.Length; c++)
            characters[c] = (char)c;

        var table = new char[characters.Length];
        characters.AsSpan(..0xD800).ToUpperInvariant(table.AsSpan(..0xD800));
        characters.AsSpan(0xD800..0xE000).CopyTo(table.AsSpan(0xD800..0xE000));
        characters.AsSpan(0xE000..).ToUpperInvariant(table.AsSpan(0xE000..));
        return table;
    }

    private sealed record PreparedQuery(string Text, SearchValues<char>[] Characters);
}
