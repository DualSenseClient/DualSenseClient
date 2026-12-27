namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// A cumulative press count for one button or touchpad area from the controller's
/// usage telemetry block.
/// </summary>
public readonly struct UsagePressCount
{
    /// <summary>
    /// Creates a new press count entry.
    /// </summary>
    /// <param name="counter">The button or touchpad counter this count belongs to.</param>
    /// <param name="count">The cumulative press count.</param>
    public UsagePressCount(UsagePressCounter counter, uint count)
    {
        Counter = counter;
        Count = count;
    }

    /// <summary>
    /// The button or touchpad counter this count belongs to.
    /// </summary>
    public UsagePressCounter Counter { get; }

    /// <summary>
    /// The cumulative press count.
    /// </summary>
    public uint Count { get; }
}