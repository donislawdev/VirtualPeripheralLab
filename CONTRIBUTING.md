# Contributing to Virtual Peripheral Lab

This tool runs as an administrator on machines that hold real data, creates disks on them and
starts other people's programs. So most of the rules below are about promises: what it will
touch, what it will start, and what it will admit it did not do. The test suite enforces many of
them, and a pull request that breaks one fails before anyone reads it.

Three kinds of contribution are worth more than code, and each is described first.

## Evidence from a machine that is not ours

Every error code and every number this tool was built against was measured on a handful of
Windows installations. Yours is different, and that difference is the most useful thing you can
send.

- **A fault reached your application as a different error.** The scenarios in `scenarios/` say
  which Windows error an application gets - `ERROR_WRITE_PROTECT` 19 from a locked card,
  `ERROR_DISK_FULL` 112 from a full one. If your application got something else, paste the
  scenario, what your application reported and the JSON report.
- **The report says something your application did not do**, or misses something it did. The
  report is what people decide on, so a wrong one is the worst bug this product can have.
- **A device that did not appear, did not go away, or got a drive letter you did not ask for.**
  Windows remembers things about devices it has seen, and an encrypting Windows writes to a new
  fixed disk by itself. Say which Windows, which edition, and whether it encrypts drives on its
  own.

Open an issue with the output. If the output holds something about your machine you would rather
not publish, say what kind of thing it was and what the tool said about it, and that is usually
enough to start.

## Scenarios for the library

The folder `scenarios/` is the library: each file reproduces one real storage problem, and anyone
can run it against their own application. A good scenario is a contribution that reaches every
user of the tool.

- **`meta.description` answers one question: what real problem does this reproduce?** "A
  pendrive that fills up in the middle of a copy" is a description. "Tests no-space" is not. A
  scenario without an answer is not accepted, because nobody can tell when to reach for it.
- **Say why in comments.** A scenario file keeps its comments, and the ones in the library say why
  each value is what it is - why exFAT, why a drive letter, why this threshold. Copy that habit.
- **A seed, even where nothing is random.** The format asks for one so that no scenario in the
  library is quietly unreproducible.
- **An application that saves files needs a file system and a drive letter.** Without
  `fileSystem` and `driveLetter: auto` the device has no volume a program can find, and the run
  says nothing about your application.
- **Run it before you send it.** `vpl device preview <file>` shows the device it describes and
  creates nothing. `vpl run <file> --launch-profile <profile>` against a real application shows
  that the fault reaches it - do that in a virtual machine.

A scenario never names a program. It has no field for one, and a file that carries a program,
its arguments or a working directory is refused. The application under test is named only in a
launch profile on your own machine.

## Translations of the window

The window is the half of this product that is translated. The command line is English only, by
decision, so that a script written on one machine reads the same on every other. Fault names and
scenario field names stay English in every language too, because they travel inside scenario
files.

Every sentence the window shows lives in `src/Vpl.Gui/UiStrings.cs`, one table per language,
English and Polish today. A new language is a new table there and one line in `Languages` at the
end of that file. The window picks it with `vpl-gui.exe --language=<code>`. Tests fail when any
key the window can show has no sentence in every language, so a partial translation does not
slip in.

- **Keep the placeholders.** `{0}`, `{1}` in a sentence stand for values the code hands over,
  and a translation keeps the same ones.
- **No semicolons, and no dash other than the plain hyphen**, in any sentence. That is the house
  rule for every piece of prose in this repository, and it applies to a translation as it does to
  the English.

## What is not accepted

These are the promises, and a change that breaks one is refused whatever else it brings:

- **Touching a disk the tool did not create.** Faults, writes and formatting go only to the
  virtual device the same run created. Pointing the tool at anything else is refused with exit
  code 20, and that refusal is a rule, not a warning.
- **A scenario that can start something.** No field for a program, a command or a path to a
  launch profile, now or later. Scenarios are shared between strangers, and a downloaded file
  must not be able to run anything.
- **Starting a program without showing its command first**, every part of it on its own, and
  without the person's consent.
- **Silence.** A run that did less than it promised says so, on the screen and in every file it
  leaves behind. A fault that never fired, a rule that could not judge, a device that stayed
  attached - each is named, never left out.
- **A guessed threshold.** A rule that needs a number nobody measured yet says it could not judge.
  It does not pick a number, because a threshold set too low produces false alarms, and false
  alarms teach people to ignore true ones.
- **A file that applies itself.** Loading a scenario fills a form and nothing more.
- **Listening on anything but `127.0.0.1`**, and reaching the network at all. No telemetry, no
  update check, no crash reporting.
- **The core knowing that an interface exists.** `Vpl.Core` references neither the window nor the
  command line, and a test reads the project graph to make sure.
- **A capability that exists in one surface only.** The window and the command line are two
  clients of one engine. A feature belongs in the engine, and reaches both.
- **A new dependency without an argument for it, and without a licence that fits GPL-3.0.** The
  tool runs as an administrator, so every dependency does too.

## Building and checking

You need Windows and the .NET 10 SDK, version 10.0.405 or a later release in the 10.0.400 band.
`global.json` keeps the build there: the newest such SDK on the machine is used, and another band
or a preview is not.

```
dotnet build Vpl.slnx -c Release
dotnet test Vpl.slnx -c Release
```

**`dotnet test` creates no device.** The suite refuses any command line that would make one, and
the one test that comes closest hands over a scenario whose device cannot be created. Creating
devices is for `vpl device create` and `vpl run --launch-profile`, run by you - preferably in a
virtual machine, because each run attaches a real disk to Windows for as long as it lasts.

**Some tests draw random inputs.** The ones in `tests/Vpl.Fuzz.Tests` hand damaged scenarios,
launch profiles, device commands and kernel events to the code that reads them. When one fails, it
prints the smallest input it failed on. Fix the code and put that input in an ordinary test beside
it, because the next run draws other ones. It may fail on a pull request that has nothing to do
with it, and that is a real find: say so in the pull request, or open an issue with the printed
input. To search for longer than a test run does:

```
dotnet build tests/Vpl.Fuzz.Tests -c Release
pwsh ci/fuzz.ps1 -Seconds 20
```

### How a change gets in

Every change to `main` goes through a pull request, the maintainer's own included. It can be merged
when all of these are green:

- **build and test** builds the solution and runs the suite on Windows.
- **Semgrep** looks for dangerous shapes in the code, the workflows and the website.
- **OSV-Scanner** and **Dependency review** ask whether any package, or the copy of .NET inside the
  programs, has a published security advisory.
- **build and check the website** builds the site with your change and looks for broken links.
- **CodeQL** finds nothing serious in the lines you changed.

None of them needs anything from you. The log of a red one says what it found and what to do.

### Conventions

The last two are guarded by tests. The rest are kept by review, so a pull request that breaks
one is sent back rather than failed.

- **Everything inside the repository is English**, including comments and commit messages.
- **A flat hyphen, never an em or en dash, and no semicolons in prose.** Code and quoted syntax are
  the only exceptions.
- **The report on standard output, everything else on standard error.** A pipeline reads the
  first and a person reads the second.
- **Text a person reads is a key into a catalogue, never a literal in code.** The command line's
  sentences live in `src/Vpl.Cli/Messages.cs`, the window's in `src/Vpl.Gui/UiStrings.cs`.
- **No view invents an appearance value of its own.** Colours, sizes, spacing and text in the
  window's markup come from named resources.
- **Every package that ships is named in `THIRD-PARTY-NOTICES.md`.**

## Things that are the maintainer's alone

- **The version number.** Raising it is a declaration to users, not housekeeping. It is never part
  of a contributed pull request.
- **Declaring a format stable.** The scenario format, the report, the exit codes and the command
  line can still change in a way that breaks existing files and scripts. Each such change is
  listed in `CHANGELOG.md`, and a change to the scenario format raises `scenarioSchema`. When one
  of them is frozen, the maintainer says so, and from then on it only grows.
- **A change to one of the promises above.** They can be discussed in an issue. A pull request that
  quietly relaxes one is closed with a pointer here.

## Licence and conduct

Contributions are licensed under **GPL-3.0**, the same as the project. By opening a pull request
you agree that your contribution ships under it.

Behaviour here is covered by [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md). Security problems go
through [SECURITY.md](SECURITY.md) rather than the issue tracker.
