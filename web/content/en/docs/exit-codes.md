---
title: Exit codes
seoTitle: vpl exit codes - what each ending of a run means
description: "Every exit code of vpl and what it means: a judged run, a run that proved nothing, a refused scenario, an unsafe target, a launch with no consent."
lead: "Every ending of a run has its own exit code, so a pipeline can tell a run that judged your application from one that proved nothing."
---

## The table

{{< exit-codes >}}

## When more than one applies

When more than one ending applies, the code that most strongly says *do not draw conclusions from this run* wins, and the summary still names every category. A run where a fault never took effect and a rule could not judge ends with `12`, because a run that injected nothing has nothing to judge.

## What a pipeline should fail on

At least `12` - the fault never reached the device, so the run proved nothing about your application - and everything from `20` up. [CI](/docs/ci/) shows the whole command.

## Your program's code is not this code

The code your program ends with is evidence about the program under test. The run reports it separately, as `applicationExitCode` in the JSON report and as its own line in the log, and it never becomes the run's exit code.

## The codes can still change

Until the exit codes are declared stable, a new version may change them in a way that breaks existing pipelines. Every such change is listed in the [changelog](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md).
