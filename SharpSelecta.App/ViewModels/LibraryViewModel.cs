using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SharpSelecta.App.Collections;
using SharpSelecta.App.Resources;
using SharpSelecta.App.Services;
using SharpSelecta.App.Styles;
using SharpSelecta.Core.AlbumArt;
using SharpSelecta.Core.Conversion;
using SharpSelecta.Core.Library;

namespace SharpSelecta.App.ViewModels;

public partial class LibraryViewModel : ViewModelBase, ISettingsCategoryViewModel
{
    private readonly IFilePickerService _filePickerService;
    private readonly PlaybackControlsViewModel _playbackControls;
    private readonly IFileManagerService _fileManagerService;
    private readonly SettingsStore _settings;
    private readonly ILogger<LibraryViewModel> _logger;
    private int _reconcileGeneration;
    private readonly IReadOnlyList<IAlbumArtProvider> _albumArtProviders;
    private readonly TrackConversionService? _conversionService;

    public string ShowInFileManagerLabel => _fileManagerService.ActionLabel;

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public LibraryFoldersViewModel Folders { get; }

    public string DisplayName => Strings.SettingsCategoryLibrary;

    public bool HasPendingChanges => Folders.HasPendingChanges || WatchFolders != IsWatchingFolders;

    ICommand ISettingsCategoryViewModel.ApplyCommand => ApplySettingsCommand;

    ICommand ISettingsCategoryViewModel.CancelCommand => CancelSettingsCommand;

    // The checkbox; IsWatchingFolders is what's applied.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingChanges))]
    public partial bool WatchFolders { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingChanges))]
    public partial bool IsWatchingFolders { get; private set; }

    [RelayCommand]
    private async Task ApplySettingsAsync()
    {
        if (WatchFolders != IsWatchingFolders)
        {
            IsWatchingFolders = WatchFolders;
            _settings.Update(s => s with { WatchLibraryFolders = WatchFolders });
        }

        await Folders.ApplyPendingChangesCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void CancelSettings()
    {
        WatchFolders = IsWatchingFolders;
        Folders.CancelPendingChangesCommand.Execute(null);
    }

    public BulkObservableCollection<LibraryTrackViewModel> Tracks { get; } = [];

    public BulkObservableCollection<LibraryTrackViewModel> DisplayedTracks { get; } = [];

    public LibrarySearchViewModel Search { get; } = new();

    private void RefreshDisplayedTracks()
    {
        if (!Search.IsActive)
        {
            DisplayedTracks.SyncTo(Tracks);
            return;
        }

        var query = Search.Query;
        var ranked = Tracks
            .Select(t => (Vm: t, Score: t.SearchScore(query)))
            .Where(x => x.Score is not null)
            .OrderByDescending(x => x.Score!.Value)
            .Select(x => x.Vm)
            .ToList();

        DisplayedTracks.SyncTo(ranked);
    }

    public bool HasTracks => Tracks.Count > 0;

    public bool NoTracks => Tracks.Count == 0;

    [ObservableProperty]
    public partial bool IsLoadingLibrary { get; set; }

    public bool ShowEmptyState => NoTracks && !IsLoadingLibrary;

    partial void OnIsLoadingLibraryChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        NotifyViewVisibilityChanged();
    }

    [ObservableProperty] public partial LibraryViewMode ViewMode { get; set; } = LibraryViewMode.TrackList;

    public LibraryViewMode ActiveViewMode
    {
        get => LibrarySection == LibrarySection.RecentlyAdded ? RecentlyAddedViewMode : ViewMode;
        set
        {
            if (LibrarySection == LibrarySection.RecentlyAdded)
                RecentlyAddedViewMode = value;
            else
                ViewMode = value;
        }
    }

    [ObservableProperty] public partial LibrarySection LibrarySection { get; set; } = LibrarySection.Library;

    [ObservableProperty] public partial LibraryViewMode RecentlyAddedViewMode { get; set; } = LibraryViewMode.TrackList;

    public bool IsTrackListViewVisible => HasTracks && !IsLoadingLibrary && LibrarySection == LibrarySection.Library && ViewMode == LibraryViewMode.TrackList;

    public bool IsAlbumGridViewVisible => HasTracks && !IsLoadingLibrary && LibrarySection == LibrarySection.Library && ViewMode == LibraryViewMode.AlbumGrid;

    public bool IsRecentlyAddedListVisible => HasTracks && !IsLoadingLibrary && LibrarySection == LibrarySection.RecentlyAdded && RecentlyAddedViewMode == LibraryViewMode.TrackList;

    public bool IsRecentlyAddedCoverArtVisible => HasTracks && !IsLoadingLibrary && LibrarySection == LibrarySection.RecentlyAdded && RecentlyAddedViewMode == LibraryViewMode.AlbumGrid;

    // No ViewMode gate here, unlike the other visibility properties - a playlist has no Cover Art mode.
    public bool IsPlaylistViewVisible => HasTracks && !IsLoadingLibrary && LibrarySection == LibrarySection.Playlist;

    private void NotifyViewVisibilityChanged()
    {
        OnPropertyChanged(nameof(IsTrackListViewVisible));
        OnPropertyChanged(nameof(IsAlbumGridViewVisible));
        OnPropertyChanged(nameof(IsRecentlyAddedListVisible));
        OnPropertyChanged(nameof(IsRecentlyAddedCoverArtVisible));
        OnPropertyChanged(nameof(IsPlaylistViewVisible));
        OnPropertyChanged(nameof(ActiveViewMode));
    }

    partial void OnViewModeChanged(LibraryViewMode value)
    {
        _settings.Update(s => s with { ViewMode = value });
        NotifyViewVisibilityChanged();
    }

    partial void OnLibrarySectionChanged(LibrarySection value)
    {
        _settings.Update(s => s with { LibrarySection = value });
        NotifyViewVisibilityChanged();
        OnPropertyChanged(nameof(PlaylistsButtonLabel));
        if (value != LibrarySection.Playlist && Playlists.HasPendingOrder)
            Playlists.RevertOrderCommand.Execute(null);
    }

    // The open playlist's name while one is shown, so the toolbar says which.
    public string PlaylistsButtonLabel =>
        LibrarySection == LibrarySection.Playlist && Playlists.SelectedPlaylistName is { } name ? name : Strings.Playlists;

    partial void OnRecentlyAddedViewModeChanged(LibraryViewMode value)
    {
        _settings.Update(s => s with { RecentlyAddedViewMode = value });
        NotifyViewVisibilityChanged();
    }

    [RelayCommand]
    private void SetViewMode(LibraryViewMode mode) => ViewMode = mode;

    [RelayCommand]
    private void SetLibrarySection(LibrarySection section) => LibrarySection = section;

    public BulkObservableCollection<LibraryTrackViewModel> RecentlyAddedTracks { get; } = [];

    // "Recently Added" is only the latest additions, not the whole library in date order.
    public const int RecentlyAddedLimit = 100;

    // The newest tracks by date added (newest first) - what the Recently Added views are made of.
    public IReadOnlyList<LibraryTrackViewModel> NewestTracks() => _newestTracks ??= Tracks
        .OrderByDescending(t => t.Track.DateAddedUtc)
        .ThenBy(t => t.Track.FilePath, StringComparer.Ordinal)
        .Take(RecentlyAddedLimit)
        .ToList();

    private IReadOnlyList<LibraryTrackViewModel>? _newestTracks;
    private IReadOnlyList<AlbumTracks>? _albumGroups;

    public IReadOnlyList<AlbumTracks> AlbumGroups() => _albumGroups ??= GroupByAlbum(Tracks);

    private static List<AlbumTracks> GroupByAlbum(IEnumerable<LibraryTrackViewModel> tracks)
    {
        var byKey = new Dictionary<AlbumKey, List<LibraryTrackViewModel>>();
        foreach (var track in tracks)
        {
            ref var albumTracks = ref CollectionsMarshal.GetValueRefOrAddDefault(byKey, AlbumKey.Of(track.Track), out _);
            (albumTracks ??= []).Add(track);
        }

        var albums = new List<AlbumTracks>(byKey.Count);
        foreach (var (key, albumTracks) in byKey)
        {
            albumTracks.Sort(CompareWithinAlbum);
            albums.Add(new AlbumTracks(key, albumTracks));
        }

        albums.Sort(static (a, b) => CompareAlbums(a.Key, b.Key));
        return albums;
    }

    private static int CompareAlbums(AlbumKey a, AlbumKey b)
    {
        var byAlbum = string.Compare(a.Album, b.Album, StringComparison.OrdinalIgnoreCase);
        return byAlbum != 0 ? byAlbum : string.Compare(a.AlbumArtist, b.AlbumArtist, StringComparison.OrdinalIgnoreCase);
    }

    private static int CompareWithinAlbum(LibraryTrackViewModel a, LibraryTrackViewModel b)
    {
        var byNumber = (a.Track.TrackNumber ?? int.MaxValue).CompareTo(b.Track.TrackNumber ?? int.MaxValue);
        if (byNumber != 0)
            return byNumber;

        var byTitle = string.Compare(a.Track.Title, b.Track.Title, StringComparison.OrdinalIgnoreCase);
        return byTitle != 0 ? byTitle : string.CompareOrdinal(a.Track.FilePath, b.Track.FilePath);
    }

    // A search narrows what is shown, so it looks within those newest tracks, not the whole library.
    private void RefreshRecentlyAddedTracks()
    {
        var newest = NewestTracks();
        RecentlyAddedTracks.SyncTo(Search.IsActive
            ? newest.Where(t => t.SearchScore(Search.Query) is not null).ToList()
            : newest);
    }

    public AlbumGridViewModel Grid { get; }

    public AlbumGridViewModel RecentlyAddedGrid { get; }

    public PlaylistsViewModel Playlists { get; }

    public LibraryColumnsViewModel Columns { get; }

    public SettingsStore Settings => _settings;

    public LibraryViewModel(
        IFilePickerService filePickerService,
        PlaybackControlsViewModel playbackControls,
        IFileManagerService fileManagerService,
        SettingsStore settings,
        ThemeLayout layout,
        ILogger<LibraryViewModel> logger,
        IReadOnlyList<IAlbumArtProvider>? albumArtProviders = null,
        TrackConversionService? conversionService = null)
    {
        _albumArtProviders = albumArtProviders ?? [];
        _conversionService = conversionService;
        _filePickerService = filePickerService;
        _playbackControls = playbackControls;
        _fileManagerService = fileManagerService;
        _settings = settings;
        _logger = logger;

        Tracks.Changed += (_, _) => (_newestTracks, _albumGroups) = (null, null);
        Grid = new AlbumGridViewModel(this, settings, layout, _logger);
        RecentlyAddedGrid = new AlbumGridViewModel(this, settings, layout, _logger, allowUserSort: false, limitToRecentlyAdded: true);
        Playlists = new PlaylistsViewModel(this, settings);
        Playlists.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlaylistsViewModel.SelectedPlaylistName))
                OnPropertyChanged(nameof(PlaylistsButtonLabel));
        };
        Columns = new LibraryColumnsViewModel(settings);
        Folders = new LibraryFoldersViewModel(filePickerService, settings, ReconcileFoldersAsync);
        IsWatchingFolders = WatchFolders = settings.Current.WatchLibraryFolders;
        ApplyAutoDjSource(settings.Current.AutoDjSourcePlaylistId);

        Search.Applied += (_, _) =>
        {
            RefreshDisplayedTracks();
            RefreshRecentlyAddedTracks();
        };

        Tracks.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(HasTracks));
            OnPropertyChanged(nameof(NoTracks));
            OnPropertyChanged(nameof(ShowEmptyState));
            NotifyViewVisibilityChanged();
            RefreshDisplayedTracks();
            RefreshRecentlyAddedTracks();
        };

        _playbackControls.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlaybackControlsViewModel.CurrentTrack))
            {
                Grid.SetPlayingTrack(_playbackControls.CurrentTrack?.FilePath);
                RecentlyAddedGrid.SetPlayingTrack(_playbackControls.CurrentTrack?.FilePath);
            }
        };

        Folders.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LibraryFoldersViewModel.HasPendingChanges))
            {
                OnPropertyChanged(nameof(HasPendingChanges));
            }
        };
    }

    public async Task InitializeAsync()
    {
        var saved = _settings.Current;
        ViewMode = saved.ViewMode;
        LibrarySection = saved.LibrarySection;
        RecentlyAddedViewMode = saved.RecentlyAddedViewMode;

        if (LibrarySection == LibrarySection.Playlist)
        {
            RestoreSelectedPlaylist();
        }

        var folderPaths = saved.LibraryFolderPaths;
        if (folderPaths is not null)
        {
            Folders.Restore(folderPaths);

            var (hydrated, hydrateMs) = await Task.Run(() => Timed(() => LibraryIndexStore.LoadIndexed(_settings.FilePath, folderPaths)));
            if (hydrated.Count > 0)
            {
                _logger.LogInformation("Hydrated {TrackCount} tracks from index in {ElapsedMs} ms", hydrated.Count, hydrateMs);
                Tracks.ReplaceAll(hydrated.Select(track => new LibraryTrackViewModel(track, this)));
            }

            await ReconcileFoldersAsync();
        }
    }

    // Restores the playlist that was selected when the app last quit while viewing it. If it was
    // since deleted, falls back to Library instead of leaving the user on an empty dead Playlist view.
    private void RestoreSelectedPlaylist()
    {
        var savedPlaylistId = _settings.Current.SelectedPlaylistId;
        Playlists.RefreshPlaylists();

        if (savedPlaylistId is not null && Playlists.Playlists.Any(p => p.Id == savedPlaylistId))
        {
            Playlists.SelectPlaylist(savedPlaylistId);
        }
        else
        {
            LibrarySection = LibrarySection.Library;
        }
    }

    [RelayCommand]
    private Task RescanAsync() => ReconcileFoldersAsync();

    private async Task ReconcileFoldersAsync()
    {
        var reconcile = ++_reconcileGeneration;
        if (!Folders.HasFolders)
        {
            Tracks.ReplaceAll([]);
            StatusMessage = null;
            _ = PruneArtworkCacheAsync([], reconcile);
            return;
        }

        var folderPaths = Folders.Paths.ToList();
        var showSpinner = Tracks.Count == 0;
        if (showSpinner)
        {
            IsLoadingLibrary = true;
        }

        try
        {
            var (result, reconcileMs) = await Task.Run(() => Timed(() => LibraryIndexStore.Reconcile(_settings.FilePath, folderPaths)));

            _logger.LogInformation("Reconciled {TrackCount} tracks in {ElapsedMs} ms", result.Tracks.Count, reconcileMs);
            SyncTracks(result.Tracks);
            foreach (var move in result.Moves)
            {
                await _playbackControls.ReplaceTrackFileAsync(move.OldFilePath, move.Track);
            }

            // A playlist's rows depend on which of its files are in the index, which a rescan may have changed.
            Playlists.RefreshTracks();
            StatusMessage = result.FailedFolders.Count > 0
                ? Strings.FailedToScanFolder(string.Join(", ", result.FailedFolders))
                : null;
            _ = PruneArtworkCacheAsync(result.Tracks, reconcile);
        }
        finally
        {
            if (showSpinner)
            {
                IsLoadingLibrary = false;
            }
        }
    }

    private static (T Result, long ElapsedMs) Timed<T>(Func<T> work)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = work();
        return (result, stopwatch.ElapsedMilliseconds);
    }

    // Applied as a diff by file path, so selection, scroll and the expanded album survive a rescan.
    private void SyncTracks(IReadOnlyList<Track> tracks)
    {
        if (Tracks.Count == 0)
        {
            if (tracks.Count > 0)
                Tracks.ReplaceAll(tracks.Select(track => new LibraryTrackViewModel(track, this)));

            return;
        }

        Tracks.SyncTo(tracks, item => item.Track, track => track.FilePath,
            track => new LibraryTrackViewModel(track, this), (item, track) => item.Update(track));

        if (_selectedTracksInOrder.Count > 0)
        {
            var byPath = Tracks.ToDictionary(item => item.Track.FilePath, item => item.Track);
            _selectedTracksInOrder = [.. _selectedTracksInOrder.Select(t => byPath.GetValueOrDefault(t.FilePath)).OfType<Track>()];
        }
    }

    private Task PruneArtworkCacheAsync(IReadOnlyList<Track> tracks, int reconcile)
    {
        var cacheDirectory = AlbumGridViewModel.ArtworkCacheDirectoryFor(_settings.FilePath);
        return Task.Run(() =>
        {
            if (reconcile != Volatile.Read(ref _reconcileGeneration))
                return;

            try
            {
                var deleted = AlbumArtworkCache.Prune(cacheDirectory, tracks.Select(AlbumGridViewModel.ArtworkKey));
                if (deleted > 0)
                {
                    _logger.LogInformation("Pruned {Count} stale artwork thumbnails", deleted);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to prune the artwork cache");
            }
        });
    }

    [RelayCommand]
    private Task PlayNowAsync(Track track)
    {
        SetAutoDjSource(null);
        return _playbackControls.PlayNowAsync(track);
    }

    // The menu's Play Now: always insert-and-play, whatever the double-click setting says.
    [RelayCommand]
    private Task PlayTrackItemAsync(LibraryTrackViewModel item)
    {
        SetAutoDjSourceForSection();
        return _playbackControls.PlayNowAsync(item.Track);
    }

    // A double-click on a track; shownInOrder is the list as displayed (sorted and filtered), for Play from here.
    public Task StartTrackAsync(LibraryTrackViewModel clicked, IReadOnlyList<LibraryTrackViewModel> shownInOrder)
    {
        var index = shownInOrder.ToList().IndexOf(clicked);
        var fromHere = index < 0 ? [clicked] : shownInOrder.Skip(index).Where(t => !t.IsMissing);
        return StartAsync([clicked.Track], [.. fromHere.Select(t => t.Track)]);
    }

    public Task StartTracksAsync(IReadOnlyList<Track> tracks) => tracks.Count == 0 ? Task.CompletedTask : StartAsync(tracks, tracks);

    private Task StartAsync(IReadOnlyList<Track> clicked, IReadOnlyList<Track> fromHere)
    {
        var action = _settings.Current.TrackStartAction;
        // Like the menu's Add to queue, appending behind what's playing leaves the Auto DJ source alone.
        if (action != TrackStartAction.AddToQueue || _playbackControls.CurrentTrack is null)
            SetAutoDjSourceForSection();

        // With Auto DJ on the rest isn't queued in order - the clicked track starts and Auto DJ adds
        // random ones from the same source after it.
        if (_playbackControls.IsAutoDjEnabled)
            fromHere = clicked;

        return _playbackControls.StartAsync(action, clicked, fromHere);
    }

    private void SetAutoDjSourceForSection() =>
        SetAutoDjSource(LibrarySection == LibrarySection.Playlist ? Playlists.SelectedPlaylistId : null);

    [RelayCommand]
    private Task PlayNext(Track track) => _playbackControls.PlayNext(ResolveSelection(track));

    [RelayCommand]
    private Task AddToQueue(Track track) => _playbackControls.AddToQueue(ResolveSelection(track));

    [RelayCommand]
    private void AddToPlaylist((Track Track, string PlaylistId) parameter) =>
        AddTracksToPlaylist(ResolveSelection(parameter.Track), parameter.PlaylistId);

    [RelayCommand]
    private void AddAlbumToPlaylist((AlbumViewModel Album, string PlaylistId) parameter) =>
        AddTracksToPlaylist(ResolveAlbumSelection(parameter.Album), parameter.PlaylistId);

    private void AddTracksToPlaylist(IReadOnlyList<Track> tracks, string playlistId)
    {
        var previouslySelected = Playlists.SelectedPlaylistId;
        Playlists.SelectPlaylist(playlistId);
        Playlists.AddTracksToSelectedPlaylist(tracks);
        if (previouslySelected != playlistId)
        {
            Playlists.SelectPlaylist(previouslySelected);
        }
    }

    [RelayCommand]
    private void RemoveFromPlaylist(Track track) => Playlists.RemoveFromSelectedPlaylist(track);

    // Auto DJ draws from the playlist playback was last started from, or the whole library (null) when it
    // was started anywhere else. Remembered across restarts.
    private void SetAutoDjSource(string? playlistId)
    {
        if (playlistId != _settings.Current.AutoDjSourcePlaylistId)
        {
            _settings.Update(s => s with { AutoDjSourcePlaylistId = playlistId });
        }

        ApplyAutoDjSource(playlistId);
    }

    private void ApplyAutoDjSource(string? playlistId) =>
        _playbackControls.AutoDjPool = playlistId is null ? LibraryTracks : () => PlaylistTracks(playlistId);

    private IReadOnlyList<Track> LibraryTracks() => Tracks.Select(t => t.Track).ToList();

    // A playlist that has since been deleted falls back to the library rather than silently ending Auto DJ.
    private IReadOnlyList<Track> PlaylistTracks(string playlistId) =>
        LibraryIndexStore.ListPlaylists(_settings.FilePath).Any(p => p.Id == playlistId)
            ? LibraryIndexStore.GetPlaylistTracks(_settings.FilePath, playlistId).Where(e => e.Track is not null).Select(e => e.Track!).ToList()
            : LibraryTracks();

    public CompilationFlagsViewModel CreateCompilationFlags() => new(LibraryTracks(), _logger);

    public TrackPropertiesViewModel CreateTrackProperties(Track track) => CreateTrackProperties([track]);

    public TrackPropertiesViewModel CreateTrackProperties(IReadOnlyList<Track> tracks)
    {
        var conversion = _conversionService is null ? null : new TrackConversionViewModel(tracks, _conversionService, _logger);
        var properties = new TrackPropertiesViewModel(tracks, _filePickerService, _fileManagerService, _logger, _albumArtProviders)
        {
            Conversion = conversion,
        };
        if (conversion is not null)
        {
            conversion.Converted += (_, outcomes) =>
            {
                _ = OnTracksConvertedAsync(outcomes);
                _ = properties.FollowConvertedAsync(outcomes);
            };
        }
        properties.TracksSaved += (_, updated) => OnTracksTagsSaved(updated);
        return properties;
    }

    // Converted copies join the library; an original that went to the trash hands its playlist spots and
    // queue entries to its copy.
    private async Task OnTracksConvertedAsync(IReadOnlyList<ConversionOutcome> outcomes)
    {
        foreach (var outcome in outcomes.Where(o => o.OriginalRemoved && o.Converted is not null))
        {
            LibraryIndexStore.ReplaceFileInPlaylists(_settings.FilePath, outcome.Source.FilePath, outcome.Converted!.FilePath);
            await _playbackControls.ReplaceTrackFileAsync(outcome.Source.FilePath, outcome.Converted);
        }

        await ReconcileFoldersAsync();
    }

    // Pushes tracks re-read after a tag/cover edit into everything that holds their old copies: the
    // index, the library grids, the playlist view, the queue and now-playing display.
    private void OnTracksTagsSaved(IReadOnlyList<Track> updatedTracks)
    {
        var updatedByPath = updatedTracks.ToDictionary(t => t.FilePath);
        var cacheDirectory = AlbumGridViewModel.ArtworkCacheDirectoryFor(_settings.FilePath);

        foreach (var updated in updatedTracks)
        {
            LibraryIndexStore.UpdateTrack(_settings.FilePath, updated);

            // The album's cached thumbnail may show the old cover (or sit under the old album name).
            var old = Tracks.FirstOrDefault(item => item.Track.FilePath == updated.FilePath)?.Track;
            if (old is not null)
            {
                AlbumArtworkCache.Invalidate(cacheDirectory, AlbumGridViewModel.ArtworkKey(old));
            }

            AlbumArtworkCache.Invalidate(cacheDirectory, AlbumGridViewModel.ArtworkKey(updated));
        }

        var previous = Tracks.Where(item => updatedByPath.ContainsKey(item.Track.FilePath)).Select(item => item.Track).ToList();
        foreach (var grid in new[] { Grid, RecentlyAddedGrid })
        {
            grid.MarkArtworkStale([.. previous, .. updatedTracks]);
        }

        SyncTracks([.. Tracks.Select(item => updatedByPath.GetValueOrDefault(item.Track.FilePath) ?? item.Track)]);
        Grid.RebuildIfStale();
        RecentlyAddedGrid.RebuildIfStale();

        Playlists.RefreshTracks();
        foreach (var updated in updatedTracks)
        {
            _ = _playbackControls.RefreshTrackMetadataAsync(updated);
        }
    }

    public Task<string?> PickM3uImportFileAsync() => _filePickerService.PickM3uImportFileAsync();

    public Task<string?> PickM3uExportPathAsync(string suggestedFileName) => _filePickerService.PickM3uExportPathAsync(suggestedFileName);

    private IReadOnlyList<Track> _selectedTracksInOrder = [];

    // Pushed by the view on every DataGrid selection change - DataGrid.SelectedItems doesn't
    // preserve click order, so the view tracks it there and hands the ordered list here.
    public void SetSelectedTracksInOrder(IReadOnlyList<Track> tracks) => _selectedTracksInOrder = tracks;

    // Right-clicking inside the multi-selection acts on all of it, outside it on the clicked track only.
    // The cover art views have no multi-selection, so a stale list selection must not leak in.
    public IReadOnlyList<Track> ResolveSelection(Track clickedTrack) =>
        !IsAlbumGridViewVisible && !IsRecentlyAddedCoverArtVisible && _selectedTracksInOrder.Contains(clickedTrack)
            ? _selectedTracksInOrder
            : [clickedTrack];

    // Like ResolveSelection for tiles: a clicked album that is one of several selected stands for all of
    // them, in click order; any other album only for itself.
    public IReadOnlyList<Track> ResolveAlbumSelection(AlbumViewModel clicked)
    {
        var grid = new[] { Grid, RecentlyAddedGrid }.FirstOrDefault(g => g.SelectedAlbums.Count > 1 && g.SelectedAlbums.Contains(clicked));
        return grid is null ? clicked.UnderlyingTracks : [.. grid.SelectedAlbums.SelectMany(a => a.UnderlyingTracks)];
    }

    [RelayCommand]
    private Task PlayAlbumNowAsync(AlbumViewModel album)
    {
        SetAutoDjSource(null);
        return _playbackControls.PlayNowAsync(ResolveAlbumSelection(album));
    }

    [RelayCommand]
    private Task PlayAlbumNext(AlbumViewModel album) => _playbackControls.PlayNext(ResolveAlbumSelection(album));

    [RelayCommand]
    private Task AddAlbumToQueue(AlbumViewModel album) => _playbackControls.AddToQueue(ResolveAlbumSelection(album));

    public Task<bool> AreAllCompilationsAsync(IReadOnlyList<Track> tracks) =>
        Task.Run(() => tracks.Count > 0 && tracks.All(t => CompilationFlag.IsSet(t.FilePath)));

    public Task SetCompilationFlagAsync(IReadOnlyList<Track> tracks, bool isCompilation) => Task.Run(() =>
    {
        foreach (var track in tracks.Where(t => File.Exists(t.FilePath)))
        {
            try
            {
                if (CompilationFlag.IsSet(track.FilePath) != isCompilation)
                {
                    TrackTagEditor.WriteCompilationFlag(track.FilePath, isCompilation);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write the compilation flag of {FilePath}", track.FilePath);
            }
        }
    });

    public void ReportDragFailure(Exception exception) => _logger.LogError(exception, "Dragging tracks failed");

    public event EventHandler<LibraryTrackViewModel>? RevealTrackRequested;

    // Stays in the section on screen when it shows the playing track; otherwise goes to the whole library,
    // clearing a search that hides it.
    [RelayCommand]
    private void RevealPlayingTrack()
    {
        if (_playbackControls.CurrentTrack?.FilePath is not { } path || Tracks.All(t => t.Track.FilePath != path))
            return;

        if (RevealIn(LibrarySection, path))
            return;

        LibrarySection = LibrarySection.Library;
        if (RevealIn(LibrarySection.Library, path))
            return;

        Search.ClearCommand.Execute(null);
        RevealIn(LibrarySection.Library, path);
    }

    private bool RevealIn(LibrarySection section, string path)
    {
        if (section == LibrarySection.Library && ViewMode == LibraryViewMode.AlbumGrid)
            return Grid.Reveal(path);

        if (section == LibrarySection.RecentlyAdded && RecentlyAddedViewMode == LibraryViewMode.AlbumGrid)
            return RecentlyAddedGrid.Reveal(path);

        IEnumerable<LibraryTrackViewModel> shown = section switch
        {
            LibrarySection.Playlist => Playlists.Tracks,
            LibrarySection.RecentlyAdded => RecentlyAddedTracks,
            _ => DisplayedTracks,
        };

        if (shown.FirstOrDefault(t => t.Track.FilePath == path) is not { } item)
            return false;

        RevealTrackRequested?.Invoke(this, item);
        return true;
    }

    [RelayCommand]
    private Task ShowInFileManagerAsync(Track track) => _fileManagerService.RevealInFileManagerAsync(track.FilePath);

    [RelayCommand]
    private Task ShowAlbumInFileManagerAsync(AlbumViewModel album) => album.UnderlyingTracks.Count > 0
        ? _fileManagerService.RevealInFileManagerAsync(album.UnderlyingTracks[0].FilePath)
        : Task.CompletedTask;
}
