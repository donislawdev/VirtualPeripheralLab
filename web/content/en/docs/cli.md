---
title: The command line
linkTitle: Command line
seoTitle: vpl command line - run, device preview, device create
description: "Every command of vpl, the Virtual Peripheral Lab command line: run a scenario, preview or create a device, write JUnit XML, and what goes to which channel."
lead: "`vpl.exe` does everything the window does. It speaks English only, so a script reads the same on every machine."
---

## What --help prints

{{< cli-help >}}

## The commands

- **`vpl run <scenario-file>`** - runs a scenario. With `--launch-profile` it creates the device, asks before it starts your program, injects the faults while the program runs and releases the device when the program ends. Without a profile it only reads the scenario and creates nothing.
- **`--launch-profile <path>`** - the [launch profile](/docs/launch-profile/) that names your program.
- **`--allow-launch`** - consent given in advance, for a session where nobody can answer.
- **`--junit <path>`** - also writes the run as a JUnit XML report. `--junit -` sends it to standard output in place of the JSON report.
- **`vpl device preview <scenario-file>`** - the device a scenario describes, as JSON, creating nothing.
- **`vpl device create <scenario-file>`** - creates the device, proves Windows sees it, and releases it again.

A device is created only when a command asks for one: `vpl device create`, or `vpl run` with a launch profile. Previewing and reading a scenario need no administrator rights and change nothing on the machine.

## Channels

The JSON report goes to standard output and everything a person reads goes to standard error, so `vpl run ... > report.json` keeps the two apart. What your program prints appears on standard error with the run log, and never in the report.

## Exit codes

Every ending has its own code. [Exit codes](/docs/exit-codes/) has the table with what each one means.
