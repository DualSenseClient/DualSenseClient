namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Stick movement counters from the DualSense usage telemetry block: full-deflection
/// round trips and observed travel range per axis.
/// </summary>
public readonly struct StickUsage
{
    /// <summary>
    /// Creates a new stick usage snapshot.
    /// </summary>
    /// <param name="roundTripsX">Full round trips on the X axis.</param>
    /// <param name="rangeX">Observed travel range on the X axis.</param>
    /// <param name="roundTripsY">Full round trips on the Y axis.</param>
    /// <param name="rangeY">Observed travel range on the Y axis.</param>
    public StickUsage(uint roundTripsX, ushort rangeX, uint roundTripsY, ushort rangeY)
    {
        RoundTripsX = roundTripsX;
        RangeX = rangeX;
        RoundTripsY = roundTripsY;
        RangeY = rangeY;
    }

    /// <summary>
    /// Full round trips on the X axis.
    /// </summary>
    public uint RoundTripsX { get; }

    /// <summary>
    /// Observed travel range on the X axis.
    /// </summary>
    public ushort RangeX { get; }

    /// <summary>
    /// Full round trips on the Y axis.
    /// </summary>
    public uint RoundTripsY { get; }

    /// <summary>
    /// Observed travel range on the Y axis.
    /// </summary>
    public ushort RangeY { get; }
}