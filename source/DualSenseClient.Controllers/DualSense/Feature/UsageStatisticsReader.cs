using System.Threading;
using DualSenseClient.Controllers.DualSense.Utilities;
using DualSenseClient.Hid;

namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Reads the DualSense usage-counter telemetry block through the factory test channel
/// (feature report SET <c>0x80</c>, GET <c>0x81</c>; test device <c>0x70</c>, action 1).
/// The controller answers with six 56-byte pages that form the counter block.
/// </summary>
internal static class UsageStatisticsReader
{
    /// <summary>
    /// Feature report ID that sends a factory test command.
    /// </summary>
    private const byte CommandReportId = 0x80;

    /// <summary>
    /// Feature report ID that returns a factory test response.
    /// </summary>
    private const byte ResponseReportId = 0x81;

    /// <summary>
    /// Test device ID of the usage telemetry block.
    /// </summary>
    private const byte TelemetryDevice = 0x70;

    /// <summary>
    /// Test action that reads the usage telemetry block.
    /// </summary>
    private const byte ReadTelemetryAction = 0x01;

    /// <summary>
    /// Response status marking that more pages follow.
    /// </summary>
    private const byte MorePagesStatus = 0x03;

    /// <summary>
    /// Response status marking the final page.
    /// </summary>
    private const byte LastPageStatus = 0x02;

    /// <summary>
    /// Size of the DualSense factory test feature reports, including the report ID.
    /// </summary>
    private const int FeatureReportSize = 64;

    /// <summary>
    /// Header size of a telemetry response page: report ID, device, action, status.
    /// </summary>
    private const int ResponseHeaderSize = 4;

    /// <summary>
    /// Telemetry payload bytes carried by one response page.
    /// </summary>
    private const int PageDataSize = 56;

    /// <summary>
    /// Number of telemetry pages the controller returns.
    /// </summary>
    private const int PageCount = 6;

    /// <summary>
    /// Upper bound of response reads while waiting for the six telemetry pages.
    /// </summary>
    private const int MaxPageReadAttempts = PageCount * 4;

    /// <summary>
    /// Delay between reads when the controller has not produced the next page yet.
    /// </summary>
    private const int RetryDelayMilliseconds = 10;

    /// <summary>
    /// Serializes the 0x80/0x81 exchange: every test command shares the same response
    /// report, so interleaved reads would steal each other's answers.
    /// </summary>
    private static readonly object ExchangeSync = new object();

    /// <summary>
    /// Reads and decodes the usage statistics block.
    /// </summary>
    /// <param name="device">The opened controller device.</param>
    /// <param name="isEdge">Whether to decode with the DualSense Edge layout.</param>
    /// <returns>The decoded statistics, or <c>null</c> when not all six pages were returned.</returns>
    public static UsageStatistics? Read(IControllerDevice device, bool isEdge)
    {
        byte[]? block = ReadBlock(device);
        if (block is null)
        {
            return null;
        }

        // Byte 0 is a status byte; the counters start right after it.
        return new UsageStatistics(block[1..], isEdge);
    }

    /// <summary>
    /// Sends the read-telemetry command and collects the six response pages.
    /// </summary>
    /// <param name="device">The opened controller device.</param>
    /// <returns>The assembled 336-byte block, or <c>null</c> when fewer than six pages arrived.</returns>
    private static byte[]? ReadBlock(IControllerDevice device)
    {
        lock (ExchangeSync)
        {
            byte[] request = new byte[FeatureReportSize];
            request[0] = CommandReportId;
            request[1] = TelemetryDevice;
            request[2] = ReadTelemetryAction;
            if (device.ConnectionType == ConnectionType.Bluetooth)
            {
                AppendBluetoothCrc(request, DualSenseCRC32.FeatureSetSeed);
            }

            device.SendFeatureReport(request, 0, request.Length);

            byte[] block = new byte[PageCount * PageDataSize];
            int page = 0;
            for (int attempt = 0; attempt < MaxPageReadAttempts && page < PageCount; attempt++)
            {
                byte[] response = device.GetFeatureReport(ResponseReportId, FeatureReportSize);
                if (!IsTelemetryPage(device, response, out byte status))
                {
                    Thread.Sleep(RetryDelayMilliseconds);
                    continue;
                }

                Array.Copy(response, ResponseHeaderSize, block, page * PageDataSize, PageDataSize);
                page++;
                if (status == LastPageStatus)
                {
                    break;
                }
            }

            return page == PageCount ? block : null;
        }
    }

    /// <summary>
    /// Checks whether a feature report is a valid telemetry page for this exchange.
    /// Bluetooth responses must carry a valid feature-report CRC.
    /// </summary>
    /// <param name="device">Controller whose transport selects the CRC check.</param>
    /// <param name="response">Raw 0x81 feature report.</param>
    /// <param name="status">The page status byte when the report is valid; otherwise zero.</param>
    private static bool IsTelemetryPage(IControllerDevice device, byte[] response, out byte status)
    {
        status = 0;
        if (response.Length < ResponseHeaderSize + PageDataSize
            || response[0] != ResponseReportId
            || response[1] != TelemetryDevice
            || response[2] != ReadTelemetryAction)
        {
            return false;
        }

        status = response[3];
        if (status != MorePagesStatus && status != LastPageStatus)
        {
            return false;
        }

        return device.ConnectionType != ConnectionType.Bluetooth || HasValidBluetoothCrc(response);
    }

    /// <summary>
    /// Appends the Bluetooth feature SET CRC32 to the last four bytes of a report.
    /// </summary>
    /// <param name="report">Feature report to sign in place.</param>
    /// <param name="seed">HIDP transaction seed.</param>
    private static void AppendBluetoothCrc(byte[] report, uint seed)
    {
        int crcOffset = report.Length - 4;
        uint crc = DualSenseCRC32.Compute(report, 0, crcOffset, seed);
        report[crcOffset] = (byte)crc;
        report[crcOffset + 1] = (byte)(crc >> 8);
        report[crcOffset + 2] = (byte)(crc >> 16);
        report[crcOffset + 3] = (byte)(crc >> 24);
    }

    /// <summary>
    /// Validates the trailing Bluetooth feature GET CRC32 of a 64-byte response.
    /// </summary>
    /// <param name="response">Raw 0x81 feature report.</param>
    private static bool HasValidBluetoothCrc(byte[] response)
    {
        if (response.Length < FeatureReportSize)
        {
            return false;
        }

        int crcOffset = FeatureReportSize - 4;
        uint expected = (uint)(response[crcOffset]
                               | (response[crcOffset + 1] << 8)
                               | (response[crcOffset + 2] << 16)
                               | (response[crcOffset + 3] << 24));
        uint actual = DualSenseCRC32.Compute(response, 0, crcOffset, DualSenseCRC32.FeatureGetSeed);
        return expected == actual;
    }
}