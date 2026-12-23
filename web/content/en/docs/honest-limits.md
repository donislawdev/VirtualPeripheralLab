---
title: Honest limits
seoTitle: Honest limits - what Virtual Peripheral Lab cannot do yet
description: "What is not built yet, what is limited by design and what Windows does by itself: seven of nine rules not judging yet, two faults still planned, storage only."
lead: "A tool that quietly fails to cover something is worse than one that says what it cannot do. This is the list."
---

## Not built yet

- **Two rules of nine judge your application.** `data-integrity` says whether every file it saved is still there, whole, after the device is unplugged and plugged in again. `unflushed-completion` says whether your application flushed what it saved, in a run with [`unflushed-write-cache`](/faults/unflushed-write-cache/). The other seven - an error ignored, a retry storm, a partial file left behind, a leaked handle, no message to the user, temporary files left over and data read without checking - neither pass nor fail yet. Each one the faults reach says it could not judge, and why: most need a threshold nobody has measured yet, and guessing one would produce false alarms. Every fault reaches at least one of them, so a run with faults ends with exit code `11` even when the first two were judged, unless the scenario raises a rule to an assertion and your application breaks it.
- **A file that was not flushed can disappear before the device does.** Under `unflushed-write-cache` a real pendrive still shows you a file it has only in its cache. This one answers reads from the medium alone, so when your application renames a folder it has just filled, Windows reads the folder again and shows it empty. `data-integrity` then says it could not judge, and the report gives the reason `fileGoneBeforeCheck`.
- **No pulled-out device and no slow motion yet.** `abrupt-disconnect` - the stick yanked out in the middle of a write - and `slow-motion` - every operation stretched, so you can watch the progress bar and the Cancel button your application otherwise shows for a split second - are planned. Until then, [`unflushed-write-cache`](/faults/unflushed-write-cache/) covers the data that was never flushed, and [`latency`](/faults/latency/) slows every operation by a fixed delay.
- **Storage only.** Keyboards, mice and serial ports are not in this version.
- **Formats can still change.** The scenario format, the JSON report, the exit codes and the command line may change in a way that breaks existing files and scripts until each is declared stable. Every such change is listed in the [changelog](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md), and a change to the scenario format raises `scenarioSchema`, so an old program refuses a newer file with exit code `6` rather than misreading it.

## By design

- **Your application runs with the tool's rights, so as administrator.** The tool needs those rights to create the device, and the program it starts inherits them. It is not a sandbox - test programs you would run as administrator anyway.
- **The device lives on the loopback interface.** The tool serves it through an iSCSI target on `127.0.0.1` for the length of a run, never on an address another machine can reach. Another program on the same machine could still reach it while the run lasts.
- **The tool leaves the iSCSI initiator service running** if it had to start it, and says so. Stopping it would disconnect any other storage attached through it on this machine. For the same reason the initiator keeps an entry for the run's device in its list of targets until that service restarts. The device itself is gone.
- **The device holds its bytes in memory**, so it can be at most about 2 GB, and a run uses as much memory as the device is large.
- **One run at a time on a machine.** While one run holds a device, a second one creates nothing and says so.
- **The check of the saved files has an end.** It goes through at most 20,000 files and folders, and it does not look at empty folders or at the alternate data streams of NTFS. When it could not look at every file, the run says so.

## Things Windows does that the tool reports as they are

- **Windows writes on a new device by itself** - indexing, file system housekeeping and, on a Windows that encrypts drives, encryption. That is why the report counts the device's operations and your application's own files separately.
- **A Windows 11 that encrypts drives may encrypt a fixed device** (`removable: false`) as soon as it appears, writing tens of megabytes before your application starts. A threshold such as `bytesWritten` can then be crossed by Windows rather than by your application. Every pendrive in the library is removable, and `plain-disk` is the one fixed device.
- **On NTFS, Windows flushes for your application.** On a removable device with NTFS, Windows sent a flush of its own in every run we measured, so the data your application left unflushed may be safe anyway. `unflushed-completion` then says so instead of judging. The same happens on a fixed device (`removable: false`) while Windows encrypts it. The library's `pulled-out-too-early` is a removable exFAT device, where neither happens.
- **Windows remembers a device it has seen** - its drive letter, or that it had none - and does not forget it between runs. If a letter behaves differently from what the scenario says, that is the memory of the machine, and the log says what Windows did.
