using System.Text;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class FlacLyricsReaderTests
{
    [Test]
    [Arguments("LYRICS")]
    [Arguments("lyrics")]
    [Arguments("UNSYNCEDLYRICS")]
    public async Task ReadAsync_TimedBilingualTag_CombinesAndSeeks(string key)
    {
        using var stream = Create(key + "=[00:04.24]夜の世界\n[00:04.24]夜晚的世界\n[00:14.20]Next");
        var result = await FlacLyricsReader.ReadAsync(stream, default);
        await Assert.That(result!.Lines.Count).IsEqualTo(2);
        await Assert.That(result.Lines[0].Text).IsEqualTo("夜の世界\n夜晚的世界");
        await Assert.That(result.FindLineIndex(TimeSpan.FromSeconds(5))).IsEqualTo(0);
        await Assert.That(result.FindLineIndex(TimeSpan.FromSeconds(15))).IsEqualTo(1);
    }

    [Test]
    [Arguments("TITLE=Song")]
    [Arguments("LYRICS=Untimed text")]
    public async Task ReadAsync_NoTimedLyrics_ReturnsNull(string comment)
    {
        using var stream = Create(comment);
        await Assert.That(await FlacLyricsReader.ReadAsync(stream, default)).IsNull();
    }

    [Test]
    public async Task ReadAsync_StandardTag_TakesPrecedence()
    {
        using var stream = Create("LYRICS=[00:01]Preferred", "UNSYNCEDLYRICS=[00:01]Fallback");
        var result = await FlacLyricsReader.ReadAsync(stream, default);
        await Assert.That(result!.Lines[0].Text).IsEqualTo("Preferred");
    }

    [Test]
    public async Task ReadAsync_TruncatedBlock_Rejects()
    {
        using var stream = Create("LYRICS=[00:01]Text");
        stream.SetLength(stream.Length - 1);
        await Assert.That(async () => await FlacLyricsReader.ReadAsync(stream, default)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task ReadAsync_InvalidVendorLength_Rejects()
    {
        using var stream = Create("LYRICS=[00:01]Text");
        stream.Position = 15;
        stream.Write([255, 255, 255, 255]);
        stream.Position = 0;
        await Assert.That(async () => await FlacLyricsReader.ReadAsync(stream, default)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task ReadAsync_Canceled_Stops()
    {
        using var stream = Create("LYRICS=[00:01]Text");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.That(async () => await FlacLyricsReader.ReadAsync(stream, cancellation.Token)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task ReadAsync_OtherFormat_ReturnsNull()
    {
        using var stream = new MemoryStream("OggS"u8.ToArray());
        await Assert.That(await FlacLyricsReader.ReadAsync(stream, default)).IsNull();
    }

    private static MemoryStream Create(params string[] comments)
    {
        using var payload = new MemoryStream();
        using (var writer = new BinaryWriter(payload, Encoding.UTF8, true))
        {
            writer.Write(0);
            writer.Write(comments.Length);
            foreach (string comment in comments)
            {
                byte[] text = Encoding.UTF8.GetBytes(comment);
                writer.Write(text.Length);
                writer.Write(text);
            }
        }

        var stream = new MemoryStream();
        stream.Write("fLaC"u8);
        // Skip an unrelated metadata block, just as for artwork or padding.
        stream.Write([6, 0, 0, 3, 1, 2, 3]);
        int length = (int)payload.Length;
        stream.Write([132, (byte)(length >> 16), (byte)(length >> 8), (byte)length]);
        stream.Write(payload.ToArray());
        stream.Position = 0;
        return stream;
    }
}