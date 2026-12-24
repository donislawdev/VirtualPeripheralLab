---
title: Simulate a full disk on Windows
linkTitle: A full disk
seoTitle: How to simulate a full disk on Windows
description: "Test what your program does when the disk is full, without filling your own: a small virtual disk, a disk quota, or a virtual USB drive that fills mid-save."
lead: "Do not fill your own disk to find out. Everything else on the computer would run out of space together with your program. There are three better ways."
---

## What your program should get

On a full disk Windows answers a write with error 112, `ERROR_DISK_FULL`: *There is not enough space on the disk.* C# passes it on as an `IOException`, Python as `[Errno 28] No space left on device` and Node.js as `ENOSPC`. [Disk errors in your code](/guides/disk-errors-in-code/) compares them.

All three ways below give this real error, so your program needs no changes for the test.

## A small virtual disk

Windows has everything this needs:

1. Open Disk Management as administrator, choose *Action*, then *Create VHD*. Make it small: 64 MB is enough, and [3 MB is the least Windows accepts](https://learn.microsoft.com/windows-server/storage/disk-management/manage-virtual-hard-disks).
2. Initialize the new disk, create a volume on it and give it a letter, for example `V:`.
3. Look in Explorer how much is free, and take most of it with one big file. This makes a file of 50 MB, in a terminal opened as administrator:

```
fsutil file createnew V:\filler.bin 50000000
```

This is all you need when the disk should be full, or nearly full, from the start. Two things are harder. To make the space run out in the middle of a save, you have to work out how much to leave. And the disk stays on your computer until you detach it and delete its file.

## A disk quota

On an NTFS disk an administrator can limit how much one user may store. A user over the limit gets `ERROR_DISK_FULL`, [the same error as on a full disk](https://learn.microsoft.com/windows/win32/fileio/user-level-administration-of-disk-quotas).

The limit belongs to the user and not to your program, so it also stops everything else that user saves on that disk. Use a separate account, or a separate disk.

## A drive that fills up in the middle of a save

A save that fails half way is the one that destroys files. [Virtual Peripheral Lab](/) gives Windows 11 a [virtual pendrive](/guides/virtual-usb-drive/), starts your program and fills that pendrive up at the moment you choose. The scenario [`no-space-after-1mb`](/scenarios/no-space-after-1mb/) does it after the first megabyte:

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: no-space
    with:
      freeBytes: 0
```

Run it in a terminal opened as administrator. `my-app.yaml` is [a short file that names your program](/docs/launch-profile/):

```
vpl run scenarios/no-space-after-1mb.yaml --launch-profile my-app.yaml
```

The space runs out at the same point in every run, and the pendrive is gone when the run ends. With `start: true` in place of `bytesWritten`, the drive is full before your program starts.

## Surprises on a full disk

- **Some writes still succeed.** NTFS keeps files of a few hundred bytes in its own index, so a tiny file can be saved on a disk with no free space. A test that saves one short line proves nothing.
- **exFAT can take up to about two more megabytes.** It reserves space for a file that is growing, and gives it back only when the file is closed.
- **Windows has no `/dev/full`.** On Linux [every write to that file fails](https://man7.org/linux/man-pages/man4/full.4.html) as on a full disk. It shows how a program reacts to the error, not what it leaves on the disk.

## What to look for

- Is the previous version of the file still there, and does it open?
- Is the unfinished file gone, or is it left looking like a good one?
- Does the message say that the disk is full, and which one?
- After making space, can the user try again without losing the work?

[`no-space`](/faults/no-space/) has every setting, and an example of handling the error in C#.
