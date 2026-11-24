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
    assert missing_client.request("HELLO 1").startswith("OK 1 ")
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

echo "PASS: udev-check"
echo "PASS: launcher/build"
echo "PASS: native"
echo "PASS: daemon"
