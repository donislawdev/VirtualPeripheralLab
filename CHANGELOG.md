# Changelog

All notable changes to Virtual Peripheral Lab are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this
project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

This file is for people who use the tool. Changes that only matter to somebody working on
it - internal structure, measurements, test guards - are kept in a developer changelog that
is not part of this repository.

**Formats can still change.** Until a format is declared stable, a release may change the
scenario format, the JSON report, the exit codes or the command line in a way that breaks
existing files and scripts. Every such change is listed here under *Changed*, and a change to
the scenario format raises `scenarioSchema`.

## [Unreleased]

### Added

- **You can switch faults on and off by hand.** The window has a new screen, *Faults by hand*. Create a
  virtual USB drive or a fixed disk, open any program on it, and press a button to make the drive fail.
  A fault starts at once, in a few seconds, or in the middle of a save, after as much more data as you
  say. You can repair the device, or plug a pulled out one back in, as many times as you like.

- **The new screen shows what your programs went through.** It lists every program that used the device, how
  much it wrote and read, and which errors it got on which file. It also names files that a program
  believes are saved, although Windows could not store them on the device afterwards. When a device is
  plugged back in, it names the files that are gone.

- **What you did by hand can be saved as a scenario.** The file holds the device and its faults, each at
  the number of bytes at which it really started, and `vpl run` repeats it.

- **`vpl device hold` does the same from the command line.** It creates a device and waits for what you
  type, for example `write-error` or `abrupt-disconnect bytesWritten=3MB`. `help` lists everything.

- **The fault `abrupt-disconnect` pulls the device out while your application is writing.** On the write
  that crosses the threshold the device is gone, and a moment later Windows removes the disk with its
  drive letter. Your application gets error 1117 or 433 first, and error 3 once the disk is gone. After it
  ends, the run plugs the device in again for a moment and names the files that are missing. The new scenario
  `pulled-out-mid-write` shows it.

- **The JSON report says whether a pulled out device was really gone.** The new field
  `deviceReportedGone` says whether Windows stopped showing the disk. In `medium`, the reason `pulledOut`
  says that missing files were looked for and the content of the others was not compared.

- **The run tells you which files did not survive.** After your application ends, the run looks at the
  device again the way you would find it after unplugging it and plugging it in, and compares the
  files. A file that is gone, is there in an older version, lost part of its content or came back
  after it was deleted is named in the run log, in the window and in the JSON report. The run also
  says whether your application got an error while working on that file.

- **The rule `data-integrity` judges your application.** It is broken when the application ended with
  code 0, a file it wrote did not survive, and no error had told it so. It catches a save that every
  check inside the application calls fine, for example a temporary file that was flushed and renamed
  over the old one on exFAT, where the rename itself is lost. A broken rule is a warning, and it ends
  the run with code 10 only when the scenario names it under `assertions`.

- **The JSON report has a new object, `medium`.** It says whether the files were checked, how many
  bytes the device did not keep, and lists the files with what became of each.

### Fixed

- **The tool no longer takes several times the memory of its device.** While an application wrote a lot, the
  memory of finished writes was given back late: with a 512 MB device the tool could reach 1.4 GB after
  one gigabyte of writes. It now takes about as much as the device holds.

- **A message the tool cannot read no longer ends the run.** The virtual device answers on a port that only
  programs on this computer can reach, and one malformed message from any of them made the whole tool
  close in the middle of a run. Windows itself sends one when the device goes away during a large write.
  The tool now reads that one, and any other costs only the connection it came over. If that was the
  connection of Windows, it connects again by itself, your application goes on, and the run says that it
  happened.

- **The run sees your application's programs on every build of Windows 11.** On some builds Windows
  stopped delivering the events the run used to follow them. The device and its faults worked, but
  the run could not say which files were your application's, and `unflushed-completion` ended as "could
  not judge". The run now takes these events from another source that Windows documents.

- **A temporary file that Windows deletes when it is closed is reported as deleted.** The report said it
  was still there, and `unflushed-completion` could be broken over a file nobody meant to keep.

- **A rename or a deletion that Windows refused is no longer reported as done.** The report used to list
  the files under names they never got, or as deleted when they were still there.

- **A scenario file that cannot be read is named.** When another program held the file open, `vpl run`
  and `vpl device preview` ended with code 5 and printed nothing.

- **The window gives back the memory of a device when a run ends.** It used to keep every device in memory until
  you closed it, so after a few runs with a large device the next one could fail to start.

- **An application that never ends its line no longer fills the memory.** A line longer than 16,384
  characters is shown as several.

- **A run no longer falls behind an application that saves tens of thousands of files.** Following
  files that are saved under a temporary name and then renamed took longer with every file.

### Changed

- **Under `unflushed-write-cache` your application sees everything it wrote until the device goes
  away.** The device used to answer reads from the medium alone, so a folder your application had just
  filled and renamed could look empty at once. A real USB stick shows what it has only in its cache, and
  the device now does the same. What was not flushed is still lost when the device goes away.

- **A run on a healthy device can end with code 0.** `plain-pendrive` and `plain-disk` used to end with
  code 11, because `data-integrity` could never be judged. If a script of yours expects 11 there,
  change it to 0. A run with faults still ends with 11, because other rules cannot be judged yet.

- **The reasons `noVerifyingRead` and `readMayHaveBeenCached` are gone from the report.**
  `data-integrity` carried them and has reasons of its own now.

## [0.4.5] - 2026-12-23

### Added

- **The first verdict about your application.** In a run with the fault `unflushed-write-cache` the
  rule `unflushed-completion` now says whether your application flushed what it saved. It is broken
  when the application ended with code 0 and left files it had written and never asked Windows to
  flush. Those are the files a person can lose by pulling the pendrive out right after saving. The run
  log, the window and the report say how many files and bytes, and name the largest. A broken rule
  is a warning, and it ends the run with code 10 only when the scenario names it under `assertions`.
  With NTFS on the device Windows flushes by itself, and so it does while it encrypts a fixed
  device. The rule then says so instead of judging: use a removable device with exFAT, as
  `pulled-out-too-early` does, or FAT32.

- **The JSON report says how much of each file was left unflushed.** Every file under `monitor` has
  a new key, `bytesWrittenAfterLastFlush`.

### Changed

- **Rules are judged on the whole run, not on its last step.** In a scenario with several faults, a
  rule that only an earlier fault could test used to be reported as having had nothing to judge. It
  is now reported as one that could not be judged, with its reason. `dying-pendrive` lists more such
  rules than before, and still ends with code 11.

- **The run log names every rule a fault reached**, also when it was kept, broken or had nothing to
  judge. Until now it named only those that could not be judged.

- **Failed operations of your application are counted the way a program sees them.** Looking for a
  file that is not there no longer counts as a failure, and neither does reading a file to its end.
  A device that is off, out of reach or was swapped now does.

- **The reason `noInputOutputMonitor` is gone from the report.** The rule that carried it is judged
  now, and `unflushed-completion` has reasons of its own.

### Fixed

- **A device filled by `no-space` now stays full.** On exFAT and FAT32 all its space came back as soon
  as any other program looked at the drive, for example `Get-Volume` in PowerShell or a monitoring
  tool. Your application then saved its files without an error, while the report still said that the
  fault took effect and that 0 bytes were left. If you tested with `no-space` on such a device,
  repeat the test with this version. NTFS was not affected.

- **Files your application copies are now counted as written by it.** Since Windows 11 22H2 a copy made
  with `robocopy`, `Copy-Item`, File Explorer, `copy` or `File.Copy` in .NET is written by Windows on
  the program's behalf. The report counted those bytes as somebody else's, said that the application
  had saved nothing, and could call a copied file that was never flushed clean. Now they belong to
  the program that asked for the copy.

- **The terminal shows every letter of a path.** Most Windows consoles start with a set of 256
  characters, so a path with letters from outside it was shown with other letters or question marks
  in their place, for example `Sibenik` for `Šibenik`. The question before a launch did that too, and it
  is where you check exactly which program will start. What a command writes to a file or a pipe is
  the same as before.

- **A badly broken scenario or launch profile is now refused, instead of ending the program with an
  internal error.** Some mistakes, such as a bracket opened and never closed, made the program print
  a stack trace and end with code 1, as if it were at fault. Now it says that the file is not valid
  YAML, names the line, and ends with code 3.

- **An empty path on the command line is now a usage error.** `vpl run ""`, which is what a pipeline
  sends when a variable is not set, ended with an internal error and code 1. An empty `--junit` did
  so only after the whole run, and the reports of that run were lost. Now an empty path ends the
  command with code 2 before anything is read or created.

- **More hidden characters are shown before a program starts.** The question before a launch warns
  about characters you cannot see, because they can make one path look like another. It missed
  several, among them the space of no width and the Arabic letter mark. Now it names every
  character of that kind.

- **No message can be rearranged by the text it repeats.** A path, a name from a scenario or an
  answer from Windows is shown with a replacement mark in place of every hidden character, in the
  window and on the command line. Until now some messages repeated the path of a scenario or a
  launch profile as it was, and a file name with a control character in it could change colours or
  move the cursor in the terminal. An emoji joined out of several, such as a family, gets a
  replacement mark inside for the same reason.

- **A write far past the end of the virtual device no longer lands at its beginning.** Windows never
  sends one. A program talking to the device's local iSCSI port itself could.

- **A program your application leaves running no longer keeps the device attached.** When the tested
  application ended but something it had started was still running, the run went on until that
  program ended too. It said nothing about it, and in CI it could wait for ever. Now the run ends
  with the application, as it always said it would: it gives such programs two seconds to end, then
  releases the device and names the ones still running, with their PIDs. If one of them is the
  program you meant to test, name it in the launch profile instead.

- **A program that keeps the virtual device open no longer makes a run fail.** Windows refuses to
  remove a disk while any program holds it open, and an open Task Manager is enough. Until now such
  a run ended with code 1, said that the device was still attached and left its iSCSI session
  behind. Now the tool asks Windows twice to remove the device, and then takes it away the way a USB
  drive is pulled out of its port. The run says so, and names the program that held the device when
  Windows names it. That program gets an error the next time it touches the device. Files the tested
  application had saved are written out before this happens.

- **An interrupted run slows the next one down less, and no longer in silence.** When a run is killed
  or the computer loses power, Windows keeps the iSCSI session of the device that is gone, and
  creating the next device used to take about a minute because of it, without a word why. The tool
  now removes what its own earlier runs left behind before it creates a device, and says that it
  did. Right after an interrupted run this still takes about 15 seconds. It never touches a session
  of another program.

- **Stop now always ends everything the tested application started.** A program that the application
  started in the first moment after its own start could survive Stop and Ctrl+C and keep the run
  waiting.

- **A run no longer reports the device as released when Windows did not answer.** If the list of
  iSCSI sessions could not be read, the run used to take that for "no session left". It now says
  that the release could not be confirmed and ends with code 1.

- **A folder created for the device no longer stays behind when the device does not fit in
  memory.** The device lives in the computer's memory, so a large one can be refused. The folder
  the run had just created for it, as named in `mountPath`, was left empty on your disk. Now it is
  removed.

### Security

- **Both programs now ignore the `DOTNET_STARTUP_HOOKS` variable.** It names code that .NET runs
  before the program itself, and a program started as administrator sees the variables of the
  account that started it. Up to 0.4.0, anything able to set a variable for your account could
  have had its code run with administrator rights the next time you started the tool that way.

- **The library that reads YAML files is updated to YamlDotNet 18.1.2**, which fixes a crash on a
  specially crafted file (GHSA-r5w3-c3gf-w53h). Scenario files and launch profiles could not cause
  that crash in earlier versions either: both programs refuse the YAML feature it needs before the
  library builds anything from the file.

## [0.4.0] - 2026-12-16

### Added

- **Restart as administrator from the window.** When a window started without administrator
  rights names an application to test, it now says that creating the device needs those rights and
  offers *Restart as administrator*. Windows asks for permission, and the new window opens with the
  scenario, the application and the folder you chose. *Run* stays unavailable until then, instead
  of failing after you press it.

### Changed

- **The virtual device is ready about two seconds sooner.** The tool now notices the attached
  device sooner and starts watching the application's file activity sooner. On our test machine
  the time from accepting a scenario to the device being ready went down from about 6 s to about
  4 s.

### Fixed

- **A run no longer says it started the iSCSI initiator service when the service was already
  running.** At the end of a run with a device, the log said the service "was started for this
  run and is left running" on every machine, including ones where it had been running all along.
  The sentence now appears only when the run actually started the service.

- **Browse for a scenario opens the scenario library** that comes with the program, so the ready
  scenarios are one click away after installing or unpacking. Until now the installed program
  could open wherever Windows last remembered for it, for example a folder of the unpacked archive.
  The next Browse in the same field opens where the last chosen file was.

## [0.3.0] - 2026-12-15

The first public release.

### Added

- **Virtual pendrives and disks.** A scenario file describes a device - its size, its file system,
  removable or fixed, a drive letter or a folder - and the tool attaches it to Windows for the
  length of a run. Your real disks are never touched.
- **Six faults on a timeline:** `write-error`, `write-protect`, `latency`, `no-space`,
  `unflushed-write-cache` and `silent-corruption`, each switched on at the point of the run the
  scenario names.
- **Your application, started while the faults run.** A launch profile names the program, its
  arguments and its working folder. Before anything starts, the window and the terminal show every
  part of the command and ask first. `--allow-launch` gives that consent in CI.
- **A report of what happened:** what each fault did on the device and what your application's own
  processes did with their files, in JSON and in JUnit XML. The nine verdict rules say why they
  cannot judge yet - see *Honest limits* in the README.
- **An exit code for every way a run can end**, listed in `vpl --help`, so a pipeline can tell a
  run that proved nothing from one that found something.
- **One run at a time on a machine.** A second run creates nothing and says so.
- **Eight ready scenarios**, from a healthy pendrive to a dying one.
- **The window**, in English and Polish, and the `vpl` command line over the same engine.
- **An installer and two archives.** Each comes with a bill of materials, a signed attestation of
  it and SHA-256 sums, and both programs and the installer carry an Authenticode signature.

[Unreleased]: https://github.com/donislawdev/VirtualPeripheralLab/compare/v0.4.5...HEAD
[0.4.5]: https://github.com/donislawdev/VirtualPeripheralLab/compare/v0.4.0...v0.4.5
[0.4.0]: https://github.com/donislawdev/VirtualPeripheralLab/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/donislawdev/VirtualPeripheralLab/releases/tag/v0.3.0
