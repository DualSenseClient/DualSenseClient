#ifndef DUAL_SENSE_USBIP_ATTACH_H
#define DUAL_SENSE_USBIP_ATTACH_H

#include <stdbool.h>
#include <stddef.h>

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

#endif
