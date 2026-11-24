namespace DualSenseClient.Core.Linux;

/// <summary>
/// Transport for the privileged Linux helper.
/// </summary>
public interface ILinuxHelperConnection : IDisposable
{
    /// <summary>
    /// Whether the connected helper advertises the USB/IP attachment capability.
    /// </summary>
    bool SupportsUsbIp { get; }

    /// <summary>
    /// Connects to the helper and performs the handshake when not already connected.
    /// </summary>
    /// <param name="error">Failure reason; empty on success.</param>
    /// <returns><c>true</c> when connected to a compatible helper.</returns>
    bool TryConnect(out string error);

    /// <summary>
    /// Attaches a loopback USB/IP device through the helper.
    /// </summary>
    /// <param name="host">USB/IP server host; must be loopback.</param>
    /// <param name="port">USB/IP server TCP port.</param>
    /// <param name="busId">Exported device bus id.</param>
    /// <param name="vhciPort">Reported vhci port, or <c>null</c> when the helper could not learn it.</param>
    /// <param name="error">Failure reason; <c>null</c> on success.</param>
    /// <param name="rejected"><c>false</c> on success. On failure, <c>true</c> when the helper
    /// received the request and explicitly rejected it (an <c>ERR</c> response: nothing was
    /// attached, so no cleanup is needed); <c>false</c> when no usable response was received
    /// (connect, send, receive, or timeout failure, or the capability was lost mid-exchange:
    /// the request may have been processed, so the caller should best-effort clean up).</param>
    /// <returns><c>true</c> when the helper attached or reused the exact device.</returns>
    bool TryUsbIpAttach(string host, int port, string busId, out int? vhciPort, out string? error, out bool rejected);

    /// <summary>
    /// Detaches a loopback USB/IP device through the helper.
    /// </summary>
    /// <param name="host">USB/IP server host; must be loopback.</param>
    /// <param name="port">USB/IP server TCP port.</param>
    /// <param name="busId">Exported device bus id.</param>
    /// <param name="error">Failure reason; <c>null</c> on success.</param>
    /// <returns><c>true</c> when the helper detached the exact device.</returns>
    bool TryUsbIpDetach(string host, int port, string busId, out string? error);
}