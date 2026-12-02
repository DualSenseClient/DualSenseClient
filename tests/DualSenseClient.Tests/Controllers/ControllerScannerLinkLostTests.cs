using System;
using System.Collections.Generic;
using System.Threading;
using DualSenseClient.Controllers;
using DualSenseClient.Controllers.Devices;
using DualSenseClient.Hid;

namespace DualSenseClient.Tests.Controllers;

[TestFixture]
public sealed class ControllerScannerLinkLostTests
{
    /// <summary>
    /// Generous upper bound for something that should happen within a few hundred milliseconds.
    /// </summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    [Test]
    public void LostInputLink_RaisesControllerDisconnectedAndInvalidatesPath()
    {
        FakeHidEnumerator enumerator = new FakeHidEnumerator();
        using ControllerScanner scanner = new ControllerScanner(enumerator);
        using ManualResetEventSlim disconnected = new ManualResetEventSlim();
        scanner.ControllerDisconnected += (_, e) =>
        {
            if (e.Info.Path == "test-dongle")
            {
                disconnected.Set();
            }
        };

        IReadOnlyList<IControllerDevice> controllers = scanner.Scan();
        Assert.That(controllers, Has.Count.EqualTo(1));
        using IControllerDevice device = controllers[0];

        enumerator.DongleDevice.FailReads = true;

        Assert.Multiple(() =>
        {
            Assert.That(disconnected.Wait(WaitLimit), Is.True, "lost input link was never reported");
            Assert.That(enumerator.InvalidatedPaths, Does.Contain("test-dongle"), "same-path re-enumeration was not requested");
        });
    }

    private sealed class FakeHidEnumerator : IHidDeviceEnumerator
    {
        private readonly Lock _gate = new Lock();
        private readonly List<string> _invalidated = [];

        public FakeHidDevice DongleDevice { get; } = new FakeHidDevice();

        public IReadOnlyList<string> InvalidatedPaths
        {
            get
            {
                lock (_gate)
                {
                    return _invalidated.ToArray();
                }
            }
        }

        public IReadOnlyList<IHidDeviceInfo> Enumerate(ushort? vendorId = null, ushort? productId = null)
        {
            return
            [
                new FakeHidDeviceInfo()
            ];
        }

        public IReadOnlyList<IHidDeviceInfo> Enumerate(IEnumerable<(ushort VendorId, ushort ProductId)> deviceIds)
        {
            return
            [
                new FakeHidDeviceInfo()
            ];
        }

        public IReadOnlyList<IHidDeviceInfo> EnumerateIncludingExcluded(ushort? vendorId = null, ushort? productId = null) =>
            Enumerate(vendorId, productId);

        public IHidDevice OpenDevice(string path) => DongleDevice;

        public void StartWatching(int intervalMs = 1000)
        {
        }

        public void StartWatching(IEnumerable<(ushort VendorId, ushort ProductId)> deviceIds, int intervalMs = 1000)
        {
        }

        public void StopWatching()
        {
        }

        public void InvalidateDevice(string devicePath)
        {
            lock (_gate)
            {
                _invalidated.Add(devicePath);
            }
        }

        public void ExcludeDevice(string path)
        {
        }

        public void RemoveExcludedDevice(string path)
        {
        }

        public event EventHandler<DeviceConnectionEventArgs>? DeviceConnected
        {
            add { }
            remove { }
        }

        public event EventHandler<DeviceConnectionEventArgs>? DeviceDisconnected
        {
            add { }
            remove { }
        }

        public void Dispose()
        {
        }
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

        public byte[] GetFeatureReport(byte reportId, int bufferSize = 64)
        {
            if (reportId == 0x09)
            {
                return CreatePairingReport();
            }

            if (reportId == 0x20)
            {
                return CreateFirmwareReport();
            }

            if (reportId == 0x05)
            {
                return CreateCalibrationReport();
            }

            if (reportId == 0xF8)
            {
                return [0xF8, (byte)'d', (byte)'e', (byte)'v'];
            }

            if (reportId == 0xF9)
            {
                return [0xF9, 0xD2, 0x82];
            }

            return [];
        }

        public void SendFeatureReport(byte[] buffer, int offset, int count)
        {
        }

        public string GetProductName() => "DualSense Test";

        public void Dispose()
        {
        }

        private static byte[] CreatePairingReport()
        {
            byte[] report = new byte[20];
            report[0] = 0x09;
            for (int i = 0; i < 6; i++)
            {
                report[1 + i] = (byte)(0x10 + i);
                report[10 + i] = (byte)(0x20 + i);
            }

            report[7] = 0x08;
            report[8] = 0x25;
            return report;
        }

        private static byte[] CreateFirmwareReport() => new byte[64];

        private static byte[] CreateCalibrationReport() => new byte[41];
    }

    private sealed class FakeHidDeviceInfo : IHidDeviceInfo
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
                return ConnectionType.Usb;
            }
        }
    }
}