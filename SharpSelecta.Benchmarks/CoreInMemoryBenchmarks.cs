using BenchmarkDotNet.Attributes;
using SharpSelecta.Core.Collections;
using SharpSelecta.Core.Library;

namespace SharpSelecta.Benchmarks;

[MemoryDiagnoser]
public class CoreInMemoryBenchmarks
{
    private const int TrackCount = 20_000;

    private List<Track> _tracks = [];
    private List<Track> _edited = [];
    private string _m3u = "";

    [Params("love", "lvdrm", "xyzzq")]
    public string Query { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _tracks = SyntheticLibrary.Tracks(TrackCount);

        // 1% removed, 1% retagged, a few added: what a typical reconcile hands the list views.
        _edited = _tracks.Where((_, i) => i % 100 != 0)
            .Select((t, i) => i % 100 == 50 ? t with { Title = t.Title + " (Remix)" } : t)
            .Concat(SyntheticLibrary.Tracks(50, seed: 7).Select(t => t with { FilePath = t.FilePath + ".new" }))
            .ToList();

        _m3u = M3uPlaylistFile.Write(_tracks.Take(5000).Select(t => (t.FilePath, t.Duration, t.Artist ?? "", t.Title ?? "")).ToList());
    }

    [Benchmark]
    public int FuzzySearchAll()
    {
        var hits = 0;
        foreach (var track in _tracks)
        {
            if (FuzzySearch.Score(track, Query) is not null)
                hits++;
        }

        return hits;
    }

    [Benchmark]
    public int ListDiffCompute() =>
        ListDiff.Compute(_tracks, _edited, t => t.FilePath, StringComparer.Ordinal)!.Count;

    [Benchmark]
    public int GroupByAlbumKey() => _tracks.GroupBy(AlbumKey.Of).Count();

    [Benchmark]
    public int ArtistListSplit()
    {
        var count = 0;
        foreach (var track in _tracks)
            count += ArtistList.Split(track.Artist).Count;

        return count;
    }

    [Benchmark]
    public int M3uParse() => M3uPlaylistFile.ParsePaths(_m3u, "/music").Count;
}
