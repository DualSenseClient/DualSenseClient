using DualSenseClient.Controllers.DualSense.Dongle;

namespace DualSenseClient.GUI.ViewModels.Dialogs;

/// <summary>
/// A bootloader volume shown in the firmware dialog's volume picker.
/// </summary>
/// <param name="Volume">Detected bootloader volume.</param>
/// <param name="DisplayName">User-facing label with board, volume label, and root path.</param>
public sealed record DongleVolumeChoice(DongleBootloaderVolume Volume, string DisplayName);