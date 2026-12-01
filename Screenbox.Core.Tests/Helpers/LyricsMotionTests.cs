using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class LyricsMotionTests
{
    [Test]
    [Arguments(500, 100, 600, 1000, 250)]
    [Arguments(500, 200, 600, 1000, 300)]
    [Arguments(0, 100, 600, 1000, 0)]
    [Arguments(1500, 100, 600, 1000, 1000)]
    [Arguments(500, 900, 600, 1000, 500)]
    [Arguments(500, 100, 600, 0, 0)]
    public async Task TargetOffset_CentersAndClamps(double top, double height, double viewport, double maximum, double expected)
    {
        await Assert.That(LyricsMotion.TargetOffset(top, height, viewport, maximum)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(-1, 0)]
    [Arguments(0, 0)]
    [Arguments(0.5, 0.875)]
    [Arguments(1, 1)]
    [Arguments(2, 1)]
    public async Task Ease_HasBoundedExactEndpoints(double progress, double expected)
    {
        await Assert.That(LyricsMotion.Ease(progress)).IsEqualTo(expected);
    }

    [Test]
    public async Task Ease_AlwaysMovesForwardWithDecreasingSpeed()
    {
        double previous = 0;
        double previousStep = 1;
        for (int i = 1; i <= 100; i++)
        {
            double next = LyricsMotion.Ease(i / 100.0);
            double step = next - previous;
            await Assert.That(step >= 0 && step <= previousStep).IsTrue();
            previous = next;
            previousStep = step;
        }
    }
}