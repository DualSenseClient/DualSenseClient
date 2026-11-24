#include "usbip_attach.h"

#include <ctype.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>

#define USBIP_URL_PREFIX "usbip://"
#define USBIP_PORT_PREFIX "Port "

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

bool usbip_parse_attach_port(const char* output, int* port)
{
    if (output == NULL || port == NULL)
    {
        return false;
    }

    const char* cursor = output;
    while (*cursor != '\0')
    {
        if (strncasecmp(cursor, "port", 4) == 0
            && (cursor == output || !isalnum((unsigned char)cursor[-1])))
        {
            const char* digits = cursor + 4;
            if (*digits == ' ' || *digits == '\t')
            {
                while (*digits == ' ' || *digits == '\t')
                {
                    digits++;
                }

                const char* end = digits;
                while (isdigit((unsigned char)*end))
                {
                    end++;
                }

                if (end > digits)
                {
                    unsigned int value = 0;
                    if (!parse_uint_text(digits, (size_t)(end - digits), &value)
                        || value > (unsigned int)INT_MAX)
                    {
                        return false;
                    }

                    *port = (int)value;
                    return true;
                }
            }
        }

        cursor++;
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
