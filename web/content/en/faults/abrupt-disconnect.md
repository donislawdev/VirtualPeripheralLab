---
title: abrupt-disconnect
codeTitle: true
notIn: "0.4.5"
seoTitle: "Test an app when its USB drive is unplugged: errors 1117, 3"
description: "Pull a virtual USB drive out while your app is writing to it. See how it handles errors 1117 and 3, which files are gone afterwards, and whether it says so."
lead: "The drive is pulled out while your application is still writing. On the write that crosses the threshold the device is gone, and a moment later Windows removes the disk together with its drive letter."
effect: "the device disappears in the middle of a write"
messages:
  - from: "ERROR_IO_DEVICE · 1117 · 0x8007045D"
    text: "The request could not be performed because of an I/O device error."
  - from: "ERROR_PATH_NOT_FOUND · 3 · 0x80070003"
    text: "The system cannot find the path specified."
---

## What your application sees

Not one error but a few, one after another, because Windows needs up to about two seconds to take the disk away:

| When | What the application does | What it gets |
|---|---|---|
| In the first moments | writes, reads, flushes or creates a file | `ERROR_IO_DEVICE` 1117 or `ERROR_NO_SUCH_DEVICE` 433 |
| Around the moment the disk goes | opens a file that is there | 1117 or 433, and the call itself can take about two seconds |
| Afterwards | uses a file it still holds open | `ERROR_FILE_INVALID` 1006 |
| Afterwards | uses any path on the drive | `ERROR_PATH_NOT_FOUND` 3 |

In .NET all of them arrive as an `IOException`, and the last one as its subclass `DirectoryNotFoundException`. An application that handles only the first code meets the others a second later. Now and then a neighbouring code comes instead, such as `ERROR_DEV_NOT_EXIST` 55, `ERROR_NOT_READY` 21 or `ERROR_MEDIA_CHANGED` 1110, so treat every error from a drive that is gone the same way.

## In a scenario

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: abrupt-disconnect
```

To pull the drive out with a button and plug it back in, use [Faults by hand](/docs/faults-by-hand/).

`abrupt-disconnect` has no settings of its own. Nothing can follow it in a timeline, because there is no device left to do anything to.

## What the run checks afterwards

When your application has ended, the run plugs the device in again for a moment and looks which of the files your application wrote are there. A file that is gone is named in the log, in the window and in the JSON report.

The rule `data-integrity` is broken when such a file is gone, no error told your application so, and it still ended with code 0.

**The content of the files is not compared.** A file that is there may still be shorter than it should be, or empty. That is why the rule says it could not judge, and not that it was kept, when no file is missing.

## Good to know

- **Windows formats the device first, and that counts.** `bytesWritten` counts every byte the device took. On a 64 MB device formatting takes about 55 KB on exFAT, a few megabytes on FAT32 and about 9 MB on NTFS. With a lower threshold the device is gone before your application starts.
- **A fixed NTFS disk can lose the most.** Windows keeps writes to such a disk in memory and sends them later. With `removable: false` and NTFS, one measured run lost all 34 files the application had written and closed without an error. On a removable exFAT drive the closed files were still there. A fixed exFAT disk loses files too: on Windows Server 2025 one closed 15 seconds before the disk went was gone.
- **The file being written at that moment comes back cut short or empty.** That is what a pulled out drive really leaves behind.
- **This is not `pulled-out-too-early`.** In that scenario the application finishes its work without an error, and what it never flushed is lost afterwards. Here the drive goes while it works. [`unflushed-write-cache`](/faults/unflushed-write-cache/) is the fault behind the other one.

## What to check in your application

- Does it say that the drive is gone, rather than show a number or nothing at all?
- Does it stop, or does it go through the remaining files one by one and fail on each?
- Does its window keep answering during the call that takes two seconds?
- Can the user plug the drive in again and carry on, without starting the application anew?
- Does it avoid calling a save finished that it could not finish?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) is 1117 or 433 or 1006 or 55 or 21 or 3)
{
    // The drive is gone. Stop, keep what is still in memory and ask for the drive.
}
```

## Scenarios that use it

{{< scenarios-using "abrupt-disconnect" >}}
