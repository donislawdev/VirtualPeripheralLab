---
title: Faults by hand
notIn: "0.4.5"
seoTitle: "Faults by hand - a virtual USB drive you break yourself"
description: "Create a virtual USB drive, open any program on it, and switch faults on and off while you click. See which program got which error and which files are gone."
lead: "Create a virtual drive, use it with any program you like, and make it fail at the moment you choose. Nothing has to be written down first."
---

## By hand or with a scenario

Both use the same virtual device and the same faults. They answer different questions.

| | Faults by hand | [A scenario](/docs/scenario-format/) |
|---|---|---|
| Who starts the program | you, in any way you like | the tool |
| Who decides when it fails | you, with a button | the file, at a given number of bytes |
| What you get | which programs used the drive, which errors they got, which files are gone | the same about your program, and a verdict for each rule |
| Good for | looking around, a demo, chasing a bug | the same check on every build |

What you find by hand can be [saved as a scenario](#save-it-as-a-scenario) and run again without you.

## In the window

1. Start `vpl-gui.exe` as administrator and choose *Faults by hand* at the top.
2. Choose the device: a USB drive or a fixed disk, its size, its file system and its name. The device from a scenario file works too.
3. Press *Create device*. In a few seconds Windows shows a new drive.
4. Open your application and save something on that drive.
5. Choose a fault and press *Switch the fault on*. Go back to your application and see what it does.

{{< screen name="by-hand.png" alt="The Faults by hand screen of Virtual Peripheral Lab with a virtual USB drive in use. On the left the state of the device says that write-error is on, with the buttons Repair the device and Release the device, and below it the next fault to choose and when it starts. On the right a sentence says which file a program could not write, and a chart shows how much was written to the device and read from it in the last minute." >}}

One fault acts at a time, and a new one takes the place of the one before it.

## When the fault starts

- **Now** - from the moment you press the button.
- **In a few seconds** - so that you have time to go back to your application and press *Save*.
- **After more is written** - in the middle of a save, once this much more data has reached the device. This is the one for a drive that fails halfway through a file.

A fault that is still waiting can be cancelled.

## Repair the device

*Repair the device* makes it work properly again. It takes writes, it has its free space back, and it is not write protected any more. Files that were damaged before stay damaged, as they would on a real drive.

After [`abrupt-disconnect`](/faults/abrupt-disconnect/) the button is called *Plug it back in*. When the drive is back, the window says whether any file that a program wrote is gone, and names the missing ones. It does not check whether the data in the other files is whole.

## See what happened

*What is happening on the device* has three views:

- **Reads and writes** - how much was written and read in the last minute, and how many operations the faults refused, delayed or changed. Windows writes and reads here too, not only your application.
- **Programs and errors** - every program that used the device, how much it wrote and read, and the errors it got, with the file and the error code. Your antivirus and File Explorer can be on the list as well.
- **Journal** - everything that happened, line by line.

**Look for the error nobody was told about.** A program can finish a save without any error while the data is still in the memory of Windows. When Windows then cannot store it on the device, the program never hears about it. The window says so in words: the program *was told that the file is saved, but Windows could not store it on the device afterwards*. It is the save that looks fine and is not there.

## Save it as a scenario

*Save as a scenario...* writes the device and the faults you switched on into a YAML file, each fault at the number of bytes at which it really started:

```yaml
timeline:
  - on: { bytesWritten: 4263936 }
    apply: abrupt-disconnect
```

Run that file with your program on the *Run a scenario* screen or [in CI](/docs/ci/), and the same fault strikes after the same number of bytes, every time.

A scenario cannot repair a device halfway through. When you repaired the device in the meantime, the file holds the last faults, and the window says how many earlier ones it left out.

## From the command line

```
vpl device hold
```

It creates the same USB drive the window offers first, 512 MB with exFAT, and waits for what you type. With a scenario file, `vpl device hold scenarios/plain-disk.yaml`, it creates the device described there and leaves the faults to you.

| You type | What happens |
|---|---|
| `write-error` | the fault is on now |
| `write-error oneIn=5` | one write in five fails |
| `latency delayMs=500` | every operation takes half a second longer |
| `no-space freeBytes=5MB` | the drive is full, except for 5 MB |
| `abrupt-disconnect bytesWritten=3MB` | the drive is pulled out after 3 more MB are written |
| `write-protect seconds=10` | the drive becomes read-only in ten seconds |
| `healthy` | the device works properly again, and is plugged back in if it was pulled out |
| `cancel` | the waiting fault will not start |
| `status` | what is on, what is waiting, how much was written and read |
| `programs` | which programs used the device and which errors they got |
| `save my-scenario.yaml` | the device and its faults as a scenario |
| `release` | the device goes away and the command ends |

The commands are read from standard input, so a script can type them too. The exit code is `0` only when everything you asked for worked and the device was released.

## Good to know

- **It needs administrator rights**, like every device this tool creates. When the window does not have them, it offers to restart with them and keeps the device you chose.
- **The device stays until you release it.** Closing the window or pressing Ctrl+C releases it too. The files saved on it are lost then, and the window asks first.
- **It lives in memory.** A 512 MB drive takes up to 512 MB of memory, more as it fills up, until you release it.
- **One device at a time.** While you hold one, a run on the same computer does not start, and says why.
- **There is no verdict.** The tool does not know which program you are testing, so it reports what happened and leaves the judgement to you.
