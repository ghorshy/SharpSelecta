using CommunityToolkit.Mvvm.ComponentModel;
using SharpSelecta.App.Formatting;
using SharpSelecta.Core.Library;

namespace SharpSelecta.App.ViewModels;

public sealed class LibraryTrackViewModel(Track track, LibraryViewModel library, bool isMissing = false) : ObservableObject
{
    private string? _scoredQuery;
    private int? _score;

    public Track Track { get; private set; } = track;

    // In place rather than a new instance, so a selected row stays selected.
    public void Update(Track track)
    {
        Track = track;
        _scoredQuery = null;
        OnPropertyChanged(string.Empty);
    }

    public int? SearchScore(string query)
    {
        if (!string.Equals(query, _scoredQuery, StringComparison.Ordinal))
        {
            _score = FuzzySearch.Score(Track, query);
            _scoredQuery = query;
        }

        return _score;
    }

    public bool IsMissing { get; } = isMissing;

    public string DisplayName => Track.DisplayName;

    public string LengthDisplay => TrackFormatting.FormatDuration(Track.Duration);

    public string SampleRateDisplay => TrackFormatting.FormatSampleRate(Track.SampleRate);

    public string BitDepthDisplay => TrackFormatting.FormatBitDepth(Track.BitDepth);

    public string BitrateDisplay => TrackFormatting.FormatBitrate(Track.Bitrate);

    public string FileTypeDisplay => TrackFormatting.FormatFileType(Track.FileType);

    public LibraryViewModel Library { get; } = library;
}
