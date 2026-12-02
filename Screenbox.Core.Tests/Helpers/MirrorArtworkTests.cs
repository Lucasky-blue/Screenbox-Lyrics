using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class MirrorArtworkTests
{
    [Test]
    public async Task Extend_ReflectsDownThenRight_WithoutChangingInput()
    {
        byte[] source = [1, 0, 0, 255, 2, 0, 0, 255, 3, 0, 0, 255, 4, 0, 0, 255];
        byte[] copy = (byte[])source.Clone();
        byte[] result = MirrorArtwork.Extend(source, 2);
        byte[] expected = [1, 2, 2, 1, 3, 4, 4, 3, 3, 4, 4, 3, 1, 2, 2, 1];
        await Assert.That(result.Where((_, i) => i % 4 == 0).SequenceEqual(expected)).IsTrue();
        await Assert.That(source.SequenceEqual(copy)).IsTrue();
    }

    [Test]
    public async Task Feather_PremultipliesAndClearsEdges_PreservesCenter()
    {
        byte[] source = Enumerable.Repeat((byte)255, 64 * 64 * 4).ToArray();
        byte[] result = MirrorArtwork.Feather(source, 64);
        await Assert.That(result[3]).IsEqualTo((byte)0);
        await Assert.That(result[(32 * 64 + 32) * 4 + 3]).IsEqualTo((byte)255);
        await Assert.That(Enumerable.Range(0, 64 * 64).All(i => result[i * 4] <= result[i * 4 + 3])).IsTrue();
        await Assert.That(result[(32 * 64 + 60) * 4]).IsEqualTo(result[(32 * 64 + 60) * 4 + 3]);
        await Assert.That(source.All(v => v == 255)).IsTrue();
    }

    [Test]
    public async Task Feather_SoftensBroadVerticalBands_WithMonotonicAlphaAndClearCenter()
    {
        const int size = 101;
        byte[] source = Enumerable.Repeat((byte)255, size * size * 4).ToArray();
        byte[] result = MirrorArtwork.Feather(source, size);
        byte Alpha(int y) => result[(y * size + 50) * 4 + 3];
        await Assert.That(Alpha(0)).IsEqualTo((byte)0);
        await Assert.That(Alpha(100)).IsEqualTo((byte)0);
        await Assert.That(Alpha(20) < 200 && Alpha(76) < 200).IsTrue();
        await Assert.That(Enumerable.Range(32, 33).All(y => Alpha(y) == 255)).IsTrue();
        await Assert.That(Enumerable.Range(1, 50).All(y => Alpha(y) >= Alpha(y - 1))).IsTrue();
        await Assert.That(Enumerable.Range(51, 50).All(y => Alpha(y) <= Alpha(y - 1))).IsTrue();
    }

    [Test]
    public async Task Feather_PreservesTransparentPixelsAndPremultipliesPartialAlpha()
    {
        const int size = 101;
        byte[] source = new byte[size * size * 4];
        int center = (50 * size + 50) * 4;
        source[center] = 200;
        source[center + 1] = 100;
        source[center + 2] = 50;
        source[center + 3] = 128;
        byte[] result = MirrorArtwork.Feather(source, size);
        await Assert.That(result[center]).IsEqualTo((byte)100);
        await Assert.That(result[center + 3]).IsEqualTo((byte)128);
        await Assert.That(result.Where((_, i) => i < center || i >= center + 4).All(v => v == 0)).IsTrue();
    }

    [Test]
    public async Task IsLight_HandlesLightDarkAndTransparentArtwork()
    {
        await Assert.That(MirrorArtwork.IsLight([240, 240, 240, 255])).IsTrue();
        await Assert.That(MirrorArtwork.IsLight([40, 40, 40, 255])).IsFalse();
        await Assert.That(MirrorArtwork.IsLight([255, 255, 255, 0])).IsFalse();
        await Assert.That(MirrorArtwork.IsLight([])).IsFalse();
    }

    [Test]
    public async Task Extend_RejectsUnboundedOrMismatchedInput()
    {
        await Assert.That(() => MirrorArtwork.Extend([], 65)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => MirrorArtwork.Extend([], 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => MirrorArtwork.Feather([0], 1)).Throws<ArgumentOutOfRangeException>();
    }
}