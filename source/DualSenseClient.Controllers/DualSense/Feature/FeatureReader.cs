using DualSenseClient.Controllers.DualSense.Utilities;
using DualSenseClient.Hid;
using DualSenseClient.Logging;

namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Reads and parses DualSense feature reports.
/// Returns null instead of throwing when a report cannot be read, so callers
/// can degrade gracefully (e.g. an unsupported transport or disconnected device).
/// </summary>
public static class FeatureReader
{
    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("FeatureReader");

    /// <summary>
    /// Minimum firmware update version that serves the usage statistics telemetry block
    /// on a standard DualSense.
    /// </summary>
    private const ushort DualSenseTelemetryMinUpdateVersion = 0x0453;

    /// <summary>
    /// Minimum firmware update version that serves the usage statistics telemetry block
    /// on a DualSense Edge.
    /// </summary>
    private const ushort EdgeTelemetryMinUpdateVersion = 0x0177;

    /// <summary>
    /// Reads the motion-sensor calibration feature report (0x05).
    /// The controller requires this read before it starts sending full Bluetooth
    /// <c>0x31</c> input reports, so it is issued during connection setup.
    /// </summary>
    /// <param name="device">The controller device to read from.</param>
    /// <returns>The parsed calibration, or <c>null</c> if the read failed or the
    /// response was not a valid 0x05 report.</returns>
    public static CalibrationInfo? ReadCalibration(IControllerDevice device)
    {
        try
        {
            byte[] raw = device.GetFeatureReport(0x05, 41);
            if (!HasValidBluetoothCrc(device, raw, 37, DualSenseCRC32.FeatureGetSeed))
            {
                // Still serve the structurally valid report: this GET is what switches a
                // Bluetooth controller from the minimal 0x01 report to the full 0x31
                // report, and the app uses the raw motion words without rescaling.
                _log.Warning($"Calibration report from {GetProductNameForLog(device)} failed the Bluetooth CRC check; using its structural content");
            }

            CalibrationInfo info = new CalibrationInfo(raw);
            if (!info.IsValid)
            {
                byte reportId = raw.Length > 0 ? raw[0] : (byte)0;
                _log.Warning(
                    $"Calibration report from {GetProductNameForLog(device)} was not valid (report ID 0x{reportId:X2}, {raw.Length} byte(s)); calibration unavailable");
                return null;
            }

            _log.Debug(
                $"Calibration: gyro plus/minus ({info.GyroPitchPlus}/{info.GyroPitchMinus}), accel plus/minus ({info.AccelXPlus}/{info.AccelXMinus})");
            return info;
        }
        catch (HidException ex)
        {
            _log.Error($"GetFeatureReport(0x05) failed for {GetProductNameForLog(device)}", ex);
            return null;
        }
    }

    /// <summary>
    /// Reads the pairing information feature report (0x09).
    /// </summary>
    /// <param name="device">The controller device to read from.</param>
    /// <returns>The parsed pairing info, or <c>null</c> if the read failed or the
    /// response was not a valid 0x09 report.</returns>
    public static PairingInfo? ReadPairingInfo(IControllerDevice device)
    {
        try
        {
            byte[] raw = device.GetFeatureReport(0x09, 20);
            if (!HasValidBluetoothCrc(device, raw, 16, DualSenseCRC32.FeatureGetSeed))
            {
                _log.Warning($"Pairing info report from {GetProductNameForLog(device)} failed the Bluetooth CRC check; pairing info unavailable");
                return null;
            }

            PairingInfo info = new PairingInfo(raw);
            if (!info.IsValid)
            {
                byte reportId = raw.Length > 0 ? raw[0] : (byte)0;
                _log.Warning(
                    $"Pairing info report from {GetProductNameForLog(device)} was not valid (report ID 0x{reportId:X2}); pairing info unavailable");
                return null;
            }

            _log.Debug($"Pairing info: client {info.ClientMac}, host {info.HostMac}");
            return info;
        }
        catch (HidException ex)
        {
            _log.Error($"GetFeatureReport(0x09) failed for {GetProductNameForLog(device)}", ex);
            return null;
        }
    }

    /// <summary>
    /// Reads the firmware and hardware info feature report (0x20).
    /// </summary>
    /// <param name="device">The controller device to read from.</param>
    /// <returns>The parsed firmware info, or <c>null</c> if the read failed or the
    /// response was not a valid 0x20 report.</returns>
    public static FirmwareInfo? ReadFirmwareInfo(IControllerDevice device)
    {
        try
        {
            byte[] raw = device.GetFeatureReport(0x20, 64);
            if (!HasValidBluetoothCrc(device, raw, 60, DualSenseCRC32.FeatureGetSeed))
            {
                _log.Warning($"Firmware info report from {GetProductNameForLog(device)} failed the Bluetooth CRC check; firmware info unavailable");
                return null;
            }

            FirmwareInfo info = new FirmwareInfo(raw);
            if (!info.IsValid)
            {
                byte reportId = raw.Length > 0 ? raw[0] : (byte)0;
                _log.Warning(
                    $"Firmware info report from {GetProductNameForLog(device)} was not valid (report ID 0x{reportId:X2}); firmware info unavailable");
                return null;
            }

            _log.Debug($"Firmware info: {info.MainFirmwareVersion} (model {info.ModelRevision}, built {info.BuildDate} {info.BuildTime})");
            return info;
        }
        catch (HidException ex)
        {
            _log.Error($"GetFeatureReport(0x20) failed for {GetProductNameForLog(device)}", ex);
            return null;
        }
    }

    /// <summary>
    /// Reads the controller's lifetime usage statistics from the firmware telemetry block
    /// (test device 0x70, action 1). The firmware serves this block only from update
    /// version 0x0453 on a DualSense and 0x0177 on a DualSense Edge.
    /// </summary>
    /// <param name="device">The controller device to read from.</param>
    /// <param name="isEdge">Whether the controller is a DualSense Edge.</param>
    /// <param name="updateVersion">The controller's firmware update version (0x20 report bytes 44-45), or <c>null</c> when the firmware info report could not be read.</param>
    /// <returns>The read result, including the reason when the statistics are unavailable.</returns>
    public static UsageStatisticsReadResult ReadUsageStatistics(IControllerDevice device, bool isEdge, ushort? updateVersion)
    {
        ushort minimumVersion = isEdge ? EdgeTelemetryMinUpdateVersion : DualSenseTelemetryMinUpdateVersion;
        if (updateVersion is null)
        {
            _log.Warning($"Usage statistics unavailable for {GetProductNameForLog(device)}: firmware info report could not be read");
            return new UsageStatisticsReadResult(
                UsageStatisticsReadStatus.ReadFailed,
                null,
                minimumVersion,
                (ushort)0);
        }

        if (updateVersion.Value < minimumVersion)
        {
            _log.Debug(
                $"Usage statistics need update version 0x{minimumVersion:X4} or newer; {GetProductNameForLog(device)} reports 0x{updateVersion.Value:X4}");
            return new UsageStatisticsReadResult(
                UsageStatisticsReadStatus.UnsupportedFirmware,
                null,
                minimumVersion,
                updateVersion.Value);
        }

        try
        {
            UsageStatistics? statistics = UsageStatisticsReader.Read(device, isEdge);
            if (statistics is null)
            {
                _log.Warning($"Usage statistics read from {GetProductNameForLog(device)} returned no complete telemetry block");
                return new UsageStatisticsReadResult(
                    UsageStatisticsReadStatus.ReadFailed,
                    null,
                    minimumVersion,
                    updateVersion.Value);
            }

            return new UsageStatisticsReadResult(
                UsageStatisticsReadStatus.Available,
                statistics.Value,
                minimumVersion,
                updateVersion.Value);
        }
        catch (HidException ex)
        {
            _log.Error($"Failed to read usage statistics from {GetProductNameForLog(device)}", ex);
            return new UsageStatisticsReadResult(
                UsageStatisticsReadStatus.ReadFailed,
                null,
                minimumVersion,
                updateVersion.Value);
        }
        catch (ObjectDisposedException ex)
        {
            _log.Error($"Failed to read usage statistics from {GetProductNameForLog(device)}", ex);
            return new UsageStatisticsReadResult(
                UsageStatisticsReadStatus.ReadFailed,
                null,
                minimumVersion,
                updateVersion.Value);
        }
    }

    /// <summary>
    /// Returns the controller's product name for log context without letting a disposed
    /// or otherwise failing HID handle escape the reader's null-returning contract.
    /// </summary>
    /// <param name="device">Controller to describe.</param>
    private static string GetProductNameForLog(IControllerDevice device)
    {
        try
        {
            return device.GetProductName();
        }
        catch (Exception)
        {
            return "Unknown";
        }
    }

    /// <summary>
    /// Validates the trailing CRC of a Bluetooth feature GET reply. USB reports carry
    /// no CRC, so the check is skipped on that transport.
    /// </summary>
    /// <param name="device">Controller whose transport selects the check.</param>
    /// <param name="raw">Raw feature report.</param>
    /// <param name="crcOffset">Wire offset of the little-endian CRC.</param>
    /// <param name="seed">HIDP transaction seed.</param>
    private static bool HasValidBluetoothCrc(IControllerDevice device, byte[] raw, int crcOffset, uint seed)
    {
        if (device.ConnectionType != ConnectionType.Bluetooth)
        {
            return true;
        }

        if (raw.Length < crcOffset + 4)
        {
            return false;
        }

        uint expected = (uint)(raw[crcOffset]
                               | (raw[crcOffset + 1] << 8)
                               | (raw[crcOffset + 2] << 16)
                               | (raw[crcOffset + 3] << 24));
        uint actual = DualSenseCRC32.Compute(raw, 0, crcOffset, seed);
        return expected == actual;
    }
}