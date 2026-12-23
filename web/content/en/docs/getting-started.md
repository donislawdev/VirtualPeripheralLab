---
title: Getting started
seoTitle: Getting started - your first failing virtual drive
description: "Download Virtual Peripheral Lab, start it as administrator, run the dying-pendrive scenario against your program and read what happened, in about two minutes."
lead: "From the download to the first run, in about two minutes."
---

## What you need

A computer with Windows 11, 64-bit, administrator rights on it, and a program that saves files - the one you want to test. [Download](/download/) the installer, or an archive that only needs unzipping. On a computer you also use for other things the installer is the safer choice - [here is why](/download/#installer-or-archive).

Creating a device needs administrator rights, because Windows attaches it through its iSCSI initiator service. Start the window or the terminal **as administrator**. Without those rights the tool says so and creates nothing.

A test machine or a virtual machine is the best place for it: every run attaches a real disk to Windows for as long as it lasts, and your program runs with the tool's rights.

## In the window

1. Start `vpl-gui.exe` as administrator. It opens on *Run a scenario*.
2. Choose a scenario. `scenarios/dying-pendrive.yaml` is a good first one: a pendrive that slows down, then refuses writes, then turns read only.
3. Point *Program* at the `.exe` you want to test.
4. Press *Run*. Before anything starts, the window shows the exact command it is about to run, every part on its own, and waits for you.
5. Say yes. The device appears, your program starts, and the log shows what happens as it happens.

When your program ends, the device goes away and the result card says what each fault did and what your program did. *Save report...* writes it as JSON or as JUnit XML. [The window](/docs/the-window/) shows each part.

## From the command line

In a terminal started as administrator:

```
vpl device preview scenarios/dying-pendrive.yaml
vpl device create scenarios/dying-pendrive.yaml
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml
```

The first line shows the device the scenario describes and creates nothing. The second creates it, proves Windows sees it and releases it again. The third does the whole thing: the device, your program, the faults and the report.

`my-app.yaml` is a **launch profile**, a small file of your own that says how to start the program you are testing:

{{< readme-code "## Two minutes with it" 2 >}}

`mountPath` puts the failing device into that folder too, so what your program saves there lands on it. [The launch profile](/docs/launch-profile/) has every field.

## What a run says

The run tells you, line by line on standard error, what it did. This one is from a test machine, shortened where the dots are:

{{< readme-code "## Two minutes with it" 3 >}}

The device's numbers include what Windows itself wrote on the new device. The line about the application's own processes leaves Windows and every other program out, so that is the one that says what your program went through. [What a run reports](/docs/reports/) goes through the rest.

## Next

- Pick another failure from [the scenario library](/scenarios/), or see [every fault](/faults/).
- Write your own with [the scenario format](/docs/scenario-format/).
- Put it into a pipeline with [CI](/docs/ci/).
