using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class AlbumPaletteTests
{
    [Test]
    public async Task ExtractAccent_EmptyAndTransparent_UseFallback()
    {
        await Assert.That(AlbumPalette.ExtractAccent([])).IsEqualTo(((byte)209, (byte)197, (byte)233));
        await Assert.That(AlbumPalette.ExtractAccent([0, 0, 255, 0])).IsEqualTo(AlbumPalette.ExtractAccent([]));
    }

    [Test]
    public async Task ExtractAccent_RedCover_PreservesHue()
    {
        var color = AlbumPalette.ExtractAccent([20, 25, 180, 255]);
        await Assert.That(color.R > color.G && color.R > color.B).IsTrue();
    }

    [Test]
    [Arguments(0, 0, 0)]
    [Arguments(255, 255, 255)]
    [Arguments(180, 20, 80)]
    [Arguments(0, 0, 255)]
    public async Task ExtractAccent_AlwaysMeetsDarkBackgroundContrast(int r, int g, int b)
    {
        var color = AlbumPalette.ExtractAccent([(byte)b, (byte)g, (byte)r, 255]);
        static double Linear(double v) => v / 255 <= 0.04045 ? v / 3294.6 : Math.Pow((v / 255 + 0.055) / 1.055, 2.4);
        double luminance = 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        await Assert.That((luminance + 0.05) / (Linear(80) + 0.05) >= 4.5).IsTrue();
    }

    [Test]
    public async Task Blur_UniformImage_PreservesColorAndInput()
    {
        byte[] original = [10, 20, 30, 255, 10, 20, 30, 255];
        var result = AlbumPalette.Blur(original, 2, 1);
        await Assert.That(result.SequenceEqual(original)).IsTrue();
        await Assert.That(ReferenceEquals(result, original)).IsFalse();
    }

    [Test]
    public async Task Blur_HardEdge_IsSmoothed()
    {
        var result = AlbumPalette.Blur([0, 0, 0, 255, 255, 255, 255, 255], 2, 1, 1);
        await Assert.That(result[0]).IsEqualTo((byte)127);
        await Assert.That(result[4]).IsEqualTo((byte)127);
    }
}