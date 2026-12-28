/*++

Copyright (c) Microsoft Corporation.  All rights reserved.

    THIS CODE AND INFORMATION IS PROVIDED "AS IS" WITHOUT WARRANTY OF ANY
    KIND, EITHER EXPRESSED OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
    IMPLIED WARRANTIES OF MERCHANTABILITY AND/OR FITNESS FOR A PARTICULAR
    PURPOSE.

ModuleName:

    public.h

Abstract:

    Contains definitions used both by driver and application


--*/

#pragma once

//
// Service GUID and name for the service published by our bth server device
//

/* c07508f2-b970-43ca-b5dd-cc4f2391bef4 */
DEFINE_GUID(BTHECHOSAMPLE_SVC_GUID, 0xc07508f2, 0xb970, 0x43ca, 0xb5, 0xdd, 0xcc, 0x4f, 0x23, 0x91, 0xbe, 0xf4);
extern __declspec(selectany) const PWSTR BthEchoSampleSvcName = L"BthEchoSampleSrv";

//
// Device interface exposed by our bth client device
//

/* fc71b33d-d528-4763-a86c-78777c7bcd7b */
DEFINE_GUID(BTHECHOSAMPLE_DEVICE_INTERFACE, 0xfc71b33d, 0xd528, 0x4763, 0xa8, 0x6c, 0x78, 0x77, 0x7c, 0x7b, 0xcd, 0x7b);

//
// Zhangwai AirPods AAP profile driver (ZwAap.sys)
//
// Apple's private Accessory Protocol runs over a classic L2CAP channel on
// PSM 0x1001 exposed by every AirPods "AAP Server" devnode, whose hardware ID
// starts with BTHENUM\{74ec2172-0bad-4d01-8f77-997b2be0722a}.  The driver
// binds to that devnode (no Bluetooth adapter takeover) and exposes one
// device interface per paired AirPods.  User mode performs blocking
// CreateFile to open the AAP L2CAP channel, ReadFile to receive AAP frames
// and WriteFile to send them.  Closing the handle closes the L2CAP channel.
//

/* 8f1a6c2e-4b7d-4c3a-9e5b-2a1f7c9d3e40 */
DEFINE_GUID(ZW_AAP_DEVICE_INTERFACE, 0x8f1a6c2e, 0x4b7d, 0x4c3a, 0x9e, 0x5b, 0x2a, 0x1f, 0x7c, 0x9d, 0x3e, 0x40);

#define ZW_AAP_PSM                  0x1001
#define ZW_AAP_L2CAP_MTU            1024
#define ZW_AAP_DRIVER_VERSION       0x00010000

#define ZW_AAP_IOCTL_GET_INFO \
    CTL_CODE(FILE_DEVICE_UNKNOWN, 0x800, METHOD_BUFFERED, FILE_ANY_ACCESS)

typedef struct _ZW_AAP_DEVICE_INFO
{
    ULONG       Size;
    ULONG       Version;
    ULONGLONG   RemoteAddress;
    ULONGLONG   LocalAddress;
    ULONG       Psm;
    ULONG       LocalFeatures;
    ULONG       ChannelOpen;
    ULONG       Reserved;
} ZW_AAP_DEVICE_INFO, *PZW_AAP_DEVICE_INFO;


