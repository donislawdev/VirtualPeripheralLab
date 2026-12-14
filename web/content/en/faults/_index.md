---
title: Faults
seoTitle: Storage faults you can inject into a virtual USB drive
description: "Every fault you can inject into a virtual USB drive or disk: refused writes, a full disk, write protection, slow operations, lost writes, corruption."
lead: "A fault happens inside the device, so the error comes up through the whole of Windows - the file system, the cache, the retries - and your application meets it the way it would on a broken stick."
---

## How a fault reaches your application

A scenario's timeline says which fault starts when: from the first operation, or once the device has taken a number of bytes. From then on the device itself misbehaves - it answers late, refuses a write, reports itself read only, or keeps what it was given in a cache that goes away with it.

Your application is not changed and nothing in it is replaced. It gets what Windows makes of the failure: the same error code, the same message in the language of Windows, the same retries along the way. That is also why a fault does not always reach it - Windows retries a refused write, and a retry that lands on a write the device accepts hides the failure. The run counts what the device did and what your application went through apart, so you can see when that happened.

## Still to come

Two more faults are planned: `abrupt-disconnect`, the stick yanked out in the middle of a write, and `slow-motion`, every operation stretched so you can watch the progress bar and the Cancel button. [Honest limits](/docs/honest-limits/) has what else is missing.

## Every fault
