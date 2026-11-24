using DualSenseClient.Controllers.DualSense.Audio.Linux;

namespace DualSenseClient.Tests.Controllers.DualSense.Audio.Linux;

/// <summary>
/// Covers <see cref="PipeWireTool"/> process handling: a fast tool returns its output,
/// and a hung tool is killed after the timeout without leaving unobserved stream reads.
/// The shell-based cases only run on Linux.
/// </summary>
[TestFixture]
public sealed class PipeWireToolTests
{
    /// <summary>
    /// A fast tool exits cleanly with its captured output.
    /// </summary>
    [Test]
    [Platform("Linux")]
    public void TryRun_FastTool_ReturnsTrueWithOutput()
    {
        bool result = PipeWireTool.TryRun("sh", ["-c", "echo hello"], 5000, out string output, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.True);
            Assert.That(output.Trim(), Is.EqualTo("hello"));
            Assert.That(error, Is.Empty);
        });
    }

    /// <summary>
    /// A hung tool is killed after the timeout and its pending stream reads are observed.
    /// </summary>
    [Test]
    [Platform("Linux")]
    public void TryRun_Timeout_KillsChildAndObservesTasks()
    {
        bool result = PipeWireTool.TryRun("sh", ["-c", "sleep 5"], 500, out string output, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.False);
            Assert.That(output, Is.Empty);
            Assert.That(error, Does.Contain("did not exit within"));
        });
    }
}