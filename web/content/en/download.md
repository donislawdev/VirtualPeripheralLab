---
title: Download Virtual Peripheral Lab
linkTitle: Download
seoTitle: Download Virtual Peripheral Lab for Windows 11
description: "Download Virtual Peripheral Lab for Windows 11: an installer, the window and the command line in one archive, or the command line alone for a CI agent."
lead: "Take the installer or an archive from the [releases page](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest). An archive needs no installing - unzip it and run - and both programs carry their own .NET runtime."
---

## The files

{{< release-files >}}

The `scenarios` folder of the repository is the library of ready scenarios, and every file above carries it too.

## Installer or archive

The installer puts both programs and the scenario library into `Program Files\Virtual Peripheral Lab` for every account on the machine, adds a Start menu entry for the window and puts `vpl` on the machine's PATH, so it answers in a new terminal. Uninstalling removes all of it, and the reports you saved stay where you saved them. The Start menu entry opens the window without administrator rights - choose *Run as administrator* from its menu to create a device.

An archive unzips to a folder you run from. Keep the folder together: the window loads five WPF libraries from beside itself and does not start without them.

**Keep the tool in a folder that only an administrator can change.** You start it as administrator to create a device, and like most programs it trusts what lies beside it: a library added to its folder, or one of the programs swapped for another, would run as administrator too. The installer uses `Program Files`, which is such a folder. An archive unzipped into Downloads or onto the desktop is not protected that way, because any program of your account could do it there.

**Close the window and every `vpl` before you upgrade.** The installer closes nothing that is running, and a copy left running can stop with an error partway through a run, leaving its device attached.

## What you need

- **Windows 11, 64-bit.** That is where most of what this site says was measured. It worked on Windows Server 2025 in our tests too. Windows 10 and older servers have not been tried yet, and a report from them is welcome.
- **Administrator rights to create a device.** Windows attaches the device through its iSCSI initiator service, and only an administrator may start that service and add a disk. Start the window or the terminal as administrator. Without those rights the tool says so and creates nothing. Previewing and reading a scenario need no rights at all.
- **The Windows iSCSI initiator**, which is part of Windows. The tool starts its service when it is not running.
- **Memory for the device.** The device keeps its bytes in memory, so a 64 MB scenario needs about 64 MB more while it runs.

The tool keeps no settings of its own and writes no files except the reports you ask for.

## Windows SmartScreen

Both programs and the installer carry an Authenticode signature with a timestamp, so Windows names the publisher rather than an unknown one. SmartScreen can still warn about a brand new build until enough people have run it. That reputation is earned over downloads, and a signature does not buy it outright.

## Check what you downloaded

Every release publishes a `SHA256SUMS` file, and beside each file a bill of materials naming everything inside it that somebody else wrote, with a signed attestation of that document. In the folder you downloaded into, in PowerShell, run the lines for the files you downloaded:

{{< readme-code "### Check what you downloaded" 1 >}}

The first three lines match a whole entry - the digest and the file name written against it - rather than looking for the digest anywhere in the file. A sums file listing your digest under another name would otherwise pass. The last three need the [GitHub CLI](https://cli.github.com/) and check the attestation against the `.sigstore.json` file beside each download. Keep `--predicate-type` in them: without it the tools look for a different kind of attestation and report none.

## Build it from source

With the .NET 10 SDK, version 10.0.405 or a later release in the 10.0.400 band, on Windows:

{{< readme-code "## Building from source" 1 >}}

The test suite creates no device: it refuses any command line that would make one. Creating a device is for `vpl device create` and `vpl run --launch-profile`, run by you - preferably in a virtual machine, because each run attaches a real disk to Windows for as long as it lasts.

## Next

[Getting started](/docs/getting-started/) takes you from the download to the first run.
