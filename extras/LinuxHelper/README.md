# Linux Helper

This archive is the optional Linux helper for DualSense Client. It provides
controller hiding and the privileged VHCI attachment used by virtual controller
emulation. It is separate from the app archive because it needs root once. When
an app update changes the helper protocol or socket path, reinstall the matching
helper from the same release before starting the new app.

## Install

1. Install the `usbip` package for your distribution (needed for virtual
   controllers): Arch `sudo pacman -S usbip`; Ubuntu/Debian
   `sudo apt install linux-tools-generic`.
2. Extract the archive.
3. Run the installer once with the path to your DualSense Client executable or
   AppImage:

   ```bash
   tar -xzf DualSenseClient-linux-helper.tar.gz
   sudo ./DualSenseClient-linux-helper/install-dualsense-helper.sh \
     --app-path /path/to/DualSenseClient.AppImage
   ```

   The installer creates the `dualsenseclient` group, installs the helper under
   `/usr/libexec/dualsenseclient/`, writes the fixed app target to
   `/etc/dualsenseclient/app-path`, installs the systemd socket/service and the
   72/74 udev rules, and reloads udev.

4. Start DualSense Client through the application menu or:

   ```bash
   /usr/libexec/dualsenseclient/launch
   ```

   The launcher must be used: it gives the app the `dualsenseclient` group while
   keeping the GUI unprivileged.

Linux 6.12 or newer hides and unhides without reconnecting the controller.
Older kernels use a HID-driver rebind fallback, which briefly reconnects the
controller.

## Compatibility and source

The helper binaries are built for x86_64 Linux and require glibc 2.35 or newer
(Ubuntu 22.04, Debian 12, or newer). The installer canonicalizes `--app-path`
and rejects relative paths, non-regular files, and binaries writable by group or
other users.

This archive is distributed under GPL-3.0; the `LICENSE` file is included. The
corresponding source is the DualSense Client repository at
<https://github.com/DualSenseClient/DualSenseClient>.

## Development

See `DEVELOPMENT.md` in the DualSense Client source repository for the build,
test, debugging, and release workflow used by contributors. The release archive
does not include that file.

## Uninstall

```bash
sudo ./DualSenseClient-linux-helper/uninstall-dualsense-helper.sh
```

See `docs/guides/controller-hiding.md` in the DualSense Client source tree for
behavior, limitations, and troubleshooting.
