---
title: What happens if you unplug a USB drive while writing
linkTitle: A drive pulled out mid-save
seoTitle: What happens if you unplug a USB drive while writing
description: "The file being written comes back cut short or empty. When files saved earlier are lost too, what a program sees at that moment, and how to test yours."
lead: "The file being written at that moment comes back cut short or empty. Files saved before it are usually still there on a pendrive, and can all be lost on a drive that Windows treats as a fixed disk."
---

## What is lost

We measured it on Windows 11, with a virtual drive that disappears while a program saves one file after another. The file being written at that moment came back cut short or empty. These are the files the program had already closed, without an error:

| The drive | Files closed before |
|---|---|
| removable, exFAT or FAT32 | all there |
| removable, NTFS | at most the last one lost |
| fixed, NTFS | all lost, 34 of 34 |

What decided was whether Windows saw a removable drive or a fixed one. It kept the files for the fixed drive in memory, to write them later, and they went with the drive. Waiting a moment does not always help: on Windows Server 2025, with a fixed exFAT drive, a file closed 15 seconds earlier was gone too.

**So when is *Safely Remove Hardware* needed?** For external drives Windows has [two policies](https://learn.microsoft.com/windows/client-management/client-tools/change-default-removal-policy-external-storage-media). With *Quick removal*, the default since Windows 10 version 1809, Microsoft says you can do without it. With *Better performance* you risk losing data. In both cases wait until the save is over.

## What a program sees

Windows takes up to about two seconds to notice that the drive has gone, and the errors change on the way. First come errors about the device, most often 1117 or 433. Then the path itself stops existing, which is error 3, *The system cannot find the path specified*. One call in between can take those two seconds, and a window that waits for it freezes.

A program that handles only the first error meets the second one a moment later. [`abrupt-disconnect`](/faults/abrupt-disconnect/) lists them all.

## How to test your program

**By hand.** Start a save and pull the drive out. It is the real thing and costs nothing, but every try hits a different moment, and somebody has to be there to do it.

**With a virtual drive, the same way every time.** [Virtual Peripheral Lab](/) gives Windows 11 a [virtual pendrive](/guides/virtual-usb-drive/), starts your program and takes the pendrive away on the write you choose. The moment is the same in every run. When your program ends, it plugs the pendrive in again and names the files that are missing.

{{< not-in "0.4.5" >}}
**Taking the drive away is not in version 0.4.5**, the one to download today. It comes with the next release.
{{< /not-in >}}

The scenario [`pulled-out-mid-write`](/scenarios/pulled-out-mid-write/) takes the drive away after the first megabyte:

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: abrupt-disconnect
```

**With a virtual drive and a button.** The same drive can be pulled out by hand while you use your program, and plugged back in: [Faults by hand](/docs/faults-by-hand/).

## What a program can do about it

- **Do not write over the only copy.** Write to a new file next to the old one and swap them at the end. Then the old version is there when the save is cut off. [How to do it](/guides/saved-file-on-disk/#a-save-that-survives) is a guide of its own.
- **Stop at the first error.** The rest of the files on that drive will fail too, one by one.
- **Keep the work in memory**, say that the drive is gone, and let the user plug it in and save again.
- **Never wait for the drive in the part of the program that draws the window.**
