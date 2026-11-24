using DualSenseClient.Core.Linux;
using DualSenseClient.Emulation.Core;

namespace DualSenseClient.Emulation.Linux;

/// <summary>
/// <see cref="IUsbIpAttachStrategy"/> backed by the privileged Linux helper. The helper is
/// loopback-only and idempotent for the exact <c>host:port/busid</c> endpoint; this strategy
/// remembers the endpoint used by each successful attach so a later detach cannot target a
/// different local server.
/// </summary>
public sealed class LinuxHelperUsbIpAttachStrategy : IUsbIpAttachStrategy, IDisposable
{
    /// <summary>
    /// Helper transport.
    /// </summary>
    private readonly ILinuxHelperConnection _connection;

    /// <summary>
    /// Whether the strategy has been disposed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Logging seam; <see langword="null"/> disables logging.
    /// </summary>
    private readonly IEmulationLogger? _logger;

    /// <summary>
    /// Endpoints used by successful attaches, keyed by bus id.
    /// </summary>
    private readonly Dictionary<string, (string Host, int Port)> _endpoints =
        new Dictionary<string, (string Host, int Port)>(StringComparer.Ordinal);

    /// <summary>
    /// Guards <see cref="_endpoints"/>.
    /// </summary>
    private readonly object _endpointsLock = new object();

    /// <summary>
    /// Initializes the strategy over the given helper transport.
    /// </summary>
    /// <param name="connection">Helper transport.</param>
    /// <param name="logger">Logging seam; <see langword="null"/> disables logging.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
    public LinuxHelperUsbIpAttachStrategy(ILinuxHelperConnection connection, IEmulationLogger? logger = null)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _logger = logger;
    }

    /// <inheritdoc/>
    public bool TryAttach(string host, int port, string busId, out string? error)
    {
        lock (_endpointsLock)
        {
            if (_disposed)
            {
                error = "The Linux helper attach strategy has been disposed.";
                return false;
            }
        }

        if (!IsValidEndpoint(host, port, busId, out error))
        {
            return false;
        }

        try
        {
            if (!_connection.TryConnect(out string connectError))
            {
                error = $"The Linux helper is not available: {connectError}";
                return false;
            }

            if (!_connection.SupportsUsbIp)
            {
                error = LinuxHelperProtocol.UsbIpUnsupportedDetail;
                return false;
            }

            if (!_connection.TryUsbIpAttach(host, port, busId, out int? vhciPort, out string? helperError, out bool rejected))
            {
                // An explicit helper rejection (EINVAL, EBUSY, ...) never attached
                // anything, so no cleanup detach is sent. Any other failure means no
                // usable response was received: the request may have reached the helper
                // and attached the kernel-side device before the response was lost, so
                // best-effort detach the endpoint instead of leaking a vhci port.
                error = helperError ?? "The Linux helper could not attach the virtual device.";
                if (!rejected)
                {
                    CleanupEndpoint(host, port, busId);
                }

                return false;
            }

            lock (_endpointsLock)
            {
                _endpoints[busId] = (host, port);
            }

            _logger?.Log(EmulationLogLevel.Information,
                vhciPort is null
                    ? $"Linux helper attached bus id '{busId}' on an unknown vhci port."
                    : $"Linux helper attached bus id '{busId}' on vhci port {vhciPort}.");
            error = null;
            return true;
        }
        catch (Exception exception)
        {
            error = $"The Linux helper attach failed unexpectedly: {exception.Message}";
            CleanupEndpoint(host, port, busId);
            _logger?.Log(EmulationLogLevel.Error, error);
            return false;
        }
    }

    /// <inheritdoc/>
    public bool TryDetach(string busId, out string? error)
    {
        (string Host, int Port) endpoint;
        lock (_endpointsLock)
        {
            if (_disposed)
            {
                error = "The Linux helper attach strategy has been disposed.";
                return false;
            }

            if (!_endpoints.TryGetValue(busId, out endpoint))
            {
                error = $"No USB/IP endpoint is recorded for bus id '{busId}'; attach it through this strategy first.";
                return false;
            }
        }

        try
        {
            if (!_connection.TryUsbIpDetach(endpoint.Host, endpoint.Port, busId, out string? helperError))
            {
                error = helperError ?? "The Linux helper could not detach the virtual device.";
                return false;
            }

            lock (_endpointsLock)
            {
                _endpoints.Remove(busId);
            }

            _logger?.Log(EmulationLogLevel.Information, $"Linux helper detached bus id '{busId}'.");
            error = null;
            return true;
        }
        catch (Exception exception)
        {
            error = $"The Linux helper detach failed unexpectedly: {exception.Message}";
            _logger?.Log(EmulationLogLevel.Error, error);
            return false;
        }
    }

    /// <summary>
    /// Releases the helper connection. Disposing twice is harmless.
    /// </summary>
    public void Dispose()
    {
        lock (_endpointsLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _connection.Dispose();
    }

    /// <summary>
    /// Validates the endpoint before any helper call.
    /// </summary>
    /// <param name="host">USB/IP host.</param>
    /// <param name="port">USB/IP TCP port.</param>
    /// <param name="busId">Bus id.</param>
    /// <param name="error">Validation error.</param>
    /// <returns><c>true</c> when the endpoint matches the helper's rules.</returns>
    private static bool IsValidEndpoint(string host, int port, string busId, out string? error)
    {
        if (!LinuxHelperProtocol.IsLoopbackHost(host)
            || port is < 1 or > 65535
            || !LinuxHelperProtocol.IsValidBusId(busId))
        {
            error = "EINVAL invalid USB/IP endpoint; the Linux helper accepts loopback hosts and numeric bus ids only.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Best-effort cleanup after a failed or ambiguous attach. A helper that attached the
    /// kernel-side device but lost its response must not leave an orphan vhci port.
    /// </summary>
    /// <param name="host">USB/IP host of the failed attempt.</param>
    /// <param name="port">USB/IP TCP port of the failed attempt.</param>
    /// <param name="busId">Bus id of the failed attempt.</param>
    private void CleanupEndpoint(string host, int port, string busId)
    {
        try
        {
            _connection.TryUsbIpDetach(host, port, busId, out _);
        }
        catch (Exception exception)
        {
            _logger?.Log(EmulationLogLevel.Warning,
                $"Best-effort USB/IP cleanup for bus id '{busId}' failed: {exception.Message}");
        }
    }
}