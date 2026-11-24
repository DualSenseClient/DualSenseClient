using System.Reflection;
using DualSenseClient.Core.Linux;
using DualSenseClient.Tests.HidHide.TestSupport;

namespace DualSenseClient.Tests.Core.Linux;

/// <summary>
/// Tests of the Linux helper socket connection against a fake helper.
/// </summary>
[TestFixture]
[Platform("Linux")]
public sealed class LinuxHelperConnectionTests
{
    /// <summary>
    /// Temporary socket directory.
    /// </summary>
    private string _tempDir = null!;

    /// <summary>
    /// Socket path under the temporary directory.
    /// </summary>
    private string _socketPath = null!;

    /// <summary>
    /// Creates an isolated socket directory.
    /// </summary>
    [SetUp]
    public void Setup()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"LinuxHelperConnectionTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _socketPath = Path.Combine(_tempDir, "helper.sock");
    }

    /// <summary>
    /// Removes the temporary directory.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_tempDir, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// A helper that advertises USB/IP support is accepted.
    /// </summary>
    [Test]
    public void TryConnect_WithUsbIpCapability_DetectsSupport()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1"
                ? "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind usbip=1"
                : "ERR EINVAL unexpected");

        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryConnect(out string error), Is.True);
        Assert.That(error, Is.Empty);
        Assert.That(connection.SupportsUsbIp, Is.True);
        Assert.That(server.Requests, Does.Contain("HELLO 1"));
    }

    /// <summary>
    /// A hiding-only helper does not accept USB/IP commands.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_WithoutCapability_ReturnsFalseWithoutSending()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1" ? "OK 1 0.1.0 revoke=hidraw,evdev fallback=rebind" : "OK 2");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Does.Contain("helper"));
        Assert.That(rejected, Is.False, "no request was sent, so there is nothing to clean up");
        Assert.That(server.Requests, Has.None.StartsWith("USBIP"));
    }

    /// <summary>
    /// A helper without the USB/IP capability fails attach with the actionable capability detail.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_WithoutCapability_FailsWithCapabilityDetail()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1" ? "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind" : "OK 2");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.EqualTo("The Linux helper cannot perform USB/IP attachment "
                                      + "(the helper is outdated or the usbip tool is missing); update the helper and install the usbip package for your distribution."));
        Assert.That(rejected, Is.False, "no request was sent, so there is nothing to clean up");
        Assert.That(server.Requests, Has.None.StartsWith("USBIP"));
    }

    /// <summary>
    /// A helper without the USB/IP capability fails detach with the actionable capability detail.
    /// </summary>
    [Test]
    public void TryUsbIpDetach_WithoutCapability_FailsWithCapabilityDetail()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1" ? "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind" : "OK");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpDetach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Is.EqualTo("The Linux helper cannot perform USB/IP attachment "
                                      + "(the helper is outdated or the usbip tool is missing); update the helper and install the usbip package for your distribution."));
        Assert.That(server.Requests, Has.None.StartsWith("USBIP"));
    }

    /// <summary>
    /// A helper that drops the USB/IP capability across a reconnect is re-checked: the pending command is not sent.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_AfterReconnectWithoutCapability_DoesNotSendCommand()
    {
        int hellos = 0;
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line =>
            {
                if (line == "HELLO 1")
                {
                    hellos++;
                    return hellos == 1
                        ? "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind usbip=1"
                        : "OK 1 0.2.0 revoke=hidraw,evdev fallback=rebind";
                }

                return "OK 2";
            });
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assume.That(connection.TryConnect(out _), Is.True);
        server.CloseConnection();

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.EqualTo("The Linux helper cannot perform USB/IP attachment "
                                      + "(the helper is outdated or the usbip tool is missing); update the helper and install the usbip package for your distribution."));
        Assert.That(rejected, Is.False, "no usable response arrived after the reconnect lost the capability, so the request may have been processed");
        Assert.That(server.Requests, Has.None.StartsWith("USBIP ATTACH"));
    }

    /// <summary>
    /// Attach sends the exact endpoint and parses the vhci port.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_ParsesPortAndSendsExactRequest()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1"
                ? "OK 1 0.2.0 usbip=1"
                : line == "USBIP ATTACH 127.0.0.1 3241 1-1"
                    ? "OK 2"
                    : "ERR EINVAL unexpected");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.True);
        Assert.That(port, Is.EqualTo(2));
        Assert.That(error, Is.Null);
        Assert.That(rejected, Is.False);
        Assert.That(server.Requests, Does.Contain("USBIP ATTACH 127.0.0.1 3241 1-1"));
    }

    /// <summary>
    /// A lost attach response (the helper attached but its reply never arrived) is
    /// retried on a fresh connection instead of surfacing a transport error.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_WhenFirstResponseLost_RetriesAndSucceeds()
    {
        int attaches = 0;
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line =>
            {
                if (line == "HELLO 1")
                {
                    return "OK 1 0.2.0 usbip=1";
                }

                if (line == "USBIP ATTACH 127.0.0.1 3241 1-1")
                {
                    attaches++;
                    return attaches == 1 ? null : "OK 2";
                }

                return "ERR EINVAL unexpected";
            });
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.True);
        Assert.That(port, Is.EqualTo(2));
        Assert.That(error, Is.Null);
        Assert.That(rejected, Is.False);
        Assert.That(attaches, Is.EqualTo(2), "the lost response is retried once");
    }

    /// <summary>
    /// Lost attach responses on both attempts report a transport failure, not a rejection:
    /// the helper may have attached before each response was lost.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_WhenAllResponsesLost_ReportsTransportFailure()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line =>
            {
                if (line == "HELLO 1")
                {
                    return "OK 1 0.2.0 usbip=1";
                }

                return line == "USBIP ATTACH 127.0.0.1 3241 1-1" ? null : "ERR EINVAL unexpected";
            });
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Is.Not.Null.And.Not.Empty);
        Assert.That(rejected, Is.False, "no usable response arrived, so the caller must clean up");
    }

    /// <summary>
    /// An attach error is surfaced with the helper's response.
    /// </summary>
    [Test]
    public void TryUsbIpAttach_ParsesError()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1" ? "OK 1 0.2.0 usbip=1" : "ERR EBUSY busy");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpAttach("127.0.0.1", 3241, "1-1", out int? port, out string? error, out bool rejected), Is.False);
        Assert.That(port, Is.Null);
        Assert.That(error, Does.Contain("EBUSY"));
        Assert.That(rejected, Is.True, "an explicit helper rejection needs no cleanup");
    }

    /// <summary>
    /// Detach sends the exact endpoint and accepts OK.
    /// </summary>
    [Test]
    public void TryUsbIpDetach_SendsExactRequest()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1"
                ? "OK 1 0.2.0 usbip=1"
                : line == "USBIP DETACH 127.0.0.1 3241 1-1"
                    ? "OK"
                    : "ERR EINVAL unexpected");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assert.That(connection.TryUsbIpDetach("127.0.0.1", 3241, "1-1", out string? error), Is.True);
        Assert.That(error, Is.Null);
        Assert.That(server.Requests, Does.Contain("USBIP DETACH 127.0.0.1 3241 1-1"));
    }

    /// <summary>
    /// A broken connection is re-established once for the next request.
    /// </summary>
    [Test]
    public void TryUsbIpDetach_AfterServerDropsConnection_ReconnectsAndSucceeds()
    {
        using FakeHidingServer server = FakeHidingServer.Start(
            _socketPath,
            line => line == "HELLO 1"
                ? "OK 1 0.2.0 usbip=1"
                : line == "USBIP DETACH 127.0.0.1 3241 1-1"
                    ? "OK"
                    : "ERR EINVAL unexpected");
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);

        Assume.That(connection.TryConnect(out _), Is.True);
        server.CloseConnection();

        Assert.That(connection.TryUsbIpDetach("127.0.0.1", 3241, "1-1", out string? error), Is.True);
        Assert.That(error, Is.Null);
        Assert.That(server.ConnectionCount, Is.GreaterThanOrEqualTo(2));
    }

    /// <summary>
    /// Disposing twice is harmless.
    /// </summary>
    [Test]
    public void Dispose_IsIdempotent()
    {
        using LinuxHelperConnection connection = new LinuxHelperConnection(_socketPath);
        connection.Dispose();
        connection.Dispose();
    }

    /// <summary>
    /// Client attach/detach timeouts cover the helper's maximum shared USB/IP budget.
    /// </summary>
    [Test]
    public void UsbIpTimeouts_CoverHelperMaximumSharedBudget()
    {
        const int helperMaximumMs = 25000;
        FieldInfo attachField = typeof(LinuxHelperConnection).GetField("AttachTimeoutMs", BindingFlags.NonPublic | BindingFlags.Static)!;
        FieldInfo detachField = typeof(LinuxHelperConnection).GetField("DetachTimeoutMs", BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.That((int)attachField.GetValue(null)!, Is.EqualTo(30000));
        Assert.That((int)detachField.GetValue(null)!, Is.EqualTo(30000));
        Assert.That((int)attachField.GetValue(null)!, Is.GreaterThanOrEqualTo(helperMaximumMs));
        Assert.That((int)detachField.GetValue(null)!, Is.GreaterThanOrEqualTo(helperMaximumMs));
    }
}