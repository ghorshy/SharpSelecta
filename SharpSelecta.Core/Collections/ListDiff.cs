namespace SharpSelecta.Core.Collections;

public abstract record ListEdit<T>(int Index)
{
    public sealed record Remove(int Index) : ListEdit<T>(Index);

    public sealed record Insert(int Index, T Item) : ListEdit<T>(Index);

    public sealed record Replace(int Index, T Item) : ListEdit<T>(Index);
}

public static class ListDiff
{
    // Edits are applied in order. Null when keys repeat or the kept items changed their order -
    // the caller rebuilds the whole list then.
    public static IReadOnlyList<ListEdit<T>>? Compute<T, TKey>(
        IReadOnlyList<T> current,
        IReadOnlyList<T> target,
        Func<T, TKey> keyOf,
        IEqualityComparer<TKey>? keyComparer = null,
        IEqualityComparer<T>? itemComparer = null)
        where TKey : notnull
    {
        itemComparer ??= EqualityComparer<T>.Default;

        var targetIndexByKey = new Dictionary<TKey, int>(target.Count, keyComparer);
        for (var i = 0; i < target.Count; i++)
        {
            if (!targetIndexByKey.TryAdd(keyOf(target[i]), i))
                return null;
        }

        // Each current item's target index (-1 when it goes away), so no key is computed or hashed twice.
        var targetIndexOfCurrent = new int[current.Count];
        var currentKeys = new HashSet<TKey>(current.Count, keyComparer);
        var previousTargetIndex = -1;
        var removeCount = 0;
        for (var i = 0; i < current.Count; i++)
        {
            var key = keyOf(current[i]);
            if (!currentKeys.Add(key))
                return null;

            if (targetIndexByKey.TryGetValue(key, out var targetIndex))
            {
                if (targetIndex < previousTargetIndex)
                    return null;

                previousTargetIndex = targetIndex;
            }
            else
            {
                targetIndex = -1;
                removeCount++;
            }

            targetIndexOfCurrent[i] = targetIndex;
        }

        var keptCount = current.Count - removeCount;
        var edits = new List<ListEdit<T>>(removeCount + target.Count - keptCount);
        for (var i = current.Count - 1; i >= 0; i--)
        {
            if (targetIndexOfCurrent[i] < 0)
                edits.Add(new ListEdit<T>.Remove(i));
        }

        var currentIndex = NextKept(targetIndexOfCurrent, 0);
        for (var i = 0; i < target.Count; i++)
        {
            if (currentIndex < current.Count && targetIndexOfCurrent[currentIndex] == i)
            {
                if (!itemComparer.Equals(current[currentIndex], target[i]))
                    edits.Add(new ListEdit<T>.Replace(i, target[i]));

                currentIndex = NextKept(targetIndexOfCurrent, currentIndex + 1);
            }
            else
            {
                edits.Add(new ListEdit<T>.Insert(i, target[i]));
            }
        }

        return edits;
    }

    private static int NextKept(int[] targetIndexOfCurrent, int from)
    {
        var offset = targetIndexOfCurrent.AsSpan(from).IndexOfAnyExcept(-1);
        return offset < 0 ? targetIndexOfCurrent.Length : from + offset;
    }
}
