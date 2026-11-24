using DualSenseClient.Emulation;
using DualSenseClient.Emulation.Linux;
using DualSenseClient.Tests.Emulation.TestSupport;

namespace DualSenseClient.Tests.Emulation.Linux;

/// <summary>
/// Tests of the Linux helper attach strategy: validation, endpoint bookkeeping, idempotent
/// helper calls, and cleanup after a failed attach.
/// </summary>
[TestFixture]
public sealed class LinuxHelperUsbIpAttachStrategyTests
{
    /// <summary>
    /// A successful attach records the endpoint for detach.
    /// </summary>
    [Test]
    public void TryAttach_Success_RecordsEndpoint()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = true,
            AttachPort = 2
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection, new RecordingLogger());

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.True);
        Assert.That(error, Is.Null);
        Assert.That(connection.AttachCalls, Has.Count.EqualTo(1));
        Assert.That(connection.AttachCalls[0].Host, Is.EqualTo("127.0.0.1"));
        Assert.That(connection.AttachCalls[0].Port, Is.EqualTo(3241));
        Assert.That(connection.AttachCalls[0].BusId, Is.EqualTo("1-1"));
        Assert.That(connection.DetachCallCount, Is.Zero);
    }

    /// <summary>
    /// A non-loopback host is rejected before the helper is asked.
    /// </summary>
    [Test]
    public void TryAttach_NonLoopbackHost_ReturnsFalseWithoutCallingHelper()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection();
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("10.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("EINVAL"));
        Assert.That(connection.AttachCallCount, Is.Zero);
    }

    /// <summary>
    /// A malformed bus id is rejected before the helper is asked.
    /// </summary>
    [Test]
    public void TryAttach_InvalidBusId_ReturnsFalseWithoutCallingHelper()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection();
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "one", out string? error), Is.False);
        Assert.That(error, Does.Contain("EINVAL"));
        Assert.That(connection.AttachCallCount, Is.Zero);
    }

    /// <summary>
    /// A helper without the USB/IP capability is rejected with an update hint.
    /// </summary>
    [Test]
    public void TryAttach_HelperWithoutCapability_ReturnsFalseWithoutAttaching()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            SupportsUsbIp = false
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("helper"));
        Assert.That(connection.AttachCallCount, Is.Zero);
    }

    /// <summary>
    /// A rejected attach never attached anything, so no cleanup detach is sent.
    /// </summary>
    [Test]
    public void TryAttach_RejectedRequest_DoesNotSendDetach()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = false,
            AttachError = "EBUSY synthetic",
            DetachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Is.EqualTo("EBUSY synthetic"));
        Assert.That(connection.DetachCallCount, Is.Zero);
    }

    /// <summary>
    /// A transport failure after the request was sent best-effort detaches: the helper may
    /// have attached the kernel-side device before its response was lost.
    /// </summary>
    [Test]
    public void TryAttach_TransportFailure_CleansUpWithDetach()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = false,
            AttachError = "synthetic transport failure",
            AttachRejected = false,
            DetachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Is.EqualTo("synthetic transport failure"));
        Assert.Multiple(() =>
        {
            Assert.That(connection.DetachCallCount, Is.EqualTo(1), "the ambiguous attach is cleaned up");
            Assert.That(connection.DetachCalls[0].Host, Is.EqualTo("127.0.0.1"));
            Assert.That(connection.DetachCalls[0].Port, Is.EqualTo(3241));
            Assert.That(connection.DetachCalls[0].BusId, Is.EqualTo("1-1"));
        });
    }

    /// <summary>
    /// An exception from the helper is contained and cleaned up.
    /// </summary>
    [Test]
    public void TryAttach_Exception_ReturnsFalseAndCleansUp()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachExceptionToThrow = new InvalidOperationException("synthetic boom"),
            DetachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("synthetic boom"));
        Assert.That(connection.DetachCallCount, Is.EqualTo(1));
    }

    /// <summary>
    /// Detach uses the endpoint remembered by the successful attach.
    /// </summary>
    [Test]
    public void TryDetach_AfterAttach_UsesRememberedEndpointAndRemovesIt()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = true,
            DetachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);
        Assume.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out _), Is.True);

        Assert.That(strategy.TryDetach("1-1", out string? error), Is.True);
        Assert.That(error, Is.Null);
        Assert.That(connection.DetachCalls, Has.Count.EqualTo(1));
        Assert.That(connection.DetachCalls[0].Host, Is.EqualTo("127.0.0.1"));
        Assert.That(connection.DetachCalls[0].Port, Is.EqualTo(3241));

        Assert.That(strategy.TryDetach("1-1", out string? secondError), Is.False);
        Assert.That(secondError, Does.Contain("1-1"));
        Assert.That(connection.DetachCalls, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// An unknown bus id cannot be detached.
    /// </summary>
    [Test]
    public void TryDetach_UnknownBusId_ReturnsFalseWithoutCallingHelper()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection();
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        Assert.That(strategy.TryDetach("1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("1-1"));
        Assert.That(connection.DetachCallCount, Is.Zero);
    }

    /// <summary>
    /// Attaching after disposal fails without touching the helper connection.
    /// </summary>
    [Test]
    public void TryAttach_AfterDispose_FailsWithoutCallingConnection()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);
        strategy.Dispose();

        Assert.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("disposed"));
        Assert.That(connection.AttachCallCount, Is.Zero);
    }

    /// <summary>
    /// Detaching after disposal fails without touching the helper connection.
    /// </summary>
    [Test]
    public void TryDetach_AfterDispose_FailsWithoutCallingConnection()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = true,
            DetachResult = true
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);
        Assume.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out _), Is.True);
        strategy.Dispose();

        Assert.That(strategy.TryDetach("1-1", out string? error), Is.False);
        Assert.That(error, Does.Contain("disposed"));
        Assert.That(connection.DetachCallCount, Is.Zero);
    }

    /// <summary>
    /// Disposing the strategy closes the helper connection.
    /// </summary>
    [Test]
    public void Dispose_DisposesConnection()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection();
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);

        strategy.Dispose();
        strategy.Dispose();

        Assert.That(connection.DisposeCount, Is.EqualTo(1));
    }

    /// <summary>
    /// A failed detach keeps the endpoint for a retry.
    /// </summary>
    [Test]
    public void TryDetach_Failure_KeepsEndpointForRetry()
    {
        FakeLinuxHelperConnection connection = new FakeLinuxHelperConnection
        {
            AttachResult = true,
            DetachResult = false,
            DetachError = "EBUSY synthetic"
        };
        LinuxHelperUsbIpAttachStrategy strategy = new LinuxHelperUsbIpAttachStrategy(connection);
        Assume.That(strategy.TryAttach("127.0.0.1", 3241, "1-1", out _), Is.True);

        Assert.That(strategy.TryDetach("1-1", out string? error), Is.False);
        Assert.That(error, Is.EqualTo("EBUSY synthetic"));

        connection.DetachResult = true;
        connection.DetachError = null;
        Assert.That(strategy.TryDetach("1-1", out _), Is.True);
        Assert.That(connection.DetachCalls, Has.Count.EqualTo(2));
    }
}