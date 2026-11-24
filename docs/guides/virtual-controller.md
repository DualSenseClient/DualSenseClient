# Emulation

The **Emulation** page creates a **virtual controller** that mirrors your physical DualSense, letting games see whichever controller type they handle best.

!!! note
    On Linux, virtual controller emulation requires the one-time Linux helper install and the `usbip` package. Start DualSense Client through the installed launcher so it can reach the helper.

## Emulated Controller Types

| Type                         | Notes                                                |
| ---------------------------- | ---------------------------------------------------- |
| Xbox 360                     | The most widely supported type in PC games           |
| DualShock 4                  | Native PlayStation-style prompts in supporting games |
| DualSense (Standard or Edge) | Exposes haptics and adaptive triggers to the host    |

The virtual device **mirrors the physical controller's input**, while rumble, lightbar, and trigger feedback from the host is **forwarded back** to your physical controller. DualShock 4 emulation also offers a V1/V2 hardware variant; DualSense emulation offers Standard/Edge.

!!! note
    DualSense emulation is unavailable while the physical controller is connected over USB or through a DS5Dongle. The controller already presents itself as a DualSense, so the option is hidden and the mode turns off automatically. Choose Xbox 360 or DualShock 4 to emulate over USB, or connect the controller over Bluetooth to use DualSense emulation.

## Requirements

The app's built-in emulation engine attaches virtual devices through the **USB/IP driver**, so that is the only requirement:

=== "Windows"

    Install [usbip-win2](https://github.com/vadimgrn/usbip-win2)

=== "Linux"

    1. Install the Linux helper from `DualSenseClient-linux-helper.tar.gz` — see [Linux: Helper](../installation.md#linux-helper-optional)
    2. Install `usbip` (Arch: `sudo pacman -S usbip`; Ubuntu/Debian: `sudo apt install linux-tools-generic`)
    3. Start DualSense Client through the application menu or `/usr/libexec/dualsenseclient/launch`

!!! note "Linux behavior and limits"

    - The helper loads `vhci-hcd` on demand; the kernel must provide that module.
    - The attached device binds the normal Linux HID, input, and USB audio drivers, so games see it through evdev, SDL, or hidraw like a physical controller.
    - The Linux helper must be reinstalled when a new app release needs a newer helper protocol. The helper is not auto-updated.
    - Hiding the physical controller is still recommended to avoid duplicate input; it uses the same helper.

If no virtual device appears after enabling emulation, see [Virtual Controller Does Not Appear](../troubleshooting.md#virtual-controller-does-not-appear).

## Enabling & Configuring

1. Connect your physical controller
2. Open the **Emulation** page
3. Turn on **Virtual Controller** and choose an emulation mode
4. Choose the hardware variant when the mode offers one

Settings are stored per controller and applied automatically on connection. To switch the emulation mode automatically per program, use [Auto Profiles](auto-profiles.md).

![Virtual controller emulation options](../assets/images/virtual-controller.png)

## Button Remapping

Each emulation mode has its own **mapping editor** where you can rewire physical buttons to different virtual outputs.

1. **Select source buttons** — click buttons on the illustrated controller. On a DualSense Edge you can also select the Edge chip buttons (FnL, FnR, L4, R4). Select several at once to create a combo; the summary shows what is selected and a **Clear** button resets it.
2. **Choose the target** — depending on the emulated controller:
    - **Xbox 360 / DualShock 4** — pick targets on the virtual-controller illustration (click to toggle). The kind of illustration follows the emulated type.
    - **DualSense** — pick targets from the combo list (multiple targets can be pressed together). **None (disabled)** creates a disabled binding that suppresses the source.
3. **Trigger output** — when a single L2 or R2 is the only source button, choose between **Full pull (analog 0 – 255)** and **Click flag only** (digital click) for the virtual trigger. Only available for DualShock 4 and DualSense emulation.
4. **Suppress solos** — when a combo is mapped, the solo presses of those buttons are muted while the combo is held. Uncheck to allow solos through.
5. Press **Assign** to save the binding. If the same source keys already have a binding, it is replaced. Each row shows the source → target summary with a **Delete** button.

Other mapping actions:

- The **bindings list** shows every rule; remove any with its delete button.
- **Reset to defaults** clears all custom bindings for the current emulation mode.

=== "Xbox 360"

    ![Xbox 360 remapping — illustration-based target picker](../assets/images/virtual-controller-xbox360.png)

=== "DualShock 4"

    ![DualShock 4 remapping — illustration-based target picker](../assets/images/virtual-controller-dualshock4.png)

=== "DualSense"

    ![DualSense remapping — combo list with None (disabled)](../assets/images/virtual-controller-dualsense.png)

If no mapping is desired, leave the editor empty — the default one-to-one mapping applies.

## Audio Forwarding

Host audio can be forwarded to your **physical controller's speaker or headset**, with hardware volume and software volume scale controls and haptic-strength controls. These settings live under **Customization → Audio Forwarding**.

![Audio Forwarding settings on the Customization page, including microphone route and level](../assets/images/audio-forwarding-customization.png)

- **Forwarded Audio Output** — `Auto` (follows the controller's headset jack), `Speaker`, or `Headset`.
- **Forwarded Audio Volume** — 0 – 255. The controller's hardware speaker/headset volume.
- **Software Volume Scale** — 1x – 8x. Applied in software to all audio sent to the controller: forwarded audio, the audio player, and special-action sounds. `1x` leaves the audio unchanged; values above `1x` are soft-limited to prevent clipping.
- **Forwarded Audio Buffer Length** — 16 – 128. Lower values reduce latency; higher values tolerate more jitter.
- **Forwarded Audio Packet Mode** — `Single (0x36)` sends one audio frame per report; `Double (0x39)` batches two frames per report. Double falls back to the single report while an output-state override (lightbar or player LEDs) is active.
- **Forwarded Haptic Strength** — 0 – 200.
- **Audio-based haptics** — derive vibration from the forwarded audio instead of the game's own haptics. The haptic-strength slider always applies to audio-based haptics. Only applies to DualSense emulation over Bluetooth.

### Host Feedback

Host feedback passthroughs are configured per controller in **Emulation → Virtual Controller → Passthroughs**. The changes apply live, without recreating the virtual device, and switching a channel off clears its current effect immediately:

- **Vibration** — the game's classic rumble. All emulation modes.
- **Adaptive triggers** — the game's trigger effects. DualSense emulation only.
- **Lightbar** — the game's lightbar color and brightness. DualShock 4 and DualSense emulation.
- **Player LEDs** — the game's player indicator LEDs. DualSense emulation only.
- **Game haptics** — the game's own haptic payload. Audio-based haptics keep running when this is off. DualSense emulation only.
- **Controller audio passthrough** — audio the game sends to the virtual controller's own audio endpoint. The system-output and specific-application sources keep working when this is off, and game haptics stay active when they are enabled. DualShock 4 and DualSense emulation.
- **Microphone passthrough** — the physical controller's microphone, exposed as the virtual controller's microphone. DualSense and DualShock 4 emulation over Bluetooth only.

![Passthroughs on the Virtual Controller page, including the Microphone passthrough switch](../assets/images/virtual-controller-passthroughs.png)

### Audio Sources

Choose what feeds the forwarding from the **Audio source** dropdown:

- **Virtual controller audio** — audio a game plays through the virtual controller. The game must select the virtual controller's audio output.
- **System output (loopback)** — whatever plays on your system's default output device. Works without a virtual controller.
- **Specific application** (Windows 11; Linux with PipeWire) — capture only one application's audio, including its child processes. Works without a virtual controller.

For the specific-application source, choose the application from the list of programs currently playing audio or browse for its executable file. The sources are mutually exclusive, and you can switch between them while a game is running.

!!! note
    On Linux the direct sources use **PipeWire**. The system source captures the default sink's monitor; it follows the default sink at the moment it starts, so reselect the source after changing the default output. The application source links the selected program's output streams, including child processes, without rerouting its audio. `pw-record`, `pw-dump`, and `pw-link` must be installed. Keep a normal desktop output as the default sink — selecting the controller's own USB audio sink would feed the forwarded audio back into itself.

Audio forwarding works in any emulation mode, including off, for the system-output and specific-application sources. It can also be overridden per program in [Auto Profiles](auto-profiles.md).

### Microphone

A virtual DualSense or DualShock 4 can feed the physical controller's microphone to the host as the virtual controller's microphone. The virtual DualSense exposes 48 kHz stereo; the virtual DualShock 4 exposes 16 kHz mono. Xbox 360 emulation has no microphone. See [Audio Playback](audio.md#microphone) for the full behavior.

- **Route** — `Auto`, `Built-in`, `Headphone`, or `Disabled`, under **Customization → Audio Forwarding → Microphone**. `Disabled` turns the controller microphone off.
- **Level** — 0 – 100% under the same section.
- **Microphone passthrough** — the master on/off switch in the **Passthroughs** section above. It applies live and requires a Bluetooth connection.

!!! note
    The route and level apply over both USB and Bluetooth, independently of emulation. The **Microphone passthrough** itself needs the physical controller connected over **Bluetooth**, and it streams only while an application is recording from the virtual microphone. Over USB, the controller's own audio device already provides the microphone. Hide the physical controller while using the virtual microphone — see [Controller Hiding](controller-hiding.md) — so other applications do not misread its microphone packets as gamepad input.

## Audio Player

The **Audio Player** on this page plays audio files to your desktop, the controller speaker, headset, or haptics. See [Audio Playback](audio.md#audio-player).

## Status & Combining With Games

The **Emulation status** text shows the lifecycle: *No virtual controller is active.*, *Creating virtual controller…*, or *Virtual controller active: {mode}* (with the Edge variant noted when applicable). The enable toggle is disabled while a virtual device is being created or when emulation is unsupported on the platform.

Games that would otherwise react to _both_ the physical and virtual controllers can be fixed by hiding the physical device — see [Controller Hiding](controller-hiding.md).
