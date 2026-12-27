namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Outcome of reading a controller's usage statistics telemetry block. Carries the
/// firmware update version gate values so callers can explain an unavailable block.
/// </summary>
public readonly struct UsageStatisticsReadResult
{
    /// <summary>
    /// Creates a new usage statistics read result.
    /// </summary>
    /// <param name="status">Outcome status.</param>
    /// <param name="statistics">Decoded statistics when available; otherwise <c>null</c>.</param>
    /// <param name="minimumUpdateVersion">Minimum firmware update version that serves the telemetry block for this model.</param>
    /// <param name="currentUpdateVersion">Firmware update version reported by the controller, or zero when unknown.</param>
    public UsageStatisticsReadResult(
        UsageStatisticsReadStatus status,
        UsageStatistics? statistics,
        ushort minimumUpdateVersion,
        ushort currentUpdateVersion)
    {
        Status = status;
        Statistics = statistics;
        MinimumUpdateVersion = minimumUpdateVersion;
        CurrentUpdateVersion = currentUpdateVersion;
    }

    /// <summary>
    /// Outcome status of the read.
    /// </summary>
    public UsageStatisticsReadStatus Status { get; }

    /// <summary>
    /// Decoded usage statistics when <see cref="Status"/> is
    /// <see cref="UsageStatisticsReadStatus.Available"/>; otherwise <c>null</c>.
    /// </summary>
    public UsageStatistics? Statistics { get; }

    /// <summary>
    /// Minimum firmware update version that serves the telemetry block for this model.
    /// </summary>
    public ushort MinimumUpdateVersion { get; }

    /// <summary>
    /// Firmware update version reported by the controller, or zero when unknown.
    /// </summary>
    public ushort CurrentUpdateVersion { get; }

    /// <summary>
    /// Whether the read returned decoded usage statistics.
    /// </summary>
    public bool IsAvailable
    {
        get
        {
            return Statistics is not null;
        }
    }
}