# Linux Helper Development

This guide is for contributors working on the standalone Linux helper.
For installing a released helper, see [`README.md`](README.md).

The helper is a native C program with systemd, udev, and shell integration. It
runs as root, while the DualSense Client GUI stays unprivileged. The app talks
to the helper over a Unix socket; the helper changes hidraw/input node
permissions and restores the original owner, group, mode, and ACL when hiding
ends, and attaches virtual controllers through USB/IP.

## Project layout

```text
extras/LinuxHelper/
├── source/      # C helper, launcher, protocol, device, marker, permission code
├── assets/      # udev rules and systemd socket/service units
├── scripts/     # install, uninstall, udev-check, and crash cleanup scripts
├── tests/       # native, shell, daemon, and root integration tests
└── README.md    # release and installation documentation
```

The build script lives at `scripts/build_linux_helper.py` in the repository
root. It assembles a flat release directory: the installer expects all binaries,
assets, and scripts in the same directory.

## Prerequisites

- Linux with systemd and udev for installation and manual end-to-end testing.
- A C11 compiler available as `cc`.
- Python 3 with `uv` (the repository's standard Python workflow).
- The `acl` package (`getfacl`/`setfacl`) for the root integration test.
- `sudo`/root for installation and the root integration test.
- A connected DualSense controller for the integration test.
- .NET 10 SDK only if you also want to build or publish the GUI.

Close the DualSense Client app and Steam before running tests that touch a real
controller. They can hold the hidraw handles and distort the result.

## Build

```bash
uv run python scripts/build_linux_helper.py \
  --output /tmp/dualsenseclient-linux-helper-build \
  --tests
```

`--tests` also builds the native unit test binary. Omit it when producing a
release asset.

The output contains:

- `dualsense-helper`
- `dualsense-launch`
- `dualsense-acl-fix`
- `test_native` when `--tests` is used
- `LICENSE`, `README.md`, the udev/systemd assets, and the shell scripts

Do not run the installer from `extras/LinuxHelper/scripts/`. It expects the
flat build output, not the repository layout.

## Non-root test gate

Run this before every commit:

```bash
bash extras/LinuxHelper/tests/test_linux_helper.sh
```

The gate builds into a temporary directory and checks:

- shell syntax for the installer, uninstaller, udev check, and cleanup scripts
- `udev-check.sh` against a fake sysfs/dev tree, including marker gating
- launcher target validation: absolute path, regular file, executable,
  non-writable by group/other, and symlink rejection
- setgid launcher hardening: mode `2750`, installing-user group membership,
  and root-only warn-and-skip, exercised with fake commands and no root
- native unit tests for protocol parsing, device discovery, marker persistence,
  permission snapshots, and ACL capture/restore
- daemon protocol behavior with fake devices, markers, and a Unix socket
- the glibc baseline of the built binaries
- the expected udev rule and systemd unit contents

The gate is safe to run without root. It removes its temporary directory when
it exits.

## Native unit tests

`tests/test_native.c` covers the pure and filesystem-level pieces that do not
need a real controller. The shell gate builds and runs it through
`scripts/build_linux_helper.py --tests`.

When changing protocol parsing, marker files, device discovery, or permission
snapshots, add or update a case in `tests/test_native.c` and run the gate.

## Root integration test

The root test is opt-in and uses a real controller:

```bash
sudo env "PATH=$PATH" DUALSENSE_HIDING_INTEGRATION=1 \
  uv run python extras/LinuxHelper/tests/test_linux_helper_integration.py
```

Add `DUALSENSE_USBIP_INTEGRATION=1` to also verify the USB/IP prerequisites and
helper capability.

It verifies:

- group, mode, and ACL changes while hidden
- an already-open app handle survives hiding
- another process's handle is revoked
- duplicate and shared hides
- exact owner/group/mode/ACL restoration after unhide
- cleanup of stale markers and permissions
- with `DUALSENSE_USBIP_INTEGRATION=1`: `usbip` is installed, `vhci-hcd` is
  available, the handshake advertises `usbip=1`, and non-loopback attach is
  rejected. The real attach/detach path runs in the C# `EMULATION_INTEGRATION=1`
  suite with the helper installed and the `dualsenseclient` group.

The test temporarily disables any installed production 72/74 hiding rules so
it exercises the checkout's templates, then restores them. It modifies real
device nodes and ACLs, so use a spare controller and do not run it while the
app or Steam owns the device.

The forced-rebind fallback is not covered by the integration test. Setting
`HIDING_FORCE_REBIND=1` makes the helper revoke every open handle, including
the app's own, and can renumber nodes. Verify that path separately on a spare
controller.

## End-to-end manual test

Publish the app to a private directory. The launcher rejects binaries and
parent directories that are writable by group or other users, so avoid
world-writable locations:

```bash
mkdir -p "$HOME/.local/opt/dualsenseclient"

dotnet publish source/DualSenseClient.GUI/DualSenseClient.GUI.csproj \
  -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -o "$HOME/.local/opt/dualsenseclient"
```

Build the helper, then install it with the app path:

```bash
uv run python scripts/build_linux_helper.py \
  --output /tmp/dualsenseclient-linux-helper-build

sudo /tmp/dualsenseclient-linux-helper-build/install-dualsense-helper.sh \
  --app-path "$HOME/.local/opt/dualsenseclient/DualSenseClient"
```

The installer creates the `dualsenseclient` group if needed, installs the
launcher `root:dualsenseclient` with mode `2750`, and adds the invoking
(`SUDO_USER`) account to the group so it can execute the launcher and reach
the helper socket. Group membership is the authorization boundary: add any
other user deliberately with `sudo usermod -aG dualsenseclient <user>`
(effective after re-login).

Launch through the installed launcher:

```bash
/usr/libexec/dualsenseclient/launch
```

Enable **Hide this controller** and verify from another terminal:

```bash
stat -c '%n %U %G %a' /dev/hidraw*
getfacl -p /dev/hidrawN
```

While hidden, the controller's nodes should be `root dualsenseclient 660` with
no named-user ACL. Disable hiding and confirm the original owner, group, mode,
and ACL return.

Also test hotplug and fail-open behavior:

1. Hide the controller, unplug it, and plug it back in. It should remain hidden.
2. Hide it again, then exit the app. The helper should restore the nodes when
   the last client disconnects or the service stops.

Uninstall when finished:

```bash
sudo /tmp/dualsenseclient-linux-helper-build/uninstall-dualsense-helper.sh
```

## How the pieces fit together

- The GUI's `LinuxControllerHidingService` resolves the controller ID from the
  hidraw `HID_UNIQ` value and connects to `/run/dualsenseclient/helper.sock`.
- The line protocol is `HELLO 1`, `HIDE <id>`, `UNHIDE <id>`,
  `STATUS <id>`, `USBIP ATTACH <host> <port> <busid>`, and
  `USBIP DETACH <host> <port> <busid>`. Success responses are `OK ...`;
  status responses are `HIDDEN` or `VISIBLE`; failures are `ERR <message>`.
  The handshake advertises `usbip=1` when the attach commands are available.
- The USB/IP commands accept only `127.0.0.1` or `::1`, a port in
  `1..65535`, and a numeric `<bus>-<port>` id. Attach is idempotent for the
  exact endpoint; detach resolves and verifies the exact endpoint before
  releasing the vhci port.
- `dualsense-helper.socket` is a root-owned socket in the `dualsenseclient`
  group, mode `0660`. systemd activates the helper service on first connection.
- The helper snapshots each node's owner, group, mode, and ACL in
  `/run/dualsenseclient/hidden/<id>`. It hides every matching HID transport,
  reapplies the hidden permissions after the udev change event, and restores
  the snapshot on unhide, disconnect, shutdown, or stale-marker startup.
- The 72 udev rule only applies the hidden group/mode when the marker exists,
  preventing queued udev events from re-hiding a node after unhide. The 74 rule
  removes the seat's `uaccess` ACL.
- `dualsense-launch` is a setgid `root:dualsenseclient` launcher (mode
  `2750`). It reads the fixed target from `/etc/dualsenseclient/app-path`
  and starts the GUI with the hiding group without giving the GUI root
  privileges. Only group members can execute it, which keeps the helper
  socket out of reach for other local users.
- `hiding-cleanup.sh` is the crash fallback. systemd runs it as
  `ExecStopPost`; it restores standard controller permissions and keeps the
  markers if restoration fails so a later run can retry.

## Debugging

Useful commands on an installed system:

```bash
systemctl status dualsense-helper.socket
systemctl status dualsense-helper.service
journalctl -u dualsense-helper.service -b
udevadm monitor --udev --property
ls -l /run/dualsenseclient/hidden/
getfacl -p /dev/hidrawN
```

If a crash leaves markers behind, stop the service and run the installed
cleanup script:

```bash
sudo systemctl stop dualsense-helper.service
sudo /usr/libexec/dualsenseclient/hiding-cleanup
```

Test-only environment variables:

- `HIDING_RUN_DIR` — marker and runtime directory (default
  `/run/dualsenseclient`)
- `HIDING_SYSFS_ROOT` — sysfs root for device resolution (default `/sys`)
- `HIDING_DEV_ROOT` — device root (default `/dev`)
- `HIDING_SOCKET` — bind a socket directly instead of using systemd socket
  activation; intended for tests and direct helper runs
- `HIDING_FORCE_REBIND` — force the rebind fallback and revoke all open handles
- `USBIP_SYSFS_ROOT` — sysfs root used for the vhci module check (default `/sys`)
- `USBIP_TIMEOUT_MS` — timeout for `usbip`/`modprobe` runs, clamped to
  `100..120000` (default `20000`)

Installer test seams (honored by `scripts/install-dualsense-helper.sh` so the
shell gate can exercise it without root; defaults preserve real behavior):

- `DUALSENSE_HELPER_TARGET` — install prefix (default
  `/usr/libexec/dualsenseclient`)
- `GROUPADD`/`USERMOD` — group/user command names (defaults `groupadd`/`usermod`)

## CI and release expectations

The Linux job in `.github/workflows/build_job.yml` builds the helper, runs the
non-root test gate, checks the glibc baseline, and uploads the flat release
archive.

- Keep the release archive flat. `scripts/build_linux_helper.py` copies
  `assets/` and `scripts/` files into the output root, and the installer
  expects that layout.
- Do not raise the glibc requirement above 2.35. The release targets Ubuntu
  22.04 and newer; `scripts/check_linux_helper_glibc.py` enforces the limit.
- The helper is built with `-std=c11 -D_GNU_SOURCE -O2 -Wall -Wextra -Werror`.
  Treat new warnings as failures.
- Do not commit build output, the release archive, or generated documentation.

## Before opening a pull request

- Run `bash extras/LinuxHelper/tests/test_linux_helper.sh`.
- Run the root integration test when changing permissions, revocation, device
  discovery, marker handling, or service lifecycle.
- Add or update native tests for parser, marker, device, and snapshot changes.
- Update this guide, `README.md`, or `docs/development.md` when the workflow or
  layout changes.
- Report the exact commands you ran, whether you needed root or a controller,
  your distribution and kernel, and the controller connection type.
