---
title: "Disk errors on Windows in C#, Python and Node.js"
linkTitle: Disk errors in your code
seoTitle: "Errno 22, EIO, error 1117: a failing disk in your code"
description: "One failing disk is error 1117 in C#, [Errno 22] Invalid argument in Python and EIO in Node.js. What each Windows disk error becomes, and how to test for it."
lead: "The same broken disk looks different from every language. C# passes on what Windows said, Node.js says *i/o error*, and Python says *Invalid argument*, as if the mistake was yours."
---

## One failure, three names

In C# every failure in this table is an `IOException`, and the number Windows gave is in it: `e.HResult & 0xFFFF`. A full disk, 112, is the `HResult` `0x80070070`, and a failed one, 1117, is `0x8007045D`. Python and Node.js have names of their own:

| What happened | Windows | Python | Node.js |
|---|---|---|---|
| The disk failed | 1117 `ERROR_IO_DEVICE` | `Errno 22` Invalid argument | `EIO` |
| The disk is full | 112 `ERROR_DISK_FULL` | `Errno 28` No space left on device | `ENOSPC` |
| The disk is write protected | 19 `ERROR_WRITE_PROTECT` | `Errno 13` Permission denied | `EROFS` |
| The disk is not ready | 21 `ERROR_NOT_READY` | `Errno 13` Permission denied | `UNKNOWN` |
| The disk was changed or is gone | 433, 1006 or 1110 | `Errno 22` Invalid argument | `UNKNOWN` |

Once Windows has removed the drive, opening any file on it gives error 3: `DirectoryNotFoundException` in C#, `FileNotFoundError` in Python and `ENOENT` in Node.js.

## Python: the number is lost

Python writes files through the C library of Windows, and that library has only a short list of errors it can name. Every other one becomes `Invalid argument`. So when `write` fails with `[Errno 22]` on Windows, check the disk before you check your arguments. `e.winerror` will not help, because for a failed `write` it is `None`.

**`os.fsync` is worse.** Whatever went wrong, it says `[Errno 9] Bad file descriptor`, although the descriptor is fine. The same is true for C and C++ programs that call `_write` and `_commit`. They can read the real number from `_doserrno`.

This comes from the source of that library, which Microsoft ships with the Windows SDK, and we checked both cases with Python 3.14.

## Node.js: four names and UNKNOWN

Of the errors in the table, Node.js has its own names for a failed, a full and a write-protected disk, and for a path that is gone. The rest are `UNKNOWN`. The names come from [a list in libuv](https://github.com/libuv/libuv/blob/v1.x/src/win/error.c), the library Node.js reads files with. A program that checks for `EIO` alone misses a drive that was pulled out.

## C#: the error can come late

`FileStream` collects small writes. A write of 100 bytes that cannot reach the disk still succeeds, and the exception comes from `Flush` or from the end of the `using` block. We checked it on .NET 10. So the `try` has to go around the whole `using` block, not only around `Write`:

```csharp
try
{
    using var file = new FileStream(path, FileMode.Create);
    file.Write(content);
}
catch (IOException e) when ((e.HResult & 0xFFFF) == 112) // ERROR_DISK_FULL
{
    // The disk is full. This also catches an error from closing the file.
}
```

## Test it with a mock, or with a real error

**A mock is fast and belongs in every build.** Make it honest: an exception without the Windows number tests a case that never happens.

```csharp
throw new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));
```

What a mock cannot show is everything around the error: that it comes from `Dispose` and not from `Write`, that Windows tried again and hid it, that a different number came next, and what is left on the disk afterwards.

**Application Verifier**, a free tool from Microsoft, makes calls of a program fail by chance. This makes 2% of its file calls fail:

```
appverif -enable lowres -for my-app.exe -with file=20000
```

It is good at finding code that never checks for errors. You do not choose [which call fails](https://learn.microsoft.com/windows-hardware/drivers/devtest/application-verifier-testing-applications), and there is no broken disk behind it.

**A virtual drive** gives the real error at the moment you choose. [Virtual Peripheral Lab](/) puts one into Windows 11 and starts your program on it:

| To get | Run the scenario |
|---|---|
| 1117, the disk failed | [`write-error-after-1mb`](/scenarios/write-error-after-1mb/) |
| 112, the disk is full | [`no-space-after-1mb`](/scenarios/no-space-after-1mb/) |
| 19, write protected | [`locked-memory-card`](/scenarios/locked-memory-card/) |
| 1117 and then 3, the drive is gone | [`pulled-out-mid-write`](/scenarios/pulled-out-mid-write/) |

{{< not-in "0.4.5" >}}
**The last one is not in version 0.4.5**, the one to download today. It comes with the next release.
{{< /not-in >}}

The program it starts can be your application, or a small one that calls only the code that saves. [Run it in CI](/docs/ci/) shows how to make a build depend on it.
