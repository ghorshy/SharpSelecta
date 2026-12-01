using System.Reflection;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SharpSelecta.App.Services;
using SharpSelecta.App.Styles;
using SharpSelecta.App.ViewModels;
using SharpSelecta.Core.Audio;
using SharpSelecta.Core.Library;
using SharpSelecta.Core.Playback;

namespace SharpSelecta.Benchmarks;

[MemoryDiagnoser]
public class AppLibraryBenchmarks
{
    private const int TrackCount = 20_000;

    private static readonly ThemeLayout Layout = new(
        TileSizeDefault: 160, TileSizeMin: 144, TileSizeMax: 320, TileSizeStep: 10, TileSpacing: 4, TilePadding: 6, RightColumnWidth: 220);

    private string _root = "";
    private LibraryViewModel _library = null!;
    private Action<string> _applySearch = null!;
    private List<Track> _tracks = [];
    private List<Track> _edited = [];
    private bool _showEdited;

    [Params("", "love", "lvdrm")]
    public string Query { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"sharpselecta-bench-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        var start = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        _tracks = SyntheticLibrary.Tracks(TrackCount)
            .Select((t, i) => t with { DateAddedUtc = start.AddMinutes((i * 7919) % TrackCount) })
            .ToList();
        _edited = _tracks.Select((t, i) => i % 500 == 0 ? t with { Title = t.Title + " (Edit)" } : t).ToList();

        var settings = new SettingsStore(Path.Combine(_root, "settings.json"));
        var playback = new PlaybackControlsViewModel(Substitute.For<IAudioEngine>(), new PlaybackQueue(), settings, NullLogger<PlaybackControlsViewModel>.Instance);
        _library = new LibraryViewModel(
            Substitute.For<IFilePickerService>(), playback, Substitute.For<IFileManagerService>(), settings, Layout, NullLogger<LibraryViewModel>.Instance);
        _library.Tracks.ReplaceAll(_tracks.Select(t => new LibraryTrackViewModel(t, _library)));
        _library.Grid.SetViewportWidth(1400);
        _library.RecentlyAddedGrid.SetViewportWidth(1400);

        var fields = typeof(LibrarySearchViewModel).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
        var query = fields.Single(f => f.Name.Contains(nameof(LibrarySearchViewModel.Query)));
        var applied = fields.Single(f => f.Name == nameof(LibrarySearchViewModel.Applied));
        _applySearch = text =>
        {
            query.SetValue(_library.Search, text);
            ((EventHandler?)applied.GetValue(_library.Search))?.Invoke(_library.Search, EventArgs.Empty);
        };
        _applySearch(Query);
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    private bool _upperCase;

    [Benchmark]
    public int SearchApplied()
    {
        _upperCase = !_upperCase;
        _applySearch(_upperCase ? Query.ToUpperInvariant() : Query);
        return _library.DisplayedTracks.Count;
    }

    [Benchmark]
    public int LibraryChanged()
    {
        _showEdited = !_showEdited;
        _library.Tracks.SyncTo(_showEdited ? _edited : _tracks, item => item.Track, track => track.FilePath,
            track => new LibraryTrackViewModel(track, _library), (item, track) => item.Update(track));
        return _library.DisplayedTracks.Count;
    }
}
