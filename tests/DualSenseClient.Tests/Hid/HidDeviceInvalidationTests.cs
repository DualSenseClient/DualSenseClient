using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DualSenseClient.Hid;

namespace DualSenseClient.Tests.Hid;

[TestFixture]
public sealed class HidDeviceInvalidationTests
{
    /// <summary>
    /// Generous upper bound for something that should happen within a few hundred milliseconds.
    /// </summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    [Test]
    public void InvalidatedDevice_RaisesConnectedAgain_WhenPathIsReEnumerated()
    {
        FakeHid hid = new FakeHid();
        hid.Add("usb-1", 0x054C, 0x0CE6, ConnectionType.Usb);
        using HidDeviceEnumerator enumerator = new HidDeviceEnumerator(hid.Enumerate);
        using CountdownEvent connected = new CountdownEvent(1);
        enumerator.DeviceConnected += (_, _) => connected.Signal();

        enumerator.StartWatching([(0x054C, 0x0CE6)], 50);
        Thread.Sleep(150);

        enumerator.InvalidateDevice("usb-1");

        Assert.That(connected.Wait(WaitLimit), Is.True, "invalidated path was never reported as a new connection");
    }

    private sealed class FakeHid
    {
        private readonly Lock _gate = new Lock();
        private readonly List<IHidDeviceInfo> _devices = [];

        public void Add(string path, ushort vid, ushort pid, ConnectionType bus)
        {
            lock (_gate)
            {
                _devices.Add(new HidDeviceInfo
                {
                    Path = path,
                    VendorId = vid,
                    ProductId = pid,
                    ProductName = "Fake",
                    Usage = HidUsageId.GamePad,
                    BusType = bus
                });
            }
        }

        public List<IHidDeviceInfo> Enumerate(ushort? vendorId, ushort? productId)
        {
            lock (_gate)
            {
                return _devices
                    .Where(d => (vendorId == null || d.VendorId == vendorId) && (productId == null || d.ProductId == productId))
                    .ToList();
            }
        }
    }
}