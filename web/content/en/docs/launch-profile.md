---
title: The launch profile
seoTitle: The launch profile - how the tool starts your program
description: "A launch profile is a small YAML file of your own that names the program to test, its arguments, its working directory and the folder for the device."
lead: "A launch profile is a small file of your own that says how to start the program you are testing. It stays on your machine, and the tool never looks for one by itself - you name it every time."
---

## The file

{{< readme-code "## Two minutes with it" 2 >}}

| Field | What it is |
|---|---|
| `executable` | The full path to the program's `.exe`. Required |
| `arguments` | A list, each argument on its own - nothing is split or joined |
| `workingDirectory` | A full path. Absent means the tool does not choose one |
| `mountPath` | A folder on a lettered drive where the device also appears |

The program is named by its full path because a bare name is looked up by Windows in its own way, never in the working directory, and could start something else. Each argument is its own entry because joining them into one line and splitting it again is where a quote or a space changes what runs.

## Where your application saves

A new drive letter is easy to test against, but most programs never save to one. They save into their own folder, the user's documents or a path from their settings. For those, give the device a **folder** as well as a letter: `mountPath` in a launch profile, or *Folder for the device* in the window.

The device then appears in that folder too, so what your program writes there lands on the failing device. A folder that does not exist is created and removed afterwards. If Windows will not mount the device there, the run stops rather than letting your program write into the folder on your own disk.

If a run ends with nothing reaching the device, the result says that the application most likely saved somewhere else.

## When your program starts another one

The run ends when the program you named ends. A program it started and left running - a helper in the background, or the real application behind a small launcher - does not keep the device. The run gives it two seconds to end, then releases the device, and the run log names every program that is still running, with its PID.

If the program named there is the one you meant to test, point `executable` at it. The run then lasts as long as that program does.

## Consent before your program starts

A run with a launch profile shows the exact command before it starts your program, every part on its own, and waits for a yes. In the window that is a screen with two buttons. In a terminal it is a question, and anything but yes refuses.

In a session with nobody to answer - a CI agent, a scheduled task - there is nothing to wait for, so the run ends with exit code `21` instead. `--allow-launch` is the consent given in advance, for that case only. [CI](/docs/ci/) shows it in a pipeline.

## Your program runs as administrator

The tool needs administrator rights to create the device, and the program it starts inherits them. It is not a sandbox. Test programs you would run as administrator anyway, preferably on a test machine or in a virtual machine.
