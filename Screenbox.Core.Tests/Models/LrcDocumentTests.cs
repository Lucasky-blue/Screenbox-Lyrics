using System.Text;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Models;

public class LrcDocumentTests
{
    [Test]
    [Arguments("[01:02]Hello", 62000)]
    [Arguments("[01:02.3]Hello", 62300)]
    [Arguments("[01:02.34]Hello", 62340)]
    [Arguments("[01:02.345]Hello", 62345)]
    [Arguments("[01:02:34]Hello", 62340)]
    public async Task Parse_TimestampPrecision_IsCorrect(string text, int milliseconds)
    {
        LrcDocument document = LrcDocument.Parse(text);
        await Assert.That(document.Lines.Count).IsEqualTo(1);
        await Assert.That(document.Lines[0].Time).IsEqualTo(TimeSpan.FromMilliseconds(milliseconds));
        await Assert.That(document.Lines[0].Text).IsEqualTo("Hello");
    }

    [Test]
    public async Task Parse_RepeatedTagsAndTranslations_AreSortedAndCombined()
    {
        LrcDocument document = LrcDocument.Parse("[00:20][00:10]Hello\n[00:10]你好\n[00:10]Hello");
        await Assert.That(document.Lines.Count).IsEqualTo(2);
        await Assert.That(document.Lines[0].Text).IsEqualTo("Hello\n你好");
        await Assert.That(document.Lines[1].Time).IsEqualTo(TimeSpan.FromSeconds(20));
    }

    [Test]
    [Arguments(500, 9500)]
    [Arguments(-500, 10500)]
    public async Task Parse_GlobalOffset_AppliesEvenAfterLyrics(int offset, int expected)
    {
        LrcDocument document = LrcDocument.Parse($"[00:10]Line\n[offset:{offset}]");
        await Assert.That(document.Lines[0].Time).IsEqualTo(TimeSpan.FromMilliseconds(expected));
    }

    [Test]
    public async Task Parse_OffsetBeforeZero_PreservesChronologicalOrder()
    {
        LrcDocument document = LrcDocument.Parse("[00:00]First\n[00:01]Second\n[offset:2000]");
        await Assert.That(document.FindLineIndex(TimeSpan.Zero)).IsEqualTo(1);
        await Assert.That(document.Lines.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments(0, -1)]
    [Arguments(9999, -1)]
    [Arguments(10000, 0)]
    [Arguments(19999, 0)]
    [Arguments(20000, 1)]
    [Arguments(99999, 1)]
    public async Task FindLineIndex_Boundaries_AreInclusive(int milliseconds, int expected)
    {
        LrcDocument document = LrcDocument.Parse("[00:10]First\n[00:20]Second");
        await Assert.That(document.FindLineIndex(TimeSpan.FromMilliseconds(milliseconds))).IsEqualTo(expected);
    }

    [Test]
    public async Task FindLineIndex_BackwardSeekAndReplay_Resynchronize()
    {
        LrcDocument document = LrcDocument.Parse("[00:10]First\n[00:20]Second");
        await Assert.That(document.FindLineIndex(TimeSpan.FromSeconds(25))).IsEqualTo(1);
        await Assert.That(document.FindLineIndex(TimeSpan.FromSeconds(12))).IsEqualTo(0);
        await Assert.That(document.FindLineIndex(TimeSpan.Zero)).IsEqualTo(-1);
    }

    [Test]
    public async Task Parse_EmptyTimedLine_ClearsDuringInstrumentalBreak()
    {
        LrcDocument document = LrcDocument.Parse("[00:01]Voice\r\n[00:02]\r[00:03]Voice again");
        await Assert.That(document.Lines[document.FindLineIndex(TimeSpan.FromSeconds(2))].Text).IsEqualTo("");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("[ar:Artist]\n[ti:Song]\nno timestamps")]
    [Arguments("[99:99]invalid\n[xx:yy]invalid\n[00:02.12345]invalid\n[offset:not a number]")]
    public async Task Parse_MissingOrMalformedLyrics_ReturnsEmpty(string? text)
    {
        LrcDocument document = LrcDocument.Parse(text);
        await Assert.That(document.Lines.Count).IsEqualTo(0);
        await Assert.That(document.FindLineIndex(TimeSpan.Zero)).IsEqualTo(-1);
    }

    [Test]
    public async Task Parse_BomAndWhitespace_RetainsUnicode()
    {
        LrcDocument document = LrcDocument.Parse("\uFEFF[00:01.00] 中文 🎵 \n   [00:02]Next");
        await Assert.That(document.Lines[0].Text).IsEqualTo("中文 🎵");
        await Assert.That(document.Lines.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Parse_OversizedInput_IsRejected()
    {
        bool rejected = false;
        try
        {
            LrcDocument.Parse(new string('x', LrcDocument.MaxTextLength + 1));
        }
        catch (InvalidDataException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
    }

    [Test]
    [Arguments("utf-8")]
    [Arguments("utf-16")]
    [Arguments("utf-16BE")]
    public async Task Decode_UnicodeWithBom_PreservesChinese(string name)
    {
        Encoding encoding = Encoding.GetEncoding(name);
        const string Text = "[00:01]中文歌词 🎵";
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(Text)];
        await Assert.That(LyricsService.Decode(bytes)).IsEqualTo(Text);
    }

    [Test]
    public async Task Decode_Gb18030_PreservesChinese()
    {
        Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(54936)!;
        const string Text = "[00:01]中文歌词";
        await Assert.That(LyricsService.Decode(encoding.GetBytes(Text))).IsEqualTo(Text);
    }
}