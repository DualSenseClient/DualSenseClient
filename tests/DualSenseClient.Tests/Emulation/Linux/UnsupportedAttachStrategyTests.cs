using DualSenseClient.Emulation;

namespace DualSenseClient.Tests.Emulation.Linux;

/// <summary>
/// Tests of the fallback strategy used on platforms without a virtual controller backend.
/// </summary>
[TestFixture]
public sealed class UnsupportedAttachStrategyTests
{
    /// <summary>
    /// Attach fails with a platform message.
    /// </summary>
    [Test]
    public void TryAttach_ReturnsFalseWithPlatformMessage()
    {
        UnsupportedAttachStrategy strategy = new UnsupportedAttachStrategy();

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("platform"));
    }

    /// <summary>
    /// Detach fails with a platform message.
    /// </summary>
    [Test]
    public void TryDetach_ReturnsFalseWithPlatformMessage()
    {
        UnsupportedAttachStrategy strategy = new UnsupportedAttachStrategy();

        Assert.That(strategy.TryDetach("1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("platform"));
    }
}