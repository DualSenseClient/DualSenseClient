namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// A DualSense Edge stick module history record from the usage telemetry block:
/// the module serial number, its stick counters, and the stick/Fn press counts
/// recorded for that module.
/// </summary>
public readonly struct EdgeStickModuleUsage
{
    /// <summary>
    /// Creates a new stick module history record.
    /// </summary>
    /// <param name="historySlot">One-based history slot number (1 or 2).</param>
    /// <param name="serial">Module serial number, or an empty string when not recorded.</param>
    /// <param name="stick">Stick movement counters recorded for the module.</param>
    /// <param name="stickPresses">Stick click (L3/R3) press count recorded for the module.</param>
    /// <param name="fnPresses">Fn button press count recorded for the module.</param>
    public EdgeStickModuleUsage(int historySlot, string serial, StickUsage stick, uint stickPresses, uint fnPresses)
    {
        HistorySlot = historySlot;
        Serial = serial ?? string.Empty;
        Stick = stick;
        StickPresses = stickPresses;
        FnPresses = fnPresses;
    }

    /// <summary>
    /// One-based history slot number (1 or 2) the module was recorded in.
    /// </summary>
    public int HistorySlot { get; }

    /// <summary>
    /// Module serial number, or an empty string when not recorded.
    /// </summary>
    public string Serial { get; }

    /// <summary>
    /// Stick movement counters recorded for the module.
    /// </summary>
    public StickUsage Stick { get; }

    /// <summary>
    /// Stick click (L3 or R3) press count recorded for the module.
    /// </summary>
    public uint StickPresses { get; }

    /// <summary>
    /// Fn button press count recorded for the module.
    /// </summary>
    public uint FnPresses { get; }
}