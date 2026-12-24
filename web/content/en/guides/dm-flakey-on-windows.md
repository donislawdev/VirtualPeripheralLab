---
title: dm-flakey, dm-delay and LazyFS on Windows
linkTitle: dm-flakey on Windows
seoTitle: "dm-flakey and dm-delay on Windows: what to use instead"
description: "dm-flakey, dm-delay and LazyFS break storage on Linux and do not run on Windows. What does the same for a Windows program, one by one, and what is missing."
lead: "On Linux a disk can be made to fail, slow down or lose writes with tools that have been there for years. None of them can do it to a Windows program. Here is what can, and what it does not do yet."
---

## Feature by feature

[Virtual Peripheral Lab](/) is a free, open source program for Windows 11. It creates a virtual disk, starts your program on it and makes the disk fail as you described in a file.

| On Linux | What it does | On Windows, with this tool |
|---|---|---|
| [dm-flakey](https://docs.kernel.org/admin-guide/device-mapper/dm-flakey.html), `error_writes` | writes fail | [`write-error`](/faults/write-error/), every write or one in N |
| dm-flakey, `error_reads` | reads fail | not yet |
| dm-flakey, `drop_writes` | writes are ignored without an error | the closest is [`unflushed-write-cache`](/faults/unflushed-write-cache/), which loses only what was not flushed |
| dm-flakey, `corrupt_bio_byte` | a chosen byte is changed | [`silent-corruption`](/faults/silent-corruption/), at a place the tool chooses |
| [dm-delay](https://docs.kernel.org/admin-guide/device-mapper/delay.html) | reads, writes and flushes wait | [`latency`](/faults/latency/), the same wait for reads and writes |
| [LazyFS](https://github.com/dsrhaslab/lazyfs) | writes that were not flushed are lost | [`unflushed-write-cache`](/faults/unflushed-write-cache/) |
| `/dev/full` | the disk is always full | [`no-space`](/faults/no-space/), from the start or after a number of bytes |

## What works differently

- **When a fault starts.** dm-flakey switches between good and bad after a number of seconds. Here a fault starts from the first operation, or after a number of bytes written, so it hits the same place in every run even when the computer is slower.
- **What is behind the disk.** dm-flakey and dm-delay sit on top of a disk you already have. Here the disk is a new one, in memory, of up to about 2 GB. Your own disks are never touched.
- **What you get at the end.** The Linux tools break the disk and leave the rest to you. This one also starts your program, counts what the disk did and what your program went through, and ends with [an exit code for CI](/docs/exit-codes/).

## Why not from a Linux machine, or from WSL

The Linux tools work inside the Linux kernel. A Windows program writes through Windows, so its writes never pass them. You can share a broken Linux disk over the network, but then your program talks to a network drive. Windows treats that differently from a disk, and so may your program.

## What Windows has of its own

Application Verifier from Microsoft can make the file calls of one program [fail by chance](https://learn.microsoft.com/windows-hardware/drivers/devtest/application-verifier-tests-within-application-verifier#low-resource-simulation). It needs no virtual disk, and it finds code that never checks for errors. It cannot make a disk slow or full, and it cannot lose a write that looked fine.

## A first run

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

This is a disk that takes the first four megabytes and then refuses one write in five. [Getting started](/docs/getting-started/) goes from the download to the first result, and [the scenario format](/docs/scenario-format/) has every field.

Is something missing that you use on Linux? [Tell us](https://github.com/donislawdev/VirtualPeripheralLab/issues) what you test with it.
