---
title: Scenario library
seoTitle: Scenario library - failing USB drives and disks to run
description: "Ready scenarios for a virtual USB drive or disk: a dying pendrive, a locked memory card, a full stick, a slow one, lost writes, and healthy baselines."
lead: "Each scenario reproduces a real storage problem, and each one is a file in the `scenarios` folder of every release. Run it as it is, or copy it and change the numbers."
---

## How to run one

In a terminal started as administrator, with a [launch profile](/docs/launch-profile/) that names your program:

```
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml
```

In the window, choose the file under *Scenario*. Every scenario here has a file system and a drive letter, so a program that saves files finds the device like any other drive.

## Write your own

A scenario is a short YAML file. [The scenario format](/docs/scenario-format/) has every field, and a new scenario for a real storage problem is one of the most useful things to [contribute](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CONTRIBUTING.md) - every user of the tool gets it.

## The library
