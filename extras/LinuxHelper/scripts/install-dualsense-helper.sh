#!/bin/sh
set -eu

if [ "$(id -u)" -ne 0 ]; then
    echo "install-dualsense-helper.sh: run as root (sudo)" >&2
    exit 1
fi

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
GROUP=dualsenseclient
TARGET=${DUALSENSE_HELPER_TARGET:-/usr/libexec/dualsenseclient}
GROUPADD=${GROUPADD:-groupadd}
USERMOD=${USERMOD:-usermod}
APP_PATH=
GROUP_CREATED=0

resolve_app_path()
{
    if [ ! -e "$APP_PATH" ]; then
        echo "install-dualsense-helper.sh: $APP_PATH does not exist" >&2
        return 1
    fi

    resolved=$(realpath -e -- "$APP_PATH") || {
        echo "install-dualsense-helper.sh: could not resolve $APP_PATH" >&2
        return 1
    }

    case "$resolved" in
        /*) ;;
        *)
            echo "install-dualsense-helper.sh: $APP_PATH did not resolve to an absolute path" >&2
            return 1
            ;;
    esac

    if [ ! -f "$resolved" ] || [ ! -x "$resolved" ]; then
        echo "install-dualsense-helper.sh: $resolved must be a regular executable file" >&2
        return 1
    fi

    mode=$(stat -c '%a' -- "$resolved") || {
        echo "install-dualsense-helper.sh: could not read permissions for $resolved" >&2
        return 1
    }

    if [ $((0$mode & 0022)) -ne 0 ]; then
        echo "install-dualsense-helper.sh: $resolved must not be group/other writable; install the app under a private directory such as ~/.local/opt" >&2
        return 1
    fi

    parent=$resolved
    while :; do
        parent=$(dirname -- "$parent")
        if [ "$parent" = "/" ]; then
            break
        fi

        mode=$(stat -c '%a' -- "$parent") || {
            echo "install-dualsense-helper.sh: could not inspect $parent" >&2
            return 1
        }
        if [ $((0$mode & 0022)) -ne 0 ] && [ $((0$mode & 01000)) -eq 0 ]; then
            echo "install-dualsense-helper.sh: $parent is group/other writable; install the app under a private directory such as ~/.local/opt or use the AppImage" >&2
            return 1
        fi
    done

    APP_PATH=$resolved
}

while [ "$#" -gt 0 ]; do
    case "$1" in
        --app-path)
            if [ "$#" -lt 2 ]; then
                echo "usage: $0 [--app-path <DualSenseClient executable or AppImage>]" >&2
                exit 2
            fi
            APP_PATH=$2
            shift 2
            ;;
        *)
            echo "usage: $0 [--app-path <DualSenseClient executable or AppImage>]" >&2
            exit 2
            ;;
    esac
done

for file in dualsense-helper dualsense-launch dualsense-acl-fix udev-check.sh \
            hiding-cleanup.sh 72-dualsense-hiding.rules 74-dualsense-hiding-acl.rules \
            dualsense-helper.socket dualsense-helper.service; do
    if [ ! -f "$SCRIPT_DIR/$file" ]; then
        echo "install-dualsense-helper.sh: missing $SCRIPT_DIR/$file" >&2
        exit 1
    fi
done

if [ -n "$APP_PATH" ]; then
    resolve_app_path || exit 1
fi

if ! getent group "$GROUP" >/dev/null 2>&1; then
    "$GROUPADD" --system "$GROUP"
    GROUP_CREATED=1
fi

INSTALL_USER=${SUDO_USER:-}
if [ -z "$INSTALL_USER" ] || [ "$INSTALL_USER" = "root" ] \
    || ! id "$INSTALL_USER" >/dev/null 2>&1; then
    INSTALL_USER=${USER:-}
fi
if [ -z "$INSTALL_USER" ] || [ "$INSTALL_USER" = "root" ] \
    || ! id "$INSTALL_USER" >/dev/null 2>&1; then
    echo "install-dualsense-helper.sh: warning: could not determine a non-root installing user; skipping group membership" >&2
    INSTALL_USER=
fi
if [ -n "$INSTALL_USER" ]; then
    "$USERMOD" -aG "$GROUP" "$INSTALL_USER"
fi

install -d -m 0755 "$TARGET"
install -d -m 0755 /etc/dualsenseclient

if [ "$GROUP_CREATED" -eq 1 ]; then
    install -m 0644 /dev/null /etc/dualsenseclient/group-created
fi

# Migrate a hiding-only installation. Restore any hidden controllers before
# the old helper disappears, then remove the old units and binaries. The group,
# app-path, and hiding udev rules are kept.
if [ -e /etc/systemd/system/dualsense-hiding.socket ] \
    || [ -e /etc/systemd/system/dualsense-hiding.service ] \
    || [ -x "$TARGET/dualsense-hiding-helper" ]; then
    systemctl disable --now dualsense-hiding.socket 2>/dev/null || true
    systemctl stop dualsense-hiding.service 2>/dev/null || true
    if [ -x "$TARGET/hiding-cleanup" ]; then
        "$TARGET/hiding-cleanup" || true
    fi
    rm -f /etc/systemd/system/dualsense-hiding.socket
    rm -f /etc/systemd/system/dualsense-hiding.service
    rm -f "$TARGET/dualsense-hiding-helper"
    rm -f "$TARGET/dualsense-hiding-launch"
    rm -f "$TARGET/dualsense-hiding-acl-fix"
    rm -f /run/dualsenseclient/hiding.sock
fi

install -m 0755 "$SCRIPT_DIR/dualsense-helper" "$TARGET/dualsense-helper"
install -m 0755 "$SCRIPT_DIR/dualsense-launch" "$TARGET/launch"
install -m 0755 "$SCRIPT_DIR/dualsense-acl-fix" "$TARGET/dualsense-acl-fix"
install -m 0755 "$SCRIPT_DIR/udev-check.sh" "$TARGET/udev-check"
install -m 0755 "$SCRIPT_DIR/hiding-cleanup.sh" "$TARGET/hiding-cleanup"

chown root:"$GROUP" "$TARGET/launch"
chmod 2750 "$TARGET/launch"

install -m 0644 "$SCRIPT_DIR/72-dualsense-hiding.rules" /etc/udev/rules.d/72-dualsense-hiding.rules
install -m 0644 "$SCRIPT_DIR/74-dualsense-hiding-acl.rules" /etc/udev/rules.d/74-dualsense-hiding-acl.rules
install -m 0644 "$SCRIPT_DIR/dualsense-helper.socket" /etc/systemd/system/dualsense-helper.socket
install -m 0644 "$SCRIPT_DIR/dualsense-helper.service" /etc/systemd/system/dualsense-helper.service

if [ -n "$APP_PATH" ]; then
    rm -f /etc/dualsenseclient/app-path
    printf '%s\n' "$APP_PATH" > /etc/dualsenseclient/app-path
    chmod 0644 /etc/dualsenseclient/app-path
    chown root:root /etc/dualsenseclient/app-path

    cat > /usr/share/applications/dualsenseclient.desktop <<EOF
[Desktop Entry]
Type=Application
Name=DualSense Client
Comment=Unofficial DualSense controller client
Exec=$TARGET/launch
Terminal=false
Categories=Utility;Game;
EOF
fi

systemctl daemon-reload
systemctl enable --now dualsense-helper.socket
udevadm control --reload-rules
udevadm trigger --action=change --subsystem-match=hidraw --subsystem-match=input || true

echo "Installed the Linux helper."
echo "Start DualSense Client through: $TARGET/launch"
if [ -z "$APP_PATH" ]; then
    echo "No launcher target was written; rerun with --app-path <DualSenseClient>."
fi
echo "Uninstall with: $SCRIPT_DIR/uninstall-dualsense-helper.sh"
