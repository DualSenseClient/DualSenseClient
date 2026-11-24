using System.Net;
using DualSenseClient.Emulation.Core;

namespace DualSenseClient.Emulation;

/// <summary>
/// Configuration of the <see cref="EmulationServer"/> facade: the endpoint the USB/IP listener
/// binds, the logging seam, the attach strategy and the pacing schedule.
/// </summary>
public sealed class EmulationServerOptions
{
    /// <summary>
    /// Endpoint the USB/IP listener binds to; <see langword="null"/> selects the USB/IP server's
    /// default of loopback 127.0.0.1:3241. Use a port of 0 to let the operating system pick a free
    /// port and read it back from <see cref="EmulationServer.BoundEndPoint"/>.
    /// </summary>
    public IPEndPoint? ListenEndPoint { get; set; }

    /// <summary>Logging seam; <see langword="null"/> disables logging.</summary>
    public IEmulationLogger? Logger { get; set; }

    /// <summary>
    /// Strategy that attaches exported devices to the local host; <see langword="null"/> falls
    /// back to <see cref="AttachStrategyFactory"/> and then to the platform default (the Linux
    /// helper on Linux; native usbip-win2 VHCI with the installed usbip.exe CLI as fallback on
    /// Windows). An explicitly provided strategy always wins over the factory, which wins over the
    /// platform default. The caller keeps ownership of an explicitly provided strategy.
    /// </summary>
    public IUsbIpAttachStrategy? AttachStrategy { get; set; }

    /// <summary>
    /// Factory that creates the attach strategy when <see cref="AttachStrategy"/> is
    /// <see langword="null"/>; <see langword="null"/> selects the platform default. The factory
    /// runs exactly once, when the <see cref="EmulationServer"/> is constructed. A factory result
    /// of <see langword="null"/> is an error: construction fails with an
    /// <see cref="InvalidOperationException"/>. The caller keeps ownership of the returned
    /// strategy.
    /// </summary>
    public Func<IUsbIpAttachStrategy>? AttachStrategyFactory { get; set; }

    /// <summary>
    /// Provider that schedules the interrupt IN pacers; <see langword="null"/> selects the system
    /// provider. Tests inject a deterministic manual provider.
    /// </summary>
    public TimeProvider? TimeProvider { get; set; }

    /// <summary>
    /// Interval between the ticks of one interrupt IN pacer; defaults to 1 ms. Must be positive.
    /// </summary>
    public TimeSpan InterruptInterval { get; set; } = TimeSpan.FromMilliseconds(1);
}