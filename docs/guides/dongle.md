# DS5Dongle Bridge

The **DS5Dongle** is a USB Bluetooth bridge for the DualSense. The host sees a wired
DualSense controller, while the bridge maintains the Bluetooth link to the controller.

DualSense Client detects the bridge automatically. The transport remains **USB** — report
formats, raw input, and audio use the wired path — but the controller picker and
**Device Info** page label it **Dongle** to distinguish it from a direct USB connection.

!!! note
    The bridge is not a separate controller model. A dongle connected to a DualSense Edge
    is still presented as a DualSense Edge, with the same Edge buttons and paddles.

!!! note "Firmware source"
    [awalol/DS5Dongle](https://github.com/awalol/DS5Dongle) is the official DS5Dongle
    project, and its release firmware is the most compatible with DualSense Client.
    [DualSenseClient/DS5Dongle](https://github.com/DualSenseClient/DS5Dongle) contains the
    upstream commits used to track client compatibility. Compatibility is tracked commit
    by commit; if an upstream commit is missing from that repository, changes in it are
    not supported by the client. Fork-only or unmerged changes may work, but they are not
    tracked or tested here.

## Requirements

- A DS5Dongle bridge with firmware that exposes its status and configuration endpoints.
- The controller paired to the bridge. The host does not need to pair with the controller.
- No extra driver on Windows or Linux; the bridge uses the standard USB HID and audio stack.

## Firmware Updates

DualSense Client can flash a DS5Dongle `.uf2` without leaving the app. It detects the
dongle's RP2 bootloader volume, validates the image, and copies it to the volume.

![Firmware update dialog with a detected bootloader volume](../assets/images/dongle-firmware-update.png)

1. Download the release `.uf2` for your board from
   [awalol/DS5Dongle releases](https://github.com/awalol/DS5Dongle/releases). The standard
   Pico 2 W image is `ds5-bridge-<version>.uf2`; other board builds are bundled in
   `other board.zip`.
2. Open **Settings → DS5Dongle → Firmware update**.
3. Put the dongle into BOOTSEL mode by holding **BOOTSEL** while plugging it into USB.
   This is the primary method and works even if the dongle firmware is missing or not
   running.
4. If the DS5Dongle firmware is already installed and running, you can instead press
   **BOOTSEL** three times to reboot into BOOTSEL mode. This shortcut is not available
   when the firmware is not running.
5. Wait for the bootloader volume to appear (`RP2350` or `RPI-RP2`), then click
   **Refresh**.
6. If more than one RP2 volume is detected, choose the dongle's volume in the
   **Bootloader volume** picker. Check the board, label, and path before continuing.
7. Click **Install firmware...**, select the `.uf2`, and wait for the copy to finish.
   The dongle restarts automatically when the firmware has been written.

!!! note "The app does not download firmware"
    The updater only writes a file you select. Download release firmware from
    [awalol/DS5Dongle](https://github.com/awalol/DS5Dongle) or build it from source.
    It validates the UF2 structure and chip family, not the firmware's origin, so only
    install files you trust.

!!! warning "Choose the correct volume"
    Any mounted RP2 board in BOOTSEL mode is detected, not only the dongle. When the
    picker is shown, select the volume that belongs to the DS5Dongle. Flashing another
    RP2 board does not update the dongle.

!!! tip "Manual fallback"
    The dongle's bootloader is standard RP2 mass storage, so you can still drag the
    `.uf2` onto the `RP2350`/`RPI-RP2` volume in Explorer or Finder.

If the dialog reports **Dongle not in BOOTSEL mode**, unplug the dongle, hold **BOOTSEL**,
and plug it back in. Check that the USB cable carries data, then click **Refresh**. The
triple-click shortcut only works when the DS5Dongle firmware is already running. On Linux
the volume must be mounted; the app does not mount it automatically.

### Community forks

The official firmware is the best default and the version this client tracks. Community
forks are available if you need their extra features, but they may change the
configuration layout, protocol behavior, or supported hardware, and are not tracked by
the client.

| Fork | Adds |
| ---- | ---- |
| [loteran/DS5Dongle](https://github.com/loteran/DS5Dongle) | Audio-driven haptics: bass and impact sounds become rumble without game-side haptic support. |
| [SundayMoments/DS5_Bridge](https://github.com/SundayMoments/DS5_Bridge) | More customization, including audio, haptics, trigger strength, lighting, remapping, and shortcuts. |
| [artzox/DS5Dongle](https://github.com/artzox/DS5Dongle) | Expanded simulated haptics, audio-leak, trigger vibrations, gyro aiming, and automated profile loading. |
| [MarcelineVPQ/DS5Dongle-OLED-Edition](https://github.com/MarcelineVPQ/DS5Dongle-OLED-Edition) | Adds an OLED status/configuration display with multi-controller pairing and lightbar controls. |
| [zurce/DS5Dongle-OLED](https://github.com/zurce/DS5Dongle-OLED) | Another OLED-display fork. |

See the official README's
[Community Fork](https://github.com/awalol/DS5Dongle#community-fork) section for the
current list. If a fork changes the configuration format, the app's **Dongle
Configuration** page may report that the report is unavailable; use that fork's own
configuration tool in that case.

## Bridge Status

Select the dongle in the title-bar controller picker, then open **Device Info** and expand
**Bridge Status**.

![Bridge Status on the Device Info page](../assets/images/bridge-status.png)

| Field | Meaning |
| ----- | ------- |
| **Dongle Firmware** | Firmware version reported by the bridge. |
| **Link Signal** | Bluetooth link quality in dB relative to the ideal range. `0` is ideal; larger negative values are weaker. `-128` means no reading. |
| **Bridge Bluetooth Address** | Bluetooth address the controller is paired to. |
| **Microphone Stream** | Whether the bridge is actively streaming the controller microphone. |
| **Speaker Stream** | Whether the bridge is actively driving the controller speaker or headset. |

The link signal is classified as **Excellent** (`>= -5 dB`), **Good** (`>= -15 dB`),
**Fair** (`>= -25 dB`), or **Weak** below that. Positive values are treated as invalid.

### Auto-refresh

**Auto-refresh status** re-reads the bridge every five seconds while **Device Info** is
visible and a dongle is selected. It is off by default and the choice is saved.

The bridge firmware returns its cached link signal and starts a new measurement in the
background. The first read after connecting can therefore report `0`; the page performs a
delayed read after opening, and auto-refresh keeps the value current. Turning the
controller on before opening the page gives the most useful reading.

The **Refresh** button in the Bridge Status or Firmware header also re-reads the bridge
status.

## Dongle Configuration

Open **Customization → Dongle Configuration**. The section appears below **Audio
Forwarding** when a dongle is selected.

![Dongle Configuration on the Customization page](../assets/images/dongle-configuration.png)

Edits are applied to the bridge automatically after a short delay. They stay in RAM until
you use **Save to Flash**, which persists them across bridge reboots.

| Action | What it does |
| ------ | ------------ |
| **Read** | Re-reads the configuration from the bridge. |
| **Save to Flash** | Applies pending edits and persists the current configuration. |
| **Reconnect USB** | Applies pending edits and re-enumerates the bridge so USB-descriptor changes take effect. |
| **Reset to Defaults** | Restores the app's defaults for the exposed settings and saves them to flash. |

Some changes need a USB reconnect before they take effect. The page shows a warning when
this applies; the affected settings are polling rate, controller mode, USB serial number,
keyboard interface, and USB wake.

### Feedback output

| Setting | Description |
| ------- | ----------- |
| **Haptics gain** | Haptic feedback multiplier. `1.0` is the default; the accepted range is `1.0–2.0`. |
| **Speaker gain** | Makes the controller speaker louder. `0` uses automatic gain. |
| **Trigger feedback reduction** | `0` uses automatic mode; higher values reduce adaptive-trigger feedback. |
| **Audio buffer length** | Controller-side audio buffer (`16–128`). Lower values reduce latency but may cause audio stutters. |
| **Lock volume** | Selects which volume and mute changes the bridge ignores. |

If the audio buffer length is below `32` and **Single packet mode** is off, a warning icon
appears next to the buffer setting. Enable single packet mode if audio stutters.

### Lock volume modes

| Mode | Behavior |
| ---- | -------- |
| **Off** | Accept volume and mute changes from every source. |
| **Games & software** | Ignore volume and mute changes in HID output reports. System USB Audio controls still work. |
| **System volume (UAC)** | Ignore volume and mute changes through USB Audio, including the Windows device volume. Game and software HID controls still work. |

Both ignore modes cover the speaker, headphones, and microphone. Set the desired volume and
mute state before enabling a lock mode. USB Audio reads return the last accepted values, and
the Windows slider may still move because the host can cache its own request. Ignoring UAC
changes does not stop a game or the Windows per-application mixer from attenuating audio
samples before they reach the bridge.

### Performance

| Setting | Description |
| ------- | ----------- |
| **Polling rate** | HID report cadence: `250 Hz`, `500 Hz`, `1000 Hz`, or **Real-time**. `500 Hz` is recommended. Real-time forwards each report immediately and may cause gyro jitter. |
| **Single packet mode** | Sends one audio frame per Bluetooth packet instead of two. Recommended when the audio buffer length is below `32`. |

### Power & indicators

| Setting | Description |
| ------- | ----------- |
| **Inactive time** | Idle minutes before the bridge disconnects the controller. `0` disables the timeout. |
| **Disconnect on dock** | Drops the Bluetooth link when the controller is placed on a charger or dock. |
| **Disable Pico LED** | Turns off the always-on Pico LED. It still blinks when the controller battery is low. |
| **Wake host on PS press** | Wakes the host when the PS button is pressed. USB stays continuously connected while enabled. |
| **Microphone** | Microphone route: **Auto**, **Built-in**, **Headphone**, or **Disabled**. |
| **Speaker / headset** | Speaker route: **Auto**, **Built-in**, **Headphone**, or **Disabled**. |

Older firmware also exposes legacy **Disable microphone**, **Disable speaker**, and **Enable
PS shortcut** toggles instead of the modern route and shortcut settings.

### Compatibility

| Setting | Description |
| ------- | ----------- |
| **Controller mode** | USB identity presented by the bridge: **DS5**, **DSE** (DualSense Edge), or **Auto**. Auto matches the connected controller. |
| **Enable USB serial number** | Exposes the USB serial-number descriptor. Requires a USB reconnect. |
| **Enable keyboard interface** | Exposes the USB keyboard interface used by shortcut actions. Requires a USB reconnect. |

The bridge may expose keyboard and consumer-control HID interfaces when the keyboard
interface or wake feature is enabled. DualSense Client only opens the generic-desktop
gamepad/joystick interface, so these extra interfaces do not appear as phantom controllers.

### Touchpad

Firmware that reports the touchpad settings adds a **Touchpad** section below
Compatibility. It configures the bridge's own USB mouse, which is driven by the
controller's touchpad and seen by the host as a real mouse.

!!! note
    This is not the [Touchpad Mouse](touchpad-mouse.md) feature on the Emulation page.
    That feature injects pointer input from the app on the host; this one configures a
    mouse HID collection inside the bridge.

| Setting | Description |
| ------- | ----------- |
| **Mouse mode** | **Off** (default) leaves the USB descriptors unchanged. **Mouse + gamepad** keeps sending the touchpad to games. **Mouse only** hides touches and clicks from the gamepad while the mouse is active. |
| **Pointer speed** | Cursor movement per finger movement, `1`–`20`; `10` is the default. |
| **Scroll speed** | Two-finger scroll speed, `1`–`20`; `10` is the default. |
| **Pointer acceleration** | Fast swipes move further, `0`–`10`; `0` is off and `3` is the default. |
| **Traditional scrolling** | Off uses natural scrolling, where moving two fingers down moves the content down. |
| **Disable tap to click** | Off accepts quick taps as left clicks; on leaves only physical clicks. |

The bridge supports these gestures: one finger moves the pointer, two fingers scroll,
a touchpad click is a left click (a click with two fingers down is a right click), a
quick tap clicks, and a two-finger tap right-clicks. **PS + touchpad click** toggles
the mouse on or off; it starts on. The PS press still reaches the game and may open
the Steam overlay or Game Bar. Turning the mouse off gives the touchpad back to games.

Enabling the mouse from **Off** exposes the Consumer Control HID interface, so choose
**Reconnect USB** after switching from Off to either enabled mode. Switching between
**Mouse + gamepad** and **Mouse only** does not need a reconnect.

### GPIO integration

| Setting | Description |
| ------- | ----------- |
| **Status GPIO pin** | Pico 2 W GPIO `2–22` or `26–28`; **Disabled** turns the output off. |
| **Status GPIO mode** | **High while connected**, or a **200 ms connect pulse**. |

### Firmware layouts

The configuration page supports current v5 firmware with the 31-byte layout (including
the touchpad settings), the earlier 24/25-byte layout, and the original 19-byte legacy
layout. Firmware versions older than v5 and intermediate 20–23-byte v5 layouts are
rejected rather than guessed at. Bytes beyond a layout this client understands round-trip
as opaque trailing bytes. Update the bridge firmware with **Settings → DS5Dongle →
Firmware update** if the page reports that the configuration report is unavailable.

## Related Pages

- [Device Information](device-info.md) — bridge status and controller details
- [Audio Playback](audio.md) — play audio through the controller
- [Emulation](virtual-controller.md) — create a virtual controller for games
- [Troubleshooting](../troubleshooting.md) — connection and configuration problems
