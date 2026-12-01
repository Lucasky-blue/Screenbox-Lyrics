using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading;

namespace Screenbox.Core.Helpers;

/// <summary>Reads MP4 covr atoms and Matroska cover attachments without decoding video.</summary>
public static class EmbeddedVideoCoverReader
{
    private const int MaximumImageBytes = 20 * 1024 * 1024;
    private const int MaximumElements = 20000;

    /// <summary>Returns embedded image bytes for supported containers, or null when absent/malformed.</summary>
    public static byte[]? Read(Stream stream, string extension, CancellationToken cancellationToken = default)
    {
        if (!stream.CanRead || !stream.CanSeek) return null;
        int budget = MaximumElements;
        try
        {
            return extension.ToLowerInvariant() switch
            {
                ".mp4" or ".m4v" or ".mov" => ReadAtoms(stream, stream.Length, 0, false, ref budget, cancellationToken),
                ".mkv" or ".webm" => ReadMatroska(stream, stream.Length, 0, ref budget, cancellationToken),
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or OverflowException or ArgumentException)
        {
            return null;
        }
    }

    private static byte[]? ReadAtoms(Stream stream, long end, int depth, bool cover,
        ref int budget, CancellationToken token)
    {
        if (depth > 8) return null;
        Span<byte> header = stackalloc byte[8];
        while (end - stream.Position >= 8 && --budget >= 0)
        {
            token.ThrowIfCancellationRequested();
            long start = stream.Position;
            stream.ReadExactly(header);
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(header);
            string type = Encoding.ASCII.GetString(header[4..]);
            int headerSize = 8;
            if (size == 1)
            {
                stream.ReadExactly(header);
                size = BinaryPrimitives.ReadUInt64BigEndian(header);
                headerSize = 16;
            }
            if (size == 0) size = (ulong)(end - start);
            if (size < (ulong)headerSize || size > (ulong)(end - start)) return null;
            long next = checked(start + (long)size);
            if (cover && type == "data" && next - stream.Position >= 8)
            {
                // Full-box type indicator and locale precede JPEG/PNG bytes.
                stream.Position += 8;
                byte[]? image = ReadImage(stream, next - stream.Position);
                if (image is not null) return image;
            }
            else if (type is "moov" or "udta" or "meta" or "ilst" or "covr")
            {
                if (type == "meta")
                {
                    if (next - stream.Position < 4) return null;
                    stream.Position += 4;
                }
                byte[]? image = ReadAtoms(stream, next, depth + 1, type == "covr", ref budget, token);
                if (image is not null) return image;
            }
            stream.Position = next;
        }
        return null;
    }

    private static byte[]? ReadMatroska(Stream stream, long end, int depth, ref int budget, CancellationToken token)
    {
        if (depth > 3) return null;
        while (stream.Position < end && --budget >= 0)
        {
            token.ThrowIfCancellationRequested();
            if (!ReadElement(stream, end, out ulong id, out long next)) return null;
            if (id is 0x18538067 or 0x1941A469) // Segment / Attachments
            {
                byte[]? image = ReadMatroska(stream, next, depth + 1, ref budget, token);
                if (image is not null) return image;
            }
            else if (id == 0x61A7) // AttachedFile
            {
                byte[]? image = ReadAttachment(stream, next, ref budget, token);
                if (image is not null) return image;
            }
            else if (id == 0x1F43B675 && next == end)
            {
                // Unknown-size clusters cannot safely be skipped without a full demuxer.
                return null;
            }
            stream.Position = next;
        }
        return null;
    }

    private static byte[]? ReadAttachment(Stream stream, long end, ref int budget, CancellationToken token)
    {
        string name = string.Empty;
        string mime = string.Empty;
        long dataStart = 0;
        long dataLength = 0;
        while (stream.Position < end && --budget >= 0)
        {
            token.ThrowIfCancellationRequested();
            if (!ReadElement(stream, end, out ulong id, out long next)) return null;
            long length = next - stream.Position;
            if (id is 0x466E or 0x4660 && length <= 4096)
            {
                byte[] text = new byte[(int)length];
                stream.ReadExactly(text);
                if (id == 0x466E) name = Encoding.UTF8.GetString(text).TrimEnd('\0');
                else mime = Encoding.UTF8.GetString(text).TrimEnd('\0');
            }
            else if (id == 0x465C)
            {
                dataStart = stream.Position;
                dataLength = length;
            }
            stream.Position = next;
        }
        // Do not mistake embedded fonts, back covers or arbitrary attachments for front artwork.
        string stem = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        if (stem is not ("cover" or "cover_land" or "folder" or "front" or "poster") ||
            mime is not ("image/jpeg" or "image/png")) return null;
        stream.Position = dataStart;
        return ReadImage(stream, dataLength);
    }

    private static bool ReadElement(Stream stream, long end, out ulong id, out long next)
    {
        id = 0;
        next = end;
        if (!ReadVint(stream, true, out id, out _) ||
            !ReadVint(stream, false, out ulong size, out bool unknown) || stream.Position > end) return false;
        if (unknown) return true;
        if (size > (ulong)(end - stream.Position)) return false;
        next = stream.Position + (long)size;
        return true;
    }

    private static bool ReadVint(Stream stream, bool keepMarker, out ulong value, out bool unknown)
    {
        value = 0;
        unknown = false;
        int first = stream.ReadByte();
        if (first <= 0) return false;
        int length = 1;
        int mask = 0x80;
        while ((first & mask) == 0) { mask >>= 1; length++; }
        if (length > (keepMarker ? 4 : 8)) return false;
        value = (ulong)(keepMarker ? first : first & (mask - 1));
        for (int i = 1; i < length; i++)
        {
            int part = stream.ReadByte();
            if (part < 0) return false;
            value = (value << 8) | (uint)part;
        }
        unknown = !keepMarker && value == ((1UL << (7 * length)) - 1);
        return true;
    }

    private static byte[]? ReadImage(Stream stream, long length)
    {
        if (length < 8 || length > MaximumImageBytes || length > stream.Length - stream.Position) return null;
        byte[] data = new byte[(int)length];
        stream.ReadExactly(data);
        bool jpeg = data[0] == 0xff && data[1] == 0xd8 && data[2] == 0xff;
        bool png = data.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        return jpeg || png ? data : null;
    }
}