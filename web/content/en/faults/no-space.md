---
title: no-space
codeTitle: true
seoTitle: "Simulate a full disk: test ERROR_DISK_FULL (112)"
description: "Fill a virtual USB drive in the middle of your app's work and see what it does with There is not enough space on the disk, error 112, on NTFS, exFAT or FAT32."
lead: "The volume fills up. From the start it is a stick that was full before your application arrived, and after a threshold it is one that runs out in the middle of saving."
effect: "the volume is full"
messages:
  - from: "ERROR_DISK_FULL · 112 · 0x80070070"
    text: "There is not enough space on the disk."
---

## What your application sees

A write that needs space fails with `ERROR_DISK_FULL` 112 from the file system - the real code, the one a full pendrive gives, measured on NTFS, exFAT and FAT32. The volume stays full until the run ends.

In .NET it arrives as an `IOException` whose `HResult` is `0x80070070` and whose message is the one Windows gives, with the path.

## In a scenario

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: no-space
    with:
      freeBytes: 0
```

- **`freeBytes`** - how much space to leave free. Zero, which is also what you get when you leave the line out, means nothing left. Any other number leaves that much free, rounded up to a whole cluster by the file system.

The fault lives in the file system, so the device needs one: a step on a device with no `fileSystem` is refused. Nothing can follow `no-space` in a timeline, because a full volume takes almost no bytes and a later threshold would never be reached.

## Good to know

- **Zero free does not mean every write fails.** NTFS keeps files of a few hundred bytes inside its own index and accepts them on a full volume.
- **Expect up to about two more megabytes on exFAT.** A file that is open and growing has clusters reserved past its end, and exFAT hands them back when the file is closed. An application writing at that moment can use them before it meets error 112. A volume filled at one instant by any other program behaves the same way.
- **You may see how the space is taken.** The tool puts a hidden system file named `vpl-no-space.ballast` in the root of the volume and holds it open for the rest of the run. It takes space without writing anything into it, and it is deleted when the run ends. An application that lists the root with hidden files included will see it.

## What to check in your application

- Does it say the disk is full, and which disk, rather than an unknown error?
- Does a save that fails half way leave the previous version of the file intact? Writing to a temporary file and replacing the original only once the write has succeeded is what keeps it.
- Does it clean up the partial file it was writing?
- Does it let the user free space or choose another place, and try again?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 112) // ERROR_DISK_FULL
{
    // Keep the original, remove the partial file and say the disk is full.
}
```

## Scenarios that use it

{{< scenarios-using "no-space" >}}
