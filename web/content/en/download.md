---
title: Download Virtual Peripheral Lab
linkTitle: Download
seoTitle: Download Virtual Peripheral Lab for Windows 11
description: "Download Virtual Peripheral Lab for Windows 11: the window and the command line in one archive, or the command line alone for a CI agent. Nothing to install."
lead: "Take the archive from the [releases page](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest), unzip it and run. There is nothing to install, and both programs carry their own .NET runtime."
---

## The files

{{< release-files >}}

The `scenarios` folder of the repository is the library of ready scenarios, and the archive carries it too.

## What you need

- **Windows 11, 64-bit.** That is where everything on this site was measured. Windows 10 and Windows Server have not been tried yet, and a report from either is welcome.
- **Administrator rights to create a device.** Windows attaches the device through its iSCSI initiator service, and only an administrator may start that service and add a disk. Start the window or the terminal as administrator. Without those rights the tool says so and creates nothing. Previewing and reading a scenario need no rights at all.
- **The Windows iSCSI initiator**, which is part of Windows. The tool starts its service when it is not running.
- **Memory for the device.** The device keeps its bytes in memory, so a 64 MB scenario needs about 64 MB more while it runs.

The tool keeps no settings of its own and writes no files except the reports you ask for.

## Windows SmartScreen

Both programs carry an Authenticode signature, so Windows names the publisher rather than an unknown one. SmartScreen can still warn about a brand new build until enough people have run it. That reputation is earned over downloads, and a signature does not buy it outright.

## Check what you downloaded

Every release publishes a `SHA256SUMS` file beside the archives. In the folder you downloaded into, in PowerShell:

{{< readme-code "### Check what you downloaded" 1 >}}

Each line matches a whole entry - the digest and the file name written against it - rather than looking for the digest anywhere in the file. A sums file listing your digest under another name would otherwise pass.

## Build it from source

With the .NET 10 SDK, version 10.0.405 or a later release in the 10.0.400 band, on Windows:

{{< readme-code "## Building from source" 1 >}}

The test suite creates no device: it refuses any command line that would make one. Creating a device is for `vpl device create` and `vpl run --launch-profile`, run by you - preferably in a virtual machine, because each run attaches a real disk to Windows for as long as it lasts.

## Next

[Getting started](/docs/getting-started/) takes you from the download to the first run.
