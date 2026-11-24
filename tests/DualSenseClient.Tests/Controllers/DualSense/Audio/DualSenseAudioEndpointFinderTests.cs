using DualSenseClient.Controllers.DualSense.Audio;

namespace DualSenseClient.Tests.Controllers.DualSense.Audio;

/// <summary>
/// Tests of the render-endpoint selection used for USB controller audio.
/// </summary>
[TestFixture]
public sealed class DualSenseAudioEndpointFinderTests
{
    /// <summary>
    /// A physical DualSense is preferred over a virtual DualShock 4 sink regardless of order.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_WirelessControllerBeforeDualSense_PrefersDualSense()
    {
        string[] names =
        [
            "Wireless Controller",
            "DualSense Wireless Controller"
        ];

        Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex(names), Is.EqualTo(1));
    }

    /// <summary>
    /// The DualSense preference also works when it appears first.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_DualSenseBeforeWirelessController_PrefersDualSense()
    {
        string[] names =
        [
            "DualSense Wireless Controller",
            "Wireless Controller"
        ];

        Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex(names), Is.EqualTo(0));
    }

    /// <summary>
    /// A lone Wireless Controller endpoint is the fallback.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_OnlyWirelessController_ReturnsItsIndex()
    {
        string[] names =
        [
            "Wireless Controller"
        ];

        Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex(names), Is.EqualTo(0));
    }

    /// <summary>
    /// Unrelated devices are not selected.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_NoControllerSink_ReturnsMinusOne()
    {
        string[] names =
        [
            "Ryzen Audio",
            "ASUS Webcam"
        ];

        Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex(names), Is.EqualTo(-1));
    }

    /// <summary>
    /// An empty list has no endpoint.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_Empty_ReturnsMinusOne() => Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex([]), Is.EqualTo(-1));

    /// <summary>
    /// The match is case-insensitive.
    /// </summary>
    [Test]
    public void SelectRenderDeviceIndex_CaseInsensitive_MatchesDualSense()
    {
        string[] names =
        [
            "dualsense wireless controller"
        ];

        Assert.That(DualSenseAudioEndpointFinder.SelectRenderDeviceIndex(names), Is.EqualTo(0));
    }
}