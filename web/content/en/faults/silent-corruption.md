---
title: silent-corruption
codeTitle: true
seoTitle: Simulate silent data corruption on a disk
description: "A virtual disk that returns other bytes than were written, with no error at all. The test for an app that checks what it reads, and for one that does not."
lead: "Reads from one part of the device return other bytes than were written, with no error at all. The write is accepted, the read completes, and only the content is wrong."
effect: "reads return other bytes than were written"
---

## What your application sees

No error. Every operation succeeds. The bytes that come back from one region of the device are not the bytes that went in, and the only way to know is to check them - a checksum, a hash, a format that validates itself.

## In a scenario

```yaml
timeline:
  - on: { start: true }
    apply: silent-corruption
```

The format has no setting yet to choose which bytes change. The device alters a fixed region of its own, and the report gives its offset and its length, so a run never pretends that someone chose it.

## How the run knows

A fault that fails at nothing can only be proven by its content, so the tool reads the device itself and compares. That read bypasses the system cache, because it has to: the same content read from the same device gave zero differing bytes through the file system and eight by a raw sector read. The cache had hidden a fault injected on the tool's own device.

The same holds for your application. Reading a file back through the file system right after writing it may only read the cache, and prove nothing about the medium.

## What to check in your application

- Does it verify what it reads where a wrong byte matters - an archive, a database, a backup?
- When the check fails, does it say the file is damaged rather than crash or carry on with it?
- Does it keep a good copy, or point the user to one?

## Scenarios that use it

{{< scenarios-using "silent-corruption" >}}
