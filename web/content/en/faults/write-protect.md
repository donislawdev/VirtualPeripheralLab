---
title: write-protect
codeTitle: true
seoTitle: "Test a write-protected drive: ERROR_WRITE_PROTECT (19)"
description: "Make a virtual USB stick read only and see what your app does with The media is write protected, error 19 - from the start or in the middle of a write."
lead: "The medium turns read only. From the start it is a memory card with its lock switch on, and in the middle of a run it is a pendrive giving up."
effect: "the medium turns read only"
messages:
  - from: "ERROR_WRITE_PROTECT · 19 · 0x80070013"
    text: "The media is write protected."
  - from: "ERROR_NOT_READY · 21 · 0x80070015"
    text: "The device is not ready."
  - from: "ERROR_MEDIA_CHANGED · 1110 · 0x80070456"
    text: "The media in the drive may have changed."
---

## What your application sees

When the medium is read only from the start, every write fails with `ERROR_WRITE_PROTECT` 19 - the code a real locked card gives. Windows shows its message in the language of Windows, so on a Polish system it is the Polish sentence.

**Turning read only while a write is in flight gives more than one answer.** When `write-protect` switches on in the middle of a write, the application gets `ERROR_WRITE_PROTECT` 19, `ERROR_NOT_READY` 21 or `ERROR_MEDIA_CHANGED` 1110, depending on the moment it catches. A real card whose lock is pushed mid-copy behaves the same way, so the tool does not hide it.

In .NET each of them arrives as an `IOException` whose `HResult` is the Windows code in its low word - `0x80070013` for 19 - and whose message is the one Windows gives, with the path.

## In a scenario

```yaml
timeline:
  - on: { start: true }
    apply: write-protect
```

`write-protect` has no settings of its own. Nothing can follow it in a timeline, because a medium that takes no more bytes would never reach a later threshold.

## What to check in your application

- Does it tell the user that the drive is write protected, in words they can act on, rather than an unknown error?
- Does it keep the work - the document still open, a way to save it somewhere else?
- When the medium turned read only half way, does it say the file it was writing is incomplete, rather than leaving it to look saved?
- Does it stop trying, or retry the same write for ever?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 19) // ERROR_WRITE_PROTECT
{
    // Say the drive is locked and offer another place to save.
}
```

## Scenarios that use it

{{< scenarios-using "write-protect" >}}
