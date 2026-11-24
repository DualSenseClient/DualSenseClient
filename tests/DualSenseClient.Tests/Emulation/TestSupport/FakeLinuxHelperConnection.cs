using DualSenseClient.Core.Linux;

namespace DualSenseClient.Tests.Emulation.TestSupport;

/// <summary>
/// <see cref="ILinuxHelperConnection"/> test double: records USB/IP calls and returns the
/// configured outcomes without a helper socket.
/// </summary>
public sealed class FakeLinuxHelperConnection : ILinuxHelperConnection
{
    /// <summary>
    /// Guards the recorded calls.
    /// </summary>
    private readonly object _lock = new object();

    /// <summary>
    /// Recorded attach calls.
    /// </summary>
    private readonly List<RecordedUsbIpCall> _attachCalls = new List<RecordedUsbIpCall>();

    /// <summary>
    /// Recorded detach calls.
    /// </summary>
    private readonly List<RecordedUsbIpCall> _detachCalls = new List<RecordedUsbIpCall>();

    /// <summary>
    /// Whether the fake helper advertises USB/IP support.
    /// </summary>
    public bool SupportsUsbIp { get; set; } = true;

    /// <summary>
    /// Result returned by <see cref="TryConnect"/>.
    /// </summary>
    public bool ConnectResult { get; set; } = true;

    /// <summary>
    /// Error returned by a failed <see cref="TryConnect"/>.
    /// </summary>
    public string ConnectError { get; set; } = "synthetic connect failure";

    /// <summary>
    /// Result returned by <see cref="TryUsbIpAttach"/>.
    /// </summary>
    public bool AttachResult { get; set; } = true;

    /// <summary>
    /// Error returned by a failed <see cref="TryUsbIpAttach"/>.
    /// </summary>
    public string? AttachError { get; set; }

    /// <summary>
    /// Whether a failed <see cref="TryUsbIpAttach"/> reports an explicit helper rejection.
    /// <c>true</c> (the default) models an <c>ERR</c> response: nothing was attached, so the
    /// strategy must not clean up. Set to <c>false</c> to model a transport failure after the
    /// request was sent: no usable response arrived, so the strategy best-effort detaches.
    /// </summary>
    public bool AttachRejected { get; set; } = true;

    /// <summary>
    /// vhci port returned by a successful <see cref="TryUsbIpAttach"/>.
    /// </summary>
    public int? AttachPort { get; set; } = 0;

    /// <summary>
    /// Exception thrown by <see cref="TryUsbIpAttach"/> instead of returning.
    /// </summary>
    public Exception? AttachExceptionToThrow { get; set; }

    /// <summary>
    /// Result returned by <see cref="TryUsbIpDetach"/>.
    /// </summary>
    public bool DetachResult { get; set; } = true;

    /// <summary>
    /// Error returned by a failed <see cref="TryUsbIpDetach"/>.
    /// </summary>
    public string? DetachError { get; set; }

    /// <summary>
    /// Exception thrown by <see cref="TryUsbIpDetach"/> instead of returning.
    /// </summary>
    public Exception? DetachExceptionToThrow { get; set; }

    /// <summary>
    /// Number of recorded attach calls.
    /// </summary>
    public int AttachCallCount
    {
        get
        {
            lock (_lock)
            {
                return _attachCalls.Count;
            }
        }
    }

    /// <summary>
    /// Number of recorded detach calls.
    /// </summary>
    public int DetachCallCount
    {
        get
        {
            lock (_lock)
            {
                return _detachCalls.Count;
            }
        }
    }

    /// <summary>
    /// Recorded attach calls, in invocation order.
    /// </summary>
    public IReadOnlyList<RecordedUsbIpCall> AttachCalls
    {
        get
        {
            lock (_lock)
            {
                return _attachCalls.ToArray();
            }
        }
    }

    /// <summary>
    /// Recorded detach calls, in invocation order.
    /// </summary>
    public IReadOnlyList<RecordedUsbIpCall> DetachCalls
    {
        get
        {
            lock (_lock)
            {
                return _detachCalls.ToArray();
            }
        }
    }

    /// <summary>
    /// Number of disposal calls.
    /// </summary>
    public int DisposeCount
    {
        get
        {
            lock (_lock)
            {
                return _disposeCount;
            }
        }
    }

    /// <summary>
    /// Recorded disposal calls.
    /// </summary>
    private int _disposeCount;

    /// <inheritdoc/>
    public bool TryConnect(out string error)
    {
        error = ConnectResult ? string.Empty : ConnectError;
        return ConnectResult;
    }

    /// <inheritdoc/>
    public bool TryUsbIpAttach(string host, int port, string busId, out int? vhciPort, out string? error, out bool rejected)
    {
        lock (_lock)
        {
            _attachCalls.Add(new RecordedUsbIpCall(host, port, busId));
        }

        if (AttachExceptionToThrow is not null)
        {
            throw AttachExceptionToThrow;
        }

        vhciPort = AttachResult ? AttachPort : null;
        error = AttachResult ? null : AttachError;
        rejected = !AttachResult && AttachRejected;
        return AttachResult;
    }

    /// <inheritdoc/>
    public bool TryUsbIpDetach(string host, int port, string busId, out string? error)
    {
        lock (_lock)
        {
            _detachCalls.Add(new RecordedUsbIpCall(host, port, busId));
        }

        if (DetachExceptionToThrow is not null)
        {
            throw DetachExceptionToThrow;
        }

        error = DetachResult ? null : DetachError;
        return DetachResult;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposeCount++;
        }
    }
}

/// <summary>
/// One USB/IP call recorded by <see cref="FakeLinuxHelperConnection"/>.
/// </summary>
public readonly struct RecordedUsbIpCall
{
    /// <summary>
    /// Initializes a recorded call.
    /// </summary>
    /// <param name="host">USB/IP host.</param>
    /// <param name="port">USB/IP TCP port.</param>
    /// <param name="busId">Bus id.</param>
    public RecordedUsbIpCall(string host, int port, string busId)
    {
        Host = host;
        Port = port;
        BusId = busId;
    }

    /// <summary>
    /// USB/IP host.
    /// </summary>
    public string Host { get; }

    /// <summary>
    /// USB/IP TCP port.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Bus id.
    /// </summary>
    public string BusId { get; }
}