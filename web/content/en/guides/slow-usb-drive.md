---
title: Test your program on a slow USB drive or disk
linkTitle: A slow drive
seoTitle: How to simulate a slow disk or USB drive on Windows
description: "Four ways to get a slow disk on Windows: an old pendrive, a speed limit in VirtualBox or Hyper-V, and a virtual USB drive that answers late. What each shows."
lead: "On a developer's SSD a save is over before you can see it. On a worn pendrive the same save takes seconds, and that is when a window freezes, a timeout runs out or somebody clicks Save for the second time."
---

## Four ways, compared

We found no setting in Windows that slows a disk down. These are the ways around it:

| Way | What it slows | Good for |
|---|---|---|
| An old pendrive | everything, by an amount you do not control | a first look |
| VirtualBox | a disk of a virtual machine, to a number of megabytes per second | a progress bar, an estimate of the time left |
| Hyper-V | a disk of a virtual machine, to a number of operations per second | the same, when you already use Hyper-V |
| Virtual Peripheral Lab | every read and write, each by the same time | a frozen window, a timeout, a Cancel button, a run you can repeat in CI |

An old pendrive is the real thing, and that is also its weakness. Nobody else has the same one, nobody can say how slow it was in a given run, and it cannot be plugged into a build server.

## A limit in megabytes per second

This needs a virtual machine with your program inside. Give the machine a second disk and limit that one. A limit on the disk Windows starts from slows the whole system down, not only your program.

**VirtualBox** limits a disk through a bandwidth group. This one allows 5 MB per second:

```
VBoxManage bandwidthctl "Test machine" add Slow --type disk --limit 5M
VBoxManage storageattach "Test machine" --storagectl "SATA" --port 1 --device 0 --type hdd --medium slow.vdi --bandwidthgroup Slow
```

The limit can be changed while the machine is running. It works only for asynchronous I/O, so leave *Use Host I/O Cache* off for that controller. [The VirtualBox manual](https://www.virtualbox.org/manual/ch05.html#storage-bandwidth-limit) has the details.

**Hyper-V** counts operations of 8 KB rather than megabytes. 640 of them per second are 5 MB per second:

```
Set-VMHardDiskDrive -VMName "Test machine" -ControllerType SCSI -ControllerNumber 0 -ControllerLocation 1 -MaximumIOPS 640
```

An operation smaller than 8 KB counts as a whole one, so a program that writes in small pieces gets less than 5 MB per second. [Microsoft explains the counting](https://learn.microsoft.com/windows-server/administration/performance-tuning/role/hyper-v-server/storage-io-performance#storage-quality-of-service-qos).

## A drive that answers late

[Virtual Peripheral Lab](/) gives Windows 11 a [virtual pendrive](/guides/virtual-usb-drive/), starts your program and makes every read and write on that pendrive wait. No virtual machine is needed. The scenario [`slow-pendrive`](/scenarios/slow-pendrive/) makes each one wait a quarter of a second:

```yaml
timeline:
  - on: { start: true }
    apply: latency
    with:
      delayMs: 250
```

Run it in a terminal opened as administrator. `my-app.yaml` is [a short file that names your program](/docs/launch-profile/):

```
vpl run scenarios/slow-pendrive.yaml --launch-profile my-app.yaml
```

**The wait is for every operation, not for every file.** On an exFAT pendrive with this scenario, saving 128 KB took 7 operations and about 1.5 seconds. Saving 4 KB took 11 operations, so a small file is not a quick one. Change `delayMs` to get a faster or a slower drive.

To let the drive start well and slow down later, replace `start: true` with `bytesWritten: 1000000`. The wait then begins after the first megabyte.

There is no limit in megabytes per second yet. If that is what you need, use a virtual machine for now.

## What to look for

- Does the window still answer while the program saves?
- Does the progress bar move, and does the time left make sense?
- Does Cancel work, and what does it leave behind?
- Does a second click on Save start a second save?
- If the program gives up after some time, does it say so and keep the work?

[`latency`](/faults/latency/) has every setting, and [Run it in CI](/docs/ci/) shows how to repeat the test on every build.
