---
title: Virtual Peripheral Lab
seoTitle: "Virtual Peripheral Lab - simulate a failing USB drive"
description: "Simulate a USB drive or disk that fails on cue - slow, full, write protected or refusing writes - and see what your Windows app does. Free and open source."
hero:
  eyebrow: "Window and command line · Windows 11"
  title: Your app saves fine.
  turn: Until the drive dies.
  lead: "**Virtual Peripheral Lab** gives Windows a virtual USB stick or disk that fails on cue - slow, full, read only or refusing writes - and shows what your application did when it happened. The same failure at the same byte, every run."
  facts:
    - Free and open source, GPL-3.0
    - Works offline, no telemetry
    - Never touches your own disks
run:
  eyebrow: A real run
  title: What the device did, and what your app went through
  text: "The `dying-pendrive` scenario against a program saving one large file, on a test machine. The pendrive slowed down after the first megabyte, refused one write in five after four and turned read only after eight. What the device did and what your program's own processes did are counted apart, because Windows also writes on a new device by itself."
  caption: Windows 11 on a test machine, shortened where the dots are
  link:
    text: What a run reports
    page: /docs/reports
steps:
  eyebrow: How it works
  title: Write the failure down once, run it on every build
  items:
    - title: Describe the failure
      text: "A scenario is a short YAML file: the device, what goes wrong and after how many bytes. Start from one of the library, or copy one and change the numbers."
    - title: Point it at your program
      text: "A launch profile names your `.exe`. The tool shows the exact command and waits for your yes, then creates the device and starts your program on it."
    - title: Read what happened
      text: "What each fault did, what your program wrote and failed on, and an exit code a pipeline can act on. Saved as JSON or as JUnit XML."
faults:
  eyebrow: The faults
  title: The failures your users meet, on demand
  text: "Each fault happens inside the device, so the error comes up through the whole of Windows and your application meets it the way it would on a broken stick."
  more: Every fault in detail
scenarios:
  eyebrow: The library
  title: Scenarios ready to run
  text: "Each one reproduces a real storage problem. Run it as it is, or copy it and change the numbers."
  more: The whole library
guides:
  eyebrow: Guides
  title: How do you test for that?
  text: "Every way we know to get a slow, full or unplugged drive on Windows, this tool among them, and what each one shows you."
  more: All the guides
pipeline:
  eyebrow: In CI
  title: An exit code for every ending
  text: "`--allow-launch` gives consent in advance for an agent with nobody to answer, and `--junit` writes a report for the test tab of your CI. A pipeline should fail at least on `12` - the fault never reached the device, so the run proved nothing - and on everything from `20` up."
  caption: the command, and the codes a pipeline meets most
  link:
    text: Run it in CI
    page: /docs/ci
promises:
  eyebrow: What it promises
  title: Made for machines with real data on them
  text: "A tool that attaches disks and starts programs has to be careful about everything else. These are the rules it keeps."
  items:
    - title: Never your disks
      text: "Faults, formatting and every write go only to the device the same run created. Any other target is refused with exit code `20` - a rule, not a warning."
    - title: Nothing starts without a yes
      text: "Before your program starts, the tool shows the exact command, every part on its own, and waits. A scenario cannot name a program at all."
    - title: A run never claims more than it did
      text: "A fault that never fired, a rule that could not judge, a device that stayed attached - each one is named on screen and in the report."
    - title: Nothing from the internet
      text: "No telemetry, no update check, no account. The only socket is the device's own, on `127.0.0.1`, for the length of a run."
    - title: Real errors, not a mock
      text: "Windows sees a real disk with a real file system. Nothing in your application changes, and the errors are the ones Windows really sends."
    - title: Open source
      text: "GPL-3.0. Using it in your CI does not make you open your application's code."
  link:
    text: How it keeps your machine safe
    page: /docs/safety
cta:
  title: Break a drive on purpose
  text: "Download it, start it as administrator, choose dying-pendrive and point it at your program. The first run takes about two minutes."
---
