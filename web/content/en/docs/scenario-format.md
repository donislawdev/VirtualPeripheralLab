---
title: The scenario format
linkTitle: Write a scenario
seoTitle: Write a scenario - a storage failure as a YAML file
description: "A scenario is a YAML file with three parts: what the device is, what goes wrong and when. Every field, what each one does and what a scenario can never contain."
lead: "A scenario is a YAML file with three parts: what the device is, what goes wrong, and when. A tester writes it once, and anyone can run it again - against the next build, on another machine, in CI."
---

## A whole scenario

This is `scenarios/dying-pendrive.yaml` from the library, as it is in the repository:

{{< scenario-file "dying-pendrive.yaml" >}}

`scenarioSchema: 1` says which version of the format the file is written in. A program that only knows an older version refuses a newer file with exit code `6` rather than misreading it.

## The device

| Field | What it is |
|---|---|
| `sizeBytes` | How many bytes the device holds. The device keeps them in memory, so it can be at most about 2 GB |
| `sectorSize` | `512`, `512e` or `4Kn` |
| `fileSystem` | `exFAT`, `NTFS`, `FAT32`, `FAT16`, `FAT12`, or `RAW` for none |
| `removable` | `true` for a USB stick or a memory card, `false` for a fixed disk |
| `driveLetter` | `auto`, `none` or a letter |
| `volumeLabel` | The name Windows shows for the volume |
| `declaredSizeBytes` | Makes the device report a size other than the one it holds - more, like a fake high-capacity stick, or less |

A device with no file system, or with no letter and no folder, is one a program looking for a place to save would not find. The window and the command line both warn about it before a run.

## The timeline

The timeline is a list of steps, in order. Each one says when it starts and which fault it applies:

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

- **`on`** - `{ start: true }` for a fault from the first operation, or `{ bytesWritten: N }` for one that starts once the device has taken N bytes.
- **`apply`** - the name of a [fault](/faults/).
- **`with`** - the fault's own settings, such as `delayMs` for `latency` or `freeBytes` for `no-space`. Each fault's page lists them.
- **`modifiers`** - `frequency: { oneIn: N }` makes the fault hit one operation in N rather than every one.

Nothing can follow `write-protect`, `no-space` or `abrupt-disconnect`, because a medium that takes no more bytes would never reach a later threshold. A scenario with no steps at all is a healthy device, a baseline to compare a failing run against.

## The meta block

- **`name`** - how the scenario is referred to everywhere else.
- **`description`** - which real problem it reproduces. It is what makes a scenario worth keeping once its author has moved on.
- **`seed`** - a whole number, required even where nothing is random, so that nothing random in a scenario is ever unrepeatable.

## What a scenario can never contain

A scenario cannot name a program, its arguments, a working directory or a folder on your machine. A file that tries is refused before anything is created. So a scenario from a stranger can describe a failure, and can never run anything. What starts your program is a [launch profile](/docs/launch-profile/), a file of your own that the tool never looks for by itself.

A file is also refused before it is read when it is too large or uses a YAML construct a scenario may not contain, with exit code `22`.

## When a file is refused

| Exit code | What went wrong |
|---|---|
| `3` | The file is malformed: bad syntax, a field in the wrong place, an unknown fault name |
| `4` | The file is well formed, but what it asks for cannot be carried out |
| `6` | The file comes from a newer version of the format than this program understands |
| `22` | The file was refused before being read |

The message names the field and says what to write instead. `vpl device preview <file>` reads a scenario and shows its device without creating anything, so it is the quickest way to check a file you are writing.

## The format can still change

Until the format is declared stable, a new version may change it in a way that breaks existing files. Every such change is listed in the [changelog](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md), and it raises `scenarioSchema`, so an old program refuses a newer file rather than misreading it.
