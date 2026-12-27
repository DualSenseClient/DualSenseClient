using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DualSenseClient.Controllers;
using DualSenseClient.Controllers.DualSense.Feature;
using DualSenseClient.Controllers.DualSense.Utilities;
using DualSenseClient.Hid;

namespace DualSenseClient.Tests.Controllers.DualSense.Feature;

public class UsageStatisticsReaderTests
{
    [Test]
    public void ReadUsageStatistics_StandardUsbController_ReturnsDecodedStatistics()
    {
        byte[] counterBlock = new byte[335];
        WriteUInt32(counterBlock, 21, 1234);
        FakeControllerDevice device = new FakeControllerDevice();
        EnqueuePages(device, counterBlock, false);

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.True);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.Available));
            Assert.That(result.Statistics!.Value.TotalActiveTimeSeconds, Is.EqualTo(1234));
            Assert.That(result.MinimumUpdateVersion, Is.EqualTo(0x0453));
            Assert.That(result.CurrentUpdateVersion, Is.EqualTo(0x0453));
            Assert.That(device.SentFeatureReports, Has.Count.EqualTo(1));
            Assert.That(device.RequestedFeatureReports, Has.Count.EqualTo(6));
            Assert.That(device.RequestedFeatureReports, Is.All.EqualTo((byte)0x81));
        });

        byte[] request = device.SentFeatureReports[0];
        Assert.Multiple(() =>
        {
            Assert.That(request, Has.Length.EqualTo(64));
            Assert.That(request[0], Is.EqualTo((byte)0x80));
            Assert.That(request[1], Is.EqualTo((byte)0x70));
            Assert.That(request[2], Is.EqualTo((byte)0x01));
            Assert.That(request[60], Is.Zero);
        });
    }

    [Test]
    public void ReadUsageStatistics_BluetoothController_SignsRequestAndValidatesResponses()
    {
        byte[] counterBlock = new byte[335];
        WriteUInt32(counterBlock, 21, 4321);
        FakeControllerDevice device = new FakeControllerDevice
        {
            ConnectionType = ConnectionType.Bluetooth
        };
        EnqueuePages(device, counterBlock, true);

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, true, 0x0177);

        Assert.That(result.IsAvailable, Is.True);
        Assert.That(result.MinimumUpdateVersion, Is.EqualTo(0x0177));
        Assert.That(result.Statistics!.Value.TotalActiveTimeSeconds, Is.EqualTo(4321));
        Assert.That(device.SentFeatureReports, Has.Count.EqualTo(1));

        byte[] request = device.SentFeatureReports[0];
        uint expectedRequestCrc = DualSenseCRC32.Compute(request, 0, 60, DualSenseCRC32.FeatureSetSeed);
        Assert.That(ReadUInt32(request, 60), Is.EqualTo(expectedRequestCrc));
    }

    [Test]
    public void ReadUsageStatistics_BluetoothInvalidResponseCrc_ReturnsReadFailed()
    {
        byte[] counterBlock = new byte[335];
        FakeControllerDevice device = new FakeControllerDevice
        {
            ConnectionType = ConnectionType.Bluetooth
        };
        EnqueuePages(device, counterBlock, false);

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.ReadFailed));
        });
    }

    [Test]
    public void ReadUsageStatistics_SkipsInvalidPageBeforeValidPages()
    {
        byte[] counterBlock = new byte[335];
        WriteUInt32(counterBlock, 21, 777);
        FakeControllerDevice device = new FakeControllerDevice();
        device.EnqueueResponse(new byte[64]);
        EnqueuePages(device, counterBlock, false);

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.That(result.IsAvailable, Is.True);
        Assert.That(result.Statistics!.Value.TotalActiveTimeSeconds, Is.EqualTo(777));
    }

    [Test]
    public void ReadUsageStatistics_MissingPages_ReturnsReadFailed()
    {
        FakeControllerDevice device = new FakeControllerDevice();
        device.EnqueueResponse(CreatePage([0x81, 0x70, 0x01, 0x03], [], false));
        device.EnqueueResponse(CreatePage([0x81, 0x70, 0x01, 0x03], [], false));

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.ReadFailed));
        });
    }

    [TestCase(false, 0x0452)]
    [TestCase(true, 0x0176)]
    public void ReadUsageStatistics_BelowMinimumUpdateVersion_ReturnsUnsupportedFirmwareWithoutFeatureTraffic(
        bool isEdge,
        int updateVersion)
    {
        FakeControllerDevice device = new FakeControllerDevice();

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, isEdge, (ushort)updateVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.UnsupportedFirmware));
            Assert.That(result.MinimumUpdateVersion, Is.EqualTo(isEdge ? 0x0177 : 0x0453));
            Assert.That(result.CurrentUpdateVersion, Is.EqualTo(updateVersion));
            Assert.That(device.SentFeatureReports, Is.Empty);
            Assert.That(device.RequestedFeatureReports, Is.Empty);
        });
    }

    [Test]
    public void ReadUsageStatistics_UnknownUpdateVersion_ReturnsReadFailedWithoutFeatureTraffic()
    {
        FakeControllerDevice device = new FakeControllerDevice();

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, null);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.ReadFailed));
            Assert.That(result.MinimumUpdateVersion, Is.EqualTo(0x0453));
            Assert.That(device.SentFeatureReports, Is.Empty);
            Assert.That(device.RequestedFeatureReports, Is.Empty);
        });
    }

    [Test]
    public void ReadUsageStatistics_FeatureReadThrows_ReturnsReadFailed()
    {
        FakeControllerDevice device = new FakeControllerDevice
        {
            ThrowOnGetFeatureReport = true
        };

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.ReadFailed));
        });
    }

    [Test]
    public void ReadUsageStatistics_FeatureReadAndProductNameThrow_ReturnsReadFailed()
    {
        FakeControllerDevice device = new FakeControllerDevice
        {
            ThrowOnGetFeatureReport = true,
            ThrowOnGetProductName = true
        };

        UsageStatisticsReadResult result = FeatureReader.ReadUsageStatistics(device, false, 0x0453);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsAvailable, Is.False);
            Assert.That(result.Status, Is.EqualTo(UsageStatisticsReadStatus.ReadFailed));
        });
    }

    private static void EnqueuePages(FakeControllerDevice device, byte[] counterBlock, bool signBluetooth)
    {
        byte[] block = new byte[336];
        counterBlock.CopyTo(block, 1);

        for (int page = 0; page < 6; page++)
        {
            byte[] header = [0x81, 0x70, 0x01, (byte)(page == 5 ? 0x02 : 0x03)];
            byte[] payload = new byte[56];
            Array.Copy(block, page * 56, payload, 0, 56);
            device.EnqueueResponse(CreatePage(header, payload, signBluetooth));
        }
    }

    private static byte[] CreatePage(byte[] header, byte[] payload, bool signBluetooth)
    {
        byte[] response = new byte[64];
        Array.Copy(header, response, header.Length);
        Array.Copy(payload, 0, response, 4, payload.Length);
        if (signBluetooth)
        {
            uint crc = DualSenseCRC32.Compute(response, 0, 60, DualSenseCRC32.FeatureGetSeed);
            response[60] = (byte)crc;
            response[61] = (byte)(crc >> 8);
            response[62] = (byte)(crc >> 16);
            response[63] = (byte)(crc >> 24);
        }

        return response;
    }

    private static void WriteUInt32(byte[] block, int offset, uint value)
    {
        block[offset] = (byte)value;
        block[offset + 1] = (byte)(value >> 8);
        block[offset + 2] = (byte)(value >> 16);
        block[offset + 3] = (byte)(value >> 24);
    }

    private static uint ReadUInt32(byte[] block, int offset) =>
        (uint)(block[offset]
               | (block[offset + 1] << 8)
               | (block[offset + 2] << 16)
               | (block[offset + 3] << 24));

    private sealed class FakeControllerDevice : IControllerDevice
    {
        private readonly Queue<byte[]> _responses = new Queue<byte[]>();

        public List<byte[]> SentFeatureReports { get; } = [];

        public List<byte> RequestedFeatureReports { get; } = [];

        public ConnectionType ConnectionType { get; set; } = ConnectionType.Usb;

        public bool ThrowOnGetFeatureReport { get; set; }

        public bool ThrowOnGetProductName { get; set; }

        public void EnqueueResponse(byte[] response) => _responses.Enqueue(response);

        public IHidDeviceInfo Info
        {
            get
            {
                throw new NotSupportedException();
            }
        }

        public ControllerType ControllerType
        {
            get
            {
                return ControllerType.DualSense;
            }
        }

        public bool IsConnected
        {
            get
            {
                return true;
            }
        }

        public int MaxOutputReportLength
        {
            get
            {
                return 48;
            }
        }

        public int PollingRateHz
        {
            get
            {
                return 0;
            }
        }

        public int ReadInput(byte[] buffer, int offset, int count, int timeoutMs) => 0;

        public void SendOutput(byte[] buffer, int offset, int count)
        {
        }

        public Task<int> ReadInputAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            Task.FromResult(0);

        public byte[] GetFeatureReport(byte reportId, int bufferSize = 64)
        {
            RequestedFeatureReports.Add(reportId);
            if (ThrowOnGetFeatureReport)
            {
                throw new HidException("simulated feature read failure");
            }

            return _responses.Count > 0 ? _responses.Dequeue() : [];
        }

        public void SendFeatureReport(byte[] buffer, int offset, int count) => SentFeatureReports.Add(buffer[offset..(offset + count)]);

        public string GetProductName() =>
            ThrowOnGetProductName ? throw new HidException("simulated product name failure") : "Test";

        public bool DisconnectController() => false;

        public void Dispose()
        {
        }
    }
}