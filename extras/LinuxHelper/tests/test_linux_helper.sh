#!/bin/sh
set -u

ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../../.." && pwd)
cd "$ROOT" || exit 1
PROJECT="$ROOT/extras/LinuxHelper"
SCRIPT="$PROJECT/scripts/udev-check.sh"
BUILD="$ROOT/scripts/build_linux_helper.py"
CHECK="$ROOT/scripts/check_linux_helper_glibc.py"
TMP=$(mktemp -d "${TMPDIR:-/tmp}/dualsense-helper-test.XXXXXX")
HELPER_PID=
cleanup()
{
    if [ -n "$HELPER_PID" ]; then
        kill "$HELPER_PID" 2>/dev/null || true
        wait "$HELPER_PID" 2>/dev/null || true
    fi
    rm -rf "$TMP"
}
trap cleanup EXIT HUP INT TERM

fail()
{
    echo "FAIL: $*" >&2
    exit 1
}

run_python()
{
    if command -v uv >/dev/null 2>&1; then
        uv run python "$@"
    else
        python3 "$@"
    fi
}

assert_exit()
{
    expected=$1
    shift
    "$@"
    actual=$?
    if [ "$actual" -ne "$expected" ]; then
        fail "expected exit $expected, got $actual: $*"
    fi
}

assert_ok()
{
    expected=$1
    shift
    if "$@"; then
        actual=0
    else
        actual=$?
    fi
    if [ "$actual" -ne "$expected" ]; then
        fail "expected exit $expected, got $actual: $*"
    fi
}

test_launcher_hardening()
{
    LAUNCH_PKG="$TMP/launcher-pkg"
    LAUNCH_TARGET="$TMP/fake-libexec"
    LAUNCH_FAKEBIN="$TMP/launcher-fakebin"
    LAUNCH_GROUPADD_LOG="$TMP/launcher-groupadd.log"
    LAUNCH_USERMOD_LOG="$TMP/launcher-usermod.log"
    LAUNCH_INSTALL_LOG="$TMP/launcher-install.log"
    LAUNCH_CHOWN_LOG="$TMP/launcher-chown.log"
    mkdir -p "$LAUNCH_PKG" "$LAUNCH_TARGET" "$LAUNCH_FAKEBIN"
    : > "$LAUNCH_GROUPADD_LOG"
    : > "$LAUNCH_USERMOD_LOG"
    : > "$LAUNCH_INSTALL_LOG"
    : > "$LAUNCH_CHOWN_LOG"

    for asset in dualsense-helper dualsense-launch dualsense-acl-fix udev-check.sh \
        hiding-cleanup.sh 72-dualsense-hiding.rules 74-dualsense-hiding-acl.rules \
        dualsense-helper.socket dualsense-helper.service; do
        : > "$LAUNCH_PKG/$asset"
    done
    cp "$PROJECT/scripts/install-dualsense-helper.sh" "$LAUNCH_PKG/install-dualsense-helper.sh"

    REAL_ID=$(command -v id)
    REAL_GETENT=$(command -v getent)
    REAL_INSTALL=$(command -v install)
    export REAL_ID REAL_GETENT REAL_INSTALL
    export FAKE_TARGET="$LAUNCH_TARGET"
    export FAKE_GROUPADD_LOG="$LAUNCH_GROUPADD_LOG" FAKE_USERMOD_LOG="$LAUNCH_USERMOD_LOG"
    export FAKE_INSTALL_LOG="$LAUNCH_INSTALL_LOG" FAKE_CHOWN_LOG="$LAUNCH_CHOWN_LOG"

    cat > "$LAUNCH_FAKEBIN/id" <<'EOF'
#!/bin/sh
if [ "${1:-}" = "-u" ]; then
    echo 0
    exit 0
fi
exec "$REAL_ID" "$@"
EOF
    cat > "$LAUNCH_FAKEBIN/getent" <<'EOF'
#!/bin/sh
if [ "${1:-}" = "group" ] && [ "${2:-}" = "dualsenseclient" ]; then
    if [ "${FAKE_GETENT_HAS_GROUP:-1}" = "1" ]; then
        exit 0
    else
        exit 1
    fi
fi
exec "$REAL_GETENT" "$@"
EOF
    cat > "$LAUNCH_FAKEBIN/groupadd" <<'EOF'
#!/bin/sh
printf '%s\n' "$*" >> "$FAKE_GROUPADD_LOG"
exit 0
EOF
    cat > "$LAUNCH_FAKEBIN/usermod" <<'EOF'
#!/bin/sh
printf '%s\n' "$*" >> "$FAKE_USERMOD_LOG"
exit 0
EOF
    cat > "$LAUNCH_FAKEBIN/install" <<'EOF'
#!/bin/sh
dest=
for arg in "$@"; do
    dest=$arg
done
case "$dest" in
    "$FAKE_TARGET"|"$FAKE_TARGET"/*)
        exec "$REAL_INSTALL" "$@"
        ;;
    *)
        printf '%s\n' "$*" >> "$FAKE_INSTALL_LOG"
        exit 0
        ;;
esac
EOF
    cat > "$LAUNCH_FAKEBIN/chown" <<'EOF'
#!/bin/sh
printf '%s\n' "$*" >> "$FAKE_CHOWN_LOG"
exit 0
EOF
    printf '#!/bin/sh\nexit 0\n' > "$LAUNCH_FAKEBIN/systemctl"
    printf '#!/bin/sh\nexit 0\n' > "$LAUNCH_FAKEBIN/udevadm"
    chmod +x "$LAUNCH_FAKEBIN"/id "$LAUNCH_FAKEBIN"/getent "$LAUNCH_FAKEBIN"/groupadd \
        "$LAUNCH_FAKEBIN"/usermod "$LAUNCH_FAKEBIN"/install "$LAUNCH_FAKEBIN"/chown \
        "$LAUNCH_FAKEBIN"/systemctl "$LAUNCH_FAKEBIN"/udevadm

    FAKE_GETENT_HAS_GROUP=0 SUDO_USER=nobody USER=nobody \
    DUALSENSE_HELPER_TARGET="$LAUNCH_TARGET" \
    GROUPADD="$LAUNCH_FAKEBIN/groupadd" USERMOD="$LAUNCH_FAKEBIN/usermod" \
    PATH="$LAUNCH_FAKEBIN:$PATH" \
    sh "$LAUNCH_PKG/install-dualsense-helper.sh" >"$TMP/launcher1.out" 2>&1 \
    || fail "installer failed for the installing user"
    mode=$(stat -c '%a' "$LAUNCH_TARGET/launch") \
    || fail "could not read mode of $LAUNCH_TARGET/launch"
    [ "$mode" = "2750" ] || fail "launcher mode is $mode, expected 2750"
    grep -q -- "-aG dualsenseclient nobody" "$LAUNCH_USERMOD_LOG" \
    || fail "usermod was not called with -aG dualsenseclient nobody"
    grep -q -- "--system dualsenseclient" "$LAUNCH_GROUPADD_LOG" \
    || fail "groupadd was not called with --system dualsenseclient"
    grep -q -- "root:dualsenseclient" "$LAUNCH_CHOWN_LOG" \
    || fail "launcher ownership was not set to root:dualsenseclient"

    : > "$LAUNCH_USERMOD_LOG"
    FAKE_GETENT_HAS_GROUP=1 DUALSENSE_HELPER_TARGET="$LAUNCH_TARGET" \
    GROUPADD="$LAUNCH_FAKEBIN/groupadd" USERMOD="$LAUNCH_FAKEBIN/usermod" \
    PATH="$LAUNCH_FAKEBIN:$PATH" \
    env -u SUDO_USER USER=root \
    sh "$LAUNCH_PKG/install-dualsense-helper.sh" >"$TMP/launcher2.out" 2>&1 \
    || fail "installer failed for the root-only case"
    grep -qi "warn" "$TMP/launcher2.out" \
    || fail "installer did not warn when skipping group membership"
    [ ! -s "$LAUNCH_USERMOD_LOG" ] \
    || fail "usermod should not run when the resolved user is root"
}

test_cleanup_keeps_markers_without_udevadm()
{
    CLEANUP_SCRIPT="$PROJECT/scripts/hiding-cleanup.sh"
    CLEANUP_TMP="$TMP/cleanup-no-udevadm"
    CLEANUP_BIN="$CLEANUP_TMP/bin"
    CLEANUP_RUN="$CLEANUP_TMP/run"
    CLEANUP_MARKER="d0:bc:c1:17:55:63"
    mkdir -p "$CLEANUP_BIN" "$CLEANUP_RUN/hidden"
    touch "$CLEANUP_RUN/hidden/$CLEANUP_MARKER"

    # The cleanup script needs these tools, but must not find udevadm.
    for tool in sh rm grep basename; do
        tool_path=$(command -v "$tool") || fail "could not find $tool"
        ln -s "$tool_path" "$CLEANUP_BIN/$tool"
    done
    # Keep the hidraw branch from failing for environmental reasons.
    for tool in chown chmod; do
        printf '#!/bin/sh\nexit 0\n' > "$CLEANUP_BIN/$tool"
        chmod +x "$CLEANUP_BIN/$tool"
    done

    if env PATH="$CLEANUP_BIN" HIDING_RUN_DIR="$CLEANUP_RUN" \
        sh "$CLEANUP_SCRIPT" >"$CLEANUP_TMP/out" 2>&1; then
        fail "hiding-cleanup succeeded without udevadm"
    fi
    if [ ! -f "$CLEANUP_RUN/hidden/$CLEANUP_MARKER" ]; then
        fail "hiding-cleanup removed the marker without udevadm"
    fi
}

if [ "${1:-}" = "--filter" ]; then
    case "${2:-}" in
        cleanup)
            test_cleanup_keeps_markers_without_udevadm
            echo "PASS: cleanup"
            exit 0
            ;;
        launcher)
            test_launcher_hardening
            echo "PASS: launcher-hardening"
            exit 0
            ;;
        *)
            echo "unknown filter: ${2:-}" >&2
            exit 2
            ;;
    esac
fi

SYS="$TMP/sys"
RUN="$TMP/run"
HIDRAW="$SYS/class/hidraw/hidraw2"
EVENT="$SYS/class/input/event8"

mkdir -p "$HIDRAW/device" "$EVENT/device" "$RUN/hidden"

printf 'HID_ID=0003:0000054C:00000CE6\nHID_UNIQ=d0:bc:c1:17:55:63\n' > "$HIDRAW/device/uevent"
printf 'PRODUCT=3/54c/ce6/8111\nUNIQ="d0:bc:c1:17:55:63"\n' > "$EVENT/device/uevent"

assert_ok 0 sh -n "$SCRIPT"

touch "$RUN/hidden/d0:bc:c1:17:55:63"
assert_ok 0 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"
assert_ok 0 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$EVENT"

# udev passes %p relative to sysfs, not as an absolute /sys path.
RELATIVE="$SYS/devices/pci-test/0003:054C:0CE6.0001/hidraw/hidraw2"
mkdir -p "$RELATIVE/device"
printf 'HID_ID=0003:0000054C:00000CE6\nHID_UNIQ=d0:bc:c1:17:55:63\n' > "$RELATIVE/device/uevent"
assert_ok 0 env HIDING_SYS_ROOT="$SYS" HIDING_RUN_DIR="$RUN" "$SCRIPT" \
    /devices/pci-test/0003:054C:0CE6.0001/hidraw/hidraw2

rm -f "$RUN/hidden/d0:bc:c1:17:55:63"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$EVENT"

assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$SYS/class/hidraw/hidraw9"

printf 'HID_UNIQ=\n' > "$HIDRAW/device/uevent"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"

printf 'HID_UNIQ=..\n' > "$HIDRAW/device/uevent"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"

printf 'HID_UNIQ=../../x\n' > "$HIDRAW/device/uevent"
touch "$TMP/x"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"

printf 'HID_UNIQ=bad id\n' > "$HIDRAW/device/uevent"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"

printf 'HID_UNIQ=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n' > "$HIDRAW/device/uevent"
assert_ok 1 env HIDING_RUN_DIR="$RUN" "$SCRIPT" "$HIDRAW"

for shell_script in "$PROJECT/scripts/"*.sh; do
    if [ -e "$shell_script" ]; then
        assert_ok 0 sh -n "$shell_script"
    fi
done

ASSETS="$PROJECT/assets"

grep -q 'chown root:dualsenseclient' "$ASSETS/72-dualsense-hiding.rules" \
    || fail "udev rule is missing the hiding group"
grep -q 'chmod 0660' "$ASSETS/72-dualsense-hiding.rules" \
    || fail "udev rule is missing the hidden mode"
grep -q 'TAG-="uaccess"' "$ASSETS/72-dualsense-hiding.rules" \
    || fail "udev rule is missing the uaccess removal"
grep -q 'PROGRAM=.*udev-check' "$ASSETS/72-dualsense-hiding.rules" \
    || fail "udev rule is missing the marker check"
grep -q 'ExecStopPost=.*hiding-cleanup' "$ASSETS/dualsense-helper.service" \
    || fail "service is missing the cleanup hook"
grep -q 'dualsense-acl-fix' "$ASSETS/74-dualsense-hiding-acl.rules" \
    || fail "post-udev ACL rule is missing the ACL fixer"
for rules_file in 72-dualsense-hiding.rules 74-dualsense-hiding-acl.rules; do
    total=$(grep -oF '%E{DEVNAME}' "$ASSETS/$rules_file" | wc -l)
    quoted=$(grep -oF '\"%E{DEVNAME}\"' "$ASSETS/$rules_file" | wc -l)
    [ "$total" -gt 0 ] || fail "$rules_file has no %E{DEVNAME} reference"
    [ "$total" -eq "$quoted" ] \
    || fail "$rules_file interpolates %E{DEVNAME} unquoted ($quoted of $total quoted)"
done

if command -v systemd-analyze >/dev/null 2>&1; then
    systemd-analyze verify \
        "$ASSETS/dualsense-helper.socket" \
        "$ASSETS/dualsense-helper.service" >/dev/null 2>&1 || true
fi

OUT="$TMP/build"
assert_ok 0 run_python "$BUILD" --output "$OUT" --tests

for asset in 72-dualsense-hiding.rules 74-dualsense-hiding-acl.rules dualsense-helper.socket \
             dualsense-helper.service hiding-cleanup.sh install-dualsense-helper.sh \
             uninstall-dualsense-helper.sh dualsense-acl-fix; do
    if [ ! -f "$OUT/$asset" ]; then
        fail "build output is missing $asset"
    fi
done

assert_ok 0 run_python "$CHECK" \
    "$OUT/dualsense-helper" "$OUT/dualsense-launch" "$OUT/dualsense-acl-fix"

LAUNCH="$OUT/dualsense-launch"
if [ ! -x "$LAUNCH" ]; then
    fail "missing executable launcher at $LAUNCH"
fi

assert_ok 2 "$LAUNCH" /bin/true

if [ -x "$OUT/test_native" ]; then
    assert_ok 0 "$OUT/test_native"
else
    fail "missing native test binary at $OUT/test_native"
fi

HELPER="$OUT/dualsense-helper"
if [ ! -x "$HELPER" ]; then
    fail "missing helper at $HELPER"
fi

DAEMON_SYS="$TMP/daemon-sys"
DAEMON_DEV="$TMP/daemon-dev"
DAEMON_RUN="$TMP/daemon-run"
DAEMON_SOCKET="$TMP/daemon.sock"
DAEMON_ID="d0:bc:c1:17:55:63"
mkdir -p "$DAEMON_SYS/bus/hid/devices/0003:054C:0CE6.0001" "$DAEMON_DEV"
printf 'HID_ID=0003:0000054C:00000CE6\nHID_UNIQ=%s\nDRIVER=playstation\n' "$DAEMON_ID" \
    > "$DAEMON_SYS/bus/hid/devices/0003:054C:0CE6.0001/uevent"

HIDING_SYSFS_ROOT="$DAEMON_SYS" HIDING_DEV_ROOT="$DAEMON_DEV" \
HIDING_RUN_DIR="$DAEMON_RUN" HIDING_SOCKET="$DAEMON_SOCKET" "$HELPER" &
HELPER_PID=$!

i=0
while [ ! -S "$DAEMON_SOCKET" ] && [ "$i" -lt 50 ]; do
    sleep 0.1
    i=$((i + 1))
done
if [ ! -S "$DAEMON_SOCKET" ]; then
    fail "helper did not create $DAEMON_SOCKET"
fi

SOCKET="$DAEMON_SOCKET" RUN_DIR="$DAEMON_RUN" ID="$DAEMON_ID" run_python - <<'PY'
import os
import socket
import time

socket_path = os.environ["SOCKET"]
run_dir = os.environ["RUN_DIR"]
controller_id = os.environ["ID"]

client = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
client.settimeout(5)
client.connect(socket_path)
stream = client.makefile("rwb", buffering=0)


def request(line):
    stream.write((line + "\n").encode())
    response = stream.readline()
    assert response, f"no response for {line}"
    return response.decode().rstrip("\r\n")


hello = request("HELLO 1")
assert hello.startswith("OK 1 "), hello
assert request("STATUS " + controller_id) == "VISIBLE"
assert request("LIST") == "END"

marker_dir = os.path.join(run_dir, "hidden")
os.makedirs(marker_dir, exist_ok=True)
marker = os.path.join(marker_dir, controller_id)
open(marker, "w", encoding="utf-8").close()
assert request("STATUS " + controller_id) == "HIDDEN"
assert request("QUIT") == "OK"

stream.close()
client.close()

deadline = time.time() + 10
while time.time() < deadline and os.path.exists(marker):
    time.sleep(0.1)
assert not os.path.exists(marker), "helper did not clear the marker on exit"
PY
if [ "$?" -ne 0 ]; then
    fail "daemon protocol client failed"
fi

i=0
while kill -0 "$HELPER_PID" 2>/dev/null && [ "$i" -lt 120 ]; do
    sleep 0.1
    i=$((i + 1))
done
if kill -0 "$HELPER_PID" 2>/dev/null; then
    fail "helper did not exit after the last client disconnected"
fi
wait "$HELPER_PID" 2>/dev/null || true
HELPER_PID=

HELPER="$HELPER" TMP="$TMP" DAEMON_SYS="$DAEMON_SYS" DAEMON_DEV="$DAEMON_DEV" \
DAEMON_RUN="$DAEMON_RUN" run_python - <<'PY'
import os
import pathlib
import socket
import subprocess
import time

HELPER = os.environ["HELPER"]
TMP = pathlib.Path(os.environ["TMP"])
DAEMON_SYS = os.environ["DAEMON_SYS"]
DAEMON_DEV = os.environ["DAEMON_DEV"]
DAEMON_RUN = os.environ["DAEMON_RUN"]
FAKE_BIN = TMP / "usbip-bin"
EMPTY_BIN = TMP / "usbip-empty-bin"
FAKE_BIN.mkdir()
EMPTY_BIN.mkdir()
CALLS = TMP / "usbip-calls"
MODE = TMP / "usbip-mode"
PORT_OUTPUT = TMP / "usbip-port-output"
ATTACH_OUTPUT = TMP / "usbip-attach-output"
MODE.write_text("ok", encoding="utf-8")
PORT_OUTPUT.write_text("", encoding="utf-8")
ATTACH_OUTPUT.write_text("", encoding="utf-8")
CALLS.write_text("", encoding="utf-8")

(FAKE_BIN / "usbip").write_text(
    """#!/bin/sh
printf '%s\\n' "$*" >> "$USBIP_CALLS"
mode=$(cat "$USBIP_MODE")
if [ "$1" = "port" ]; then
    [ -f "$USBIP_PORT_OUTPUT" ] && cat "$USBIP_PORT_OUTPUT"
    exit 0
fi
if [ "$3" = "attach" ]; then
    if [ "$mode" = "timeout" ]; then
        sleep 30
        exit 0
    fi
    if [ "$mode" = "fail" ]; then
        echo "simulated attach failure" >&2
        exit 1
    fi
    [ -f "$USBIP_ATTACH_OUTPUT" ] && cat "$USBIP_ATTACH_OUTPUT"
    exit 0
fi
if [ "$1" = "detach" ]; then
    if [ "$mode" = "detach-fail" ]; then
        echo "simulated detach failure" >&2
        exit 1
    fi
    exit 0
fi
exit 0
""",
    encoding="utf-8",
)
(FAKE_BIN / "usbip").chmod(0o755)
(FAKE_BIN / "modprobe").write_text(
    """#!/bin/sh
printf '%s\\n' "$*" >> "$USBIP_CALLS"
mkdir -p "$USBIP_SYSFS_ROOT/devices/platform/vhci_hcd.0"
exit 0
""",
    encoding="utf-8",
)
(FAKE_BIN / "modprobe").chmod(0o755)


def wait_for_socket(path, process):
    deadline = time.time() + 5
    while time.time() < deadline:
        if path.exists():
            return
        if process.poll() is not None:
            raise AssertionError(
                f"helper exited before creating {path}: {process.stderr.read() if process.stderr else ''}"
            )
        time.sleep(0.05)
    raise AssertionError(f"helper did not create {path}")


def start_helper(index, path, sysfs_root, path_value):
    env = os.environ.copy()
    env.update(
        {
            "HIDING_SYSFS_ROOT": DAEMON_SYS,
            "HIDING_DEV_ROOT": DAEMON_DEV,
            "HIDING_RUN_DIR": DAEMON_RUN,
            "HIDING_SOCKET": str(path),
            "USBIP_SYSFS_ROOT": str(sysfs_root),
            "USBIP_TIMEOUT_MS": "200",
            "USBIP_CALLS": str(CALLS),
            "USBIP_MODE": str(MODE),
            "USBIP_PORT_OUTPUT": str(PORT_OUTPUT),
            "USBIP_ATTACH_OUTPUT": str(ATTACH_OUTPUT),
            "PATH": path_value,
        }
    )
    process = subprocess.Popen(
        [HELPER],
        env=env,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.PIPE,
        text=True,
    )
    wait_for_socket(path, process)
    return process


class Client:
    def __init__(self, path):
        self.socket = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        self.socket.settimeout(5)
        self.socket.connect(str(path))
        self.stream = self.socket.makefile("rwb", buffering=0)

    def request(self, line):
        self.stream.write((line + "\n").encode())
        response = self.stream.readline()
        assert response, f"no response for {line}"
        return response.decode().rstrip("\r\n")

    def close(self):
        self.stream.close()
        self.socket.close()


def reset():
    CALLS.write_text("", encoding="utf-8")
    PORT_OUTPUT.write_text("", encoding="utf-8")
    ATTACH_OUTPUT.write_text("", encoding="utf-8")
    MODE.write_text("ok", encoding="utf-8")


def calls():
    return CALLS.read_text(encoding="utf-8").splitlines()


def expect_error(client, request, code):
    response = client.request(request)
    assert response.startswith(f"ERR {code} "), response


SYSFS = TMP / "usbip-sys"
(SYSFS / "devices" / "platform" / "vhci_hcd.0").mkdir(parents=True)
SOCKET = TMP / "usbip.sock"

helper = start_helper(0, SOCKET, SYSFS, f"{FAKE_BIN}:/usr/bin:/bin")
client = Client(SOCKET)
try:
    hello = client.request("HELLO 1")
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" in hello, hello

    reset()
    ATTACH_OUTPUT.write_text("port 2 attached\n", encoding="utf-8")
    assert client.request("USBIP ATTACH 127.0.0.1 3241 1-1") == "OK 2"
    assert "--tcp-port 3241 attach -r 127.0.0.1 -b 1-1" in calls(), calls()

    reset()
    PORT_OUTPUT.write_text(
        "Port 00: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3241/1-1\n",
        encoding="utf-8",
    )
    MODE.write_text("fail", encoding="utf-8")
    assert client.request("USBIP ATTACH 127.0.0.1 3241 1-1") == "OK 0"
    assert not any("attach" in call for call in calls()), calls()

    reset()
    PORT_OUTPUT.write_text(
        "Port 00: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3242/1-1\n",
        encoding="utf-8",
    )
    expect_error(client, "USBIP ATTACH 127.0.0.1 3241 1-1", "EBUSY")

    reset()
    PORT_OUTPUT.write_text(
        "Port 00: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3241/1-1\n",
        encoding="utf-8",
    )
    assert client.request("USBIP DETACH 127.0.0.1 3241 1-1") == "OK"
    assert "detach -p 0" in calls(), calls()

    reset()
    expect_error(client, "USBIP ATTACH 10.0.0.1 3241 1-1", "EINVAL")
    expect_error(client, "USBIP ATTACH 127.0.0.1 0 1-1", "EINVAL")
    expect_error(client, "USBIP ATTACH 127.0.0.1 3241 1", "EINVAL")
    assert calls() == [], calls()

    reset()
    MODE.write_text("fail", encoding="utf-8")
    expect_error(client, "USBIP ATTACH 127.0.0.1 3241 1-1", "EIO")
    assert any("attach" in call for call in calls()), calls()

    reset()
    MODE.write_text("timeout", encoding="utf-8")
    expect_error(client, "USBIP ATTACH 127.0.0.1 3241 1-1", "ETIMEDOUT")
    reset()
    PORT_OUTPUT.write_text(
        "Port 00: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3241/1-1\n",
        encoding="utf-8",
    )
    assert client.request("USBIP DETACH 127.0.0.1 3241 1-1") == "OK"

    reset()
    expect_error(client, "USBIP DETACH 127.0.0.1 3241 1-1", "ENODEV")

    reset()
    PORT_OUTPUT.write_text(
        "Port 00: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3241/1-1\n"
        "Port 01: <Port in Use>\n       1-1 -> usbip://127.0.0.1:3241/1-1\n",
        encoding="utf-8",
    )
    expect_error(client, "USBIP DETACH 127.0.0.1 3241 1-1", "EBUSY")

    assert client.request("QUIT") == "OK"
finally:
    client.close()
    if helper.poll() is None:
        helper.terminate()
    try:
        helper.wait(timeout=5)
    except subprocess.TimeoutExpired:
        helper.kill()
        helper.wait(timeout=5)

# Missing usbip: the helper must fail with guidance, not crash.
MISSING_SOCKET = TMP / "usbip-missing.sock"
missing = start_helper(1, MISSING_SOCKET, SYSFS, str(EMPTY_BIN))
missing_client = Client(MISSING_SOCKET)
try:
    hello = missing_client.request("HELLO 1")
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" not in hello, hello
    response = missing_client.request("USBIP ATTACH 127.0.0.1 3241 1-1")
    assert response.startswith("ERR ENOENT "), response
    assert "usbip" in response, response
    assert missing_client.request("QUIT") == "OK"
finally:
    missing_client.close()
    if missing.poll() is None:
        missing.terminate()
    try:
        missing.wait(timeout=5)
    except subprocess.TimeoutExpired:
        missing.kill()
        missing.wait(timeout=5)

# Truthful capability advertisement: HELLO carries usbip=1 only when a
# working usbip is on PATH. The probe reads the live filesystem per HELLO,
# so one helper covers every scenario below.
CAP_BIN = TMP / "usbip-cap-bin"
CAP_BIN.mkdir()
CAP_USBIP = CAP_BIN / "usbip"
CAP_SOCKET = TMP / "usbip-cap.sock"
cap_helper = start_helper(3, CAP_SOCKET, SYSFS, str(CAP_BIN))
try:
    def cap_hello():
        client = Client(CAP_SOCKET)
        try:
            return client.request("HELLO 1")
        finally:
            client.close()

    CAP_USBIP.write_text("#!/bin/sh\nexit 0\n", encoding="utf-8")
    CAP_USBIP.chmod(0o755)
    hello = cap_hello()
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" in hello, hello

    CAP_USBIP.write_text("#!/bin/sh\nexit 1\n", encoding="utf-8")
    hello = cap_hello()
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" not in hello, hello

    CAP_USBIP.write_text("#!/bin/sh\nexit 0\n", encoding="utf-8")
    CAP_USBIP.chmod(0o644)
    hello = cap_hello()
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" not in hello, hello

    CAP_USBIP.write_text(
        '#!/bin/sh\nif [ "$1" = "version" ]; then while :; do :; done; fi\nexit 0\n',
        encoding="utf-8",
    )
    CAP_USBIP.chmod(0o755)
    start = time.monotonic()
    hello = cap_hello()
    elapsed = time.monotonic() - start
    assert hello.startswith("OK 1 "), hello
    assert "usbip=1" not in hello, hello
    assert elapsed < 10, f"HELLO probe took {elapsed:.2f}s without a bound"
finally:
    if cap_helper.poll() is None:
        cap_helper.terminate()
    try:
        cap_helper.wait(timeout=5)
    except subprocess.TimeoutExpired:
        cap_helper.kill()
        cap_helper.wait(timeout=5)

# Module loading: no vhci device, fake modprobe creates it.
MODPROBE_SYSFS = TMP / "usbip-modprobe-sys"
MODPROBE_SYSFS.mkdir()
MODPROBE_SOCKET = TMP / "usbip-modprobe.sock"
modprobe_helper = start_helper(2, MODPROBE_SOCKET, MODPROBE_SYSFS, f"{FAKE_BIN}:/usr/bin:/bin")
modprobe_client = Client(MODPROBE_SOCKET)
try:
    reset()
    ATTACH_OUTPUT.write_text("port 3 attached\n", encoding="utf-8")
    assert modprobe_client.request("USBIP ATTACH 127.0.0.1 3241 1-1") == "OK 3"
    assert "vhci-hcd" in calls(), calls()
    assert (MODPROBE_SYSFS / "devices" / "platform" / "vhci_hcd.0").is_dir()
    assert modprobe_client.request("QUIT") == "OK"
finally:
    modprobe_client.close()
    if modprobe_helper.poll() is None:
        modprobe_helper.terminate()
    try:
        modprobe_helper.wait(timeout=5)
    except subprocess.TimeoutExpired:
        modprobe_helper.kill()
        modprobe_helper.wait(timeout=5)
PY
if [ "$?" -ne 0 ]; then
    fail "USB/IP daemon protocol client failed"
fi

# Shared USB/IP deadline: every child process of one attach shares a single
# absolute deadline instead of each getting its own full timeout.
SHARED_SYSFS="$TMP/usbip-shared-sys"
SHARED_BIN="$TMP/usbip-shared-bin"
SHARED_SOCKET="$TMP/usbip-shared.sock"
mkdir -p "$SHARED_SYSFS/devices/platform/vhci_hcd.0" "$SHARED_BIN"
cat > "$SHARED_BIN/usbip" <<'EOF'
#!/bin/sh
if [ "$1" = "port" ]; then
    sleep 1
    exit 0
fi
sleep 30
exit 0
EOF
chmod +x "$SHARED_BIN/usbip"
HELPER="$HELPER" TMP="$TMP" DAEMON_SYS="$DAEMON_SYS" DAEMON_DEV="$DAEMON_DEV" \
DAEMON_RUN="$DAEMON_RUN" SHARED_SYSFS="$SHARED_SYSFS" SHARED_BIN="$SHARED_BIN" \
SHARED_SOCKET="$SHARED_SOCKET" run_python - <<'PY'
import os
import pathlib
import socket
import subprocess
import time

HELPER = os.environ["HELPER"]
TMP = pathlib.Path(os.environ["TMP"])
SHARED_SYSFS = os.environ["SHARED_SYSFS"]
SHARED_BIN = os.environ["SHARED_BIN"]
SHARED_SOCKET = pathlib.Path(os.environ["SHARED_SOCKET"])

env = os.environ.copy()
env.update(
    {
        "HIDING_SYSFS_ROOT": os.environ["DAEMON_SYS"],
        "HIDING_DEV_ROOT": os.environ["DAEMON_DEV"],
        "HIDING_RUN_DIR": os.environ["DAEMON_RUN"],
        "HIDING_SOCKET": str(SHARED_SOCKET),
        "USBIP_SYSFS_ROOT": SHARED_SYSFS,
        "USBIP_TIMEOUT_MS": "1500",
        "PATH": f"{SHARED_BIN}:/usr/bin:/bin",
    }
)
process = subprocess.Popen(
    [HELPER], env=env, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True
)
try:
    deadline = time.time() + 5
    while time.time() < deadline:
        if SHARED_SOCKET.exists():
            break
        if process.poll() is not None:
            raise AssertionError("helper exited before creating the shared-deadline socket")
        time.sleep(0.05)
    assert SHARED_SOCKET.exists(), "helper did not create the shared-deadline socket"

    client = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    client.settimeout(30)
    try:
        client.connect(str(SHARED_SOCKET))
        stream = client.makefile("rwb", buffering=0)
        stream.write(b"HELLO 1\n")
        hello = stream.readline().decode().rstrip("\r\n")
        assert hello.startswith("OK 1 "), hello

        # The fake port call sleeps 1 s and the fake attach sleeps 30 s. With
        # one shared 1.5 s deadline the request must time out after about
        # 1.5 s; with one timeout per child it would take about 2.5 s.
        start = time.monotonic()
        stream.write(b"USBIP ATTACH 127.0.0.1 3241 1-1\n")
        response = stream.readline().decode().rstrip("\r\n")
        elapsed = time.monotonic() - start
        assert response.startswith("ERR ETIMEDOUT "), response
        assert elapsed < 2.2, f"attach took {elapsed:.2f}s without a shared deadline"
        assert elapsed >= 1.0, f"attach returned in {elapsed:.2f}s without waiting out the deadline"
        stream.write(b"QUIT\n")
        stream.readline()
        stream.close()
    finally:
        client.close()
finally:
    if process.poll() is None:
        process.terminate()
    try:
        process.wait(timeout=5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=5)
PY
if [ "$?" -ne 0 ]; then
    fail "USB/IP shared deadline client failed"
fi

NO_SOCKET_RUN="$TMP/no-socket-run"
mkdir -p "$NO_SOCKET_RUN"
touch "$NO_SOCKET_RUN/hiding.sock"
if env -u LISTEN_PID -u LISTEN_FDS -u HIDING_SOCKET \
    HIDING_SYSFS_ROOT="$DAEMON_SYS" HIDING_DEV_ROOT="$DAEMON_DEV" \
    HIDING_RUN_DIR="$NO_SOCKET_RUN" "$HELPER" >"$TMP/no-socket.out" 2>&1; then
    fail "helper started without socket activation or HIDING_SOCKET"
else
    code=$?
fi
if [ "$code" -ne 1 ]; then
    fail "helper without a socket returned $code, expected 1"
fi
grep -q "HIDING_SOCKET" "$TMP/no-socket.out" \
    || fail "helper did not explain the missing socket"
if [ ! -f "$NO_SOCKET_RUN/hiding.sock" ]; then
    fail "helper removed a socket it did not create"
fi

if "$LAUNCH" /bin/true >"$TMP/launch.out" 2>&1; then
    fail "launcher accepted an arbitrary program path"
else
    code=$?
fi
if [ "$code" -ne 2 ]; then
    fail "launcher with an argument returned $code, expected 2"
fi
grep -q "usage:" "$TMP/launch.out" || fail "launcher did not print usage"

TEST_CONFIG="$TMP/app-path"
TEST_LAUNCH="$TMP/launch-test"
cc -std=c11 -D_GNU_SOURCE -O2 -Wall -Wextra -Werror \
    -DHIDING_LAUNCH_TEST -DHIDING_LAUNCH_CONFIG="\"$TEST_CONFIG\"" \
    "$PROJECT/source/launch.c" -o "$TEST_LAUNCH" \
    || fail "could not compile the launcher test binary"

VALID_TARGET="$TMP/valid-target"
cp -L /bin/true "$VALID_TARGET"
chmod 0755 "$VALID_TARGET"
printf '%s\n' "$VALID_TARGET" > "$TEST_CONFIG"
assert_ok 0 "$TEST_LAUNCH"

printf 'relative-target\n' > "$TEST_CONFIG"
assert_ok 2 "$TEST_LAUNCH"

cp -L /bin/true "$TMP/writable-target"
chmod 0777 "$TMP/writable-target"
printf '%s\n' "$TMP/writable-target" > "$TEST_CONFIG"
assert_ok 2 "$TEST_LAUNCH"

chmod 0775 "$TMP/writable-target"
assert_ok 2 "$TEST_LAUNCH"

ln -s /bin/true "$TMP/linked-target"
printf '%s\n' "$TMP/linked-target" > "$TEST_CONFIG"
assert_ok 2 "$TEST_LAUNCH"

rm -f "$TEST_CONFIG"
ln -s /bin/true "$TEST_CONFIG"
assert_ok 2 "$TEST_LAUNCH"

test_launcher_hardening
test_cleanup_keeps_markers_without_udevadm

echo "PASS: udev-check"
echo "PASS: launcher/build"
echo "PASS: launcher-hardening"
echo "PASS: cleanup"
echo "PASS: native"
echo "PASS: daemon"
