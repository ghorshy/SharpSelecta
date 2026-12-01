using System.Buffers.Binary;

namespace SharpSelecta.Core.Library;

// ATL reports ALAC and AAC alike, so the codec is read from the MP4 itself: the first sample entry of the
// audio track's stsd box is "alac" or "mp4a".
internal static class Mp4File
{
    public const string Alac = "alac";
    public const string Aac = "mp4a";

    private static readonly uint[] SampleTablePath = [FourCc("mdia"), FourCc("minf"), FourCc("stbl"), FourCc("stsd")];
    private static readonly uint[] TrackHeaderPath = [FourCc("tkhd")];
    private static readonly uint Ftyp = FourCc("ftyp");
    private static readonly uint Moov = FourCc("moov");
    private static readonly uint Trak = FourCc("trak");
    private static readonly uint AlacType = FourCc(Alac);
    private static readonly uint AacType = FourCc(Aac);

    public static string? ReadAudioCodec(string path)
    {
        try
        {
            // Unbuffered: only a few small headers are read, each at a known offset.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
            for (var moov = new BoxReader(file, 0, file.Length); moov.MoveNext();)
            {
                if (moov.Type != Moov)
                    continue;

                for (var trak = new BoxReader(file, moov.Start, moov.End); trak.MoveNext();)
                {
                    if (trak.Type != Trak || Descend(file, trak.Start, trak.End, SampleTablePath) is not { } stsdStart)
                        continue;

                    // Version/flags (4) and entry count (4), then the first entry: size (4) and its type.
                    var entryType = ReadUInt32(file, stsdStart + 12);
                    if (entryType == AlacType)
                        return Alac;
                    if (entryType == AacType)
                        return Aac;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
        }

        return null;
    }

    public static bool HasDuplicateTrackIds(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
            if (file.Length < 8 || ReadUInt32(file, 4) != Ftyp)
                return false;

            var ids = new HashSet<uint>();
            for (var moov = new BoxReader(file, 0, file.Length); moov.MoveNext();)
            {
                if (moov.Type != Moov)
                    continue;

                for (var trak = new BoxReader(file, moov.Start, moov.End); trak.MoveNext();)
                {
                    if (trak.Type != Trak || Descend(file, trak.Start, trak.End, TrackHeaderPath) is not { } tkhdStart)
                        continue;

                    var version = ReadUInt32(file, tkhdStart) >> 24;
                    if (!ids.Add(ReadUInt32(file, tkhdStart + (version == 1 ? 20 : 12))))
                        return true;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
        }

        return false;
    }

    private static long? Descend(Stream file, long start, long end, uint[] path)
    {
        foreach (var name in path)
        {
            var found = false;
            for (var box = new BoxReader(file, start, end); box.MoveNext();)
            {
                if (box.Type != name)
                    continue;

                (start, end, found) = (box.Start, box.End, true);
                break;
            }

            if (!found)
                return null;
        }

        return start;
    }

    private static uint ReadUInt32(Stream file, long offset)
    {
        Span<byte> buffer = stackalloc byte[4];
        ReadExactly(file, buffer, offset);
        return BinaryPrimitives.ReadUInt32BigEndian(buffer);
    }

    private static void ReadExactly(Stream file, Span<byte> buffer, long offset)
    {
        file.Position = offset;
        file.ReadExactly(buffer);
    }

    private static uint FourCc(string type) =>
        (uint)type[0] << 24 | (uint)type[1] << 16 | (uint)type[2] << 8 | type[3];

    // Child boxes between start and end: each has a 4-byte big-endian size and a 4-byte type; size 1 means a
    // 64-bit size follows, size 0 means "to the end". Start/End are the box's content, after its header.
    private struct BoxReader(Stream file, long start, long end)
    {
        private long _position = start;

        public uint Type { get; private set; }
        public long Start { get; private set; }
        public long End { get; private set; }

        public bool MoveNext()
        {
            if (_position + 8 > end)
                return false;

            Span<byte> header = stackalloc byte[16];
            ReadExactly(file, header[..8], _position);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var headerLength = 8;

            if (size == 1)
            {
                ReadExactly(file, header[8..], _position + 8);
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
                headerLength = 16;
            }
            else if (size == 0)
            {
                size = end - _position;
            }

            if (size < headerLength || _position + size > end)
                return false;

            Type = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
            Start = _position + headerLength;
            End = _position + size;
            _position += size;
            return true;
        }
    }
}
