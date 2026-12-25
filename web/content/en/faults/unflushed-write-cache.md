---
title: unflushed-write-cache
codeTitle: true
seoTitle: Test data loss from writes that were never flushed
description: "A virtual USB drive that caches every write and loses what was not flushed when it goes away. Find the save your app reports before it is on the medium."
lead: "The device acknowledges every write and keeps it in a cache. Whatever nobody asked to flush is lost when the device goes away at the end of the run - as if the pendrive was pulled out right after your application finished."
effect: "writes stay in a cache that is lost unless flushed"
---

## What your application sees

Nothing, while it runs. Every write succeeds, every read returns what was written. The loss happens after: when the device goes away, whatever was still in the cache never reaches the medium.

A flush request commits the cache to the medium. In Windows that is `FlushFileBuffers`, and in .NET `FileStream.Flush(true)`. A save that ends without one has said *done* about bytes that were only in a cache.

## Where the loss shows

In what the run says, not on the screen of your application. The rule `unflushed-completion` is broken when your program ended normally and left files it had written and not flushed, and it names them. In the report, `bytesWrittenAfterLastFlush` says how much of each file that was, `faultUnflushedBytes` how many acknowledged bytes never reached the medium, and `faultFlushRequests` how many flushes the device received.

{{< not-in "0.4.5" >}}
**The rule `data-integrity`, described next, is not in version 0.4.5**, the one to download today. It comes with the next release. On some builds of Windows 11, version 0.4.5 also cannot see your program's files, and then it says that `unflushed-completion` could not be judged.
{{< /not-in >}}

The rule `data-integrity` says what it cost: which files are gone once the device is plugged in again, which are there in an older version, and which lost part of their content.

**A save through a temporary file can lose the rename.** On exFAT and FAT32 a program can write a temporary file, flush it, rename it over the old one, and still leave the device without the new file under its name. The rename is the file system's own record, and nobody flushed that. `unflushed-completion` is kept in such a run, because every file was flushed, and `data-integrity` is broken.

**Use a removable device with exFAT or FAT32.** With NTFS, or on a fixed device it is encrypting, Windows sends flushes of its own, so the data your application left unflushed may be safe anyway, and the rule says that instead of judging.

**On Windows Server 2025 use a fixed device.** There Windows asks a removable device to store every write at once, so nothing waits in its cache and nothing is lost. With `removable: false` the fault works as described here.

**Flushed and closed saves the file, not the volume.** A file flushed before it is closed is on the medium. The file system's own records, written after that flush and flushed by nobody, may still be in the cache, so a run where your application flushed everything can still show a few kilobytes unflushed.

## In a scenario

```yaml
timeline:
  - on: { start: true }
    apply: unflushed-write-cache
```

`unflushed-write-cache` has no settings of its own. The device advertises a write cache from the moment it attaches, because Windows sends a flush request only to a device that says it has something to flush.

## What to check in your application

- Does it flush what it promised to keep before it tells the user the save is done?
- If it saves through a temporary file and a rename, does it flush the new file before the rename takes the place of the old one?
- After a save it calls finished, does the run say that `unflushed-completion` and `data-integrity` were kept?

## Scenarios that use it

{{< scenarios-using "unflushed-write-cache" >}}
