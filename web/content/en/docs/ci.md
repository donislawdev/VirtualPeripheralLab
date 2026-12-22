---
title: Run it in CI
linkTitle: CI
seoTitle: Run storage fault tests in CI on a Windows agent
description: "Run a failing USB drive or disk scenario on every build on a Windows agent: consent in advance, JUnit XML for the test tab and exit codes to act on."
lead: "The same scenario that failed your program on your desk can fail it again on every build. A run needs three things in a pipeline: consent in advance, a report the CI understands, and an exit code to act on."
---

## The command

{{< readme-code "## In CI" 1 >}}

- **`--allow-launch`** is the consent for a session with nobody to answer. Without it, a run that would start a program in a non-interactive session ends with exit code `21` instead of waiting.
- **`--junit results.xml`** writes a JUnit XML report next to the JSON one, for the test tab of your CI system. Each rule is a test case, a fault that did not take effect is an error, and one test case carries the run's exit code. `--junit -` sends it to standard output instead.
- **`ci-app.yaml`** is a [launch profile](/docs/launch-profile/) that names the build of your program the pipeline produced.

## What to fail the build on

The exit code is the contract, and every ending has its own. A pipeline should at least fail on `12` - the fault never reached the device, so the run proved nothing about your application - and on everything from `20` up. [Exit codes](/docs/exit-codes/) has the whole table.

When more than one ending applies, the code that most strongly says *do not draw conclusions from this run* wins, and the summary still names every category.

## The agent

The agent has to be a Windows 11 machine where the job runs **as administrator**, because creating a device needs those rights. A virtual machine kept for this is the best place: every run attaches a real disk to Windows for as long as it lasts, and your program runs with the job's rights.

Hosted runners of CI services are mostly Windows Server, where this tool has not been tried yet. A report from one is welcome in the [issue tracker](https://github.com/donislawdev/VirtualPeripheralLab/issues).

## One run at a time

While one run holds a device, a second one on the same machine creates nothing and says so. Two jobs on one agent cannot fight over a device, and the second one is told to wait rather than left to guess.

## Keep the report

The JSON report goes to standard output, so `vpl run ... > report.json` keeps it as a file to attach to the build, next to `results.xml`. Both say the same run, and the JSON one has every number.

If the step runs in **Windows PowerShell 5.1**, write `vpl run ... | Out-File report.json -Encoding ascii` instead. There `>` saves the file as UTF-16, and many JSON readers, `jq` among them, refuse it. The report holds only ASCII characters, so nothing is lost. `cmd`, PowerShell 7 and Git Bash save it right with `>`.
