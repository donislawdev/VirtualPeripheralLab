---
title: Create a virtual USB drive on Windows 11
linkTitle: A virtual USB drive
seoTitle: Create a virtual USB drive on Windows 11 for testing
description: "Get a removable drive on Windows 11 without a USB stick: what a VHD can and cannot do, and a virtual pendrive that can also slow down, fill up and fail."
lead: "You need a USB drive for a test and have none at hand, or you want the same one on every computer. Windows can make a virtual disk by itself, but not a removable one."
---

## What Windows can do by itself

Disk Management creates a virtual hard disk, a VHD: *Action*, then *Create VHD*. It is one file on your disk that Windows shows as a drive with a letter of its own. [Microsoft describes the steps](https://learn.microsoft.com/windows-server/storage/disk-management/manage-virtual-hard-disks).

**Windows treats it as a fixed disk, not a removable one.** We measured that on Windows 11. A program that only needs another drive letter will not mind. A program that looks for removable drives, or treats them differently, will not see a USB drive there.

Some programs that open disk images can show one as removable. OSFMount, for example, has an option *Mount as removable media*. What you get is a healthy drive.

## A virtual pendrive

[Virtual Peripheral Lab](/) is a free, open source program that gives Windows 11 a virtual pendrive for as long as your program runs. It has a file system and a drive letter, and Windows calls it removable everywhere we asked: in `Get-Volume`, in `DriveInfo.DriveType` in .NET, in `Win32_DiskDrive` and in `Win32_LogicalDisk`.

A short file describes the device. This one is a 64 MB pendrive with nothing wrong with it:

```yaml
device:
  sizeBytes: 67108864
  sectorSize: 512
  fileSystem: exFAT
  removable: true
  driveLetter: auto
```

It is part of [`plain-pendrive`](/scenarios/plain-pendrive/), a scenario that comes with the program. To run it, open a terminal as administrator:

```
vpl run scenarios/plain-pendrive.yaml --launch-profile my-app.yaml
```

`my-app.yaml` says which program to start, and [the launch profile](/docs/launch-profile/) shows how to write one. The same can be done in a window, without a terminal: [Getting started](/docs/getting-started/) goes through both.

`fileSystem` can also be `FAT32` or `NTFS`, and `removable: false` makes a fixed disk.

## What it is not

- **It is not a USB device.** Windows connects it as a disk over iSCSI, inside your own computer. A program that saves files cannot tell, but a program that looks for USB hardware, by its vendor and product number for example, will not find it.
- **It is there only while your program runs.** You cannot plug it in and click around by hand yet.
- **It lives in memory**, so it can have at most about 2 GB, and what was on it is gone when the run ends.
- **It needs administrator rights**, because it adds a disk to Windows.

## Now make it fail

A healthy virtual drive is the start. The same pendrive can also be one of the bad ones:

- [a slow one](/guides/slow-usb-drive/),
- [a full one](/guides/full-disk/),
- [one with its lock switch on](/scenarios/locked-memory-card/),
- [one that refuses writes](/faults/write-error/),
- [one that is pulled out in the middle of a save](/guides/usb-drive-pulled-out/).
