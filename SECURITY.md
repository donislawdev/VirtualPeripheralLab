# Security

## Reporting a vulnerability

**Please do not open a public issue for a security problem.**

Use GitHub's private vulnerability reporting on this repository: go to the **Security** tab
and choose **Report a vulnerability**. That gives us a private thread, and it needs no email
address from either of us.

## What is supported

Only the latest release - the one the Releases page marks as *Latest*. A fix goes into the next
release rather than into an older one.

## What to expect

**This is a one-person project.** Saying so is more useful than a promise nobody would keep:
expect a first reply within about a week, and expect it from one person who may be busy.

If a report is valid, the fix and the credit both happen in the open once the problem is
closed. If a report describes something already known and deliberate, you will get the
reasoning rather than silence - see the scope below.

## Scope

Virtual Peripheral Lab creates virtual storage devices on the machine it runs on, makes them
fail on purpose, and starts the application under test against them. Creating a device needs
administrator rights, so the tool usually runs elevated. That is why the list below is longer
than you might expect from a testing tool.

**In scope**, and worth reporting:

- **Anything that makes the tool write to, format or inject a fault into a disk it did not
  create in the same run** - a physical disk above all, but also any other virtual disk. This
  is the promise the whole product stands on.
- **Anything that makes a scenario start a program.** A scenario is data: it has no field for a
  program, its arguments or a working directory, and a scenario that carries one is refused.
  A program is named only in a launch profile, a local file you pass on the command line or pick
  in the window, and the tool never looks for one by itself.
- **A program started without its command being shown first**, every part of it on its own,
  and without your consent - in the window, the button on its consent screen, and on the command
  line, a *yes* to its question or `--allow-launch`. Also a program that differs from what was
  shown.
- **The tool's iSCSI target reachable from another machine.** It listens on `127.0.0.1` only,
  for as long as a run holds a device, and it must never listen on any other address.
- **Anything that makes the tool write outside the file you named** for a report.
- **A crash, a hang or a wrong answer caused by a malformed scenario, launch profile or
  request on the loopback port.** These files can come from anywhere, and the tool reads them
  with administrator rights.
- **A device left attached after the tool said it was released**, or a run that reports more
  than it did - a fault as injected when it was not, a report that reads as complete when part of
  it was refused. A wrong report is a security problem here, because people decide what to ship
  on it.

**Out of scope**, deliberately, and each of these is a decision rather than an oversight:

- **Anything that requires administrator rights on the machine to begin with.** Somebody who
  has them does not need a vulnerability in this tool.
- **A file added to the tool's own folder, or one of its programs replaced, where your account can
  write to that folder.** The tool trusts the folder it runs from, and .NET looks there for some
  Windows libraries first. The installer puts the tool into `Program Files`, which only an
  administrator can change. An archive unzipped into Downloads does not have that protection.
  Doing the same to an installed copy without administrator rights is in scope.
- **The application under test.** It runs with the tool's rights, so as administrator whenever a
  device is created, and the tool does not limit it in any way. It can write to a physical disk
  whenever it likes. The virtual device is a test fixture, not a sandbox and not a quarantine for
  programs you do not trust.
- **Other programs on the same machine reading or writing the virtual device** while a run holds
  it. Any process can reach `127.0.0.1`, and the device holds test data that the run creates and
  throws away.
- **The tool doing what it was told.** Creating a device, making it fail, and starting the
  program from your launch profile after you agreed is the point of the program.
- **Using a verdict as a security assessment.** This is a testing tool for QA. A verdict says
  what an application did when its storage failed. It does not say the application is secure.

A fuller version of the same boundary, including what the project deliberately does not
protect, is kept with the project's own documentation.
