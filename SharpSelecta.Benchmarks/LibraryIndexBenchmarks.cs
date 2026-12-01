using BenchmarkDotNet.Attributes;
using SharpSelecta.Core.Library;

namespace SharpSelecta.Benchmarks;

// Real files (copies of the test fixtures) and a real SQLite index in a temp folder.
[MemoryDiagnoser]
public class LibraryIndexBenchmarks
{
    private const int FileCount = 5_000;

    private string _root = "";
    private string _settingsPath = "";
    private string[] _folders = [];

    // A library that has been listened to: every track has cached waveform peaks (8 KB each).
    [Params(false, true)]
    public bool WithPeaks { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"sharpselecta-bench-{Guid.NewGuid():N}");
        var music = Path.Combine(_root, "music");
        var fixtures = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"));
        for (var i = 0; i < FileCount; i++)
        {
            var source = fixtures[i % fixtures.Length];
            var folder = Path.Combine(music, $"Artist {i / 200:D3}", $"Album {i / 12:D4}");
            Directory.CreateDirectory(folder);
            File.Copy(source, Path.Combine(folder, $"{i:D5} track{Path.GetExtension(source)}"));
        }

        _settingsPath = Path.Combine(_root, "settings.json");
        _folders = [music];
        var tracks = LibraryIndexStore.Reconcile(_settingsPath, _folders).Tracks;
        if (WithPeaks)
        {
            var peaks = new float[2000];
            foreach (var track in tracks)
                LibraryIndexStore.SaveWaveformPeaks(_settingsPath, track.FilePath, peaks);
        }
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    [Benchmark]
    public int LoadIndexed() => LibraryIndexStore.LoadIndexed(_settingsPath, _folders).Count;

    [Benchmark]
    public int ReconcileUnchanged() => LibraryIndexStore.Reconcile(_settingsPath, _folders).Tracks.Count;

    [Benchmark]
    public int FindAudioFiles() => MusicLibraryScanner.FindAudioFiles(_folders[0]).ToList().Count;
}

[MemoryDiagnoser]
public class TrackReadBenchmarks
{
    private string _m4a = "";
    private string _mp3 = "";

    [GlobalSetup]
    public void Setup()
    {
        _m4a = Path.Combine(AppContext.BaseDirectory, "Fixtures", "untagged-track-alac.m4a");
        _mp3 = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tagged-track.mp3");
    }

    [Benchmark]
    public AudioFileType ReadM4a() => MusicLibraryScanner.ReadTrackIfExists(_m4a)!.FileType;

    [Benchmark]
    public AudioFileType ReadMp3() => MusicLibraryScanner.ReadTrackIfExists(_mp3)!.FileType;
}
