using System.Buffers.Binary;
using System.Text;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public sealed class EmbeddedVideoCoverReaderTests
{
    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3];

    private static byte[] Atom(string type, params byte[][] payload)
    {
        byte[] body = payload.SelectMany(part => part).ToArray();
        byte[] result = new byte[body.Length + 8];
        BinaryPrimitives.WriteUInt32BigEndian(result, (uint)result.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(result, 4);
        body.CopyTo(result, 8);
        return result;
    }

    private static byte[] Ebml(byte[] id, params byte[][] payload)
    {
        byte[] body = payload.SelectMany(part => part).ToArray();
        return [.. id, (byte)(0x80 | body.Length), .. body];
    }

    [Test]
    public async Task Read_Mp4FindsCoverAfterVideoData()
    {
        byte[] input = [.. Atom("mdat", new byte[100]), .. Atom("moov", Atom("udta",
            Atom("meta", new byte[4], Atom("ilst", Atom("covr", Atom("data", new byte[8], Png))))))];
        using var stream = new MemoryStream(input);
        await Assert.That(EmbeddedVideoCoverReader.Read(stream, ".mp4")!.SequenceEqual(Png)).IsTrue();
    }

    [Test]
    public async Task Read_MatroskaFindsNamedCoverButIgnoresOtherImages()
    {
        byte[] attachment = Ebml([0x61, 0xa7],
            Ebml([0x46, 0x6e], Encoding.UTF8.GetBytes("cover.png")),
            Ebml([0x46, 0x60], Encoding.UTF8.GetBytes("image/png")), Ebml([0x46, 0x5c], Png));
        using var stream = new MemoryStream(Ebml([0x18, 0x53, 0x80, 0x67], Ebml([0x19, 0x41, 0xa4, 0x69], attachment)));
        await Assert.That(EmbeddedVideoCoverReader.Read(stream, ".mkv")!.SequenceEqual(Png)).IsTrue();
        byte[] other = Ebml([0x61, 0xa7],
            Ebml([0x46, 0x6e], Encoding.UTF8.GetBytes("back.png")),
            Ebml([0x46, 0x60], Encoding.UTF8.GetBytes("image/png")), Ebml([0x46, 0x5c], Png));
        using var otherStream = new MemoryStream(Ebml([0x18, 0x53, 0x80, 0x67], Ebml([0x19, 0x41, 0xa4, 0x69], other)));
        await Assert.That(EmbeddedVideoCoverReader.Read(otherStream, ".mkv")).IsNull();
    }

    [Test]
    public async Task Read_InvalidOrOversizedAtomDoesNotAllocateOrThrow()
    {
        using var stream = new MemoryStream(new byte[] { 255, 255, 255, 255, 109, 111, 111, 118 });
        await Assert.That(EmbeddedVideoCoverReader.Read(stream, ".mp4")).IsNull();
        using var truncated = new MemoryStream(new byte[] { 0, 0, 0, 1, 109, 111, 111, 118, 0 });
        await Assert.That(EmbeddedVideoCoverReader.Read(truncated, ".mov")).IsNull();
    }

    [Test]
    public async Task Read_NoCoverOrUnsupportedContainerReturnsNull()
    {
        using var stream = new MemoryStream(Atom("mdat", Png));
        await Assert.That(EmbeddedVideoCoverReader.Read(stream, ".mp4")).IsNull();
        stream.Position = 0;
        await Assert.That(EmbeddedVideoCoverReader.Read(stream, ".avi")).IsNull();
    }
}