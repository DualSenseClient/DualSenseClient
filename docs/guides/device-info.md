# Device Information

The **Device Info** page shows everything the controller reports about itself and hosts the live input view. Select the active controller from the title-bar picker — all sections on this page reflect that controller.

## Controller Identification

- **Controller illustration** — a skin-tinted visualization of the connected controller, including live button, stick, trigger, and touchpad input.
- **Name** — rename the selected controller. The name is stored per controller and used in the title-bar picker, tray menu, and notifications.
- **Skin** — choose the illustration skin used for the visualization above. Skins are stored per controller.
- **Assigned profile** — choose which profile the controller uses. The profile is applied automatically when the controller connects; the **Re-apply profile** button pushes its settings to the controller again. See [Profiles](profiles.md).
- **Connection** — the current transport: USB, Dongle, or Bluetooth.
- **Controller MAC** — the Bluetooth MAC address, or `-` when the controller does not report one. Profile and controller identity fall back to the HID path where needed.
- **Polling rate** — how often input reports are arriving from the controller.

![Device information page](../assets/images/device-info.png)

## Input Data

The **Input Data** expander shows the live values behind the illustration: L2/R2 travel, stick axes, touch positions, and gyroscope/accelerometer readings. See [Input Monitoring](input-monitor.md) for details.

## Battery

- Current **battery level** (percentage when known)
- **Power state**, such as charging or discharging

A toggle lets you switch between the percentage text and a battery icon. The tray icon can also show the active controller's battery — see [Settings](settings.md#window-tray).

## Controller Hiding

The **Hide this controller** row blocks other applications from using the physical controller. On Windows it requires the [HidHide driver](controller-hiding.md); on Linux it requires the [Linux helper](controller-hiding.md#linux-setup) and the app started through the installed launcher. When the backend is missing, the row explains that it is unavailable.

## Connection Status

Live status indicators show whether:

- Headphones are plugged into the controller's jack
- A microphone is plugged in
- The microphone is muted
- USB carries data and/or power only

## Bridge Status

When the selected controller is connected through a **DS5Dongle**, a **Bridge Status**
expander shows the dongle firmware version, bridge Bluetooth address, link signal, and
microphone/speaker stream state. **Auto-refresh status** re-reads those values every five
seconds while the page is visible; it is off by default.

See [DS5Dongle Bridge](dongle.md#bridge-status) for the signal thresholds, cached-reading
behavior, and configuration options.

## Firmware & Hardware

Use the **Refresh** button in the Firmware header to re-read all values from the controller:

- **Firmware versions** — main, SBL, DSP, and MCU/Spider DSP
- **Model revision**, hardware version, and hardware generation
- **Build date** and **Build time** of the installed firmware

These values describe the controller. With a DS5Dongle, the bridge's own firmware version
is shown under **Bridge Status**; to update it, use **Settings → DS5Dongle → Firmware
update** and see [Firmware Updates](dongle.md#firmware-updates).

---

Controller hiding lives on this page; virtual controller emulation has its own [Emulation page](virtual-controller.md). DS5Dongle status and configuration are described in the [DS5Dongle Bridge guide](dongle.md). The title-bar Scan/Disconnect controls are described in [Settings](settings.md#other-window-controls).
