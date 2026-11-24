#include "usbip_attach.h"

#include <ctype.h>
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <poll.h>
#include <signal.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

#define USBIP_URL_PREFIX "usbip://"
#define USBIP_PORT_PREFIX "Port "
#define USBIP_MAX_OUTPUT 8192
#define USBIP_TOOL_OUTPUT 4096

static void set_error(char* error, size_t error_size, const char* format, ...)
{
    if (error == NULL || error_size == 0)
    {
        return;
    }

    va_list arguments;
    va_start(arguments, format);
    vsnprintf(error, error_size, format, arguments);
    va_end(arguments);
}

static int64_t monotonic_milliseconds(void)
{
    struct timespec now;
    if (clock_gettime(CLOCK_MONOTONIC, &now) != 0)
    {
        return 0;
    }

    return (int64_t)now.tv_sec * 1000 + now.tv_nsec / 1000000;
}

int usbip_clamp_timeout_ms(long requested)
{
    if (requested < USBIP_TIMEOUT_MIN_MS)
    {
        return USBIP_TIMEOUT_MIN_MS;
    }

    if (requested > USBIP_TIMEOUT_MAX_MS)
    {
        return USBIP_TIMEOUT_MAX_MS;
    }

    return (int)requested;
}

int64_t usbip_deadline_ms_from_now(int timeout_ms)
{
    int64_t deadline = monotonic_milliseconds() + timeout_ms;
    if (deadline <= 0)
    {
        deadline = INT64_MAX;
    }

    return deadline;
}

static void flatten_output(char* destination, size_t destination_size,
                           const char* source, size_t source_length)
{
    if (destination == NULL || destination_size == 0)
    {
        return;
    }

    size_t out = 0;
    bool last_space = false;
    for (size_t i = 0; i < source_length && out + 1 < destination_size; i++)
    {
        char character = source[i];
        if (character == '\n' || character == '\r' || character == '\t')
        {
            character = ' ';
        }

        if (character == ' ' && (out == 0 || last_space))
        {
            continue;
        }

        destination[out++] = character;
        last_space = character == ' ';
    }

    while (out > 0 && destination[out - 1] == ' ')
    {
        out--;
    }

    destination[out] = '\0';
}

static int run_process(const char* const argv[], int64_t deadline_ms, char* output,
                       size_t output_size, char* error, size_t error_size)
{
    if (output != NULL && output_size > 0)
    {
        output[0] = '\0';
    }

    int pipe_fds[2];
    if (pipe2(pipe_fds, O_CLOEXEC) != 0)
    {
        set_error(error, error_size, "could not create a pipe: %s", strerror(errno));
        return -errno;
    }

    pid_t child = fork();
    if (child < 0)
    {
        int result = -errno;
        close(pipe_fds[0]);
        close(pipe_fds[1]);
        set_error(error, error_size, "could not start %s: %s", argv[0], strerror(errno));
        return result;
    }

    if (child == 0)
    {
        setpgid(0, 0);
        signal(SIGPIPE, SIG_DFL);
        if (dup2(pipe_fds[1], STDOUT_FILENO) < 0
            || dup2(pipe_fds[1], STDERR_FILENO) < 0)
        {
            _exit(127);
        }

        close(pipe_fds[0]);
        close(pipe_fds[1]);
        execvp(argv[0], (char* const*)argv);
        _exit(127);
    }

    setpgid(child, child);
    close(pipe_fds[1]);

    char raw[USBIP_MAX_OUTPUT];
    size_t raw_length = 0;
    bool timed_out = false;
    int64_t deadline = deadline_ms;
    if (deadline <= 0)
    {
        deadline = INT64_MAX;
    }

    for (;;)
    {
        int64_t remaining = deadline - monotonic_milliseconds();
        if (remaining <= 0)
        {
            timed_out = true;
            break;
        }

        int poll_timeout = remaining > INT_MAX ? INT_MAX : (int)remaining;
        struct pollfd descriptor;
        descriptor.fd = pipe_fds[0];
        descriptor.events = POLLIN | POLLHUP;
        descriptor.revents = 0;
        int ready = poll(&descriptor, 1, poll_timeout);
        if (ready < 0)
        {
            if (errno == EINTR)
            {
                continue;
            }

            break;
        }

        if (ready == 0)
        {
            timed_out = true;
            break;
        }

        char buffer[512];
        ssize_t received = read(pipe_fds[0], buffer, sizeof(buffer));
        if (received > 0)
        {
            if (raw_length < sizeof(raw))
            {
                size_t space = sizeof(raw) - raw_length;
                size_t copy = (size_t)received < space ? (size_t)received : space;
                memcpy(raw + raw_length, buffer, copy);
                raw_length += copy;
            }

            continue;
        }

        if (received == 0)
        {
            break;
        }

        if (errno != EINTR)
        {
            break;
        }
    }

    close(pipe_fds[0]);

    if (timed_out)
    {
        kill(-child, SIGKILL);
    }

    int status = 0;
    for (;;)
    {
        pid_t waited = waitpid(child, &status, WNOHANG);
        if (waited == child)
        {
            break;
        }

        if (waited < 0 && errno != EINTR)
        {
            break;
        }

        if (monotonic_milliseconds() >= deadline)
        {
            timed_out = true;
            kill(-child, SIGKILL);
        }

        struct timespec pause = {0, 10 * 1000 * 1000};
        nanosleep(&pause, NULL);
    }

    if (output != NULL && output_size > 0)
    {
        size_t copy = raw_length < output_size - 1 ? raw_length : output_size - 1;
        memcpy(output, raw, copy);
        output[copy] = '\0';
    }

    if (timed_out)
    {
        set_error(error, error_size, "%s timed out waiting for the shared USB/IP deadline",
                  argv[0]);
        return -ETIMEDOUT;
    }

    if (WIFEXITED(status) && WEXITSTATUS(status) == 127)
    {
        set_error(error, error_size, "%s was not found on PATH", argv[0]);
        return -ENOENT;
    }

    if (!WIFEXITED(status) || WEXITSTATUS(status) != 0)
    {
        if (output != NULL && output[0] != '\0')
        {
            char flattened[USBIP_TOOL_OUTPUT];
            flatten_output(flattened, sizeof(flattened), output, strlen(output));
            set_error(error, error_size, "%s", flattened);
        }
        else if (WIFEXITED(status))
        {
            set_error(error, error_size, "%s exited with status %d", argv[0],
                      WEXITSTATUS(status));
        }
        else
        {
            set_error(error, error_size, "%s was terminated by a signal", argv[0]);
        }

        return -EIO;
    }

    return 0;
}

static bool vhci_present(const char* sysfs_root)
{
    char path[PATH_MAX];
    int written = snprintf(path, sizeof(path), "%s/devices/platform",
                           sysfs_root != NULL ? sysfs_root : "/sys");
    if (written < 0 || (size_t)written >= sizeof(path))
    {
        return false;
    }

    DIR* directory = opendir(path);
    if (directory == NULL)
    {
        return false;
    }

    bool found = false;
    struct dirent* entry;
    while ((entry = readdir(directory)) != NULL)
    {
        if (strncmp(entry->d_name, "vhci_hcd", strlen("vhci_hcd")) == 0)
        {
            found = true;
            break;
        }
    }

    closedir(directory);
    return found;
}

static bool parse_uint_text(const char* text, size_t length, unsigned int* value)
{
    if (length == 0)
    {
        return false;
    }

    unsigned int result = 0;
    for (size_t i = 0; i < length; i++)
    {
        if (text[i] < '0' || text[i] > '9')
        {
            return false;
        }

        unsigned int digit = (unsigned int)(text[i] - '0');
        if (result > (UINT_MAX - digit) / 10)
        {
            return false;
        }

        result = result * 10 + digit;
    }

    *value = result;
    return true;
}

bool usbip_host_valid(const char* host)
{
    return host != NULL
           && (strcmp(host, "127.0.0.1") == 0 || strcmp(host, "::1") == 0);
}

bool usbip_busid_valid(const char* busid)
{
    if (busid == NULL)
    {
        return false;
    }

    const char* dash = strchr(busid, '-');
    if (dash == NULL || dash == busid || dash[1] == '\0' || strchr(dash + 1, '-') != NULL)
    {
        return false;
    }

    size_t left = (size_t)(dash - busid);
    size_t right = strlen(dash + 1);
    if (left > 5 || right > 5)
    {
        return false;
    }

    for (size_t i = 0; i < left; i++)
    {
        if (!isdigit((unsigned char)busid[i]))
        {
            return false;
        }
    }

    for (size_t i = 0; i < right; i++)
    {
        if (!isdigit((unsigned char)dash[1 + i]))
        {
            return false;
        }
    }

    return true;
}

bool usbip_port_valid(unsigned int port)
{
    return port >= 1 && port <= 65535;
}

static bool line_reports_attached(const char* line, size_t length, size_t from)
{
    static const char marker[] = "attached";
    size_t marker_length = sizeof(marker) - 1;

    for (size_t i = from; i + marker_length <= length; i++)
    {
        if (strncasecmp(line + i, marker, marker_length) == 0)
        {
            return true;
        }
    }

    return false;
}

bool usbip_parse_attach_port(const char* output, int* port)
{
    if (output == NULL || port == NULL)
    {
        return false;
    }

    const char* cursor = output;
    while (*cursor != '\0')
    {
        const char* newline = strchr(cursor, '\n');
        const char* end = newline != NULL ? newline : cursor + strlen(cursor);
        size_t length = (size_t)(end - cursor);

        for (size_t i = 0; i + 4 <= length; i++)
        {
            if (strncasecmp(cursor + i, "port", 4) != 0
                || (i > 0 && isalnum((unsigned char)cursor[i - 1])))
            {
                continue;
            }

            size_t digits = i + 4;
            if (digits >= length || (cursor[digits] != ' ' && cursor[digits] != '\t'))
            {
                continue;
            }

            while (digits < length && (cursor[digits] == ' ' || cursor[digits] == '\t'))
            {
                digits++;
            }

            size_t digit_end = digits;
            while (digit_end < length && isdigit((unsigned char)cursor[digit_end]))
            {
                digit_end++;
            }

            if (digit_end == digits)
            {
                continue;
            }

            unsigned int value = 0;
            if (!parse_uint_text(cursor + digits, digit_end - digits, &value)
                || value > (unsigned int)INT_MAX)
            {
                return false;
            }

            // Only the attach-success line reports the vhci port: a warning
            // mentioning another port must not win over the success line.
            if (line_reports_attached(cursor, length, digit_end))
            {
                *port = (int)value;
                return true;
            }
        }

        if (newline == NULL)
        {
            break;
        }

        cursor = newline + 1;
    }

    return false;
}

static int parse_port_number(const char* line, size_t length)
{
    if (length <= strlen(USBIP_PORT_PREFIX)
        || strncasecmp(line, USBIP_PORT_PREFIX, strlen(USBIP_PORT_PREFIX)) != 0)
    {
        return -1;
    }

    size_t offset = strlen(USBIP_PORT_PREFIX);
    while (offset < length && (line[offset] == ' ' || line[offset] == '\t'))
    {
        offset++;
    }

    size_t digits = offset;
    while (digits < length && isdigit((unsigned char)line[digits]))
    {
        digits++;
    }

    unsigned int value = 0;
    if (digits == offset || !parse_uint_text(line + offset, digits - offset, &value)
        || value > (unsigned int)INT_MAX)
    {
        return -1;
    }

    return (int)value;
}

static bool line_has_url(const char* line, size_t length, const char* expected,
                         size_t expected_length, const char* busid, bool* exact,
                         bool* same_busid)
{
    const char* arrow = memchr(line, '>', length);
    if (arrow == NULL)
    {
        return false;
    }

    size_t offset = (size_t)(arrow - line) + 1;
    while (offset < length && (line[offset] == ' ' || line[offset] == '\t'))
    {
        offset++;
    }

    if (offset >= length)
    {
        return true;
    }

    const char* url = line + offset;
    size_t token_length = 0;
    while (offset + token_length < length
           && !isspace((unsigned char)url[token_length]))
    {
        token_length++;
    }

    if (token_length == expected_length
        && strncmp(url, expected, expected_length) == 0)
    {
        *exact = true;
        return true;
    }

    if (token_length > strlen(USBIP_URL_PREFIX)
        && strncasecmp(url, USBIP_URL_PREFIX, strlen(USBIP_URL_PREFIX)) == 0)
    {
        size_t slash_index = token_length;
        while (slash_index > 0)
        {
            slash_index--;
            if (url[slash_index] == '/')
            {
                break;
            }
        }

        size_t suffix_length = token_length - slash_index - 1;
        if (url[slash_index] == '/'
            && suffix_length == strlen(busid)
            && memcmp(url + slash_index + 1, busid, suffix_length) == 0)
        {
            *same_busid = true;
        }
    }

    return true;
}

enum usbip_port_lookup usbip_find_port(const char* output, const char* host,
                                       unsigned int port, const char* busid,
                                       int* vhci_port)
{
    if (output == NULL || host == NULL || busid == NULL || vhci_port == NULL)
    {
        return USBIP_PORT_NOT_FOUND;
    }

    char expected[256];
    int written = snprintf(expected, sizeof(expected), "%s%s:%u/%s", USBIP_URL_PREFIX, host, port, busid);
    if (written < 0 || (size_t)written >= sizeof(expected))
    {
        return USBIP_PORT_NOT_FOUND;
    }

    int current_port = -1;
    int found_port = -1;
    size_t exact_count = 0;
    bool same_busid_elsewhere = false;

    const char* cursor = output;
    while (*cursor != '\0')
    {
        const char* newline = strchr(cursor, '\n');
        const char* end = newline != NULL ? newline : cursor + strlen(cursor);
        size_t length = (size_t)(end - cursor);

        int parsed_port = parse_port_number(cursor, length);
        if (parsed_port >= 0)
        {
            current_port = parsed_port;
        }
        else
        {
            bool exact = false;
            bool same_busid = false;
            if (line_has_url(cursor, length, expected, (size_t)written, busid, &exact, &same_busid))
            {
                if (exact)
                {
                    exact_count++;
                    found_port = current_port;
                }

                if (same_busid)
                {
                    same_busid_elsewhere = true;
                }
            }
        }

        if (newline == NULL)
        {
            break;
        }

        cursor = newline + 1;
    }

    if (exact_count > 1)
    {
        return USBIP_PORT_AMBIGUOUS;
    }

    if (exact_count == 1 && found_port >= 0)
    {
        *vhci_port = found_port;
        return USBIP_PORT_FOUND;
    }

    if (same_busid_elsewhere)
    {
        return USBIP_PORT_BUSY;
    }

    return USBIP_PORT_NOT_FOUND;
}

int usbip_ensure_vhci(const char* sysfs_root, int64_t deadline_ms,
                      char* error, size_t error_size)
{
    if (vhci_present(sysfs_root))
    {
        return 0;
    }

    char output[USBIP_TOOL_OUTPUT];
    const char* argv[] = {"modprobe", "vhci-hcd", NULL};
    int result = run_process(argv, deadline_ms, output, sizeof(output), error, error_size);
    if (result != 0)
    {
        if (result == -ENOENT)
        {
            set_error(error, error_size,
                      "modprobe was not found; install the kernel module tools for your distribution");
        }

        return result;
    }

    if (!vhci_present(sysfs_root))
    {
        set_error(error, error_size,
                  "vhci-hcd is not available; install the kernel modules for the running kernel");
        return -ENODEV;
    }

    return 0;
}

int usbip_attach_device(const char* sysfs_root, int64_t deadline_ms, const char* host,
                        unsigned int port, const char* busid, int* vhci_port,
                        bool* port_known, char* error, size_t error_size)
{
    if (vhci_port != NULL)
    {
        *vhci_port = -1;
    }

    if (port_known != NULL)
    {
        *port_known = false;
    }

    if (!usbip_host_valid(host) || !usbip_port_valid(port) || !usbip_busid_valid(busid))
    {
        set_error(error, error_size, "invalid USB/IP endpoint");
        return -EINVAL;
    }

    int result = usbip_ensure_vhci(sysfs_root, deadline_ms, error, error_size);
    if (result != 0)
    {
        return result;
    }

    char port_output[USBIP_MAX_OUTPUT];
    const char* port_argv[] = {"usbip", "port", NULL};
    result = run_process(port_argv, deadline_ms, port_output, sizeof(port_output), error, error_size);
    if (result != 0)
    {
        return result;
    }

    int existing_port = -1;
    enum usbip_port_lookup lookup =
        usbip_find_port(port_output, host, port, busid, &existing_port);
    if (lookup == USBIP_PORT_FOUND)
    {
        if (vhci_port != NULL)
        {
            *vhci_port = existing_port;
        }

        if (port_known != NULL)
        {
            *port_known = true;
        }

        return 0;
    }

    if (lookup == USBIP_PORT_BUSY)
    {
        set_error(error, error_size,
                  "bus id '%s' is already attached to a different USB/IP endpoint", busid);
        return -EBUSY;
    }

    if (lookup == USBIP_PORT_AMBIGUOUS)
    {
        set_error(error, error_size,
                  "multiple vhci ports carry the same USB/IP endpoint for bus id '%s'", busid);
        return -EBUSY;
    }

    char port_text[16];
    int written = snprintf(port_text, sizeof(port_text), "%u", port);
    if (written < 0 || (size_t)written >= sizeof(port_text))
    {
        set_error(error, error_size, "invalid USB/IP port");
        return -EINVAL;
    }

    const char* attach_argv[] = {"usbip", "--tcp-port", port_text, "attach", "-r", host,
                                 "-b", busid, NULL};
    char attach_output[USBIP_MAX_OUTPUT];
    result = run_process(attach_argv, deadline_ms, attach_output, sizeof(attach_output),
                         error, error_size);
    if (result != 0)
    {
        if (result == -ENOENT)
        {
            set_error(error, error_size,
                      "usbip was not found; install the usbip package for your distribution");
        }

        return result;
    }

    int parsed_port = -1;
    if (usbip_parse_attach_port(attach_output, &parsed_port))
    {
        if (vhci_port != NULL)
        {
            *vhci_port = parsed_port;
        }

        if (port_known != NULL)
        {
            *port_known = true;
        }

        return 0;
    }

    result = run_process(port_argv, deadline_ms, port_output, sizeof(port_output), error, error_size);
    if (result == 0)
    {
        lookup = usbip_find_port(port_output, host, port, busid, &existing_port);
        if (lookup == USBIP_PORT_FOUND)
        {
            if (vhci_port != NULL)
            {
                *vhci_port = existing_port;
            }

            if (port_known != NULL)
            {
                *port_known = true;
            }
        }
    }

    return 0;
}

int usbip_detach_device(const char* host, unsigned int port, const char* busid,
                        int64_t deadline_ms, char* error, size_t error_size)
{
    if (!usbip_host_valid(host) || !usbip_port_valid(port) || !usbip_busid_valid(busid))
    {
        set_error(error, error_size, "invalid USB/IP endpoint");
        return -EINVAL;
    }

    char port_output[USBIP_MAX_OUTPUT];
    const char* port_argv[] = {"usbip", "port", NULL};
    int result = run_process(port_argv, deadline_ms, port_output, sizeof(port_output), error, error_size);
    if (result != 0)
    {
        return result;
    }

    int vhci_port = -1;
    enum usbip_port_lookup lookup =
        usbip_find_port(port_output, host, port, busid, &vhci_port);
    if (lookup == USBIP_PORT_NOT_FOUND)
    {
        set_error(error, error_size,
                  "bus id '%s' is not attached to the requested USB/IP endpoint", busid);
        return -ENODEV;
    }

    if (lookup == USBIP_PORT_BUSY)
    {
        set_error(error, error_size,
                  "bus id '%s' is also attached to a different USB/IP endpoint", busid);
        return -EBUSY;
    }

    if (lookup == USBIP_PORT_AMBIGUOUS)
    {
        set_error(error, error_size,
                  "multiple vhci ports carry the same USB/IP endpoint for bus id '%s'", busid);
        return -EBUSY;
    }

    char port_text[16];
    int written = snprintf(port_text, sizeof(port_text), "%d", vhci_port);
    if (written < 0 || (size_t)written >= sizeof(port_text))
    {
        set_error(error, error_size, "invalid vhci port");
        return -EINVAL;
    }

    const char* detach_argv[] = {"usbip", "detach", "-p", port_text, NULL};
    result = run_process(detach_argv, deadline_ms, port_output, sizeof(port_output),
                         error, error_size);
    if (result != 0)
    {
        if (result == -ENOENT)
        {
            set_error(error, error_size,
                      "usbip was not found; install the usbip package for your distribution");
        }

        return result;
    }

    return 0;
}
