using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DualSenseClient.Controllers;
using DualSenseClient.Controllers.DualSense.Feature;
using DualSenseClient.GUI.Models.Items;
using DualSenseClient.Hid;

namespace DualSenseClient.Tests.GUI.Models.Items;

public class DeviceInfoItemTests
{
    [Test]
    public void DeviceInfoItem_WithoutUsageStatistics_HidesRows()
    {
        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        using DeviceInfoItem item = new DeviceInfoItem(controller);

        Assert.Multiple(() =>
        {
            Assert.That(item.HasUsageStatistics, Is.False);
            Assert.That(item.UsageStatisticsMessage, Is.Not.Empty);
            Assert.That(item.UsageRows, Is.Empty);
            Assert.That(item.StickRows, Is.Empty);
            Assert.That(item.PressRows, Is.Empty);
            Assert.That(item.DiagnosticRows, Is.Empty);
        });
    }

    [Test]
    public void DeviceInfoItem_UnsupportedFirmware_ShowsFirmwareVersionMessage()
    {
        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        controller.UsageStatisticsResult = new UsageStatisticsReadResult(
            UsageStatisticsReadStatus.UnsupportedFirmware,
            null,
            0x0453,
            0x0452);
        using DeviceInfoItem item = new DeviceInfoItem(controller);

        Assert.Multiple(() =>
        {
            Assert.That(item.HasUsageStatistics, Is.False);
            Assert.That(item.UsageStatisticsMessage, Does.Contain("Unavailable.FirmwareVersion"));
            Assert.That(item.UsageRows, Is.Empty);
        });
    }

    [Test]
    public void DeviceInfoItem_ReadFailed_ShowsReadFailedMessage()
    {
        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        controller.UsageStatisticsResult = new UsageStatisticsReadResult(
            UsageStatisticsReadStatus.ReadFailed,
            null,
            0x0453,
            0x0453);
        using DeviceInfoItem item = new DeviceInfoItem(controller);

        Assert.Multiple(() =>
        {
            Assert.That(item.HasUsageStatistics, Is.False);
            Assert.That(item.UsageStatisticsMessage, Does.Contain("Unavailable.ReadFailed"));
            Assert.That(item.UsageRows, Is.Empty);
        });
    }

    [Test]
    public void DeviceInfoItem_StandardUsageStatistics_BuildsGroupedRows()
    {
        byte[] block = new byte[335];
        WriteUInt32(block, 17, 42);
        WriteUInt32(block, 110 + 5 * 4, 10);
        WriteUInt32(block, 110 + 7 * 4, 30);
        WriteUInt32(block, 110 + 19 * 4, 20);

        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        controller.UsageStatisticsResult = new UsageStatisticsReadResult(
            UsageStatisticsReadStatus.Available,
            new UsageStatistics(block, false),
            0x0453,
            0x0453);
        using DeviceInfoItem item = new DeviceInfoItem(controller);

        Assert.Multiple(() =>
        {
            Assert.That(item.HasUsageStatistics, Is.True);
            Assert.That(item.UsageRows, Has.Count.EqualTo(19));
            Assert.That(item.UsageRows[4].Value, Is.EqualTo("42"));
            Assert.That(item.StickRows, Has.Count.EqualTo(4));
            Assert.That(item.StickRows[0].Value, Is.EqualTo("0 / 0"));
            Assert.That(item.DiagnosticRows, Has.Count.EqualTo(7));
            Assert.That(item.PressRows, Has.Count.EqualTo(20));
        });

        Assert.Multiple(() =>
        {
            Assert.That(item.PressRows[0].Value, Is.EqualTo("30"));
            Assert.That(item.PressRows[0].BarPercent, Is.EqualTo(100).Within(0.01));
            Assert.That(item.PressRows[1].Value, Is.EqualTo("20"));
            Assert.That(item.PressRows[1].BarPercent, Is.EqualTo(66.67).Within(0.01));
            Assert.That(item.PressRows[2].Value, Is.EqualTo("10"));
            Assert.That(item.PressRows[2].BarPercent, Is.EqualTo(33.33).Within(0.01));
            Assert.That(item.PressRows[3].Value, Is.EqualTo("0"));
            Assert.That(item.PressRows[3].BarPercent, Is.Zero);
        });
    }

    [Test]
    public void DeviceInfoItem_EdgeUsageStatistics_AppendsModuleHistoryRows()
    {
        byte[] block = new byte[335];
        WriteUInt32(block, 86 + 15 * 4, 5);
        WriteAscii(block, 182 + 2 * 37, "OLD-1");
        WriteUInt32(block, 182 + 2 * 37 + 17, 70);
        WriteUInt32(block, 182 + 2 * 37 + 23, 80);
        WriteUInt16(block, 182 + 2 * 37 + 21, 90);
        WriteUInt16(block, 182 + 2 * 37 + 27, 100);
        WriteUInt32(block, 182 + 2 * 37 + 29, 110);
        WriteUInt32(block, 182 + 2 * 37 + 33, 120);

        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        controller.UsageStatisticsResult = new UsageStatisticsReadResult(
            UsageStatisticsReadStatus.Available,
            new UsageStatistics(block, true),
            0x0177,
            0x0177);
        using DeviceInfoItem item = new DeviceInfoItem(controller);

        Assert.Multiple(() =>
        {
            Assert.That(item.PressRows, Has.Count.EqualTo(28));
            Assert.That(item.PressRows[0].Value, Is.EqualTo("5"));
            Assert.That(item.StickRows, Has.Count.EqualTo(8));
            Assert.That(item.StickRows[4].Value, Is.EqualTo("OLD-1"));
            Assert.That(item.StickRows[5].Value, Is.EqualTo("70 / 80"));
            Assert.That(item.StickRows[6].Value, Is.EqualTo("90 / 100"));
            Assert.That(item.StickRows[7].Value, Is.EqualTo("110 / 120"));
        });
    }

    [Test]
    public void DeviceInfoItem_NotifyUsageStatisticsChanged_RaisesRowProperties()
    {
        ControllerItem controller = new ControllerItem(new FakeControllerDevice(), "Test");
        using DeviceInfoItem item = new DeviceInfoItem(controller);
        List<string?> changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.NotifyUsageStatisticsChanged();

        Assert.That(
            changed,
            Is.EquivalentTo(new[]
            {
                nameof(DeviceInfoItem.HasUsageStatistics), nameof(DeviceInfoItem.UsageStatisticsMessage), nameof(DeviceInfoItem.UsageRows),
                nameof(DeviceInfoItem.StickRows), nameof(DeviceInfoItem.PressRows), nameof(DeviceInfoItem.DiagnosticRows)
            }));
    }

    private static void WriteAscii(byte[] block, int offset, string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            block[offset + i] = (byte)value[i];
        }
    }

    private static void WriteUInt32(byte[] block, int offset, uint value)
    {
        block[offset] = (byte)value;
        block[offset + 1] = (byte)(value >> 8);
        block[offset + 2] = (byte)(value >> 16);
        block[offset + 3] = (byte)(value >> 24);
    }

    private static void WriteUInt16(byte[] block, int offset, ushort value)
    {
        block[offset] = (byte)value;
        block[offset + 1] = (byte)(value >> 8);
    }

    private sealed class FakeControllerDevice : IControllerDevice
    {
        public IHidDeviceInfo Info
        {
            get
            {
                throw new NotSupportedException();
            }
        }

        public ConnectionType ConnectionType
        {
            get
            {
                return ConnectionType.Usb;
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

        public byte[] GetFeatureReport(byte reportId, int bufferSize = 64) => [];

        public void SendFeatureReport(byte[] buffer, int offset, int count)
        {
        }

        public string GetProductName() => "Test";

        public bool DisconnectController() => false;

        public void Dispose()
        {
        }
    }
}