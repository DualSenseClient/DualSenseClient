using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DualSenseClient.Controllers.DualSense.Enum;
using DualSenseClient.Controllers.DualSense.Events;
using DualSenseClient.Controllers.DualSense.Feature;
using DualSenseClient.Controllers.DualSense.Input;
using DualSenseClient.Controllers.Devices;
using DualSenseClient.GUI.Services;
using DualSenseClient.Hid;
using FluentIcons.Common;

namespace DualSenseClient.GUI.Models.Items;

/// <summary>
/// Display model for the device info page. Wraps a <see cref="ControllerItem"/>
/// and exposes human-readable firmware, hardware, battery, and connection properties
/// bound by the UI. Missing or unreadable values render as "-".
/// </summary>
/// <remarks>
/// <para>
/// Firmware/hardware data is static and read once at connect time. Battery and
/// connection status are live: the item subscribes to the controller's
/// <see cref="DualSenseDevice.BatteryStateChanged"/> and
/// <see cref="DualSenseDevice.ConnectionStatusChanged"/> events and raises
/// <see cref="ObservableObject.PropertyChanged"/> so bound UI values update as reports arrive.
/// </para>
/// <para>
/// Event handlers fire on the device read-loop thread, so property-change notifications are
/// marshaled to the UI thread via <see cref="Dispatcher.UIThread"/>.
/// </para>
/// </remarks>
public sealed partial class DeviceInfoItem : ObservableObject, IDisposable
{
    /// <summary>
    /// Placeholder rendered when a value is missing or unreadable.
    /// </summary>
    private const string Unavailable = "-";

    /// <summary>
    /// Battery level icons indexed by level (0..10) for the non-charging case.
    /// </summary>
    private static readonly Icon[] RegularBatteryIcons =
    [
        Icon.Battery0, Icon.Battery1, Icon.Battery2, Icon.Battery3,
        Icon.Battery4, Icon.Battery5, Icon.Battery6, Icon.Battery7,
        Icon.Battery8, Icon.Battery9, Icon.Battery10
    ];

    /// <summary>
    /// Battery level icons indexed by level (0..10) for the charging case.
    /// </summary>
    private static readonly Icon[] ChargingBatteryIcons =
    [
        Icon.BatteryCharge0, Icon.BatteryCharge1, Icon.BatteryCharge2,
        Icon.BatteryCharge3, Icon.BatteryCharge4, Icon.BatteryCharge5,
        Icon.BatteryCharge6, Icon.BatteryCharge7, Icon.BatteryCharge8,
        Icon.BatteryCharge9, Icon.BatteryCharge10
    ];

    /// <summary>
    /// The concrete controller the live status is read from, or <c>null</c> for
    /// non-DualSense devices or when the device is not reachable.
    /// </summary>
    private readonly DualSenseDevice? _device;

    /// <summary>
    /// The dongle bridge backing this controller, or <c>null</c> for other connections.
    /// </summary>
    private readonly DualSenseDongle? _dongle;

    /// <summary>
    /// Tracks whether the event subscriptions have been released.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// The controller item being displayed.
    /// </summary>
    public ControllerItem Controller { get; }

    /// <summary>
    /// Human-readable product name.
    /// </summary>
    public string DisplayName
    {
        get
        {
            return Controller.DisplayName;
        }
    }

    /// <summary>
    /// Physical transport (USB or Bluetooth).
    /// </summary>
    public ConnectionType ConnectionType
    {
        get
        {
            return Controller.ConnectionType;
        }
    }

    /// <summary>
    /// User-visible connection label, including the USB dongle distinction.
    /// </summary>
    public string ConnectionLabel
    {
        get
        {
            return Controller.ConnectionLabel;
        }
    }

    /// <summary>
    /// Whether this controller is connected through a DS5Dongle bridge.
    /// </summary>
    public bool IsDongle
    {
        get
        {
            return _dongle is not null;
        }
    }

    // ── Dongle Bridge Status ──────────────────────────────────

    /// <summary>
    /// Dongle firmware version, or "-" when unavailable.
    /// </summary>
    public string DongleFirmwareVersion
    {
        get
        {
            string version = Controller.DongleStatus?.FirmwareVersion ?? string.Empty;
            return string.IsNullOrEmpty(version) ? Unavailable : version;
        }
    }

    /// <summary>
    /// Bluetooth link signal as dB relative to the ideal range, with a quality label,
    /// or "-" when unavailable.
    /// </summary>
    public string DongleLinkSignal
    {
        get
        {
            if (Controller.DongleStatus?.RssiDb is not { } rssi)
            {
                return Unavailable;
            }

            return $"{rssi} dB ({FormatSignalQuality(rssi)})";
        }
    }

    /// <summary>
    /// Bluetooth address the controller is paired to, or "-" when unavailable.
    /// </summary>
    public string DongleBridgeAddress
    {
        get
        {
            string address = Controller.PairingInfo?.HostMac ?? string.Empty;
            return string.IsNullOrEmpty(address) ? Unavailable : address;
        }
    }

    /// <summary>
    /// Whether the dongle's USB microphone stream is active, or "-" when the firmware
    /// does not report audio flags.
    /// </summary>
    public string DongleMicrophoneStream
    {
        get
        {
            if (Controller.DongleStatus is not { HasAudioFlags: true } status)
            {
                return Unavailable;
            }

            return IsActive(status.MicrophoneStreaming);
        }
    }

    /// <summary>
    /// Whether the dongle's USB speaker stream is active, or "-" when the firmware
    /// does not report audio flags.
    /// </summary>
    public string DongleSpeakerStream
    {
        get
        {
            if (Controller.DongleStatus is not { HasAudioFlags: true } status)
            {
                return Unavailable;
            }

            return IsActive(status.SpeakerActive);
        }
    }

    // ── Firmware / Hardware ────────────────────────────────────

    /// <summary>
    /// Whether a valid firmware info report was read from the controller.
    /// </summary>
    public bool HasFirmwareInfo
    {
        get
        {
            return Controller.FirmwareInfo?.IsValid == true;
        }
    }

    /// <summary>
    /// Main firmware version (major.minor.patch).
    /// </summary>
    public string MainFirmwareVersion
    {
        get
        {
            return Controller.FirmwareInfo?.MainFirmwareVersion ?? Unavailable;
        }
    }

    /// <summary>
    /// SBL firmware version (major.minor.patch).
    /// </summary>
    public string SblFirmwareVersion
    {
        get
        {
            return Controller.FirmwareInfo?.SblFirmwareVersion ?? Unavailable;
        }
    }

    /// <summary>
    /// DSP firmware version (hex_hex).
    /// </summary>
    public string DspFirmwareVersion
    {
        get
        {
            return Controller.FirmwareInfo?.DspFirmwareVersion ?? Unavailable;
        }
    }

    /// <summary>
    /// MCU/Spider DSP firmware version (major.minor.patch).
    /// </summary>
    public string McuSpiderDspFirmwareVersion
    {
        get
        {
            return Controller.FirmwareInfo?.McuSpiderDspFirmwareVersion ?? Unavailable;
        }
    }

    /// <summary>
    /// Model revision number, or "-" when unavailable.
    /// </summary>
    public string ModelRevision
    {
        get
        {
            return HasFirmwareInfo ? Controller.FirmwareInfo!.Value.ModelRevision.ToString() : Unavailable;
        }
    }

    /// <summary>
    /// Raw hardware info value (bytes 24-27) rendered as hex, or "-" when unavailable.
    /// </summary>
    public string HardwareVersion
    {
        get
        {
            return HasFirmwareInfo ? $"0x{Controller.FirmwareInfo!.Value.HardwareInfo:X8}" : Unavailable;
        }
    }

    /// <summary>
    /// Hardware generation (bits 8-15 of the hardware info value), or "-" when unavailable.
    /// </summary>
    public string HardwareGeneration
    {
        get
        {
            return HasFirmwareInfo
                ? FormatHardwareGeneration(Controller.FirmwareInfo!.Value.HardwareGeneration)
                : Unavailable;
        }
    }

    /// <summary>
    /// Formats a hardware generation as a friendly name with the raw value in brackets,
    /// e.g. "Generation 4 (0x04)".
    /// </summary>
    private static string FormatHardwareGeneration(DualSenseHardwareGeneration generation) =>
        $"{generation.ToString().Replace("Generation", "Generation ")} (0x{(byte)generation:X2})";

    /// <summary>
    /// Firmware build date.
    /// </summary>
    public string BuildDate
    {
        get
        {
            return Controller.FirmwareInfo?.BuildDate ?? Unavailable;
        }
    }

    /// <summary>
    /// Firmware build time.
    /// </summary>
    public string BuildTime
    {
        get
        {
            return Controller.FirmwareInfo?.BuildTime ?? Unavailable;
        }
    }

    // ── Pairing ─────────────────────────────────────────────────

    /// <summary>
    /// Whether pairing information (MAC addresses) was read from the controller.
    /// </summary>
    public bool HasPairingInfo
    {
        get
        {
            return Controller.PairingInfo?.IsValid == true;
        }
    }

    /// <summary>
    /// Controller (client) Bluetooth MAC address, or "-" when unavailable.
    /// </summary>
    public string ClientMac
    {
        get
        {
            return Controller.PairingInfo?.ClientMac ?? Unavailable;
        }
    }

    /// <summary>
    /// Host Bluetooth MAC address, or "-" when unavailable.
    /// </summary>
    public string HostMac
    {
        get
        {
            return Controller.PairingInfo?.HostMac ?? Unavailable;
        }
    }

    // ── Usage statistics ──────────────────────────────────────

    /// <summary>
    /// Whether this device is a DualSense whose usage statistics section is shown
    /// (including when its statistics are unavailable).
    /// </summary>
    public bool IsUsageStatisticsVisible
    {
        get
        {
            return _device is not null;
        }
    }

    /// <summary>
    /// Whether lifetime usage statistics were read from the controller.
    /// </summary>
    public bool HasUsageStatistics
    {
        get
        {
            return AvailableStatistics is not null;
        }
    }

    /// <summary>
    /// Loading or unavailable explanation shown when no usage statistics are available.
    /// </summary>
    public string UsageStatisticsMessage
    {
        get
        {
            if (Controller.UsageStatisticsResult is not { } readResult)
            {
                return GetText("DeviceInfoPage.Stats.Loading");
            }

            return readResult.Status switch
            {
                UsageStatisticsReadStatus.UnsupportedFirmware => string.Format(
                    CultureInfo.CurrentCulture,
                    GetText("DeviceInfoPage.Stats.Unavailable.FirmwareVersion"),
                    FormatUpdateVersion(readResult.MinimumUpdateVersion),
                    FormatUpdateVersion(readResult.CurrentUpdateVersion)),
                UsageStatisticsReadStatus.ReadFailed => GetText("DeviceInfoPage.Stats.Unavailable.ReadFailed"),
                _ => string.Empty
            };
        }
    }

    /// <summary>
    /// Decoded statistics when the last read succeeded; otherwise <c>null</c>.
    /// </summary>
    private UsageStatistics? AvailableStatistics
    {
        get
        {
            if (Controller.UsageStatisticsResult is { } readResult && readResult.IsAvailable)
            {
                return readResult.Statistics;
            }

            return null;
        }
    }

    /// <summary>
    /// General usage rows: active/charging/haptics/adaptive-trigger times, charge and
    /// connection counters, and USB charger detect counts.
    /// </summary>
    public IReadOnlyList<DeviceInfoStatRow> UsageRows
    {
        get
        {
            return AvailableStatistics is { } statistics ? BuildUsageRows(statistics) : [];
        }
    }

    /// <summary>
    /// Stick movement rows and, on a DualSense Edge, recorded stick module history.
    /// </summary>
    public IReadOnlyList<DeviceInfoStatRow> StickRows
    {
        get
        {
            return AvailableStatistics is { } statistics ? BuildStickRows(statistics) : [];
        }
    }

    /// <summary>
    /// Button and touchpad press counts sorted from most to least pressed.
    /// </summary>
    public IReadOnlyList<DeviceInfoPressStatRow> PressRows
    {
        get
        {
            return AvailableStatistics is { } statistics ? BuildPressRows(statistics) : [];
        }
    }

    /// <summary>
    /// Error and authentication diagnostic rows.
    /// </summary>
    public IReadOnlyList<DeviceInfoStatRow> DiagnosticRows
    {
        get
        {
            return AvailableStatistics is { } statistics ? BuildDiagnosticRows(statistics) : [];
        }
    }

    /// <summary>
    /// Re-raises property changes for the usage statistics rows after a background read
    /// completes or is refreshed.
    /// </summary>
    public void NotifyUsageStatisticsChanged()
    {
        OnPropertyChanged(nameof(HasUsageStatistics));
        OnPropertyChanged(nameof(UsageStatisticsMessage));
        OnPropertyChanged(nameof(UsageRows));
        OnPropertyChanged(nameof(StickRows));
        OnPropertyChanged(nameof(PressRows));
        OnPropertyChanged(nameof(DiagnosticRows));
    }

    /// <summary>
    /// Builds the general usage rows for the given statistics snapshot.
    /// </summary>
    /// <param name="statistics">Decoded usage statistics.</param>
    private static IReadOnlyList<DeviceInfoStatRow> BuildUsageRows(UsageStatistics statistics)
    {
        return
        [
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.TotalActiveTime"),
                FormatDuration(statistics.TotalActiveTimeSeconds)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.TotalChargingTime"),
                FormatDuration(statistics.TotalChargingTimeSeconds)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.HapticsActiveTime"),
                FormatDuration(statistics.HapticsActiveTimeSeconds)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.AdaptiveTriggerActiveTime"),
                FormatDuration(statistics.AdaptiveTriggerLeftActiveTimeSeconds)
                + " / "
                + FormatDuration(statistics.AdaptiveTriggerRightActiveTimeSeconds)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.TelemetryRecordCount"),
                FormatCount(statistics.TelemetryRecordCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.BatteryChargeCount"),
                FormatCount(statistics.BatteryChargeCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.FullChargeCount"),
                FormatCount(statistics.FullChargeCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.ChargerConnectCount"),
                FormatCount(statistics.ChargerConnectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbConnections"),
                FormatCount(statistics.UsbConnections)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbSdpDetectCount"),
                FormatCount(statistics.UsbSdpDetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbCdpDetectCount"),
                FormatCount(statistics.UsbCdpDetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbDcpDetectCount"),
                FormatCount(statistics.UsbDcpDetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbTypeC15ADetectCount"),
                FormatCount(statistics.UsbTypeC15ADetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbTypeC30ADetectCount"),
                FormatCount(statistics.UsbTypeC30ADetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.UsbUnknownDetectCount"),
                FormatCount(statistics.UsbUnknownDetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.BluetoothConnections"),
                FormatCount(statistics.BluetoothConnections)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.BluetoothConnectTimeouts"),
                FormatCount(statistics.BluetoothConnectTimeouts)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.HeadsetDetectCount"),
                FormatCount(statistics.HeadsetDetectCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Usage.HeadphoneDetectCount"),
                FormatCount(statistics.HeadphoneDetectCount))
        ];
    }

    /// <summary>
    /// Builds the stick movement rows and any recorded DualSense Edge stick module
    /// history rows.
    /// </summary>
    /// <param name="statistics">Decoded usage statistics.</param>
    private static IReadOnlyList<DeviceInfoStatRow> BuildStickRows(UsageStatistics statistics)
    {
        List<DeviceInfoStatRow> rows =
        [
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Sticks.LeftRoundTrips"),
                FormatPair(statistics.LeftStick.RoundTripsX, statistics.LeftStick.RoundTripsY)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Sticks.LeftRange"),
                FormatPair(statistics.LeftStick.RangeX, statistics.LeftStick.RangeY)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Sticks.RightRoundTrips"),
                FormatPair(statistics.RightStick.RoundTripsX, statistics.RightStick.RoundTripsY)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Sticks.RightRange"),
                FormatPair(statistics.RightStick.RangeX, statistics.RightStick.RangeY))
        ];

        foreach (EdgeStickModuleUsage module in statistics.StickModuleHistory)
        {
            rows.Add(new DeviceInfoStatRow(
                string.Format(CultureInfo.CurrentCulture, GetText("DeviceInfoPage.Stats.Sticks.ModuleHistorySerial"), module.HistorySlot),
                module.Serial));
            rows.Add(new DeviceInfoStatRow(
                string.Format(CultureInfo.CurrentCulture, GetText("DeviceInfoPage.Stats.Sticks.ModuleHistoryRoundTrips"), module.HistorySlot),
                FormatPair(module.Stick.RoundTripsX, module.Stick.RoundTripsY)));
            rows.Add(new DeviceInfoStatRow(
                string.Format(CultureInfo.CurrentCulture, GetText("DeviceInfoPage.Stats.Sticks.ModuleHistoryRange"), module.HistorySlot),
                FormatPair(module.Stick.RangeX, module.Stick.RangeY)));
            rows.Add(new DeviceInfoStatRow(
                string.Format(CultureInfo.CurrentCulture, GetText("DeviceInfoPage.Stats.Sticks.ModuleHistoryPresses"), module.HistorySlot),
                FormatPair(module.StickPresses, module.FnPresses)));
        }

        return rows;
    }

    /// <summary>
    /// Builds the error and authentication diagnostic rows.
    /// </summary>
    /// <param name="statistics">Decoded usage statistics.</param>
    private static IReadOnlyList<DeviceInfoStatRow> BuildDiagnosticRows(UsageStatistics statistics)
    {
        return
        [
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.BatteryChargeVoltageErrors"),
                FormatCount(statistics.BatteryChargeVoltageErrors)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.BatteryChargeTemperatureErrors"),
                FormatCount(statistics.BatteryChargeTemperatureErrors)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.BatteryChargePmicErrors"),
                FormatCount(statistics.BatteryChargePmicErrors)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.SubCpuStartupErrors"),
                FormatCount(statistics.SubCpuStartupErrors)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.AuthChallengeCount"),
                FormatCount(statistics.AuthChallengeCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.AuthSuccessCount"),
                FormatCount(statistics.AuthSuccessCount)),
            new DeviceInfoStatRow(
                GetText("DeviceInfoPage.Stats.Diagnostics.AuthFailCount"),
                FormatCount(statistics.AuthFailCount))
        ];
    }

    /// <summary>
    /// Builds the press-count rows sorted from most to least pressed, with each bar
    /// proportional to the highest count.
    /// </summary>
    /// <param name="statistics">Decoded usage statistics.</param>
    private static IReadOnlyList<DeviceInfoPressStatRow> BuildPressRows(UsageStatistics statistics)
    {
        IReadOnlyList<UsagePressCount> counts = statistics.PressCounts;
        uint maxCount = 0;
        foreach (UsagePressCount count in counts)
        {
            if (count.Count > maxCount)
            {
                maxCount = count.Count;
            }
        }

        List<DeviceInfoPressStatRow> rows = new List<DeviceInfoPressStatRow>();
        foreach (UsagePressCount count in counts.OrderByDescending(entry => entry.Count))
        {
            double barPercent = maxCount == 0 ? 0 : (double)count.Count / maxCount * 100;
            rows.Add(new DeviceInfoPressStatRow(
                GetPressLabel(count.Counter),
                FormatCount(count.Count),
                barPercent));
        }

        return rows;
    }

    /// <summary>
    /// Resolves the localized display label for a press counter.
    /// </summary>
    /// <param name="counter">Counter identity.</param>
    private static string GetPressLabel(UsagePressCounter counter)
    {
        return counter switch
        {
            UsagePressCounter.DPadUp => GetText("CustomizationPage.SpecialActions.Button.DPadUp"),
            UsagePressCounter.DPadDown => GetText("CustomizationPage.SpecialActions.Button.DPadDown"),
            UsagePressCounter.DPadLeft => GetText("CustomizationPage.SpecialActions.Button.DPadLeft"),
            UsagePressCounter.DPadRight => GetText("CustomizationPage.SpecialActions.Button.DPadRight"),
            UsagePressCounter.Triangle => GetText("CustomizationPage.SpecialActions.Button.Triangle"),
            UsagePressCounter.Cross => GetText("CustomizationPage.SpecialActions.Button.Cross"),
            UsagePressCounter.Square => GetText("CustomizationPage.SpecialActions.Button.Square"),
            UsagePressCounter.Circle => GetText("CustomizationPage.SpecialActions.Button.Circle"),
            UsagePressCounter.L1 => GetText("CustomizationPage.SpecialActions.Button.L1"),
            UsagePressCounter.L2 => GetText("CustomizationPage.SpecialActions.Button.L2"),
            UsagePressCounter.L3 => GetText("CustomizationPage.SpecialActions.Button.L3"),
            UsagePressCounter.R1 => GetText("CustomizationPage.SpecialActions.Button.R1"),
            UsagePressCounter.R2 => GetText("CustomizationPage.SpecialActions.Button.R2"),
            UsagePressCounter.R3 => GetText("CustomizationPage.SpecialActions.Button.R3"),
            UsagePressCounter.TouchpadTouches => GetText("DeviceInfoPage.Stats.Press.TouchpadTouches"),
            UsagePressCounter.TouchpadClicks => GetText("DeviceInfoPage.Stats.Press.TouchpadClicks"),
            UsagePressCounter.Options => GetText("CustomizationPage.SpecialActions.Button.Options"),
            UsagePressCounter.Create => GetText("CustomizationPage.SpecialActions.Button.Create"),
            UsagePressCounter.PS => GetText("CustomizationPage.SpecialActions.Button.PS"),
            UsagePressCounter.Mute => GetText("CustomizationPage.SpecialActions.Button.Mute"),
            UsagePressCounter.L2Short => GetText("DeviceInfoPage.Stats.Press.L2Short"),
            UsagePressCounter.L2Middle => GetText("DeviceInfoPage.Stats.Press.L2Middle"),
            UsagePressCounter.L2Full => GetText("DeviceInfoPage.Stats.Press.L2Full"),
            UsagePressCounter.R2Short => GetText("DeviceInfoPage.Stats.Press.R2Short"),
            UsagePressCounter.R2Middle => GetText("DeviceInfoPage.Stats.Press.R2Middle"),
            UsagePressCounter.R2Full => GetText("DeviceInfoPage.Stats.Press.R2Full"),
            UsagePressCounter.LeftBack => GetText("CustomizationPage.SpecialActions.Button.Edge_LeftPaddle"),
            UsagePressCounter.RightBack => GetText("CustomizationPage.SpecialActions.Button.Edge_RightPaddle"),
            UsagePressCounter.FnLeft => GetText("CustomizationPage.SpecialActions.Button.Edge_LeftFunction"),
            UsagePressCounter.FnRight => GetText("CustomizationPage.SpecialActions.Button.Edge_RightFunction"),
            _ => counter.ToString()
        };
    }

    /// <summary>
    /// Resolves a localization key to its current text.
    /// </summary>
    /// <param name="key">Resource key.</param>
    private static string GetText(string key) => LocalizationService.GetText(key);

    /// <summary>
    /// Formats a counter value with the current culture's group separators.
    /// </summary>
    /// <param name="value">Counter value.</param>
    private static string FormatCount(uint value) => value.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>
    /// Formats a firmware update version word as hex(x).hex(y), matching the format
    /// used by the firmware info section.
    /// </summary>
    /// <param name="value">Raw update version word.</param>
    private static string FormatUpdateVersion(ushort value) =>
        $"{(value >> 8) & 0xFF:X}.{value & 0xFF:X}";

    /// <summary>
    /// Formats two counter values as "X / Y".
    /// </summary>
    /// <param name="first">First value.</param>
    /// <param name="second">Second value.</param>
    private static string FormatPair(uint first, uint second) =>
        $"{FormatCount(first)} / {FormatCount(second)}";

    /// <summary>
    /// Formats a duration in seconds using the shortest localized day/hour/minute/second
    /// representation, mirroring the reference stats tab.
    /// </summary>
    /// <param name="totalSeconds">Duration in seconds.</param>
    private static string FormatDuration(uint totalSeconds)
    {
        uint days = totalSeconds / 86400;
        uint hours = totalSeconds % 86400 / 3600;
        uint minutes = totalSeconds % 3600 / 60;
        uint seconds = totalSeconds % 60;

        if (days > 0)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                GetText("DeviceInfoPage.Stats.DurationFormat.Days"),
                days,
                hours,
                minutes,
                seconds);
        }

        if (hours > 0)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                GetText("DeviceInfoPage.Stats.DurationFormat.Hours"),
                hours,
                minutes,
                seconds);
        }

        if (minutes > 0)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                GetText("DeviceInfoPage.Stats.DurationFormat.Minutes"),
                minutes,
                seconds);
        }

        return string.Format(
            CultureInfo.CurrentCulture,
            GetText("DeviceInfoPage.Stats.DurationFormat.Seconds"),
            seconds);
    }

    // ── Battery ────────────────────────────────────────────────

    /// <summary>
    /// Whether an input report has been received, so live status is available.
    /// </summary>
    public bool HasStatus
    {
        get
        {
            return _device?.InputReport is not null;
        }
    }

    /// <summary>
    /// Battery level as a percentage (e.g. "85%"), or "-" when unknown.
    /// </summary>
    public string BatteryPercentage
    {
        get
        {
            if (_device?.InputReport is not { } report)
            {
                return Unavailable;
            }

            int percentage = report.Battery.DisplayPercentage;
            return percentage < 0 ? Unavailable : $"{percentage}%";
        }
    }

    /// <summary>
    /// Battery level icon, using <c>Battery0</c>..<c>Battery10</c> or, while charging,
    /// <c>BatteryCharge0</c>..<c>BatteryCharge10</c>. Renders an empty battery until the
    /// first input report arrives.
    /// </summary>
    public Icon BatteryIcon
    {
        get
        {
            if (_device?.InputReport is not { } report)
            {
                return Icon.Battery0;
            }

            int level = Math.Clamp((int)report.Battery.RawLevel, 0, 10);
            bool charging = report.Battery.PowerState == BatteryPowerState.Charging;
            return (charging ? ChargingBatteryIcons : RegularBatteryIcons)[level];
        }
    }

    /// <summary>
    /// Battery power/charging state (e.g. "Charging"), or "-" when unknown.
    /// </summary>
    public string PowerState
    {
        get
        {
            if (_device?.InputReport is not { } report)
            {
                return Unavailable;
            }

            BatteryPowerState state = report.Battery.PowerState;
            return state == BatteryPowerState.Unknown ? Unavailable : state.ToString();
        }
    }

    // ── Connection Status ──────────────────────────────────────

    /// <summary>
    /// Whether headphones are connected to the controller, or "-" when unknown.
    /// </summary>
    public string Headphones
    {
        get
        {
            return ConnectionText(status => status.Headphone, IsConnected);
        }
    }

    /// <summary>
    /// Whether a microphone is connected to the controller, or "-" when unknown.
    /// </summary>
    public string Microphone
    {
        get
        {
            return ConnectionText(status => status.Mic, IsConnected);
        }
    }

    /// <summary>
    /// Whether the microphone is muted, or "-" when unknown.
    /// </summary>
    public string MicrophoneMuted
    {
        get
        {
            return ConnectionText(status => status.MicMuted, IsYesNo);
        }
    }

    /// <summary>
    /// Whether the USB data connection is active, or "-" when unknown.
    /// </summary>
    public string UsbData
    {
        get
        {
            return ConnectionText(status => status.UsbData, IsActive);
        }
    }

    /// <summary>
    /// Whether USB power is connected, or "-" when unknown.
    /// </summary>
    public string UsbPower
    {
        get
        {
            return ConnectionText(status => status.UsbPower, IsConnected);
        }
    }

    /// <summary>
    /// Formats an RSSI value as a localized quality label.
    /// </summary>
    /// <param name="rssi">RSSI in dB relative to the ideal range.</param>
    private static string FormatSignalQuality(sbyte rssi)
    {
        return rssi switch
        {
            >= -5 => LocalizationService.GetText("DeviceInfoPage.Dongle.Signal.Excellent"),
            >= -15 => LocalizationService.GetText("DeviceInfoPage.Dongle.Signal.Good"),
            >= -25 => LocalizationService.GetText("DeviceInfoPage.Dongle.Signal.Fair"),
            _ => LocalizationService.GetText("DeviceInfoPage.Dongle.Signal.Weak")
        };
    }

    /// <summary>
    /// Creates a new device info item for the given controller and subscribes to its
    /// live battery/connection status events.
    /// </summary>
    /// <param name="controller">The controller item to display.</param>
    public DeviceInfoItem(ControllerItem controller)
    {
        Controller = controller;
        _device = controller.Device as DualSenseDevice;
        _dongle = controller.Device as DualSenseDongle;
        if (_device is not null)
        {
            _device.BatteryStateChanged += OnBatteryStateChanged;
            _device.ConnectionStatusChanged += OnConnectionStatusChanged;
        }

        if (_dongle is not null)
        {
            _dongle.DongleStatusChanged += OnDongleStatusChanged;
        }
    }

    /// <summary>
    /// Unsubscribes from the controller's live status events.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_device is not null)
        {
            _device.BatteryStateChanged -= OnBatteryStateChanged;
            _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        }

        if (_dongle is not null)
        {
            _dongle.DongleStatusChanged -= OnDongleStatusChanged;
        }
    }

    /// <summary>
    /// Resolves a connection status field to a localized display string, falling back
    /// to "-" when no report has been received yet.
    /// </summary>
    /// <param name="selector">Selects the bool field from the current connection status.</param>
    /// <param name="formatter">Formats the selected bool as a localized string.</param>
    private string ConnectionText(Func<ConnectionStatus, bool> selector, Func<bool, string> formatter)
    {
        if (_device?.InputReport is not { } report)
        {
            return Unavailable;
        }

        return formatter(selector(report.Connection));
    }

    /// <summary>
    /// Localized "Connected"/"Not connected" text.
    /// </summary>
    private string IsConnected(bool value) => value
        ? LocalizationService.GetText("DeviceInfoPage.Common.Connected")
        : LocalizationService.GetText("DeviceInfoPage.Common.NotConnected");

    /// <summary>
    /// Localized "Active"/"Inactive" text.
    /// </summary>
    private string IsActive(bool value) => value
        ? LocalizationService.GetText("DeviceInfoPage.Common.Active")
        : LocalizationService.GetText("DeviceInfoPage.Common.Inactive");

    /// <summary>
    /// Localized "Yes"/"No" text.
    /// </summary>
    private string IsYesNo(bool value) => value
        ? LocalizationService.GetText("DeviceInfoPage.Common.Yes")
        : LocalizationService.GetText("DeviceInfoPage.Common.No");

    /// <summary>
    /// Re-raises battery-related property changes on the UI thread when the battery changes.
    /// </summary>
    private void OnBatteryStateChanged(object? sender, BatteryStateEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(BatteryIcon));
            OnPropertyChanged(nameof(BatteryPercentage));
            OnPropertyChanged(nameof(PowerState));
        });
    }

    /// <summary>
    /// Re-raises connection-related property changes on the UI thread when the
    /// connection status changes.
    /// </summary>
    private void OnConnectionStatusChanged(object? sender, ConnectionStatusEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(Headphones));
            OnPropertyChanged(nameof(Microphone));
            OnPropertyChanged(nameof(MicrophoneMuted));
            OnPropertyChanged(nameof(UsbData));
            OnPropertyChanged(nameof(UsbPower));
        });
    }

    /// <summary>
    /// Re-raises dongle bridge property changes on the UI thread when the bridge status
    /// is refreshed.
    /// </summary>
    private void OnDongleStatusChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(DongleFirmwareVersion));
            OnPropertyChanged(nameof(DongleLinkSignal));
            OnPropertyChanged(nameof(DongleMicrophoneStream));
            OnPropertyChanged(nameof(DongleSpeakerStream));
        });
    }
}