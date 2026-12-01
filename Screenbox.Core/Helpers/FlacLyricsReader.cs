using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>Reads timed lyrics from native FLAC Vorbis comments without decoding audio.</summary>
public static class FlacLyricsReader
{
    /// <summary>Reads LYRICS or UNSYNCEDLYRICS tags from a seekable stream; leaves ownership with the caller.</summary>
    public static async Task<LrcDocument?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellationToken);
        if (!header.AsSpan().SequenceEqual("fLaC"u8)) return null;
        for (int block = 0; block < 256; block++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await stream.ReadExactlyAsync(header, cancellationToken);
            bool last = (header[0] & 128) != 0;
            int type = header[0] & 127;
            int length = (header[1] << 16) | (header[2] << 8) | header[3];
            if (length > stream.Length - stream.Position || stream.Position + length > 64 * 1024 * 1024)
                throw new InvalidDataException("Invalid or excessive FLAC metadata.");
            if (type == 4)
            {
                if (length > 4 * LrcDocument.MaxTextLength)
                    throw new InvalidDataException("FLAC comments are too large.");
                byte[] data = new byte[length];
                await stream.ReadExactlyAsync(data, cancellationToken);
                LrcDocument? lyrics = ParseComments(data, cancellationToken);
                if (lyrics is not null) return lyrics;
            }
            else
            {
                stream.Seek(length, SeekOrigin.Current);
            }

            if (last) return null;
        }

        throw new InvalidDataException("Too many FLAC metadata blocks.");
    }

    private static LrcDocument? ParseComments(byte[] data, CancellationToken cancellationToken)
    {
        int position = 0;
        int vendorLength = ReadLength(data, ref position);
        Take(data, ref position, vendorLength);
        int count = ReadLength(data, ref position);
        if (count > (data.Length - position) / 4) throw new InvalidDataException("Invalid FLAC comment count.");
        LrcDocument? result = null;
        var utf8 = new UTF8Encoding(false, true);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = ReadLength(data, ref position);
            ReadOnlySpan<byte> comment = Take(data, ref position, length);
            int separator = comment.IndexOf((byte)'=');
            if (separator < 0 || separator > 32) continue;
            string key = Encoding.ASCII.GetString(comment[..separator]);
            if (!key.Equals("LYRICS", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("UNSYNCEDLYRICS", StringComparison.OrdinalIgnoreCase)) continue;
            if (comment.Length - separator - 1 > LrcDocument.MaxTextLength)
                throw new InvalidDataException("Embedded lyrics are too large.");
            LrcDocument document = LrcDocument.Parse(utf8.GetString(comment[(separator + 1)..]));
            if (document.Lines.Count > 0 && (result is null || key.Equals("LYRICS", StringComparison.OrdinalIgnoreCase)))
                result = document;
        }

        return result;
    }

    private static int ReadLength(byte[] data, ref int position)
    {
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(Take(data, ref position, 4));
        if (length > int.MaxValue) throw new InvalidDataException("Invalid FLAC comment length.");
        return (int)length;
    }

    private static ReadOnlySpan<byte> Take(byte[] data, ref int position, int length)
    {
        if (length > data.Length - position) throw new InvalidDataException("Truncated FLAC comments.");
        ReadOnlySpan<byte> result = data.AsSpan(position, length);
        position += length;
        return result;
    }
}