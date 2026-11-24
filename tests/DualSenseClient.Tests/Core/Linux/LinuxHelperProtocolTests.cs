using DualSenseClient.Core.Linux;

namespace DualSenseClient.Tests.Core.Linux;

/// <summary>
/// Tests of the Linux helper line protocol used by the app.
/// </summary>
[TestFixture]
public sealed class LinuxHelperProtocolTests
{
    /// <summary>
    /// The handshake uses the stable protocol version.
    /// </summary>
    [Test]
    public void HelloRequest_UsesProtocolOne() => Assert.That(LinuxHelperProtocol.HelloRequest(), Is.EqualTo("HELLO 1"));

    /// <summary>
    /// A helper that advertises the USB/IP capability is recognized.
    /// </summary>
    [Test]
    public void TryParseHelloResponse_WithUsbIpCapability_ParsesVersionAndCapability()
    {
        bool parsed = LinuxHelperProtocol.TryParseHelloResponse(
            "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind usbip=1",
            out int protocol,
            out string helperVersion,
            out bool supportsUsbIp);

        Assert.That(parsed, Is.True);
        Assert.That(protocol, Is.EqualTo(1));
        Assert.That(helperVersion, Is.EqualTo("0.2.0"));
        Assert.That(supportsUsbIp, Is.True);
    }

    /// <summary>
    /// A hiding-only helper is still accepted but has no USB/IP capability.
    /// </summary>
    [Test]
    public void TryParseHelloResponse_WithoutUsbIpCapability_ReportsUnsupported()
    {
        bool parsed = LinuxHelperProtocol.TryParseHelloResponse(
            "OK 1 0.1.0 revoke=hidraw,evdev fallback=rebind",
            out _,
            out _,
            out bool supportsUsbIp);

        Assert.That(parsed, Is.True);
        Assert.That(supportsUsbIp, Is.False);
    }

    /// <summary>
    /// Malformed handshakes are rejected.
    /// </summary>
    [Test]
    public void TryParseHelloResponse_MalformedResponse_ReturnsFalse()
    {
        Assert.That(LinuxHelperProtocol.TryParseHelloResponse("ERR EPROTO bad", out _, out _, out _), Is.False);
        Assert.That(LinuxHelperProtocol.TryParseHelloResponse("OK one 0.2.0", out _, out _, out _), Is.False);
    }

    /// <summary>
    /// USB/IP requests carry the exact endpoint and bus id.
    /// </summary>
    [Test]
    public void UsbIpRequests_UseExactArguments()
    {
        Assert.That(
            LinuxHelperProtocol.UsbIpAttachRequest("127.0.0.1", 3241, "1-1"),
            Is.EqualTo("USBIP ATTACH 127.0.0.1 3241 1-1"));
        Assert.That(
            LinuxHelperProtocol.UsbIpDetachRequest("127.0.0.1", 3241, "1-1"),
            Is.EqualTo("USBIP DETACH 127.0.0.1 3241 1-1"));
    }

    /// <summary>
    /// Attach replies parse a numeric port, an unknown port, and errors.
    /// </summary>
    [Test]
    public void TryParseUsbIpAttachResponse_ParsesPortUnknownAndError()
    {
        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("OK 2", out int? port, out string error), Is.True);
        Assert.That(port, Is.EqualTo(2));
        Assert.That(error, Is.Empty);

        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("OK unknown", out port, out error), Is.True);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.Empty);

        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("ERR EBUSY busy", out port, out error), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.EqualTo("EBUSY busy"));
    }

    /// <summary>
    /// Responses that merely start with <c>OK</c> are rejected, not treated as success.
    /// </summary>
    [Test]
    public void TryParseUsbIpAttachResponse_MalformedOkPrefix_IsRejected()
    {
        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("OKAY", out int? port, out string error), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.EqualTo("unexpected response: OKAY"));

        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("OK2", out port, out error), Is.False);
        Assert.That(port, Is.Null);

        Assert.That(LinuxHelperProtocol.TryParseUsbIpAttachResponse("OKAY 2", out port, out error), Is.False);
        Assert.That(port, Is.Null);
    }

    /// <summary>
    /// Command replies parse OK and ERR.
    /// </summary>
    [Test]
    public void TryParseCommandResponse_ParsesOkAndError()
    {
        Assert.That(LinuxHelperProtocol.TryParseCommandResponse("OK", out string error), Is.True);
        Assert.That(error, Is.Empty);

        Assert.That(LinuxHelperProtocol.TryParseCommandResponse("ERR ENODEV not attached", out error), Is.False);
        Assert.That(error, Is.EqualTo("ENODEV not attached"));

        Assert.That(LinuxHelperProtocol.TryParseCommandResponse("unexpected", out error), Is.False);
        Assert.That(error, Is.EqualTo("unexpected response: unexpected"));
    }

    /// <summary>
    /// The endpoint validators match the helper's rules.
    /// </summary>
    [Test]
    public void EndpointValidators_MatchHelperRules()
    {
        Assert.That(LinuxHelperProtocol.IsLoopbackHost("127.0.0.1"), Is.True);
        Assert.That(LinuxHelperProtocol.IsLoopbackHost("::1"), Is.True);
        Assert.That(LinuxHelperProtocol.IsLoopbackHost("localhost"), Is.False);
        Assert.That(LinuxHelperProtocol.IsValidBusId("1-1"), Is.True);
        Assert.That(LinuxHelperProtocol.IsValidBusId("12-3"), Is.True);
        Assert.That(LinuxHelperProtocol.IsValidBusId("1-1-1"), Is.False);
        Assert.That(LinuxHelperProtocol.IsValidBusId("a-b"), Is.False);
    }
}