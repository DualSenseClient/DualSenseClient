namespace DualSenseClient.GUI.Models.Items;

/// <summary>
/// A single label/value row in the device info page's usage statistics section.
/// </summary>
public sealed class DeviceInfoStatRow
{
    /// <summary>
    /// Gets the localized row label.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the formatted row value.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a new statistics row.
    /// </summary>
    /// <param name="label">Localized row label.</param>
    /// <param name="value">Formatted row value.</param>
    public DeviceInfoStatRow(string label, string value)
    {
        Label = label;
        Value = value;
    }
}

/// <summary>
/// A button or touchpad press-count row in the device info page's usage statistics
/// section, with a bar width proportional to the highest press count.
/// </summary>
public sealed class DeviceInfoPressStatRow
{
    /// <summary>
    /// Gets the localized button or touchpad label.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the formatted press count.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Gets the bar fill percentage (0-100) relative to the highest press count.
    /// </summary>
    public double BarPercent { get; }

    /// <summary>
    /// Creates a new press-count row.
    /// </summary>
    /// <param name="label">Localized button or touchpad label.</param>
    /// <param name="value">Formatted press count.</param>
    /// <param name="barPercent">Bar fill percentage (0-100).</param>
    public DeviceInfoPressStatRow(string label, string value, double barPercent)
    {
        Label = label;
        Value = value;
        BarPercent = barPercent;
    }
}