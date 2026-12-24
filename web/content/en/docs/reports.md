---
title: What a run reports
linkTitle: Reports
seoTitle: What a run reports - the JSON report and JUnit XML
description: "What each fault did, what your program's own processes did on the device, and why each rule could or could not judge: the run log, JSON and JUnit XML."
lead: "A run reports three things apart: what each fault did on the device, what your program did, and what that proves. It says so on screen, in the JSON report and in JUnit XML."
---

## Two channels

Everything a person reads goes to standard error, and the JSON report goes to standard output. So `vpl run ... > report.json` keeps the two apart, and a pipeline reads the report without parsing prose. Whatever your program prints appears with the run log, on standard error, and never reaches the report.

## What each fault did

For every step of the timeline the run says whether the fault took effect and what it did: how many operations it delayed, how many it refused, how many bytes it altered or kept unflushed. A step whose threshold was never reached says that too. A fault that never fired is a fault that tested nothing, and the run never counts it as one that did.

When no fault took effect, the run ends with exit code `12`: the fault never reached the device, so the run proved nothing about your application.

## What your program did

The device counts every operation it served. Windows also reads and writes on a new device by itself - indexing, file system housekeeping, sometimes encryption - so those numbers alone do not show that your program used it.

So the run also follows the files your program's own processes opened on the device, through a kernel event session that lasts from the moment the volume is ready to the release. That line - bytes written, files, bytes read and failed operations - leaves Windows and every other program out. When the device refused more writes than your program failed on, Windows retried and absorbed the difference, and your program was asked a smaller question than the scenario suggests. The report shows both numbers, so you can see when that happened.

## What is still on the device

{{< not-in "0.4.5" >}}
**This check is not in version 0.4.5**, the one to download today. It comes with the next release, and so do the rule `data-integrity` and the field `medium` below.
{{< /not-in >}}

A program can say *saved* and the file can still be missing from the device. Windows hides it, because it answers from its own memory for as long as the device is plugged in.

So once your program has ended, the run makes Windows let go of the volume and read it from the device again, as it would after you unplug a pendrive and plug it in again, and compares the files. A file that is gone, is there in an older version, lost part of its content or came back after it was deleted is named in the log, in the window and in the JSON report, together with whether your program got an error while working on it. When the device kept everything it was sent, there is nothing to look for and the run skips this.

## The rules

The report has nine rules: an error ignored, a retry storm, a partial file left behind, a leaked handle, no message to the user, temporary files left over, a save reported before it was flushed, data read without checking, and data that changed on the medium.

Two of them judge your application today:

- **`data-integrity`**, in every run that starts your program. It is broken when your program ended normally, a file it wrote did not survive, and no error had told your program so. When it got an error for every lost file, the rule does not apply: your program had its chance to react.
- **`unflushed-completion`**, in a run with [`unflushed-write-cache`](/faults/unflushed-write-cache/). It is broken when your program ended normally and left files it had written and not flushed, and it names them.

The other seven say they could not judge, and why - most need a threshold nobody has measured yet, and guessing one would produce false alarms.

A broken rule is a warning: a run with faults still ends with exit code `11`, because the other rules could not be judged. To make it fail the run with exit code `10`, name the rule under `assertions` in the scenario. A run on a healthy device, such as `plain-pendrive`, has no other rule to judge, so it ends with `0`. [Honest limits](/docs/honest-limits/) says what is missing.

## The JSON report

The report is one JSON object. Among its fields:

| Field | What it says |
|---|---|
| `exitCode` | The run's exit code, the same one the process ends with |
| `faultsRequested`, `faultsInjected` | How many faults the scenario asked for, and how many took effect |
| `launchPerformed`, `applicationExitCode` | Whether your program was started, and the code it ended with |
| `anythingUnexamined` | `true` when something the run should have looked at was not looked at |
| `medium` | Whether the files were checked again after your program ended, and which of them did not survive |
| `verdicts` | Every rule with its status and its reason |

The report's format can still change until it is declared stable. Every such change is listed in the [changelog](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md).

## JUnit XML

`--junit results.xml` writes the run as a JUnit XML report as well, for the test tab of a CI system. Each rule is a test case, a fault that did not take effect is an error, and one test case carries the run's exit code. `--junit -` sends the JUnit XML to standard output in place of the JSON report. In the window, *Save report...* offers both formats.
