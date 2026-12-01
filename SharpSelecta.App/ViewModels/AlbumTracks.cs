using SharpSelecta.Core.Library;

namespace SharpSelecta.App.ViewModels;

public readonly record struct AlbumTracks(AlbumKey Key, IReadOnlyList<LibraryTrackViewModel> Tracks);
