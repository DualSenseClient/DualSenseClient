using System.Collections.Generic;
using System.Linq;
using DualSenseClient.Controllers.DualSense.Feature;

namespace DualSenseClient.Tests.Controllers.DualSense.Feature;

public class UsageStatisticsTests
{
    [Test]
    public void UsageStatistics_StandardBlock_ParsesCommonCounters()
    {
        byte[] block = CreateStandardBlock();

        UsageStatistics statistics = new UsageStatistics(block, false);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.IsValid, Is.True);
            Assert.That(statistics.IsEdge, Is.False);
            Assert.That(statistics.TelemetryRecordCount, Is.EqualTo(42));
            Assert.That(statistics.TotalActiveTimeSeconds, Is.EqualTo(90061));
            Assert.That(statistics.TotalChargingTimeSeconds, Is.EqualTo(3600));
            Assert.That(statistics.HapticsActiveTimeSeconds, Is.EqualTo(7200));
            Assert.That(statistics.AdaptiveTriggerLeftActiveTimeSeconds, Is.EqualTo(11));
            Assert.That(statistics.AdaptiveTriggerRightActiveTimeSeconds, Is.EqualTo(22));
            Assert.That(statistics.BatteryChargeCount, Is.EqualTo(100));
            Assert.That(statistics.UsbSdpDetectCount, Is.EqualTo(1));
            Assert.That(statistics.UsbCdpDetectCount, Is.EqualTo(2));
            Assert.That(statistics.UsbDcpDetectCount, Is.EqualTo(3));
            Assert.That(statistics.UsbTypeC15ADetectCount, Is.EqualTo(4));
            Assert.That(statistics.UsbTypeC30ADetectCount, Is.EqualTo(5));
            Assert.That(statistics.UsbUnknownDetectCount, Is.EqualTo(6));
            Assert.That(statistics.ChargerConnectCount, Is.EqualTo(7));
            Assert.That(statistics.BatteryChargeVoltageErrors, Is.EqualTo(8));
            Assert.That(statistics.BatteryChargeTemperatureErrors, Is.EqualTo(9));
            Assert.That(statistics.BatteryChargePmicErrors, Is.EqualTo(10));
            Assert.That(statistics.FullChargeCount, Is.EqualTo(11));
            Assert.That(statistics.HeadsetDetectCount, Is.EqualTo(12));
            Assert.That(statistics.HeadphoneDetectCount, Is.EqualTo(13));
            Assert.That(statistics.UsbConnections, Is.EqualTo(14));
            Assert.That(statistics.BluetoothConnections, Is.EqualTo(15));
            Assert.That(statistics.BluetoothConnectTimeouts, Is.EqualTo(16));
            Assert.That(statistics.SubCpuStartupErrors, Is.EqualTo(17));
            Assert.That(statistics.AuthChallengeCount, Is.EqualTo(1000));
            Assert.That(statistics.AuthSuccessCount, Is.EqualTo(1001));
            Assert.That(statistics.AuthFailCount, Is.EqualTo(1002));
        });
    }

    [Test]
    public void UsageStatistics_StandardBlock_ParsesSticks()
    {
        UsageStatistics statistics = new UsageStatistics(CreateStandardBlock(), false);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.LeftStick.RoundTripsX, Is.EqualTo(101));
            Assert.That(statistics.LeftStick.RangeX, Is.EqualTo(201));
            Assert.That(statistics.LeftStick.RoundTripsY, Is.EqualTo(102));
            Assert.That(statistics.LeftStick.RangeY, Is.EqualTo(202));
            Assert.That(statistics.RightStick.RoundTripsX, Is.EqualTo(103));
            Assert.That(statistics.RightStick.RangeX, Is.EqualTo(203));
            Assert.That(statistics.RightStick.RoundTripsY, Is.EqualTo(104));
            Assert.That(statistics.RightStick.RangeY, Is.EqualTo(204));
            Assert.That(statistics.StickModuleHistory, Is.Empty);
        });
    }

    [Test]
    public void UsageStatistics_StandardBlock_ParsesButtonPressCounts()
    {
        UsageStatistics statistics = new UsageStatistics(CreateStandardBlock(), false);

        IReadOnlyList<UsagePressCount> counts = statistics.PressCounts;

        Assert.That(counts, Has.Count.EqualTo(20));
        Assert.Multiple(() =>
        {
            Assert.That(counts[0].Counter, Is.EqualTo(UsagePressCounter.DPadUp));
            Assert.That(counts[0].Count, Is.EqualTo(500));
            Assert.That(counts[4].Counter, Is.EqualTo(UsagePressCounter.Triangle));
            Assert.That(counts[5].Counter, Is.EqualTo(UsagePressCounter.Cross));
            Assert.That(counts[5].Count, Is.EqualTo(505));
            Assert.That(counts[14].Counter, Is.EqualTo(UsagePressCounter.TouchpadTouches));
            Assert.That(counts[14].Count, Is.EqualTo(514));
            Assert.That(counts[15].Counter, Is.EqualTo(UsagePressCounter.TouchpadClicks));
            Assert.That(counts[19].Counter, Is.EqualTo(UsagePressCounter.Mute));
            Assert.That(counts[19].Count, Is.EqualTo(519));
        });

        for (int i = 0; i < counts.Count; i++)
        {
            Assert.That(counts[i].Count, Is.EqualTo((uint)(500 + i)), $"count {i}");
        }
    }

    [Test]
    public void UsageStatistics_EdgeBlock_ParsesCommonCounters()
    {
        UsageStatistics statistics = new UsageStatistics(CreateEdgeBlock(), true);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.IsValid, Is.True);
            Assert.That(statistics.IsEdge, Is.True);
            Assert.That(statistics.TotalActiveTimeSeconds, Is.EqualTo(90061));
            Assert.That(statistics.BatteryChargeCount, Is.EqualTo(100));
            Assert.That(statistics.AuthFailCount, Is.EqualTo(1002));
        });
    }

    [Test]
    public void UsageStatistics_EdgeBlock_ParsesStickModulesAndHistory()
    {
        UsageStatistics statistics = new UsageStatistics(CreateEdgeBlock(), true);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.LeftStick.RoundTripsX, Is.EqualTo(10));
            Assert.That(statistics.LeftStick.RangeX, Is.EqualTo(20));
            Assert.That(statistics.LeftStick.RoundTripsY, Is.EqualTo(30));
            Assert.That(statistics.LeftStick.RangeY, Is.EqualTo(40));
            Assert.That(statistics.RightStick.RoundTripsX, Is.EqualTo(11));
            Assert.That(statistics.RightStick.RangeX, Is.EqualTo(21));
            Assert.That(statistics.RightStick.RoundTripsY, Is.EqualTo(31));
            Assert.That(statistics.RightStick.RangeY, Is.EqualTo(41));
        });

        IReadOnlyList<EdgeStickModuleUsage> history = statistics.StickModuleHistory;
        Assert.That(history, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(history[0].HistorySlot, Is.EqualTo(1));
            Assert.That(history[0].Serial, Is.EqualTo("OLD-1"));
            Assert.That(history[0].Stick.RoundTripsX, Is.EqualTo(70));
            Assert.That(history[0].Stick.RangeX, Is.EqualTo(90));
            Assert.That(history[0].Stick.RoundTripsY, Is.EqualTo(80));
            Assert.That(history[0].Stick.RangeY, Is.EqualTo(100));
            Assert.That(history[0].StickPresses, Is.EqualTo(110));
            Assert.That(history[0].FnPresses, Is.EqualTo(120));
        });
    }

    [Test]
    public void UsageStatistics_EdgeBlock_ParsesEdgeButtonPressCounts()
    {
        UsageStatistics statistics = new UsageStatistics(CreateEdgeBlock(), true);

        IReadOnlyList<UsagePressCount> counts = statistics.PressCounts;
        Dictionary<UsagePressCounter, uint> byCounter = counts.ToDictionary(entry => entry.Counter, entry => entry.Count);

        Assert.That(counts, Has.Count.EqualTo(28));
        Assert.Multiple(() =>
        {
            Assert.That(byCounter[UsagePressCounter.DPadUp], Is.EqualTo(1000));
            Assert.That(byCounter[UsagePressCounter.Circle], Is.EqualTo(1007));
            Assert.That(byCounter[UsagePressCounter.L1], Is.EqualTo(1008));
            Assert.That(byCounter[UsagePressCounter.L2Short], Is.EqualTo(1009));
            Assert.That(byCounter[UsagePressCounter.L2Middle], Is.EqualTo(1010));
            Assert.That(byCounter[UsagePressCounter.L2Full], Is.EqualTo(1011));
            Assert.That(byCounter[UsagePressCounter.R1], Is.EqualTo(1012));
            Assert.That(byCounter[UsagePressCounter.R2Short], Is.EqualTo(1013));
            Assert.That(byCounter[UsagePressCounter.R2Middle], Is.EqualTo(1014));
            Assert.That(byCounter[UsagePressCounter.R2Full], Is.EqualTo(1015));
            Assert.That(byCounter[UsagePressCounter.TouchpadTouches], Is.EqualTo(1016));
            Assert.That(byCounter[UsagePressCounter.TouchpadClicks], Is.EqualTo(1017));
            Assert.That(byCounter[UsagePressCounter.Options], Is.EqualTo(1018));
            Assert.That(byCounter[UsagePressCounter.Create], Is.EqualTo(1019));
            Assert.That(byCounter[UsagePressCounter.PS], Is.EqualTo(1020));
            Assert.That(byCounter[UsagePressCounter.Mute], Is.EqualTo(1021));
            Assert.That(byCounter[UsagePressCounter.LeftBack], Is.EqualTo(1022));
            Assert.That(byCounter[UsagePressCounter.RightBack], Is.EqualTo(1023));
            Assert.That(byCounter[UsagePressCounter.L3], Is.EqualTo(50));
            Assert.That(byCounter[UsagePressCounter.R3], Is.EqualTo(51));
            Assert.That(byCounter[UsagePressCounter.FnLeft], Is.EqualTo(60));
            Assert.That(byCounter[UsagePressCounter.FnRight], Is.EqualTo(61));
        });
    }

    [Test]
    public void UsageStatistics_UnwrittenCounters_ReadAsZero()
    {
        byte[] block = new byte[335];
        Array.Fill(block, (byte)0xFF);
        WriteUInt32(block, 21, 123);
        WriteUInt16(block, 41, 5);

        UsageStatistics statistics = new UsageStatistics(block, false);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.TotalActiveTimeSeconds, Is.EqualTo(123));
            Assert.That(statistics.BatteryChargeCount, Is.EqualTo(5));
            Assert.That(statistics.TotalChargingTimeSeconds, Is.Zero);
            Assert.That(statistics.TelemetryRecordCount, Is.Zero);
            Assert.That(statistics.BatteryChargeVoltageErrors, Is.Zero);
            Assert.That(statistics.SubCpuStartupErrors, Is.Zero);
            Assert.That(statistics.AuthChallengeCount, Is.Zero);
            Assert.That(statistics.LeftStick.RoundTripsX, Is.Zero);
            Assert.That(statistics.PressCounts.All(entry => entry.Count == 0), Is.True);
        });
    }

    [Test]
    public void UsageStatistics_EdgeHistoryWithUnwrittenSerial_IsSkipped()
    {
        byte[] block = new byte[335];
        Array.Fill(block, (byte)0xFF);
        WriteAscii(block, 182 + 2 * 37, "SLOT-1");
        WriteAscii(block, 182 + 3 * 37, "SLOT-2");

        UsageStatistics statistics = new UsageStatistics(block, true);

        Assert.That(statistics.StickModuleHistory, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(statistics.StickModuleHistory[0].HistorySlot, Is.EqualTo(1));
            Assert.That(statistics.StickModuleHistory[0].Serial, Is.EqualTo("SLOT-1"));
            Assert.That(statistics.StickModuleHistory[1].HistorySlot, Is.EqualTo(2));
            Assert.That(statistics.StickModuleHistory[1].Serial, Is.EqualTo("SLOT-2"));
        });
    }

    [TestCase(false, 100)]
    [TestCase(true, 300)]
    public void UsageStatistics_TruncatedBlock_IsInvalidAndReadsZero(bool isEdge, int length)
    {
        UsageStatistics statistics = new UsageStatistics(new byte[length], isEdge);

        Assert.Multiple(() =>
        {
            Assert.That(statistics.IsValid, Is.False);
            Assert.That(statistics.TotalActiveTimeSeconds, Is.Zero);
            Assert.That(statistics.LeftStick.RoundTripsX, Is.Zero);
            Assert.That(statistics.PressCounts, Is.Empty);
            Assert.That(statistics.StickModuleHistory, Is.Empty);
        });
    }

    private static byte[] CreateStandardBlock()
    {
        byte[] block = new byte[335];
        WriteCommonCounters(block);

        // Standard stick counters: each axis is a round-trip u32 followed by a range u16.
        WriteUInt32(block, 86, 101);
        WriteUInt16(block, 90, 201);
        WriteUInt32(block, 92, 102);
        WriteUInt16(block, 96, 202);
        WriteUInt32(block, 98, 103);
        WriteUInt16(block, 102, 203);
        WriteUInt32(block, 104, 104);
        WriteUInt16(block, 108, 204);

        for (int i = 0; i < 20; i++)
        {
            WriteUInt32(block, 110 + i * 4, (uint)(500 + i));
        }

        return block;
    }

    private static byte[] CreateEdgeBlock()
    {
        byte[] block = new byte[335];
        WriteCommonCounters(block);

        for (int i = 0; i < 24; i++)
        {
            WriteUInt32(block, 86 + i * 4, (uint)(1000 + i));
        }

        WriteEdgeModule(block, 0, "LEFT-MOD", 10, 20, 30, 40, 50, 60, false);
        WriteEdgeModule(block, 1, "RIGHT-MOD", 11, 21, 31, 41, 51, 61, false);
        WriteEdgeModule(block, 2, "OLD-1", 70, 90, 80, 100, 110, 120, false);
        WriteEdgeModule(block, 3, string.Empty, 1, 2, 3, 4, 5, 6, true);

        return block;
    }

    private static void WriteCommonCounters(byte[] block)
    {
        WriteUInt32(block, 17, 42);
        WriteUInt32(block, 21, 90061);
        WriteUInt32(block, 25, 3600);
        WriteUInt32(block, 29, 7200);
        WriteUInt32(block, 33, 11);
        WriteUInt32(block, 37, 22);
        WriteUInt16(block, 41, 100);
        WriteUInt16(block, 43, 1);
        WriteUInt16(block, 45, 2);
        WriteUInt16(block, 47, 3);
        WriteUInt16(block, 49, 4);
        WriteUInt16(block, 51, 5);
        WriteUInt16(block, 53, 6);
        WriteUInt16(block, 55, 7);
        block[57] = 8;
        block[58] = 9;
        block[59] = 10;
        WriteUInt16(block, 60, 11);
        WriteUInt16(block, 62, 12);
        WriteUInt16(block, 64, 13);
        WriteUInt16(block, 66, 14);
        WriteUInt16(block, 68, 15);
        WriteUInt16(block, 70, 16);
        WriteUInt16(block, 72, 17);
        WriteUInt32(block, 74, 1000);
        WriteUInt32(block, 78, 1001);
        WriteUInt32(block, 82, 1002);
    }

    private static void WriteEdgeModule(
        byte[] block,
        int moduleIndex,
        string serial,
        uint roundTripsX,
        ushort rangeX,
        uint roundTripsY,
        ushort rangeY,
        uint stickPresses,
        uint fnPresses,
        bool unwritten)
    {
        int offset = 182 + moduleIndex * 37;
        if (unwritten)
        {
            Array.Fill(block, (byte)0xFF, offset, 37);
            return;
        }

        WriteAscii(block, offset, serial);
        WriteUInt32(block, offset + 17, roundTripsX);
        WriteUInt16(block, offset + 21, rangeX);
        WriteUInt32(block, offset + 23, roundTripsY);
        WriteUInt16(block, offset + 27, rangeY);
        WriteUInt32(block, offset + 29, stickPresses);
        WriteUInt32(block, offset + 33, fnPresses);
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
}