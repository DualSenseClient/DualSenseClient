#ifndef DUAL_SENSE_USBIP_ATTACH_H
#define DUAL_SENSE_USBIP_ATTACH_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

bool usbip_host_valid(const char* host);
bool usbip_busid_valid(const char* busid);
bool usbip_port_valid(unsigned int port);
bool usbip_parse_attach_port(const char* output, int* port);

enum usbip_port_lookup
{
    USBIP_PORT_NOT_FOUND = 0,
    USBIP_PORT_FOUND,
    USBIP_PORT_AMBIGUOUS,
    USBIP_PORT_BUSY
};

enum usbip_port_lookup usbip_find_port(const char* output, const char* host,
                                       unsigned int port, const char* busid,
                                       int* vhci_port);

#define USBIP_TIMEOUT_DEFAULT_MS 20000
#define USBIP_TIMEOUT_MIN_MS 100
#define USBIP_TIMEOUT_MAX_MS 25000

int usbip_clamp_timeout_ms(long requested);

int64_t usbip_deadline_ms_from_now(int timeout_ms);

int usbip_ensure_vhci(const char* sysfs_root, int64_t deadline_ms,
                      char* error, size_t error_size);

int usbip_attach_device(const char* sysfs_root, int64_t deadline_ms, const char* host,
                        unsigned int port, const char* busid, int* vhci_port,
                        bool* port_known, char* error, size_t error_size);

int usbip_detach_device(const char* host, unsigned int port, const char* busid,
                        int64_t deadline_ms, char* error, size_t error_size);

#endif
