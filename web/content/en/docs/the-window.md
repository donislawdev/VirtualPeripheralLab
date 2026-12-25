---
title: The window
seoTitle: The window - run a failing drive scenario without a terminal
description: "vpl-gui.exe: choose a scenario and your program, approve the exact command, watch the run log, stop it any time and save the report as JSON or JUnit XML."
lead: "`vpl-gui.exe` is the same engine as the command line, with a face. Everything it does, the command line does too."
---

## Two screens

{{< not-in "0.4.5" >}}
**Version 0.4.5, the one to download today, has one screen, *Run a scenario*.** *Faults by hand* comes with the next release.
{{< /not-in >}}

At the top you choose what you want to do:

- *Run a scenario* - the tool starts your program and breaks the device as a file says. This page is about that screen, and the window opens on it.
- *Faults by hand* - you open any program yourself and switch faults on and off with a button. [Faults by hand](/docs/faults-by-hand/) shows how.

You can change the screen when no device exists. During a run, or while you hold a device, the other screen waits.

## Run a scenario

The screen asks for four things:

- **Scenario** - the YAML file that describes the device and what goes wrong. The window shows its name and its description as soon as you choose it.
- **Program** - the `.exe` you want to test, or a [launch profile](/docs/launch-profile/) that names it with its arguments and working directory.
- **Folder for the device** - optional. The device then appears in that folder as well as under its drive letter, so a program that saves into a folder of its own lands on the failing device. [Where your application saves](/docs/launch-profile/#where-your-application-saves) says why that matters.
- **Run** - the main action.

The window warns before the run when the device would have no file system, or no letter and no folder, because a program looking for a place to save would not find it.

## Approve the command

Before anything is created, the window shows the exact command it is about to run and waits. The program, its working directory and the folder for the device are each shown as written, with hidden characters shown and as bytes, so a name that only looks right cannot slip through.

{{< screen name="consent.png" alt="The consent screen of Virtual Peripheral Lab, titled Start this program? It says nothing has been created yet, and shows the program, its working directory and the folder the device will also appear in, each one as written, with hidden characters shown and as bytes, then two buttons - Start the program and Do not start." >}}

*Do not start* ends the run with nothing created.

## Watch the run

While the run lasts, the window shows the run log and, under it, what your program prints. *Stop* ends your program, together with any processes it started, and releases the device.

## Read the result

When your program ends, the device goes away and the result card says what happened: the exit code, what each fault did, what your program did on the device, the drive letter it had, and the verdict for each rule with its reason.

{{< screen name="run-result.png" alt="The Virtual Peripheral Lab window after a run of the dying-pendrive scenario. The result card is headed Not judged, a rule had nothing to judge with, and shows exit code 11, three faults requested and three injected, what each fault did - delayed operations, refused writes, the medium held read only - the application's own exit code, what the application's own processes did, the device's drive letter, and the first rules marked blocked, each with its reason." >}}

*Save report...* writes the run as JSON or as JUnit XML, the same reports the command line writes. [What a run reports](/docs/reports/) explains both.

## Language and start options

- `--language=pl` - the window in Polish. English is the default, whatever language Windows is in. Fault names and scenario fields stay English in every language, because they travel inside scenario files.
- `--scenario=<path>` - opens with that scenario already loaded.
- `--screen=manual` - opens on *Faults by hand*. The next release has it, together with that screen.
