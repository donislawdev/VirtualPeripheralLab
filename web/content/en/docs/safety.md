---
title: How it keeps your machine safe
linkTitle: Safety
seoTitle: How Virtual Peripheral Lab keeps your real disks safe
description: "Why the tool never touches your own disks, why a scenario can never run anything, what it asks before your program starts and what an EDR will see."
lead: "A tool that attaches disks to Windows and starts programs with administrator rights has to be careful about everything else. These are the rules it keeps, and how to check them."
---

## Your disks are never the target

The faults, the formatting and every write go only to the device the same run created. Before it acts on a disk, the tool checks that the disk is that device, by its serial number, read through the same handle it is about to act through, and anything else is refused with exit code `20` - a rule, not a warning.

The device's bytes live in the tool's memory. Nothing is written to your disks except the reports you ask for, and the folder a launch profile names for the device, which a run creates only if it is missing and then removes again.

## A scenario cannot run anything

A scenario cannot name a program, its arguments, a working directory or a folder on your machine. A file that tries is refused before anything is created. So a scenario from a stranger can describe a failure, and can never run anything.

What starts your program is a [launch profile](/docs/launch-profile/): a file of your own, which the tool never looks for by itself. You name it every time.

## Nothing starts without a yes

Before your program starts, the window shows the exact command it is about to run, every part on its own, with hidden characters shown and as bytes, and waits. In a terminal it asks, and anything but yes refuses. In a session with nobody to answer, a run that would start a program ends with exit code `21`, unless `--allow-launch` gave the consent in advance.

## Nothing from the internet

No telemetry, no update check, no crash reporting, no account. The only socket the tool opens is the iSCSI target of the device, on `127.0.0.1`, for the length of a run.

## A run never claims more than it did

A fault that never fired, a rule that could not judge, a device that stayed attached - each one is named on screen and in the report. A report that says something your application did not do is the worst bug this tool can have, and the [issue tracker](https://github.com/donislawdev/VirtualPeripheralLab/issues) is the place for it.

## Antivirus and EDR

The tool does things security software watches for: it starts a service, adds a disk to the system, opens a port on `127.0.0.1`, starts a program with administrator rights and watches the file operations that program makes through a kernel event session. An EDR that flags some of this is doing its job.

What it does **not** do, so you can check the claim: it injects nothing into any process, installs no driver, packs or obfuscates nothing, leaves none of its own processes running after a run and opens no connection to another machine. It is open source under GPL-3.0, and you can [build both programs yourself](/download/#build-it-from-source).

If your policy needs an exclusion, exclude the two programs by file rather than a folder. On a test machine or a CI agent - which is where this tool belongs - that is usually all it takes.

## Reporting a security problem

Security problems go through the [security policy](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/SECURITY.md) of the repository rather than the issue tracker.
