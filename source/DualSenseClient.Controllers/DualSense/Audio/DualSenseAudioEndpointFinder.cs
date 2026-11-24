using DualSenseClient.Logging;
using SoundFlow.Abstracts;
using SoundFlow.Structs;

namespace DualSenseClient.Controllers.DualSense.Audio;

/// <summary>
/// Locates the audio render endpoint exposed by a connected DualSense (the UAC1
/// streaming interface). Used to play controller audio over USB on Windows and Linux.
/// </summary>
/// <remarks>
/// <para>
/// The host names the endpoint after the HID product string. The physical pad is
/// always a DualSense in this app, so a first pass prefers "DualSense" and only then
/// falls back to "Wireless Controller" (a virtual DualShock 4 sink). This keeps USB
/// audio routed to the physical pad while a virtual DualShock 4 is attached.
/// </para>
/// <para>
/// Not the transport used over Bluetooth — a BT-paired pad is driven directly with
/// HID reports (<c>0x35</c>), see <see cref="DualSenseClient.Controllers.Devices.DualSenseDevice"/>.
/// </para>
/// <para>
/// TODO(audio-endpoints): Multiple physical pads remain ambiguous, and a future
/// combination of a USB physical DualSense with a virtual DualSense would need
/// OS-level correlation between the pad's HID path and its UAC endpoint. Virtual
/// DualSense emulation is currently normalized off on USB, so the supported modes
/// are covered by the two-pass name rule. SoundFlow's <see cref="DeviceInfo.Id"/> is
/// an opaque miniaudio device id and cannot disambiguate on its own.
/// </para>
/// </remarks>
public sealed class DualSenseAudioEndpointFinder
{
    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("DualSenseAudioEndpointFinder");

    /// <summary>
    /// The shared audio engine whose device list is refreshed before each lookup.
    /// </summary>
    private readonly AudioEngine _engine;

    /// <summary>
    /// Creates the finder backed by the shared audio engine, whose device list is
    /// refreshed on every lookup.
    /// </summary>
    public DualSenseAudioEndpointFinder(AudioEngine engine)
    {
        _engine = engine;
    }

    /// <summary>
    /// Finds the first active render endpoint that looks like a DualSense. Returns
    /// <c>null</c> when no such endpoint is present.
    /// </summary>
    public DeviceInfo? FindRenderDevice()
    {
        _engine.UpdateAudioDevicesInfo();
        DeviceInfo[] devices = _engine.PlaybackDevices;
        string[] names = new string[devices.Length];
        for (int i = 0; i < devices.Length; i++)
        {
            names[i] = devices[i].Name;
        }

        int index = SelectRenderDeviceIndex(names);
        if (index < 0)
        {
            return null;
        }

        _log.Debug($"Found DualSense render endpoint: '{devices[index].Name}'");
        return devices[index];
    }

    /// <summary>
    /// Selects the physical DualSense render endpoint from the available names.
    /// A first pass prefers names containing "DualSense"; a second pass falls back
    /// to "Wireless Controller" for hosts that name the UAC function differently.
    /// </summary>
    /// <param name="names">Playback device names, in enumeration order.</param>
    /// <returns>The selected index, or -1 when no controller endpoint is present.</returns>
    internal static int SelectRenderDeviceIndex(IReadOnlyList<string> names)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (names[i].Contains("DualSense", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        for (int i = 0; i < names.Count; i++)
        {
            if (names[i].Contains("Wireless Controller", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}