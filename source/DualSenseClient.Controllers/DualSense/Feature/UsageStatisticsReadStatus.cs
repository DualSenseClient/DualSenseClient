namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Outcome of reading a controller's usage statistics telemetry block.
/// </summary>
public enum UsageStatisticsReadStatus
{
    /// <summary>
    /// The telemetry block was read and decoded successfully.
    /// </summary>
    Available,

    /// <summary>
    /// The controller's firmware update version is older than the minimum version that
    /// serves the usage statistics telemetry block.
    /// </summary>
    UnsupportedFirmware,

    /// <summary>
    /// The telemetry block could not be read from the controller.
    /// </summary>
    ReadFailed
}