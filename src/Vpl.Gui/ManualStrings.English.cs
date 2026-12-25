using Vpl.Core.Devices;

namespace Vpl.Gui;

/// <content>The sentences in English.</content>
public static partial class ManualStrings
{
    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        [Heading] = "Faults by hand",
        [Explanation] =
            "Create a virtual device, save files on it with your own application, and switch faults on and "
            + "off while it works. The faults act on the virtual device only, never on your real drives.",
        [ScreenSwitch] = "Screen",
        [ScreenHeldByDevice] = "You can go to the other screen once the device is released.",
        [ScreenHeldByRun] = "You can go to the other screen once the run is over.",
        [DeviceSection] = "Device",
        [KindLabel] = "Kind",
        [KindUsb] = "USB drive",
        [KindUsbNote] = "Can be ejected, like a stick in a USB port.",
        [KindFixed] = "Fixed disk",
        [KindFixedNote] =
            "Stays in the computer, like an internal disk. Windows 11 may start encrypting it at once, and "
            + "then it writes to the disk before any of your programs does.",
        [KindFromScenario] = "From a scenario file",
        [KindFromScenarioNote] =
            "The device is created as the file describes it. The faults in the file are left out, because "
            + "you switch them on yourself.",
        [SizeLabel] = "Size",
        [SizeNote] = "The whole device is kept in memory and takes up this much of it until you release it.",
        [FileSystemLabel] = "File system",
        [NameLabel] = "Drive name",
        [NameNote] = "Shown in File Explorer beside the drive letter. Leave it empty for a drive without a name.",
        [LabelTooLong] = "With {0} the name can have up to {1} characters.",
        [LabelHasASign] = "The name cannot contain any of these characters: {0}",
        [CreateNote] =
            "In a few seconds it appears in Windows as a new drive. It stays until you release it or close "
            + "this window.",
        [ElevationNeeded] =
            "Creating a virtual device needs administrator rights, which this window does not have. Restart "
            + "the window as administrator. Windows asks for permission, and the device you chose here is "
            + "chosen in the new window as well.",
        [StateCreating] = "The device is being created",
        [StateCreatingNote] = "Windows shows a new drive when it is ready.",
        [StateHealthy] = "The device works properly",
        [StateHealthyNote] = "Open your application, save something on the drive and switch a fault on below.",
        [StateWaitingNote] = "Go on working in your application. The fault switches itself on.",
        [StateActing] = "{0} is on",
        [StateOut] = "The device is pulled out",
        [StateOutNote] = "Its drive is gone from Windows, as if somebody had pulled a USB stick out.",
        [StateReleasing] = "The device is being released",
        [StateReleasingNote] = "Its drive disappears from Windows in a moment.",
        [DriveIs] = "Drive {0}:",
        [DriveWithoutLetter] = "No drive letter",
        [WaitsForBytes] = "Waiting to start: {0}, after {1} more is written.",
        [ActionRepair] = "Repair the device",
        [ActionPlugIn] = "Plug it back in",
        [ActionCancelWaiting] = "Cancel the waiting fault",
        [ActionRelease] = "Release the device",
        [ReleaseQuestion] =
            "Release the device? Its drive disappears from Windows, and the files saved on it are lost.",
        [CloseQuestion] = "Close the window? The device is released first, and the files saved on it are lost.",
        [NotSavedYet] = "The faults you switched on are not saved as a scenario yet.",
        [ActionConfirmRelease] = "Yes, release it",
        [ActionKeepDevice] = "Keep the device",
        [SessionOver] = "The device is released. You can create another one.",
        [SessionOverWithTrouble] =
            "The session is over, but not everything went as asked. The journal below says what happened.",
        [SessionNeverBegan] = "The device was not created. The journal below says why.",
        [SessionThrew] = "The program ran into an error it did not expect, and the session ended: {0}",
        [FaultSection] = "Next fault",
        [FaultLabel] = "Fault",
        [StartLabel] = "Start",
        [StartNow] = "Now",
        [StartNowNote] = "It acts from the moment you press the button.",
        [StartInSeconds] = "In a few seconds",
        [StartInSecondsNote] = "Gives you time to go back to your application.",
        [StartAfterBytes] = "After more is written",
        [StartAfterBytesNote] =
            "It strikes in the middle of a save, once this much more has been written to the device.",
        [SecondsHint] = "How many seconds, up to {0}.",
        [AmountHint] = "For example 500 KB or 5 MB.",
        [DelayHint] =
            "How long each operation takes in addition, in milliseconds, from {0} to {1}. 1000 is one second.",
        [FreeBytesHint] = "How much space stays free, for example 500 KB or 5 MB. Leave it empty for none.",
        [OneInHint] = "5 means that one operation in five is hit. Leave it empty for every one.",
        [ActionSwitchOn] = "Switch the fault on",
        [OneAtATime] = "One fault acts at a time. A new one takes the place of the one before it.",
        [WhilePulledOut] = "The device is pulled out. Plug it back in to switch another fault on.",
        [TrafficSection] = "What is happening on the device",
        [PaneLabel] = "Show",
        [PaneTraffic] = "Reads and writes",
        [PanePrograms] = "Programs and errors",
        [ColumnProgram] = "Program",
        [ColumnWritten] = "Written",
        [ColumnRead] = "Read",
        [ColumnErrors] = "Errors",
        [ErrorRepeated] = "{0} It happened {1} times.",
        [TrafficWritten] = "Written: {0} in total, {1} in the last second",
        [TrafficRead] = "Read: {0} in total, {1} in the last second",
        [TrafficScale] = "Last 60 seconds. The top line is {0} per second.",
        [TrafficAt] = "{0} s ago: {1} written, {2} read.",
        [TrafficNote] = "Windows writes and reads here too, not only your application.",
        [EffectRefused] = "Refused operations",
        [EffectDelayed] = "Delayed operations",
        [EffectChanged] = "Changed on reading",
        [EffectHeldBack] = "Accepted, not stored",
        [EffectsNote] = "Counted since the device was ready.",
        [JournalSection] = "Journal",
        [JournalEmpty] = "What happens to the device appears here, line by line.",
        [ActionSave] = "Save as a scenario...",
        [SaveNote] =
            "The file repeats this device and its faults without you, at the same amounts of written data. "
            + "Run it on the other screen or in your build pipeline.",
        [ScenarioSaveFilter] = "Scenarios (*.yaml)|*.yaml|All files (*.*)|*.*",
        [ScenarioFileName] = "my-scenario",
        [StayOnTop] = "Keep this window above the others",
        [GalleryChoices] = "Choices and check boxes",
        [GalleryForm] = "Rows of a form",
        [GallerySwitch] = "The way between the screens, free and held",
        [GalleryCard] = "The device of a manual session, in every state",
        [GalleryQuestion] = "A question before something that cannot be taken back",
        [DecimalSign] = ".",
        [EffectOf(FaultNames.WriteError)] =
            "Every write is refused with an I/O error (code 1117). Reading still works.",
        [EffectOf(FaultNames.NoSpace)] =
            "The drive is full. Programs get \"There is not enough space on the disk\" (code 112).",
        [EffectOf(FaultNames.WriteProtect)] =
            "The drive becomes read-only. Programs get \"The media is write protected\" (code 19).",
        [EffectOf(FaultNames.AbruptDisconnect)] =
            "The drive disappears, as if somebody pulled a USB stick out. Open files stop working and the "
            + "last changes may be lost.",
        [EffectOf(FaultNames.UnflushedWriteCache)] =
            "Every write succeeds, but new data stays in the memory of the device until a program asks to "
            + "store it. To see what is lost, switch abrupt-disconnect on afterwards.",
        [EffectOf(FaultNames.Latency)] =
            "Every read and write takes longer. Programs may look frozen.",
        [EffectOf(FaultNames.SilentCorruption)] =
            "Reading the very end of the device gives back other data than was written, and no error appears. "
            + "On exFAT that is the file that fills the drive completely. On FAT32 and NTFS no file lies there.",
    };
}
