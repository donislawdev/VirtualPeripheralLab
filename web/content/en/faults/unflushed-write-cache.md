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

In the report, not on the screen of your application. `faultUnflushedBytes` says how many acknowledged bytes never reached the medium, and `faultFlushRequests` how many flushes arrived.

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
- After a save it calls finished, does `faultUnflushedBytes` stay at the few kilobytes of the file system's own records, rather than the size of the file?

## Scenarios that use it

{{< scenarios-using "unflushed-write-cache" >}}
