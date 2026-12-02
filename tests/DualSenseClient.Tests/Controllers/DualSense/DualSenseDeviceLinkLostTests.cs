using System;
using System.Threading;
using DualSenseClient.Controllers.Devices;
using DualSenseClient.Hid;

namespace DualSenseClient.Tests.Controllers.DualSense;

[TestFixture]
public sealed class DualSenseDeviceLinkLostTests
{
    /// <summary>
    /// Generous upper bound for something that should happen within a few hundred milliseconds.
    /// </summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    [Test]
    public void ReadLoop_WhenInputReadFails_RaisesLinkLost()
    {
        FakeHidDevice hid = new FakeHidDevice();
        hid.FailReads = true;
        using ManualResetEventSlim linkLost = new ManualResetEventSlim();
        using DualSenseDevice device = new DualSenseDevice(hid, new FakeHidDeviceInfo(ConnectionType.Usb));
        device.LinkLost += (_, _) => linkLost.Set();

        Assert.That(linkLost.Wait(WaitLimit), Is.True, "lost input link was never reported");
    }

    private sealed class FakeHidDevice : IHidDevice
    {
        public bool FailReads { get; set; }

        public ushort VendorId
        {
            get
            {
                return 0x054C;
            }
        }

        public ushort ProductId
        {
            get
            {
                return 0x0CE6;
            }
        }

        public string DevicePath
        {
            get
            {
                return "test-dongle";
            }
        }

        public bool IsConnected
        {
            get
            {
                return !FailReads;
            }
        }

        public int Read(byte[] buffer, int offset, int count, int timeoutMs)
        {
            if (FailReads)
            {
                throw new HidException("test read failure");
            }

            return 0;
        }

        public Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
        {
            if (FailReads)
            {
                throw new HidException("test read failure");
            }

            return Task.FromResult(0);
        }

        public int Write(byte[] buffer, int offset, int count) => count;

        public byte[] GetFeatureReport(byte reportId, int bufferSize = 64) => [];

        public void SendFeatureReport(byte[] buffer, int offset, int count)
        {
        }

        public string GetProductName() => "DualSense Test";

        public void Dispose()
        {
        }
    }

    private sealed class FakeHidDeviceInfo(ConnectionType connectionType) : IHidDeviceInfo
    {
        public string Path
        {
            get
            {
                return "test-dongle";
            }
        }

        public ushort VendorId
        {
            get
            {
                return 0x054C;
            }
        }

        public ushort ProductId
        {
            get
            {
                return 0x0CE6;
            }
        }

        public string ProductName
        {
            get
            {
                return "DualSense Test";
            }
        }

        public string Manufacturer
        {
            get
            {
                return "Sony";
            }
        }

        public int InterfaceNumber
        {
            get
            {
                return 3;
            }
        }

        public ushort UsagePage
        {
            get
            {
                return 0x01;
            }
        }

        public HidUsageId Usage
        {
            get
            {
                return HidUsageId.GamePad;
            }
        }

        public ConnectionType BusType
        {
            get
            {
                return connectionType;
            }
        }
    }
}