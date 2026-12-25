---
title: write-error
codeTitle: true
seoTitle: "Simulate a failing write: ERROR_IO_DEVICE (1117)"
description: "Make a virtual USB drive refuse writes and see what your app does with an I/O device error, 1117 - every write or one in N, from the start or after a threshold."
lead: "The device refuses writes: every one, or one in N. It is the pendrive on its way out, which still takes some of what it is given."
effect: "writes are refused"
messages:
  - from: "ERROR_IO_DEVICE · 1117 · 0x8007045D"
    text: "The request could not be performed because of an I/O device error."
---

## What your application sees

A write the device refuses reaches your application as `ERROR_IO_DEVICE` 1117. Windows builds that code out of the device's failure on its way up, so whatever the device says, the application gets this one.

Now and then Windows answers one of the failed writes with `ERROR_FILE_INVALID` 1006 instead, "The volume for a file has been externally altered so that the opened file is no longer valid", and the next one with 1117 again. Measured on a test machine with a removable exFAT device that refuses every write: 4 runs in 24. An application that recognises only 1117 misses that one, so treat any failed write as a save that did not happen.

In .NET it arrives as an `IOException` whose `HResult` is `0x8007045D` and whose message is the one Windows gives, with the path.

## In a scenario

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

- **`frequency: { oneIn: N }`** - refuse one write in N. Without it, every write is refused.

A threshold such as `bytesWritten` counts the bytes the medium accepted, not the bytes your application wrote. The file system writes more than the application asks for - its own records, for every file - so the switch comes a little earlier than the application's own count, and the report says at how many bytes it really happened.

## A refused write may never reach your application

Windows retries a refused write, and with `frequency: { oneIn: 5 }` the retry almost always lands on a write the device accepts. Measured on a test machine: 68 refused writes, and the application saw no error at all. One in two let 3 errors through, every write 51.

That is why the report counts what the device refused apart from what your application's own processes failed on. A run where the two differ asked your application a smaller question than the scenario suggests. To be sure the error reaches it, refuse every write.

## A save that looks fine and is not

On a fixed disk Windows takes the data, tells your application that the write is done and sends it to the device a moment later. When the device refuses it then, nobody tells your application. Measured on a fixed NTFS device with `robocopy`: it reported 54 files it could not copy, and did not know about 6 more.

A program finds out only if it asks: `FlushFileBuffers`, or `FileStream.Flush(true)` in .NET, comes back with 1117. The screen [Faults by hand](/docs/faults-by-hand/) names the files a program believes are saved and are not.

**NTFS can come out of this damaged.** When the refused write was one of its own records, the harm may show only later. After such a device worked again and was then pulled out, in one test nearly every file on it was gone, and in another Windows could not open the drive at all, with `ERROR_FILE_CORRUPT` 1392. A real failing disk does the same.

## What to check in your application

- Does it report that the save failed, rather than saying it is done?
- Does a failed save leave the previous version of the file intact?
- Does it retry a few times and then stop, or loop on the same write for ever?
- Does the user's work survive - still open, or saved somewhere else?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 1117) // ERROR_IO_DEVICE
{
    // The device failed: keep the work and say the save did not happen.
}
```

## Scenarios that use it

{{< scenarios-using "write-error" >}}
