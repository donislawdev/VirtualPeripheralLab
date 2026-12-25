# Virtual Peripheral Lab 🔌 - see what your Windows app does when a USB stick or disk starts to fail
<p align="center">
  <b>Follow me:</b>
  &nbsp
  <a href="https://discord.gg/bDTu8HX"><img src="https://cdn.simpleicons.org/discord/5865F2" alt="Discord" height="26" align="absmiddle"></a>
  &nbsp
  <a href="https://facebook.com/donislawdev"><img src="https://cdn.simpleicons.org/facebook/0866FF" alt="Facebook" height="26" align="absmiddle"></a>
  &nbsp
  <a href="https://x.com/donislawdev"><picture><source media="(prefers-color-scheme: dark)" srcset="https://cdn.simpleicons.org/x/FFFFFF"><img src="https://cdn.simpleicons.org/x/000000" alt="X (Twitter)" height="26" align="absmiddle"></picture></a>
  &nbsp
  <a href="https://bsky.app/profile/donislawdev.bsky.social"><img src="https://cdn.simpleicons.org/bluesky/0285FF" alt="Bluesky" height="26" align="absmiddle"></a>
  &nbsp
 <a href="https://store.steampowered.com/developer/DonislawDev"><picture><source media="(prefers-color-scheme: dark)" srcset="https://cdn.simpleicons.org/steam/FFFFFF"><img src="https://cdn.simpleicons.org/steam/000000" alt="Steam" height="26" align="absmiddle"></picture></a>
</p>

[![Latest release](https://img.shields.io/github/v/release/donislawdev/VirtualPeripheralLab?sort=semver)](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/donislawdev/VirtualPeripheralLab/total)](https://github.com/donislawdev/VirtualPeripheralLab/releases)
[![License: GPLv3](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D6)

**Virtual Peripheral Lab** puts a virtual USB stick or disk into Windows, starts your application,
and makes the device fail on cue - slow, full, read only, refusing writes, losing whatever was
never flushed. Your application meets the failure through the same Windows calls and the same
error codes it would meet from a real pendrive on its way out. Afterwards the tool tells you what
happened: what each fault did, what your application wrote, read and failed on, and how it ended.

No drawer of broken pendrives, no pulling sticks out by hand, no disk you fill up and clean again.
A scenario file describes the failure, so the same failure happens again tomorrow, on a
colleague's machine and in CI.

⭐ **If it showed you a bug before your users did, leave a star.** That is how the next tester
finds out it exists.

**What it can do**

- **Make a device Windows believes in** - a disk with a drive letter, exFAT, NTFS or FAT,
  removable like a pendrive or fixed like a disk, up to 2 GB. Your application finds it the way it
  finds any drive, and no part of your application has to know it is being tested.
- **Break it on cue** - at the start or after a given number of bytes, with one fault or a few, one
  after another: a write error, a medium that turns read only, slow operations, a full volume, a
  write cache that loses what was not flushed, reads that return other bytes than were stored, and a
  device pulled out in the middle of a write.
- **Break it by hand** - create a drive, open any program on it, and switch faults on and off with a
  button while you click. The tool shows which program got which error, and saves what you did as a
  scenario you can run again.
- **Give your application the real error** - a locked memory card gives it `ERROR_WRITE_PROTECT`
  19, a full pendrive `ERROR_DISK_FULL` 112, a failing write `ERROR_IO_DEVICE` 1117. The faults
  happen inside the device, so they travel the whole way up through Windows, as a real failure does.
- **Follow your application's own files** - what its processes wrote, read and failed on, apart
  from what Windows itself did on the device.
- **Ask before it starts anything** - every part of the command is shown on its own before your
  program runs, and nothing runs without your yes. A scenario file cannot start a program at all,
  so scenarios are safe to share.
- **Never touch your disks** - the faults go only to the device the same run created, its bytes live
  in memory, and it goes away when the run ends, however your application ends.
- **Fit into CI** - a JSON report on standard output, a JUnit XML report for the test tab of your
  CI system, and an exit code for every way a run can end.
- **Come with a library** - ready scenarios, from a dying pendrive to a locked memory card.
  A window and a command line over one engine, offline, GPL-3.0.

![Three windows side by side during a run of the write-error-after-1mb scenario. On the left Virtual Peripheral Lab with the scenario loaded, a pendrive that takes the first megabyte and then refuses every write. In the middle Testing Files Generator, set to write into F:, says another run is already writing there. On the right Explorer shows the pendrive F: empty, then two half-written files appear, are selected and deleted, the generator is started again and stops after 0 files because its lock file is in use, and Explorer shows the deleted files back beside the lock file.](.github/readme/write-error-run.gif)

*A real run of `scenarios/write-error-after-1mb.yaml`: a pendrive that takes the first megabyte
and then refuses every write. The application under test is Testing Files Generator, and Explorer
is open on the pendrive, drive F. An earlier batch left half-written files there, so the generator
will not start a new one. Explorer deletes them without a word - and a moment later they are back,
and the generator still cannot start.*

![The Star button on the page of this repository, clicked, turning into Starred.](.github/readme/star.gif)

---

## Download and run

Grab the latest build from the
**[Releases page](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest)**:

| File | What it is |
|---|---|
| `VirtualPeripheralLab-win-x64.msi` | The window and the command line, installed for every account on the machine, with `vpl` on PATH |
| `VirtualPeripheralLab-win-x64.zip` | The window and the command line, `vpl-gui.exe` and `vpl.exe` - no .NET to install |
| `vpl-cli-win-x64.zip` | The command line alone, for a CI agent |

This page describes the code on `main`. What the latest release does not have yet is listed under
*Unreleased* in [CHANGELOG.md](CHANGELOG.md).

Windows 11, 64-bit. Each archive unzips to a folder you run from - nothing to install. The full
archive's `VirtualPeripheralLab` folder holds both programs, five WPF libraries the window loads
from beside itself, the licences, the notices for the borrowed code and the `scenarios` library.
The command line archive's `vpl` folder holds `vpl.exe`, the licences, the notices and the library.
Keep each folder together: the window does not start without the five libraries next to it.

**Keep the tool in a folder that only an administrator can change.** You start it as administrator to
create a device, and like most programs it trusts what lies beside it: a library added to its folder, or
one of the programs swapped for another, would run as administrator too. The installer uses
`Program Files`, which is such a folder. An archive unzipped into Downloads or onto the desktop is not
protected that way, because any program of your account could do it there.

**Creating a device needs administrator rights**, because Windows attaches the device through its
iSCSI initiator service, and only an administrator may start that service and add disks. Start the
window or the terminal **as administrator**. Without those rights the tool says so and creates
nothing, and the window offers *Restart as administrator*, which keeps the scenario, the program and
the folder you chose. Previewing a scenario and reading one need no rights at all.

The `.msi` is the other way in, and it installs exactly what the full archive holds. It puts both
programs and the scenario library into `Program Files\Virtual Peripheral Lab` for every account on
the machine, a Start menu entry for the window, and that folder on the machine's PATH, so `vpl`
answers in a new terminal and on a build agent. Installing needs administrator rights, and it can
run silently - `msiexec /i VirtualPeripheralLab-win-x64.msi /qn`. Besides the programs it adds the
Start menu entry, the PATH entry, an entry in Settings, Apps, and the key
`HKLM\SOFTWARE\DonislawDev\Virtual Peripheral Lab`. Uninstalling removes all of that, and the
reports you saved stay where you saved them. The Start menu entry opens the window without
administrator rights - choose *Run as administrator* from its menu, or *Restart as administrator*
in the window, to create a device. A newer
version installs over an older one, and an older one is refused. The installer closes nothing that
is running, so **finish every run and close the window and any `vpl` before you upgrade**. The new
version is in place at once, but each program reads parts of itself from its own file as it needs
them, so a copy left running can stop with an error the next time it reaches for one - and a run
that stops that way leaves its device attached.

The executables and the installer carry an Authenticode signature with a timestamp, so Windows
names the publisher rather than an unknown one. SmartScreen can still warn about a brand new build
until enough people have run it - that reputation is earned over downloads, and a signature does
not buy it outright.

### Check what you downloaded

Every release publishes, beside each archive and beside the installer: a bill of materials naming
everything inside it that somebody else wrote, a signed attestation of that document, and one file
of SHA-256 sums. Run these in the folder you downloaded into, for the files you downloaded. The
first three need nothing at all. The last three need the [GitHub CLI](https://cli.github.com/), and
because the `.sigstore.json` beside each file is passed to `--bundle`, they check it against what
GitHub signed rather than by asking GitHub.

<!-- verify-commands -->
```powershell
if (-not ((Get-Content SHA256SUMS) -match ('^' + (Get-FileHash VirtualPeripheralLab-win-x64.zip -Algorithm SHA256).Hash.ToLower() + '\s+\*?VirtualPeripheralLab-win-x64\.zip$'))) { throw 'VirtualPeripheralLab-win-x64.zip does not match SHA256SUMS' }
if (-not ((Get-Content SHA256SUMS) -match ('^' + (Get-FileHash vpl-cli-win-x64.zip -Algorithm SHA256).Hash.ToLower() + '\s+\*?vpl-cli-win-x64\.zip$'))) { throw 'vpl-cli-win-x64.zip does not match SHA256SUMS' }
if (-not ((Get-Content SHA256SUMS) -match ('^' + (Get-FileHash VirtualPeripheralLab-win-x64.msi -Algorithm SHA256).Hash.ToLower() + '\s+\*?VirtualPeripheralLab-win-x64\.msi$'))) { throw 'VirtualPeripheralLab-win-x64.msi does not match SHA256SUMS' }
gh attestation verify VirtualPeripheralLab-win-x64.zip --repo donislawdev/VirtualPeripheralLab --predicate-type https://spdx.dev/Document/v2.3 --bundle VirtualPeripheralLab-win-x64.zip.sigstore.json
gh attestation verify vpl-cli-win-x64.zip --repo donislawdev/VirtualPeripheralLab --predicate-type https://spdx.dev/Document/v2.3 --bundle vpl-cli-win-x64.zip.sigstore.json
gh attestation verify VirtualPeripheralLab-win-x64.msi --repo donislawdev/VirtualPeripheralLab --predicate-type https://spdx.dev/Document/v2.3 --bundle VirtualPeripheralLab-win-x64.msi.sigstore.json
```
<!-- /verify-commands -->

The first three match a whole line - the digest **and** the file name written against it - rather
than looking for the digest anywhere in the file. A sums file listing your digest under another name
would otherwise pass.

**`--predicate-type` is not optional, and leaving it out looks like a broken release.** The tools
ask for build provenance by default, and a signed file deliberately has none: a person signed those
bytes on their own machine with a card in a reader, and an attestation saying a workflow produced
them would not be true. What is attested is what is inside the file. Without the flag one spelling
answers "no attestation found" and another returns 404.

These six commands are not decoration: a workflow runs them, out of this file and unchanged, every
time a release is published. If the command you are about to type has stopped working, that
workflow is what turns red.

> **Early release.** Devices, faults, the launch of your application, the report and both
> interfaces work end to end. What is not there yet is under [Honest limits](#honest-limits), and
> the biggest piece is the verdict on *did the application cope?*: two rules of nine judge your
> application today, and for the other seven a run carries the evidence.

**One promise to hold it to:** a run never claims more than it did. A fault that never fired, a
rule that could not judge, a device that stayed attached - each one is named on the screen and in
the report. A report that says something your application did not do is the worst bug this tool can
have - report it.

---

## Two minutes with it

**In the window:** start `vpl-gui.exe` as administrator. It opens on *Run a scenario*. Choose a
scenario - `scenarios/dying-pendrive.yaml` is a good first one - and point *Program* at the `.exe`
you want to test. Press *Run*. Before anything starts, the window shows the exact command it is
about to run, every part on its own, and waits for you. Say yes, and the device appears, your
program starts, and the log shows what happens as it happens. When your program ends, the device
goes away and the result card says what each fault did and what your program did. *Save report...*
writes it as JSON or as JUnit XML.

![The consent screen of Virtual Peripheral Lab, titled Start this program? It says nothing has been created yet, and shows the program, its working directory and the folder the device will also appear in, each one as written, with hidden characters shown and as bytes, then two buttons - Start the program and Do not start.](.github/readme/consent.png)

**By hand:** choose *Faults by hand* at the top of the window. Pick a USB drive or a fixed disk, its
size and its file system, and press *Create device*. Windows shows a new drive. Save something on it with
any program you like, then choose a fault and press *Switch the fault on*: now, in a few seconds, or in
the middle of a save, after so many more bytes. *Repair the device* makes it work again, and after a
drive was pulled out it plugs it back in and names the files that are gone.

![The Faults by hand screen of Virtual Peripheral Lab with a virtual USB drive in use. On the left the state of the device says that write-error is on, with the buttons Repair the device and Release the device, and below it the next fault to choose and when it starts. On the right a sentence says which file a program could not write, and a chart shows how much was written to the device and read from it in the last minute.](.github/readme/by-hand.png)

**From the command line**, in a terminal started as administrator:

```
vpl device preview scenarios/dying-pendrive.yaml           the device this scenario describes, creating nothing
vpl device create scenarios/dying-pendrive.yaml            create it, prove Windows sees it, release it again
vpl device hold                                            create a USB drive and switch faults on as you type
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml
                                                           the whole thing: device, your program, faults, report
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml --junit results.xml
                                                           the same, with a JUnit XML report for CI
```

A **launch profile** is a small file of your own that says how to start the program you are testing.
It stays on your machine, and the tool never looks for one by itself - you name it every time:

```yaml
# my-app.yaml
executable: C:\Program Files\MyApp\MyApp.exe
arguments:
  - --output
  - C:\Tests\MyAppOutput
workingDirectory: C:\Program Files\MyApp
mountPath: C:\Tests\MyAppOutput
```

`mountPath` puts the failing device into that folder, so what the program saves there lands on
it - more on that under [Where your application saves](#where-your-application-saves).

The run then reads like this, on standard error, while the JSON report goes to standard output for a
pipeline to read:

```
The virtual device VPLDBB101DEAC7D4 exists and stays for exactly as long as the application does. It is released when the application ends, however it ends.
The device is drive E:. Only what the application saves there reaches the device.
Starting it now. Everything the application prints appears below, on this channel - its own output never reaches the data channel, which carries the report a pipeline reads.
...
The application ended with code 7. That is the application's own code, not this tool's - it is evidence about the program under test, and what this run proved is reported separately below.
The virtual device was released after the application ended.
While the application ran, the device served 1316 operations, refused 87 and its medium accepted 8978944 bytes. Windows also reads and writes on the device by itself, so these numbers alone do not show that the application used it.
What the application's own processes did on this device: bytes written 7602176 (files: 1), bytes read 0, failed operations 77. Unlike the device's numbers, these leave out Windows and every other program.
3 of the 3 faults this scenario asks for took effect on the device.
  step 1 ('latency'): took effect - delayed operations: 242.
  step 2 ('write-error'): took effect - refused operations: 87, strikes: 87 of 455 judged operations.
  step 3 ('write-protect'): took effect - the system holds the medium read only.
```

From a real run on a test machine, shortened where the dots are.

<details>
<summary><b>Contents</b></summary>

- [Download and run](#download-and-run)
- [Two minutes with it](#two-minutes-with-it)
- [Why this exists](#why-this-exists)
- [Scenarios - the failure, written down](#scenarios---the-failure-written-down)
- [The faults](#the-faults)
- [Where your application saves](#where-your-application-saves)
- [In CI](#in-ci)
- [Honest limits](#honest-limits)
- [Antivirus and EDR](#antivirus-and-edr)
- [Requirements](#requirements)
- [Building from source](#building-from-source)
- [Reference](#reference) - [Commands](#commands), [Exit codes](#exit-codes), [The window](#the-window)
- [Questions](#questions)
- [Where this is](#where-this-is)
- [Contributing](#contributing)
- [Licence](#licence)

</details>

---

## Why this exists

Every application that saves a file will one day save it onto a pendrive that is full, locked,
dying or pulled out half way. What it does then - a clear message, a retry, a half-written file left
behind, a crash, or silence - is decided by code paths that almost nobody tests, because testing them
takes broken hardware and patience.

The usual answers each miss something. A real broken pendrive fails differently every time, and
never on the day of the demo. A mock in unit tests checks the code you thought of, not the error
Windows really sends. A full disk you prepare by hand tests one failure, and only on your machine.

Virtual Peripheral Lab sits in between. The device is real enough that Windows, its file system and
your application all treat it as a disk, and controlled enough that the same failure happens at the
same byte every time. The failure is a text file that a tester writes once and anyone can run again -
against the next build, on another machine, in CI.

---

## Scenarios - the failure, written down

A scenario is a YAML file with three parts: what the device is, what goes wrong, and when. This is
`scenarios/dying-pendrive.yaml`, comments shortened:

```yaml
scenarioSchema: 1

meta:
  name: dying-pendrive
  description: >
    A pendrive wearing out while the application writes to it. After the first megabyte it
    slows down, after four it refuses one write in five, and after eight it turns read only.
  seed: 20260908

device:
  sizeBytes: 67108864          # 64 MB
  sectorSize: 512
  fileSystem: exFAT
  removable: true              # a pendrive, not a fixed disk
  driveLetter: auto            # so an application can find it

timeline:
  - on: { bytesWritten: 1000000 }
    apply: latency
    with:
      delayMs: 250

  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }

  - on: { bytesWritten: 8000000 }
    apply: write-protect
```

- **`device`** - `sizeBytes`, `sectorSize` (`512`, `512e` or `4Kn`), `fileSystem` (`exFAT`, `NTFS`,
  `FAT32`, `FAT16`, `FAT12` or `RAW` for none), `removable`, `driveLetter` (`auto`, `none` or a
  letter) and `volumeLabel`. `declaredSizeBytes` makes the device report a size other than the one
  it holds - more, like a fake high-capacity stick, or less.
- **`timeline`** - steps in order. Each one starts `on: { start: true }` or
  `on: { bytesWritten: N }`, counting the bytes the device has taken. Nothing can follow
  `write-protect`, `no-space` or `abrupt-disconnect`, because a medium that takes no more bytes
  would never reach a later threshold.
- **`meta`** - a name, a description saying which real problem it reproduces, and a seed, so that
  nothing random in a scenario is ever unrepeatable.

A scenario cannot name a program, its arguments, a working directory or a folder on your machine.
A file that tries is refused before anything is created - so a scenario from a stranger can describe
a failure, and can never run anything.

**The library** in [`scenarios/`](scenarios):

| Scenario | The problem it reproduces |
|---|---|
| `dying-pendrive` | A pendrive wearing out while the application writes: slow, then failing writes, then read only |
| `locked-memory-card` | A memory card with its lock switch on - every write is refused as write protected |
| `no-space-after-1mb` | A pendrive that fills up in the middle of the application's work |
| `pulled-out-mid-write` | A pendrive pulled out while the application is still writing to it |
| `pulled-out-too-early` | Writes acknowledged but kept in a cache, and lost if the application did not flush them |
| `slow-pendrive` | Every operation a quarter of a second late - saving a small file takes seconds |
| `write-error-after-1mb` | The first megabyte goes through, then every write is refused |
| `plain-pendrive` | A healthy USB stick, as a baseline for your own scenarios |
| `plain-disk` | A healthy fixed disk, the same for a disk |

---

## The faults

| Fault | What your application sees | Settings |
|---|---|---|
| `write-error` | A write fails with `ERROR_IO_DEVICE` 1117 | `frequency: { oneIn: N }` to fail one write in N |
| `write-protect` | The medium is read only - `ERROR_WRITE_PROTECT` 19 when it starts that way | - |
| `latency` | Every operation is slow | `delayMs`, and `frequency` like `write-error` |
| `no-space` | The volume is full - `ERROR_DISK_FULL` 112 | `freeBytes` left free |
| `abrupt-disconnect` | The device disappears in the middle of a write - `ERROR_IO_DEVICE` 1117 or `ERROR_NO_SUCH_DEVICE` 433, and once Windows has removed the disk, `ERROR_PATH_NOT_FOUND` 3 | - |
| `unflushed-write-cache` | Writes succeed, and whatever was not flushed is gone when the device goes away | - |
| `silent-corruption` | Reads from one part of the device return other bytes than were written, with no error at all | - |

**Turning read only while a write is in flight gives more than one answer.** When `write-protect`
switches on in the middle of a write, the application gets `ERROR_WRITE_PROTECT` 19,
`ERROR_NOT_READY` 21 or `ERROR_MEDIA_CHANGED` 1110, depending on the moment it catches. A real card
whose lock is pushed mid-copy behaves the same way, so the tool does not hide it.

**A write refused now and then may never reach your application.** Windows retries a refused
write, and with `frequency: { oneIn: 5 }` the retry almost always lands on a write the device
accepts. Measured on a test machine: 68 refused writes, and the application saw no error at all.
One in two let 3 errors through, every write 51. The run above shows the same thing. That is why
the report counts what the device refused apart from what your application's own processes failed
on - a run where the two differ asked your application a smaller question than the scenario
suggests.

**On a fixed disk a save can fail without your application knowing.** Windows takes the data, says the
write is done and sends it to the device a moment later. When the device refuses it then, only a program
that asks finds out - `FlushFileBuffers`, or `FileStream.Flush(true)` in .NET. Measured with `robocopy` on
a fixed NTFS device: it reported 54 files it could not copy and did not know about 6 more. *Faults by
hand* names such files.

---

## Where your application saves

A new drive letter is easy to test against, but most programs never save to one. They save into
their own folder, the user's documents or a path from their settings. For those, give the device a
**folder** as well as a letter: in the window, *Folder for the device*, and in a launch profile:

```yaml
mountPath: C:\Tests\MyAppData
```

The device then appears in that folder too, so what your program writes there lands on the failing
device. A folder that does not exist is created and removed afterwards. If Windows will not mount
the device there, the run stops rather than letting your program write into the folder on your own
disk.

The window and the command line both warn when the device would have no file system, or no letter
and no folder, because a program looking for a place to save would not find it. And if a run ends
with nothing reaching the device, the result says that the application most likely saved
somewhere else.

---

## In CI

```
vpl run scenarios/no-space-after-1mb.yaml --launch-profile ci-app.yaml --allow-launch --junit results.xml
```

- **`--allow-launch`** is the consent for a session with nobody to answer. Without it a run that
  would start a program in a non-interactive session ends with exit code 21 instead of waiting.
- **`--junit results.xml`** writes a JUnit XML report next to the JSON one, for the test tab of your
  CI system. Each rule is a test case, a fault that did not take effect is an error, and one test
  case carries the run's exit code. `--junit -` sends it to standard output instead.
- **The exit code** is the contract, and every ending has its own. A pipeline should at least fail
  on `12` - the fault never reached the device, so the run proved nothing about your application -
  and on everything from `20` up. The table is under [Exit codes](#exit-codes).

**One run at a time on a machine.** While one run holds a device, a second one creates nothing and
says so, so two jobs on one agent cannot fight over a device. A device you keep by hand counts as a
run.

---

## Honest limits

A tool that quietly fails to cover something is worse than one that says what it cannot do.

**Not built yet:**

- **Two rules of nine judge your application.** `data-integrity` says whether every file it saved is
  still there, whole, after the device is unplugged and plugged in again. `unflushed-completion` says
  whether your application flushed what it saved, in a run with the fault `unflushed-write-cache`.
  The other seven - an error ignored, a retry storm, a partial file left behind, a leaked handle, no
  message to the user, temporary files left over and data read without checking - neither pass nor
  fail yet. Each one the faults reach says it could not judge, and why: most need a threshold nobody
  has measured yet, and guessing one would produce false alarms. Every fault reaches at least one of
  them, so a run with faults ends with exit code `11` even when the first two were judged, unless the
  scenario raises a rule to an assertion and your application breaks it.
- **No slow motion yet.** `slow-motion` - every operation stretched, so you can watch the progress
  bar and the Cancel button your application otherwise shows for a split second - is planned. Until
  then, `latency` slows every operation by a fixed delay.
- **Storage only.** Keyboards, mice and serial ports are not in this version.
- **Formats can still change.** The scenario format, the JSON report, the exit codes and the
  command line may change in a way that breaks existing files and scripts until each is declared
  stable. Every such change is listed in [CHANGELOG.md](CHANGELOG.md), and a change to the scenario
  format raises `scenarioSchema`, so an old binary refuses a newer file with exit code 6 rather than
  misreading it.

**By design:**

- **Your application runs with the tool's rights, so as administrator.** The tool needs those rights
  to create the device, and the program it starts inherits them. It is not a sandbox - test programs
  you would run as administrator anyway.
- **The device lives on the loopback interface.** The tool serves it through an iSCSI target on
  `127.0.0.1` for the length of a run, never on an address another machine can reach. Another
  program on the same machine could still reach it while the run lasts.
- **The tool leaves the iSCSI initiator service running** if it had to start it, and says so -
  stopping it would disconnect any other storage attached through it on this machine. For the
  same reason the initiator keeps an entry for the run's device in its list of targets until that
  service restarts. The device itself is gone.
- **The device holds its bytes in memory**, so it can be at most about 2 GB, and a run uses as much
  memory as the device is large.
- **One run at a time on a machine**, as above.
- **The check of the saved files has an end.** It goes through at most 20,000 files and folders, and it
  does not look at empty folders or at the alternate data streams of NTFS. When it could not look at
  every file, the run says so.

**Things Windows does that this tool reports as they are:**

- **On NTFS, Windows flushes for your application.** On a removable device with NTFS, Windows sent a
  flush of its own in every run we measured, so the data your application left unflushed may be safe
  anyway. `unflushed-completion` then says so instead of judging. The same happens on a fixed device
  (`removable: false`) while Windows encrypts it. `pulled-out-too-early` is a removable exFAT device,
  where neither happens.
- **Windows writes on a new device by itself** - indexing, file system housekeeping and, on a
  Windows that encrypts drives, encryption. That is why the report counts the device's operations
  and your application's own files separately.
- **A Windows 11 that encrypts drives may encrypt a fixed device** (`removable: false`) as soon as it
  appears, writing tens of megabytes before your application starts. A threshold such as
  `bytesWritten` can then be crossed by Windows rather than by your application. Every pendrive
  in the library is removable, and `plain-disk` is the one fixed device.
- **Windows remembers a device it has seen** - its drive letter, or that it had none - and does not
  forget it between runs. If a letter behaves differently from what the scenario says, that is the
  memory of the machine, and the log says what Windows did.

---

## Antivirus and EDR

This tool does things that security software watches for: it starts a service, adds a disk to the
system, opens a port on `127.0.0.1`, starts a program with administrator rights and watches the file
operations that program makes through a kernel event session. An EDR that flags some of this is doing
its job.

What it does **not** do, so you can check the claim: it injects nothing into any process, installs no
driver, packs or obfuscates nothing, leaves none of its own processes running after a run and opens
no connection to another machine. It is open source under GPL-3.0, and you can build both
executables yourself from this repository.

If your policy needs an exclusion, exclude the two executables by file rather than a folder. On a
test machine or a CI agent - which is where this tool belongs - that is usually all it takes.

---

## Requirements

- Windows 11, 64-bit. That is where most of this page was measured. It worked on Windows Server 2025 in
  our tests too. Windows 10 and older servers have not been tried yet - a report from them is welcome.
  Windows 10 lacks the source of events the run uses to follow your application's programs, so expect
  the rules about your application to end there as "could not judge".
- Administrator rights to create a device. Previewing and reading a scenario need none.
- The Windows iSCSI initiator, which is part of Windows. The tool starts its service if it is not
  running.
- Memory for the device - a 64 MB scenario needs about 64 MB more while it runs.
- Nothing else to install. Both executables carry their own .NET runtime.

The tool keeps no settings of its own and writes no files except the reports you ask for. What
Windows itself remembers after a run is under [Honest limits](#honest-limits).

---

## Building from source

.NET 10 SDK, version 10.0.405 or a later release in the 10.0.400 band, on Windows. `global.json`
keeps the build there: the newest such SDK on the machine is used, and another band or a preview is
not.

```
git clone https://github.com/donislawdev/VirtualPeripheralLab
cd VirtualPeripheralLab
dotnet build Vpl.slnx -c Release
dotnet test Vpl.slnx -c Release
```

**The test suite creates no device.** It refuses any command line that would make one. Creating a
device is for `vpl device create` and `vpl run --launch-profile`, run by you - preferably in a virtual
machine, because each run attaches a real disk to Windows for as long as it lasts.

---

# Reference

## Commands

```
vpl run <scenario-file> [--launch-profile <path>] [--allow-launch] [--junit <path>|-]
vpl device preview <scenario-file>
vpl device create <scenario-file>
vpl device hold [<scenario-file>]
vpl --help
```

- **`vpl run`** - runs a scenario. With `--launch-profile` it creates the device, asks before it
  starts your program, injects the faults while the program runs and releases the device when the
  program ends. Without a profile it only reads the scenario and creates nothing.
- **`--allow-launch`** - consent given in advance, for a session where nobody can answer.
- **`--junit <path>`** - also writes the run as a JUnit XML report. `--junit -` sends it to standard
  output in place of the JSON report.
- **`vpl device preview`** - the device a scenario describes, as JSON, creating nothing.
- **`vpl device create`** - creates the device, proves Windows sees it, and releases it again.
- **`vpl device hold`** - creates a device and keeps it while you type which fault to switch on, for example
  `write-error` or `abrupt-disconnect bytesWritten=3MB`. Without a file it is a 512 MB USB drive. `help`
  lists everything you can type, and `release` takes the device away.

The JSON report goes to standard output and everything a person reads goes to standard error, so
`vpl run ... > report.json` keeps the two apart. The command line is English only, so a script reads
the same on every machine.

**In Windows PowerShell 5.1** - the blue one that comes with Windows - `>` saves the file as UTF-16, and
many JSON readers refuse it. Write `vpl run ... | Out-File report.json -Encoding ascii` there. The
report holds only ASCII characters, so nothing is lost. `cmd`, PowerShell 7 and Git Bash save it right
with `>`.

A launch profile has four fields:

| Field | What it is |
|---|---|
| `executable` | The full path to the program's `.exe`. Required |
| `arguments` | A list, each argument on its own - nothing is split or joined |
| `workingDirectory` | A full path. Absent means the tool does not choose one |
| `mountPath` | A folder on a lettered drive where the device also appears, see [Where your application saves](#where-your-application-saves) |

## Exit codes

| Code | Name | Meaning |
|---|---|---|
| `0` | OK | The run succeeded and no assertion failed. Warnings also end here |
| `1` | RUNTIME | A tool failure that cannot be attributed anywhere else |
| `2` | USAGE | Bad invocation syntax or an unknown flag |
| `3` | CONFIG | The scenario is malformed: bad syntax, unknown fault or rule name |
| `4` | DATA | The scenario is well formed but cannot be carried out |
| `5` | IO | Writing a report failed, or the tool lacks access to its own files |
| `6` | SCHEMA_TOO_NEW | The file comes from a newer schema version than this binary understands |
| `10` | ASSERTION_FAILED | A rule raised to an assertion was broken |
| `11` | NOT_EVALUABLE | At least one rule could not be judged. The report says why for each of them |
| `12` | FAULT_NOT_INJECTED | The fault could not be injected, so the run proved nothing |
| `20` | UNSAFE_TARGET | The chosen target is not a virtual device created by this tool |
| `21` | LAUNCH_REFUSED | A program would start, the session is non-interactive and no consent was given |
| `22` | INPUT_REFUSED | The input was refused before being read: too large, or using a construct a scenario may not contain |
| `130` | INTERRUPTED | Interrupted by the user |
| `143` | TERMINATED | Terminated by the operating system |

When more than one applies, the code that most strongly says *do not draw conclusions from this run*
wins, and the summary still names every category.

## The window

`vpl-gui.exe` is the same engine with a face. It has two screens, *Run a scenario* and *Faults by hand*,
and opens on the first: a scenario, a program or a
launch profile, an optional folder for the device, and *Run*. While the run lasts it shows the run log
and, under it, what your program prints, and *Stop* ends your program and releases the device. The
result card has the exit code, what each fault did, what your program did, and the verdict for each
rule. *Save report...* writes the JSON or the JUnit XML report.

- `--language=pl` - Polish. English is the default, whatever language Windows is in. Fault names and
  scenario fields stay English in every language, because they travel inside scenario files.
- `--scenario=<path>` - opens with that scenario already loaded.
- `--screen=manual` - opens on *Faults by hand*.

---

## Questions

### Is this a mock?

No. Windows sees a disk, mounts a file system on it and gives it a drive letter if the scenario asks
for one. Your application
reaches it through the same calls it uses for any drive, and the faults happen inside the device, so
the errors come up through the whole of Windows to your application, as a real failure's do. Nothing
in your application has to change, and nothing in it is replaced.

### Does it touch my real disks?

No. The faults, the formatting and every write go only to the device the same run created. Before
it acts on a disk, the tool checks that the disk is that device, and anything else is refused with
exit code `20` - a rule, not a warning. The device's bytes live in the tool's memory, and nothing is
written to your disks except the reports you ask for, and the folder a launch profile names for the
device, which a run creates only if it is missing and then removes again.

### Does it need the internet?

Never. No telemetry, no update check, no crash reporting, no account. The only socket it opens is the
iSCSI target on `127.0.0.1`, for the length of a run.

### Does it need administrator rights?

To create a device, yes - starting the iSCSI initiator service and adding a disk to Windows both
need them. To preview or read a scenario, no.

### Is it free? Can I use it at work?

Yes to both. GPL-3.0. Using it in your CI does not make you open your application's code: the tool
runs as a separate process that tests your application, and your application does not become a
work derived from it. A scenario you write is your own file.

### Is this a Microsoft product?

No. Virtual Peripheral Lab is an independent open source project and is not affiliated with,
endorsed by or sponsored by Microsoft. Windows is a trademark of the Microsoft group of companies.

---

## Where this is

**Working end to end:** virtual pendrives and disks with a file system and a drive letter or folder,
faults on a timeline, starting your application with consent shown first, what each fault did and
what your application's own processes did, the JSON and JUnit XML reports, exit codes, one run at a
time on a machine, the window in English and Polish and the command line, faults switched on by hand, and a library of
ready scenarios.

**Not there yet:** everything under [Honest limits](#honest-limits), above all the other seven verdicts.

Found a problem, or a failure your application meets in the field that the tool cannot reproduce?
The [issue tracker](https://github.com/donislawdev/VirtualPeripheralLab/issues) is open, and the
report of the run is the most useful thing you can paste into it.

---

## Contributing

The most useful contribution is evidence: a fault that reached your application as a different
error, a report that says something your application did not do, a device that misbehaved on your
Windows. Open an issue with the output. A scenario for a real storage problem is the next best thing -
every user of the tool gets it. [CONTRIBUTING.md](CONTRIBUTING.md) says what a change has to satisfy,
what the test suite enforces and what is not accepted. Behaviour here follows the
[Code of Conduct](CODE_OF_CONDUCT.md), and security problems go through [SECURITY.md](SECURITY.md)
rather than the issue tracker.

---

## Licence

Copyright (C) 2026 DonislawDev. The project is built with an AI-assisted workflow.

Released under the GNU General Public License, version 3 - see [LICENSE](LICENSE). Free, no account,
no telemetry, and it never talks to the internet. Other people's code is redistributed with the
program, and what it is and what its licences require is written down in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

If it saved you a week of chasing a bug that only happens on a broken pendrive,
[donislawdev.com/support](https://donislawdev.com/support/) is where that can be said in a way that
keeps the next week funded.
