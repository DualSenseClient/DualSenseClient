# FAQ

Frequently asked questions about DualSense Client. If your question is not answered here, check [Troubleshooting](troubleshooting.md) or [open an issue](https://github.com/DualSenseClient/DualSenseClient/issues).

## General

### Is DualSense Client free?

Yes. It is open source under the [GPL-3.0 license](https://github.com/DualSenseClient/DualSenseClient/blob/main/LICENSE).

### Which controllers are supported?

The PlayStation 5 **DualSense** and **DualSense Edge** controllers, over USB and Bluetooth, including through a **DS5Dongle** USB bridge. Other controllers (such as the DualShock 4) are not supported as physical devices. See [Supported Controllers](index.md#supported-controllers).

!!! note
    DualSense Edge support (Fn buttons and paddles) is implemented but not yet verified on real hardware.

### Can I use multiple controllers at once?

Yes. The app supports multiple connected controllers, with an in-window controller picker for switching between them. Profiles can be assigned to specific controllers by MAC address on the Device Info page so each one gets its own settings automatically.

### Is it safe for my controller?

The app uses the controller's standard HID protocol — the same interfaces used by games and official software on the PS5. That said, this is unofficial software provided without warranty of any kind under its license.

---

## Installation

### Do I need to install drivers?

No driver is required just to connect a controller over USB or Bluetooth — HID access is provided through HIDAPI (bundled on Windows; system libhidapi-hidraw on Linux). Optional components that do need drivers or packages:

- **[HidHide](https://github.com/nefarius/HidHide)** (Windows only) for [controller hiding](guides/controller-hiding.md)
- **Linux helper** (Linux only) for [controller hiding](guides/controller-hiding.md#linux-setup) and [virtual controller emulation](guides/virtual-controller.md)
- **USB/IP** for [virtual controller emulation](guides/virtual-controller.md): [usbip-win2](https://github.com/vadimgrn/usbip-win2) on Windows, the Linux helper plus the `usbip` package on Linux

### Why does Windows need the .NET runtime?

The Windows build is framework-dependent to keep downloads small. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). The Linux build is self-contained and needs nothing extra.

### Does the app need administrator/root privileges?

Normally no:

- On **Linux**, install the [udev rule](installation.md#linux-controller-access-without-root) instead of running as root. The optional Linux helper is installed once with `sudo`; the GUI itself stays unprivileged.
- On **Windows**, the app itself runs unprivileged; only installing the optional HidHide/USB/IP drivers requires admin (once per driver).

---

## Features

### Does the app support the DS5Dongle?

Yes. The DS5Dongle is detected as a USB DualSense bridge. The app shows its firmware, link
signal, and audio-stream state on the [Device Information](guides/device-info.md) page,
exposes its on-bridge settings under **Customization → Dongle Configuration**, and can
install a firmware `.uf2` under **Settings → DS5Dongle**. See the
[DS5Dongle Bridge guide](guides/dongle.md).

[awalol/DS5Dongle](https://github.com/awalol/DS5Dongle) is the official project, and its
release firmware is the most compatible with this app.
[DualSenseClient/DS5Dongle](https://github.com/DualSenseClient/DS5Dongle) contains the
upstream commits used to track compatibility. Compatibility is tracked commit by commit;
if an upstream commit is missing from that repository, changes in it are not supported.
Forked or unmerged firmware changes are not tracked.

### Can I play game audio through the controller?

Yes — audio can be played to your desktop speakers, the DualSense speaker, or the haptics, each independently. See the [Audio Playback guide](guides/audio.md). With a DS5Dongle, the bridge's microphone and speaker routes are configured on the [DS5Dongle Bridge](guides/dongle.md#dongle-configuration) page.

### Can the app update firmware?

The DualSense controller's own firmware must be updated through Sony's official tools. The
app can _display_ controller firmware versions on the [Device Information](guides/device-info.md)
page. It can update a **DS5Dongle** bridge from a `.uf2` file you select under **Settings →
DS5Dongle → Firmware update**; see [Firmware Updates](guides/dongle.md#firmware-updates).

### How does virtual controller emulation help in games?

Games that only recognize certain controller types (or that handle rumble/trigger feedback better for one type) can be given an emulated Xbox 360, DualShock 4, or DualSense device that mirrors your physical controller. See the [Emulation guide](guides/virtual-controller.md).

### My game sees two controllers / inputs are doubled

Enable [controller hiding](guides/controller-hiding.md) so games only use the virtual controller while the app keeps access to the real one. On Linux this requires the one-time Linux helper install.

### What are Special Actions?

Button combinations (exact match) or single-finger touchpad swipes that trigger effects: disconnect over Bluetooth, set the lightbar/LEDs, play a sound (speaker or headset, with optional haptics), or show the battery level on the lightbar, player LEDs, and/or a desktop notification. Each action is enabled per controller and has its own hold time, duration, and apply-while-held behavior. See the [Special Actions guide](guides/special-actions.md).

### What themes are available?

System (follows the OS), Light, Dark, AMOLED (true black for OLED), and PlayStation (deep blue PS5-style accent). They are listed on the [Settings](guides/settings.md) page.

### Does the app update itself?

It can check for updates. Open **Settings → Updates** to choose the stable or nightly channel and enable automatic daily checks. When an update is available, the **Update** button in the Settings header downloads and installs it. See [Settings](guides/settings.md#updates).

### Can I control the app without opening the window?

Yes. The tray icon has per-controller submenus to select the active controller, switch its profile, change the virtual controller mode, and disconnect Bluetooth controllers. With **Close to tray** and **Start in tray**, the app can run entirely from the tray — see [Settings](guides/settings.md#window-tray).

### Can I rename my controller or change its illustration?

Yes — both are on the [Device Information](guides/device-info.md) page. The name and skin are stored per controller (by MAC address with an HID-path fallback).

### How does button remapping work?

On the [Emulation](guides/virtual-controller.md) page, select source buttons on the illustrated controller (including Edge paddles on a DualSense Edge), pick one or more virtual targets, optionally choose the trigger output mode for single L2/R2, and assign. Multiple targets can be pressed together; use **None** to suppress a source button.

---

## Troubleshooting

### My problem isn't listed here — where do I start?

Head to the [Troubleshooting](troubleshooting.md) page. If nothing helps, please [open an issue](https://github.com/DualSenseClient/DualSenseClient/issues) and attach your log file (see [Logs](troubleshooting.md#logs)).

