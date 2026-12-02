using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class MusicPresentationLayoutTests
{
    [Test]
    [Arguments(0, 0)]
    [Arguments(200, 16)]
    [Arguments(400, 16)]
    [Arguments(800, 32)]
    [Arguments(1280, 51.2)]
    [Arguments(2560, 64)]
    public async Task ControlsInset_ProvidesBoundedResponsiveGutters(double width, double expected)
    {
        double inset = MusicPresentationLayout.ControlsInset(width);
        await Assert.That(Math.Abs(inset - expected) < 0.001).IsTrue();
        await Assert.That(inset * 2 <= width * 0.16).IsTrue();
    }

    [Test]
    public async Task ControlsInset_InvalidSizes_AreSafe()
    {
        await Assert.That(MusicPresentationLayout.ControlsInset(double.NaN)).IsEqualTo(0.0);
        await Assert.That(MusicPresentationLayout.ControlsInset(double.PositiveInfinity)).IsEqualTo(0.0);
        await Assert.That(MusicPresentationLayout.ControlsInset(-1)).IsEqualTo(0.0);
    }

    [Test]
    [Arguments(1280, 800)]
    [Arguments(1000, 700)]
    [Arguments(800, 500)]
    [Arguments(720, 400)]
    [Arguments(1800, 700)]
    [Arguments(900, 1100)]
    [Arguments(2560, 1440)]
    public async Task WideLayout_CoverFitsBetweenChromeAndWithinLeftPane(int width, int height)
    {
        var layout = MusicPresentationLayout.Calculate(width, height);
        await Assert.That(layout.Compact).IsFalse();
        await Assert.That(layout.CoverLeft >= 0).IsTrue();
        await Assert.That(layout.CoverLeft + layout.CoverSize <= width / 2.0).IsTrue();
        await Assert.That(layout.CoverTop >= layout.Top).IsTrue();
        await Assert.That(layout.CoverTop + layout.CoverSize <= height - layout.Bottom + 0.001).IsTrue();
        await Assert.That(layout.Scale >= 0.55 && layout.Scale <= 1.35).IsTrue();
    }

    [Test]
    public async Task Resizing_UsesHeightAsWellAsWidth_AndScalesContinuously()
    {
        var large = MusicPresentationLayout.Calculate(1280, 800);
        var medium = MusicPresentationLayout.Calculate(1000, 650);
        var small = MusicPresentationLayout.Calculate(800, 500);
        var shortWindow = MusicPresentationLayout.Calculate(1280, 500);
        await Assert.That(large.Scale > medium.Scale && medium.Scale > small.Scale).IsTrue();
        await Assert.That(shortWindow.Scale < large.Scale).IsTrue();
        await Assert.That(shortWindow.CoverSize < large.CoverSize).IsTrue();
        for (int width = 721; width < 1600; width++)
        {
            double change = Math.Abs(MusicPresentationLayout.Calculate(width, 800).Scale
                - MusicPresentationLayout.Calculate(width - 1, 800).Scale);
            await Assert.That(change < 0.002).IsTrue();
        }
    }

    [Test]
    [Arguments(719, 600)]
    [Arguments(800, 1100)]
    [Arguments(0, 0)]
    public async Task CompactLayout_RetainsExistingBreakpointAndNonnegativeGeometry(int width, int height)
    {
        var layout = MusicPresentationLayout.Calculate(width, height);
        await Assert.That(layout.Compact).IsTrue();
        await Assert.That(layout.CoverSize >= 0 && layout.Top >= 0 && layout.CoverTop >= 0).IsTrue();
    }
}