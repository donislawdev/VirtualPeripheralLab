---
title: Is a saved file really on the disk?
linkTitle: Saved, but on the disk?
seoTitle: "FlushFileBuffers, Flush(true), fsync: is the file saved?"
description: "Closing a file on Windows does not write it to the disk. Which call does in C, C#, Python, Node.js, Java, Go and Rust, and how to test that yours makes it."
lead: "Closing a file does not put it on the disk. Windows may keep it in memory and write it later. If the power fails or the drive is pulled out first, a program has said *Saved* about a file that is gone."
---

## Where a write waits

What a program writes stops at up to three places on its way:

1. **In the program itself**, which collects small writes into bigger ones.
2. **In Windows**, which writes to the disk [when it finds it convenient](https://learn.microsoft.com/windows/win32/fileio/flushing-system-buffered-i-o-data-to-disk). Closing the file does not hurry it.
3. **In the drive**, when it has a write cache of its own.

An ordinary flush moves the data from the first place to the second. To get it onto the disk, a program has to ask Windows for exactly that.

## The call that does it

| Language | Call |
|---|---|
| Windows API | `FlushFileBuffers(handle)` |
| C and C++ | `fflush(file)`, then `_commit(_fileno(file))` |
| C#, .NET | `stream.Flush(flushToDisk: true)` |
| Python | `f.flush()`, then `os.fsync(f.fileno())` |
| Node.js | `fs.fsyncSync(fd)` or `await handle.sync()` |
| Java | `channel.force(true)` |
| Go | `file.Sync()` |
| Rust | `file.sync_all()` |

**Calls that look right and are not.** In C# `Flush()` and `FlushAsync()` stop at Windows, and [Microsoft says so for the second](https://learn.microsoft.com/dotnet/api/system.io.filestream.flushasync). `File.WriteAllText` has no way to ask for more. In C `fflush` alone stops at Windows too.

Do it once, at the end of a save. Asking after every write [makes a program slow](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers#remarks).

## A save that survives

Two rules together: do not touch the old file until the new one is complete, and make sure that it is complete on the disk. In C#:

```csharp
string temporary = path + ".tmp";
using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write))
{
    file.Write(content);
    file.Flush(flushToDisk: true);   // the new file is on the disk
}
File.Move(temporary, path, overwrite: true);   // and only now it replaces the old one
```

If anything fails before the last line, the old file has not been touched.

**On a pendrive this is still not the whole story.** Most pendrives use exFAT or FAT32. There, the new name can be lost when the drive is pulled out right after the save, because the name is a separate record that nobody flushed. We measured it on exFAT. So a program should not tell people that they can pull the drive out. That is what *Safely Remove Hardware* is for.

## How to test it

You cannot see this by opening the file again. Windows answers from its memory, and everything looks fine.

[Virtual Peripheral Lab](/) gives Windows 11 a [virtual pendrive](/guides/virtual-usb-drive/) that says yes to every write and keeps it in a cache of its own. When your program ends, whatever it did not flush is lost, as if the pendrive was pulled out right after *Saved*. The scenario is [`pulled-out-too-early`](/scenarios/pulled-out-too-early/). Run it in a terminal opened as administrator, with [a short file that names your program](/docs/launch-profile/):

```
vpl run scenarios/pulled-out-too-early.yaml --launch-profile my-app.yaml
```

The result names every file your program wrote and did not flush, and every file that did not survive.

{{< not-in "0.4.5" >}}
**Version 0.4.5, the one to download today, does a part of this.** It names the files that were not flushed, but does not check which files survived, and on some builds of Windows 11 it cannot see your program's files. Both come with the next release.
{{< /not-in >}}

[`unflushed-write-cache`](/faults/unflushed-write-cache/) explains how the drive does it and how to read the result.
