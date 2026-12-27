namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Identifies a button or touchpad press counter in <see cref="UsageStatistics.PressCounts"/>.
/// The available counters depend on the model: the DualSense Edge adds per-stop trigger
/// counters and back buttons, and reports L3/R3 and Fn presses from its stick module records.
/// </summary>
public enum UsagePressCounter
{
    /// <summary>
    /// D-Pad up.
    /// </summary>
    DPadUp,

    /// <summary>
    /// D-Pad down.
    /// </summary>
    DPadDown,

    /// <summary>
    /// D-Pad left.
    /// </summary>
    DPadLeft,

    /// <summary>
    /// D-Pad right.
    /// </summary>
    DPadRight,

    /// <summary>
    /// Triangle button.
    /// </summary>
    Triangle,

    /// <summary>
    /// Cross button.
    /// </summary>
    Cross,

    /// <summary>
    /// Square button.
    /// </summary>
    Square,

    /// <summary>
    /// Circle button.
    /// </summary>
    Circle,

    /// <summary>
    /// Left bumper (L1).
    /// </summary>
    L1,

    /// <summary>
    /// Left trigger (L2) digital press.
    /// </summary>
    L2,

    /// <summary>
    /// Left stick click (L3).
    /// </summary>
    L3,

    /// <summary>
    /// Right bumper (R1).
    /// </summary>
    R1,

    /// <summary>
    /// Right trigger (R2) digital press.
    /// </summary>
    R2,

    /// <summary>
    /// Right stick click (R3).
    /// </summary>
    R3,

    /// <summary>
    /// Touchpad touches.
    /// </summary>
    TouchpadTouches,

    /// <summary>
    /// Touchpad clicks.
    /// </summary>
    TouchpadClicks,

    /// <summary>
    /// Options button.
    /// </summary>
    Options,

    /// <summary>
    /// Create button.
    /// </summary>
    Create,

    /// <summary>
    /// PlayStation button.
    /// </summary>
    PS,

    /// <summary>
    /// Mute button.
    /// </summary>
    Mute,

    /// <summary>
    /// DualSense Edge L2 press at the short trigger stop.
    /// </summary>
    L2Short,

    /// <summary>
    /// DualSense Edge L2 press at the middle trigger stop.
    /// </summary>
    L2Middle,

    /// <summary>
    /// DualSense Edge L2 press at the full trigger stop.
    /// </summary>
    L2Full,

    /// <summary>
    /// DualSense Edge R2 press at the short trigger stop.
    /// </summary>
    R2Short,

    /// <summary>
    /// DualSense Edge R2 press at the middle trigger stop.
    /// </summary>
    R2Middle,

    /// <summary>
    /// DualSense Edge R2 press at the full trigger stop.
    /// </summary>
    R2Full,

    /// <summary>
    /// DualSense Edge left back button (LB).
    /// </summary>
    LeftBack,

    /// <summary>
    /// DualSense Edge right back button (RB).
    /// </summary>
    RightBack,

    /// <summary>
    /// DualSense Edge left Fn button.
    /// </summary>
    FnLeft,

    /// <summary>
    /// DualSense Edge right Fn button.
    /// </summary>
    FnRight
}