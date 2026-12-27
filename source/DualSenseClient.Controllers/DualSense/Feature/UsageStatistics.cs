using System.Text;

namespace DualSenseClient.Controllers.DualSense.Feature;

/// <summary>
/// Lifetime usage counters and diagnostics decoded from the DualSense telemetry block
/// (test device <c>0x70</c>, action 1). The block is produced by the factory test channel
/// and decoded with the layout Sony's PlayStation Accessories app uses for the DualSense
/// or the DualSense Edge.
/// </summary>
/// <remarks>
/// All values are cumulative counters stored in controller NVRAM. Unwritten counters read
/// back as all <c>0xFF</c> bytes and are exposed as zero. The firmware does not update the
/// counters while the controller is in use, so the values reflect previous sessions.
/// </remarks>
public readonly struct UsageStatistics
{
    /// <summary>
    /// Byte offset of DualSense Edge button press counters within the counter block.
    /// </summary>
    private const int EdgeButtonsOffset = 86;

    /// <summary>
    /// Byte offset of the DualSense Edge stick module records within the counter block.
    /// </summary>
    private const int EdgeModulesOffset = 182;

    /// <summary>
    /// Size of one DualSense Edge stick module record in bytes.
    /// </summary>
    private const int EdgeModuleSize = 37;

    /// <summary>
    /// Minimum counter-block length for the DualSense Edge layout.
    /// </summary>
    private const int EdgeLength = 330;

    /// <summary>
    /// Byte offset of the standard DualSense stick counters within the counter block.
    /// </summary>
    private const int StandardSticksOffset = 86;

    /// <summary>
    /// Size of one standard DualSense stick counter block in bytes.
    /// </summary>
    private const int StandardStickSize = 12;

    /// <summary>
    /// Byte offset of the standard DualSense button press counters within the counter block.
    /// </summary>
    private const int StandardButtonsOffset = 110;

    /// <summary>
    /// Minimum counter-block length for the standard DualSense layout.
    /// </summary>
    private const int StandardLength = 190;

    /// <summary>
    /// Size of a DualSense Edge stick module serial number in bytes.
    /// </summary>
    private const int ModuleSerialLength = 17;

    /// <summary>
    /// Counter block without the leading status byte.
    /// </summary>
    private readonly byte[] _block;

    /// <summary>
    /// Whether this block uses the DualSense Edge layout.
    /// </summary>
    private readonly bool _isEdge;

    /// <summary>
    /// Creates a view over a usage counter block (the telemetry payload after its
    /// leading status byte).
    /// </summary>
    /// <param name="block">The usage counter block.</param>
    /// <param name="isEdge">Whether the block uses the DualSense Edge layout.</param>
    public UsageStatistics(byte[] block, bool isEdge)
    {
        _block = block;
        _isEdge = isEdge;
    }

    /// <summary>
    /// Whether the block is long enough for the selected model's layout.
    /// </summary>
    public bool IsValid
    {
        get
        {
            return _block is not null && _block.Length >= (_isEdge ? EdgeLength : StandardLength);
        }
    }

    /// <summary>
    /// Whether this block uses the DualSense Edge layout.
    /// </summary>
    public bool IsEdge
    {
        get
        {
            return _isEdge;
        }
    }

    /// <summary>
    /// Number of telemetry records stored by the firmware.
    /// </summary>
    public uint TelemetryRecordCount
    {
        get
        {
            return GetUInt32(17);
        }
    }

    /// <summary>
    /// Total time the controller was active, in seconds.
    /// </summary>
    public uint TotalActiveTimeSeconds
    {
        get
        {
            return GetUInt32(21);
        }
    }

    /// <summary>
    /// Total time the controller was charging, in seconds.
    /// </summary>
    public uint TotalChargingTimeSeconds
    {
        get
        {
            return GetUInt32(25);
        }
    }

    /// <summary>
    /// Total time haptics were active, in seconds.
    /// </summary>
    public uint HapticsActiveTimeSeconds
    {
        get
        {
            return GetUInt32(29);
        }
    }

    /// <summary>
    /// Total time the left adaptive trigger was active, in seconds.
    /// </summary>
    public uint AdaptiveTriggerLeftActiveTimeSeconds
    {
        get
        {
            return GetUInt32(33);
        }
    }

    /// <summary>
    /// Total time the right adaptive trigger was active, in seconds.
    /// </summary>
    public uint AdaptiveTriggerRightActiveTimeSeconds
    {
        get
        {
            return GetUInt32(37);
        }
    }

    /// <summary>
    /// Number of battery charge cycles.
    /// </summary>
    public ushort BatteryChargeCount
    {
        get
        {
            return GetUInt16(41);
        }
    }

    /// <summary>
    /// Number of USB Standard Downstream Port detections.
    /// </summary>
    public ushort UsbSdpDetectCount
    {
        get
        {
            return GetUInt16(43);
        }
    }

    /// <summary>
    /// Number of USB Charging Downstream Port detections.
    /// </summary>
    public ushort UsbCdpDetectCount
    {
        get
        {
            return GetUInt16(45);
        }
    }

    /// <summary>
    /// Number of USB Dedicated Charging Port detections.
    /// </summary>
    public ushort UsbDcpDetectCount
    {
        get
        {
            return GetUInt16(47);
        }
    }

    /// <summary>
    /// Number of USB Type-C 1.5 A charger detections.
    /// </summary>
    public ushort UsbTypeC15ADetectCount
    {
        get
        {
            return GetUInt16(49);
        }
    }

    /// <summary>
    /// Number of USB Type-C 3.0 A charger detections.
    /// </summary>
    public ushort UsbTypeC30ADetectCount
    {
        get
        {
            return GetUInt16(51);
        }
    }

    /// <summary>
    /// Number of unrecognized USB charger detections.
    /// </summary>
    public ushort UsbUnknownDetectCount
    {
        get
        {
            return GetUInt16(53);
        }
    }

    /// <summary>
    /// Number of charger connections.
    /// </summary>
    public ushort ChargerConnectCount
    {
        get
        {
            return GetUInt16(55);
        }
    }

    /// <summary>
    /// Battery charge voltage error count.
    /// </summary>
    public byte BatteryChargeVoltageErrors
    {
        get
        {
            return GetUInt8(57);
        }
    }

    /// <summary>
    /// Battery charge temperature error count.
    /// </summary>
    public byte BatteryChargeTemperatureErrors
    {
        get
        {
            return GetUInt8(58);
        }
    }

    /// <summary>
    /// Battery charge PMIC error count.
    /// </summary>
    public byte BatteryChargePmicErrors
    {
        get
        {
            return GetUInt8(59);
        }
    }

    /// <summary>
    /// Number of full battery charges.
    /// </summary>
    public ushort FullChargeCount
    {
        get
        {
            return GetUInt16(60);
        }
    }

    /// <summary>
    /// Number of headset detections.
    /// </summary>
    public ushort HeadsetDetectCount
    {
        get
        {
            return GetUInt16(62);
        }
    }

    /// <summary>
    /// Number of headphone detections.
    /// </summary>
    public ushort HeadphoneDetectCount
    {
        get
        {
            return GetUInt16(64);
        }
    }

    /// <summary>
    /// Number of USB connections.
    /// </summary>
    public ushort UsbConnections
    {
        get
        {
            return GetUInt16(66);
        }
    }

    /// <summary>
    /// Number of Bluetooth connections.
    /// </summary>
    public ushort BluetoothConnections
    {
        get
        {
            return GetUInt16(68);
        }
    }

    /// <summary>
    /// Number of Bluetooth connection timeouts.
    /// </summary>
    public ushort BluetoothConnectTimeouts
    {
        get
        {
            return GetUInt16(70);
        }
    }

    /// <summary>
    /// Sub-CPU startup error count.
    /// </summary>
    public ushort SubCpuStartupErrors
    {
        get
        {
            return GetUInt16(72);
        }
    }

    /// <summary>
    /// Number of authentication challenges.
    /// </summary>
    public uint AuthChallengeCount
    {
        get
        {
            return GetUInt32(74);
        }
    }

    /// <summary>
    /// Number of successful authentications.
    /// </summary>
    public uint AuthSuccessCount
    {
        get
        {
            return GetUInt32(78);
        }
    }

    /// <summary>
    /// Number of failed authentications.
    /// </summary>
    public uint AuthFailCount
    {
        get
        {
            return GetUInt32(82);
        }
    }

    /// <summary>
    /// Left stick movement counters.
    /// </summary>
    public StickUsage LeftStick
    {
        get
        {
            if (!IsValid)
            {
                return default;
            }

            return _isEdge ? ReadEdgeStick(0) : ReadStandardStick(StandardSticksOffset);
        }
    }

    /// <summary>
    /// Right stick movement counters.
    /// </summary>
    public StickUsage RightStick
    {
        get
        {
            if (!IsValid)
            {
                return default;
            }

            return _isEdge
                ? ReadEdgeStick(1)
                : ReadStandardStick(StandardSticksOffset + StandardStickSize);
        }
    }

    /// <summary>
    /// DualSense Edge stick module history records that carry a module serial number;
    /// empty for the standard DualSense layout.
    /// </summary>
    public IReadOnlyList<EdgeStickModuleUsage> StickModuleHistory
    {
        get
        {
            if (!IsValid || !_isEdge)
            {
                return [];
            }

            List<EdgeStickModuleUsage> history = new List<EdgeStickModuleUsage>();
            for (int slot = 1; slot <= 2; slot++)
            {
                EdgeStickModuleUsage module = ReadEdgeModule(1 + slot, slot);
                if (module.Serial.Length > 0)
                {
                    history.Add(module);
                }
            }

            return history;
        }
    }

    /// <summary>
    /// Cumulative press counts in the order the model's layout defines them.
    /// </summary>
    public IReadOnlyList<UsagePressCount> PressCounts
    {
        get
        {
            if (!IsValid)
            {
                return [];
            }

            return _isEdge ? BuildEdgePressCounts() : BuildStandardPressCounts();
        }
    }

    /// <summary>
    /// Builds the button and touchpad press counters for the standard DualSense layout.
    /// </summary>
    private IReadOnlyList<UsagePressCount> BuildStandardPressCounts()
    {
        return
        [
            Press(UsagePressCounter.DPadUp, 0),
            Press(UsagePressCounter.DPadDown, 1),
            Press(UsagePressCounter.DPadLeft, 2),
            Press(UsagePressCounter.DPadRight, 3),
            Press(UsagePressCounter.Triangle, 4),
            Press(UsagePressCounter.Cross, 5),
            Press(UsagePressCounter.Square, 6),
            Press(UsagePressCounter.Circle, 7),
            Press(UsagePressCounter.L1, 8),
            Press(UsagePressCounter.L2, 9),
            Press(UsagePressCounter.L3, 10),
            Press(UsagePressCounter.R1, 11),
            Press(UsagePressCounter.R2, 12),
            Press(UsagePressCounter.R3, 13),
            Press(UsagePressCounter.TouchpadTouches, 14),
            Press(UsagePressCounter.TouchpadClicks, 15),
            Press(UsagePressCounter.Options, 16),
            Press(UsagePressCounter.Create, 17),
            Press(UsagePressCounter.PS, 18),
            Press(UsagePressCounter.Mute, 19)
        ];
    }

    /// <summary>
    /// Builds the button, touchpad, stick-click and Fn press counters for the
    /// DualSense Edge layout.
    /// </summary>
    private IReadOnlyList<UsagePressCount> BuildEdgePressCounts()
    {
        int leftModuleOffset = EdgeModulesOffset;
        int rightModuleOffset = EdgeModulesOffset + EdgeModuleSize;

        return
        [
            PressEdgeButton(UsagePressCounter.DPadUp, 0),
            PressEdgeButton(UsagePressCounter.DPadDown, 1),
            PressEdgeButton(UsagePressCounter.DPadLeft, 2),
            PressEdgeButton(UsagePressCounter.DPadRight, 3),
            PressEdgeButton(UsagePressCounter.Triangle, 4),
            PressEdgeButton(UsagePressCounter.Cross, 5),
            PressEdgeButton(UsagePressCounter.Square, 6),
            PressEdgeButton(UsagePressCounter.Circle, 7),
            PressEdgeButton(UsagePressCounter.L1, 8),
            PressEdgeButton(UsagePressCounter.L2Short, 9),
            PressEdgeButton(UsagePressCounter.L2Middle, 10),
            PressEdgeButton(UsagePressCounter.L2Full, 11),
            PressEdgeButton(UsagePressCounter.R1, 12),
            PressEdgeButton(UsagePressCounter.R2Short, 13),
            PressEdgeButton(UsagePressCounter.R2Middle, 14),
            PressEdgeButton(UsagePressCounter.R2Full, 15),
            PressEdgeButton(UsagePressCounter.TouchpadTouches, 16),
            PressEdgeButton(UsagePressCounter.TouchpadClicks, 17),
            PressEdgeButton(UsagePressCounter.Options, 18),
            PressEdgeButton(UsagePressCounter.Create, 19),
            PressEdgeButton(UsagePressCounter.PS, 20),
            PressEdgeButton(UsagePressCounter.Mute, 21),
            PressEdgeButton(UsagePressCounter.LeftBack, 22),
            PressEdgeButton(UsagePressCounter.RightBack, 23),
            PressAt(UsagePressCounter.L3, leftModuleOffset + 29),
            PressAt(UsagePressCounter.R3, rightModuleOffset + 29),
            PressAt(UsagePressCounter.FnLeft, leftModuleOffset + 33),
            PressAt(UsagePressCounter.FnRight, rightModuleOffset + 33)
        ];
    }

    /// <summary>
    /// Creates a press count entry for one standard DualSense button slot.
    /// </summary>
    /// <param name="counter">Counter identity.</param>
    /// <param name="index">Button slot index within the standard layout.</param>
    private UsagePressCount Press(UsagePressCounter counter, int index) => PressAt(counter, StandardButtonsOffset + index * 4);

    /// <summary>
    /// Creates a press count entry for one DualSense Edge button slot.
    /// </summary>
    /// <param name="counter">Counter identity.</param>
    /// <param name="index">Button slot index within the Edge layout.</param>
    private UsagePressCount PressEdgeButton(UsagePressCounter counter, int index) => PressAt(counter, EdgeButtonsOffset + index * 4);

    /// <summary>
    /// Creates a press count entry from a counter byte offset.
    /// </summary>
    /// <param name="counter">Counter identity.</param>
    /// <param name="offset">Byte offset of the 32-bit counter.</param>
    private UsagePressCount PressAt(UsagePressCounter counter, int offset) => new UsagePressCount(counter, GetUInt32(offset));

    /// <summary>
    /// Reads the stick counters of one standard DualSense stick block.
    /// </summary>
    /// <param name="offset">Byte offset of the stick block.</param>
    private StickUsage ReadStandardStick(int offset)
    {
        return new StickUsage(
            GetUInt32(offset),
            GetUInt16(offset + 4),
            GetUInt32(offset + 6),
            GetUInt16(offset + 10));
    }

    /// <summary>
    /// Reads the stick counters of one DualSense Edge stick module record.
    /// </summary>
    /// <param name="moduleIndex">Module record index (0 = left, 1 = right, 2-3 = history).</param>
    private StickUsage ReadEdgeStick(int moduleIndex)
    {
        int offset = EdgeModulesOffset + moduleIndex * EdgeModuleSize;
        return new StickUsage(
            GetUInt32(offset + 17),
            GetUInt16(offset + 21),
            GetUInt32(offset + 23),
            GetUInt16(offset + 27));
    }

    /// <summary>
    /// Reads one DualSense Edge stick module history record.
    /// </summary>
    /// <param name="moduleIndex">Module record index in the block.</param>
    /// <param name="historySlot">One-based history slot number.</param>
    private EdgeStickModuleUsage ReadEdgeModule(int moduleIndex, int historySlot)
    {
        int offset = EdgeModulesOffset + moduleIndex * EdgeModuleSize;
        return new EdgeStickModuleUsage(
            historySlot,
            ReadModuleSerial(offset),
            ReadEdgeStick(moduleIndex),
            GetUInt32(offset + 29),
            GetUInt32(offset + 33));
    }

    /// <summary>
    /// Reads the ASCII serial number of a stick module record, stopping at the first
    /// zero or unwritten (<c>0xFF</c>) byte.
    /// </summary>
    /// <param name="offset">Byte offset of the serial number.</param>
    private string ReadModuleSerial(int offset)
    {
        if (!IsValid)
        {
            return string.Empty;
        }

        int length = 0;
        while (length < ModuleSerialLength)
        {
            byte value = _block[offset + length];
            if (value == 0x00 || value == 0xFF)
            {
                break;
            }

            length++;
        }

        return Encoding.ASCII.GetString(_block, offset, length);
    }

    /// <summary>
    /// Reads an unsigned 32-bit little-endian counter, mapping the unwritten
    /// <c>0xFFFFFFFF</c> sentinel to zero.
    /// </summary>
    /// <param name="offset">Byte offset of the value.</param>
    private uint GetUInt32(int offset)
    {
        if (!IsValid)
        {
            return 0;
        }

        uint value = (uint)_block[offset]
                     | ((uint)_block[offset + 1] << 8)
                     | ((uint)_block[offset + 2] << 16)
                     | ((uint)_block[offset + 3] << 24);
        return value == uint.MaxValue ? 0 : value;
    }

    /// <summary>
    /// Reads an unsigned 16-bit little-endian counter, mapping the unwritten
    /// <c>0xFFFF</c> sentinel to zero.
    /// </summary>
    /// <param name="offset">Byte offset of the value.</param>
    private ushort GetUInt16(int offset)
    {
        if (!IsValid)
        {
            return 0;
        }

        ushort value = (ushort)(_block[offset] | (_block[offset + 1] << 8));
        if (value == ushort.MaxValue)
        {
            return 0;
        }

        return value;
    }

    /// <summary>
    /// Reads an 8-bit counter, mapping the unwritten <c>0xFF</c> sentinel to zero.
    /// </summary>
    /// <param name="offset">Byte offset of the value.</param>
    private byte GetUInt8(int offset)
    {
        if (!IsValid)
        {
            return 0;
        }

        byte value = _block[offset];
        if (value == byte.MaxValue)
        {
            return 0;
        }

        return value;
    }
}