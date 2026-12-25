---
title: Questions
seoTitle: Questions about Virtual Peripheral Lab
description: "Is it a mock? Does it touch my real disks, need the internet or administrator rights? Is it free for work? Short answers to what people ask first."
lead: "What people ask first, answered briefly. The rest of the documentation goes deeper."
layout: faq
faq:
  - question: Is this a mock?
    answer: "No. Windows sees a disk, mounts a file system on it and gives it a drive letter if the scenario asks for one. Your application reaches it through the same calls it uses for any drive, and the faults happen inside the device, so the errors come up through the whole of Windows to your application, as a real failure's do. Nothing in your application has to change, and nothing in it is replaced."
  - question: Does it touch my real disks?
    answer: "No. The faults, the formatting and every write go only to the device the same run created. Before it acts on a disk, the tool checks that the disk is that device, and anything else is refused with exit code `20` - a rule, not a warning. [How it keeps your machine safe](/docs/safety/) says more."
  - question: Does it need the internet?
    answer: "Never. No telemetry, no update check, no crash reporting, no account. The only socket it opens is the iSCSI target on `127.0.0.1`, for the length of a run."
  - question: Does it need administrator rights?
    answer: "To create a device, yes - starting the iSCSI initiator service and adding a disk to Windows both need them. To preview or read a scenario, no."
  - question: Does it work on Windows 10 or Windows Server?
    answer: "On Windows Server 2025 it worked in our tests: the device, the faults, the window and the command line. Windows 10 and older servers have not been tried yet. Unless a page says otherwise, what it says was measured on Windows 11, 64-bit. A report from another Windows is welcome in the [issue tracker](https://github.com/donislawdev/VirtualPeripheralLab/issues)."
  - question: Can it simulate a keyboard, a mouse or a serial port?
    answer: "Not in this version. It is storage only: USB sticks, memory cards and fixed disks."
  - question: Is it free? Can I use it at work?
    answer: "Yes to both. GPL-3.0. Using it in your CI does not make you open your application's code: the tool runs as a separate process that tests your application, and your application does not become a work derived from it. A scenario you write is your own file."
  - question: Is this a Microsoft product?
    answer: "No. Virtual Peripheral Lab is an independent open source project and is not affiliated with, endorsed by or sponsored by Microsoft. Windows is a trademark of the Microsoft group of companies."
  - question: Something it reported is wrong. Where do I say so?
    answer: "In the [issue tracker](https://github.com/donislawdev/VirtualPeripheralLab/issues), with the report of the run - it is the most useful thing you can paste there. A fault that reached your application as a different error, or a failure your application meets in the field that the tool cannot reproduce, is just as welcome."
---
