namespace DualSenseClient.Emulation;

/// <summary>
/// <see cref="IUsbIpAttachStrategy"/> for platforms without a virtual controller backend.
/// Every operation fails with a platform message so the caller can surface one actionable line.
/// </summary>
public sealed class UnsupportedAttachStrategy : IUsbIpAttachStrategy
{
    /// <summary>
    /// The platform message used by both operations.
    /// </summary>
    private const string PlatformError = "Emulation is not available on this platform.";

    /// <inheritdoc/>
    public bool TryAttach(string host, int port, string busId, out string? error)
    {
        error = PlatformError;
        return false;
    }

    /// <inheritdoc/>
    public bool TryDetach(string busId, out string? error)
    {
        error = PlatformError;
        return false;
    }
}