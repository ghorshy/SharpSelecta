using SharpSelecta.Core.Library;

namespace SharpSelecta.Benchmarks;

// Deterministic fake library: same seed, same tracks, so runs before and after a change compare.
internal static class SyntheticLibrary
{
    private static readonly string[] Words =
    [
        "love", "night", "dream", "fire", "summer", "blue", "heart", "dance", "light", "city",
        "rain", "gold", "shadow", "river", "storm", "echo", "velvet", "neon", "silence", "wild",
        "Zażółć", "gęślą", "jaźń", "Déjà", "Über",
    ];

    public static List<Track> Tracks(int count, int seed = 42)
    {
        var random = new Random(seed);
        var artists = Enumerable.Range(0, Math.Max(1, count / 40)).Select(_ => Phrase(random, 1, 3)).ToArray();
        var albums = Enumerable.Range(0, Math.Max(1, count / 12)).Select(_ => Phrase(random, 1, 4)).ToArray();

        var tracks = new List<Track>(count);
        for (var i = 0; i < count; i++)
        {
            var album = albums[random.Next(albums.Length)];
            var artist = random.Next(8) == 0
                ? $"{artists[random.Next(artists.Length)]}; {artists[random.Next(artists.Length)]}"
                : artists[random.Next(artists.Length)];
            var title = Phrase(random, 1, 5);
            tracks.Add(new Track($"/music/{artist}/{album}/{i:D5} {title}.flac", title)
            {
                Title = title,
                Artist = artist,
                Album = album,
                AlbumArtist = random.Next(3) == 0 ? null : artist,
                TrackNumber = random.Next(1, 20),
                Year = 1970 + random.Next(55),
                Duration = TimeSpan.FromSeconds(random.Next(90, 600)),
                SampleRate = 44100,
                BitDepth = 16,
                Bitrate = 900,
                FileType = AudioFileType.Flac,
            });
        }

        return tracks;
    }

    private static string Phrase(Random random, int min, int max) =>
        string.Join(' ', Enumerable.Range(0, random.Next(min, max + 1)).Select(_ => Words[random.Next(Words.Length)]));
}
