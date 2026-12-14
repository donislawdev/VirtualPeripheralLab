---
title: latency
codeTitle: true
seoTitle: Simulate a slow USB drive or disk with a fixed delay
description: "Slow every read and write of a virtual USB drive by a fixed delay and see whether your app freezes, gives up on its own timeout or lets the user cancel."
lead: "Every operation the device serves comes back late. Nothing fails and no error is delivered - the device is only slow, like a worn pendrive from the moment it is plugged in."
effect: "every operation is slow"
---

## What your application sees

No error at all. Every read and write still succeeds, a fixed delay later. What changes is time: a save that took a blink takes seconds, and a window that waits for it on the wrong thread stops answering.

**The delay is per operation, not per file**, and a small file costs more operations per byte than a large one. Measured on exFAT at a quarter of a second: 128 KiB took 7 operations, about 1.5 s, and 4 KiB took 11. A small save is slower than it looks.

## In a scenario

```yaml
timeline:
  - on: { start: true }
    apply: latency
    with:
      delayMs: 250
```

- **`delayMs`** - how late each operation comes back, in milliseconds, up to 20000. It is required: any number the tool picked by itself would decide the size of the experiment.
- **`frequency: { oneIn: N }`** - delay one operation in N rather than every one.

## What to check in your application

- Does the window keep answering while it saves, or does it freeze?
- Does it show progress, and is there a way to cancel?
- Does it give up on a timeout of its own, and if it does, does it say so and keep the work?
- Does a second click on *Save* start a second save on top of the first?

## Scenarios that use it

{{< scenarios-using "latency" >}}
