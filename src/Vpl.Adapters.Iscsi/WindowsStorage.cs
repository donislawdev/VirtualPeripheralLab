using System.Management;
using System.Runtime.Versioning;
using ObservedLayout = Vpl.Core.Devices.ObservedLayout;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// What this adapter asks of Windows storage management about our device, and asks it to do.
/// </summary>
/// <remarks>
/// Nothing here decides anything - it answers questions and performs asked for actions, and
/// the decisions live above it. How the objects are found is <see cref="StorageObjects"/>'s. What goes
/// below the file system is in <see cref="PhysicalDrive"/> and <see cref="WindowsVolume"/>.
///
/// The platform declaration sits on the types and never on the
/// assembly. Marking the assembly was tried first and the compiler rejected it for a
/// good reason: ScsiAnswers is byte arithmetic with no operating system in it, and
/// declaring it Windows only would have been a false statement that also stopped its
/// tests compiling. The analyser drew the line between the pure and the impure half
/// of this adapter more sharply than the file layout did.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsStorage
{
    /// <summary>
    /// A status code of our own, for a failure the provider has no code for.
    /// </summary>
    /// <remarks>
    /// Chosen outside the documented range - the provider uses 0 to 5 and the 40000 and
    /// 42000 bands - so it can never be mistaken for one of its answers.
    /// </remarks>
    public const uint UnknownAssignmentFailure = 99999;

    /// <summary>The argument that carries a drive letter or a folder, the same in AddAccessPath and RemoveAccessPath.</summary>
    private const string AccessPathArgument = "AccessPath";

    /// <summary>
    /// Creates a file system on a volume, and says whether it actually happened.
    /// </summary>
    /// <remarks>
    /// 🔴 THROUGH THE STORAGE MANAGEMENT CLASSES RATHER THAN FormatEx, and that is a
    /// measurement rather than a preference - ADR-26, corrected 2026-08-23.
    ///
    /// FormatEx needs no package and REQUIRES A DRIVE LETTER. Measured: it refuses a
    /// volume path, and it refuses it on a FIXED disk too, so the letter is the
    /// obstacle rather than removability. Windows does not give a letter to a
    /// partition with no file system on removable media, and this product is about
    /// removable media - so waiting for a letter waits forever. MSFT_Volume.Format
    /// works on the volume, which exists from about a second after the device
    /// attaches.
    ///
    /// THE INJECTION ARGUMENT SURVIVES THE CHANGE. Every value here travels as a
    /// typed CIM property, so no command text is assembled out of anything a scenario
    /// carries. volumeLabel comes from a scenario file and has no validation - in a
    /// diskpart script a newline inside it would be extra commands, and here it is a
    /// string property and nothing else.
    ///
    /// The query asks for ALL volumes and the match is made in code. A WQL filter
    /// would mean building a query string containing a path, which is the shape this
    /// method exists to avoid, even though the path is one we generated ourselves.
    /// </remarks>
    public static bool FormatVolume(string volumePath, string fileSystem, string? label)
    {
        using ManagementObject? volume = StorageObjects.FindVolume(volumePath);
        if (volume is null)
        {
            return false;
        }

        // 🔴 THE FAILURE HERE USED TO LEAVE THE PROCESS THROUGH THE TOP. Asking the
        // provider for parameters or invoking a method throws when the management
        // service is in a bad state, and nothing on the way out caught it: the
        // exception passed through creating a device, through the command, and into
        // an entry point with no handler - abandoning a device that already existed
        // and was already attached. Not creating a file system is a failure the
        // caller already knows how to report.
        try
        {
            return StorageObjects.Invoke(volume, "Format", arguments =>
            {
                arguments["FileSystem"] = fileSystem;
                arguments["FileSystemLabel"] = label ?? string.Empty;

                // Quick rather than full. A full format writes every sector, which on a
                // device whose whole purpose is injected faults would be a long run of
                // exactly the operations under test.
                arguments["Full"] = false;
                arguments["Force"] = true;
            }) == 0;
        }
        catch (Exception failure) when (StorageObjects.IsManagementFailure(failure))
        {
            return false;
        }
    }

    /// <summary>
    /// The file system a volume really carries, or null when it has none.
    /// </summary>
    /// <remarks>
    /// 🔴 ASKED AFTER FORMATTING RATHER THAN ASSUMED. The scenario vocabulary
    /// distinguishes FAT12 from FAT16 and no formatting interface takes either - the
    /// width follows the volume size. So a scenario asking for FAT12 on a large
    /// enough device gets FAT16, and without this the tool would report having
    /// delivered what was asked for.
    ///
    /// This is inviolable rule 1 where the product is most tempted to skip it: the
    /// operation SUCCEEDED and still did not do quite what the scenario said.
    /// </remarks>
    public static string? ReadFileSystemName(string volumePath)
    {
        using ManagementObject? volume = StorageObjects.FindVolume(volumePath);
        if (volume is null)
        {
            return null;
        }

        // 🔴 FileSystem, NOT FileSystemType. The type property is a numeric enum and
        // reporting it puts "16" in a field whose whole job is to name the file system
        // - measured 2026-08-23 on the first live run through this path.
        string? name = volume["FileSystem"]?.ToString();

        // Windows reports an unformatted volume as "Unknown" rather than as nothing.
        // Passing that through would put the word Unknown in a report where the
        // honest answer is that there is no file system.
        if (string.IsNullOrWhiteSpace(name)
            || name.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return name;
    }

    /// <summary>
    /// Whether a drive letter is free right now, asked before anything is created.
    /// </summary>
    /// <remarks>
    /// 🔴 ASKED EARLY SO THE REFUSAL IS CHEAP AND THE MESSAGE IS GOOD. Without it, a
    /// scenario naming a letter somebody else's disk holds would create a device, log in
    /// an iSCSI session, format a volume, and only then be told 42002 by the storage
    /// layer - leaving a person with a status code and a device to clean up.
    ///
    /// ⚠️ IT IS NOT A GUARANTEE AND MUST NOT BE READ AS ONE. Between this answer and the
    /// assignment, any process on the machine can take the letter - a memory card, a
    /// mapped network drive, another tool. That race is real, it is why the assignment
    /// still handles "already in use", and neither check replaces the other.
    ///
    /// Every letter currently in use appears here, including ones held by an empty card
    /// reader or a disconnected network drive, because those hold the letter just as
    /// firmly as a disk with files on it.
    /// </remarks>
    public static bool IsDriveLetterFree(char letter)
    {
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.Name.Length > 0
                && char.ToUpperInvariant(drive.Name[0]) == char.ToUpperInvariant(letter))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the partition on a disk a drive letter, either a named one or any free one.
    /// </summary>
    /// <remarks>
    /// 🔴 THE TWO ARGUMENTS ARE MUTUALLY EXCLUSIVE AND THE DOCUMENTATION SAYS SO - giving
    /// both produces Invalid Parameter. So this sets exactly one of them and leaves the
    /// other untouched rather than passing a neutral value, because "not specified" and
    /// "specified as false" are not obviously the same thing to the provider.
    ///
    /// The status codes are the provider's own and they are worth keeping whole rather
    /// than collapsing into a boolean: 42002 says the letter is taken, 42007 says it is
    /// not a letter at all, 40001 says this process may not do it. Those are three
    /// different repairs for the person reading the report.
    ///
    /// The query asks for every partition and matches in code, for the same reason
    /// FormatVolume does: a WQL filter would mean building a query string around a value.
    /// </remarks>
    /// <returns>
    /// The provider's status code, or null when the partition could not be found at all -
    /// which is a different failure from any code it could have returned.
    /// </returns>
    public static uint? AssignDriveLetter(OurDrive drive, char? letter) =>
        ChangeAccessPath("AddAccessPath", drive, arguments =>
        {
            if (letter is { } named)
            {
                // "E:" rather than "E:\". The documentation says the trailing backslash
                // is not required, and the shorter form has one less thing to get wrong.
                arguments[AccessPathArgument] = named + ":";
            }
            else
            {
                arguments["AssignDriveLetter"] = true;
            }
        });

    /// <summary>
    /// Takes a drive letter away from the partition on a disk.
    /// </summary>
    /// <remarks>
    /// 🔴 IT EXISTS BECAUSE OF A MEASUREMENT, not because the design called for it. On
    /// 2026-09-01 a scenario asking for a named letter failed with status 42012 - "cannot
    /// assign multiple drive letters to a partition" - which means Windows had already
    /// given the volume one of its own choosing before we asked. A tool that only ever
    /// ADDS an access path cannot honour a scenario naming a letter, because by the time
    /// it asks, the partition is already spoken for. Since W18 it also takes away the letter
    /// Windows gave a device whose scenario asked for none.
    ///
    /// ⚠️ 42012 IS NOT IN THE AddAccessPath RETURN TABLE. It is in the storage
    /// management API's common return codes, one page away. Reading only the method's
    /// own documented list would have left this as an unexplained number.
    /// </remarks>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? RemoveDriveLetter(OurDrive drive, char letter) =>
        ChangeAccessPath("RemoveAccessPath", drive, arguments => arguments[AccessPathArgument] = letter + ":");

    /// <summary>Mounts the partition on a disk in an empty folder as well - ADR-64.</summary>
    /// <remarks>
    /// The same method as a letter, with a folder for the access path. The trailing separator is
    /// written because the AddAccessPath reference asks for one on a folder, though the m1 probe
    /// measured both forms accepted.
    /// </remarks>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? AddMountPath(OurDrive drive, string folder) =>
        ChangeAccessPath("AddAccessPath", drive, arguments => arguments[AccessPathArgument] = AsFolderPath(folder));

    /// <summary>Takes the folder access path off the partition on a disk - ADR-64.</summary>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? RemoveMountPath(OurDrive drive, string folder) =>
        ChangeAccessPath("RemoveAccessPath", drive, arguments => arguments[AccessPathArgument] = AsFolderPath(folder));

    /// <summary>Whether the partition on a disk carries this folder among its access paths, read back.</summary>
    /// <remarks>Read back rather than echoed, for the reason ReadDriveLetter gives: the mount can have failed.</remarks>
    public static bool CarriesMountPath(OurDrive drive, string folder)
    {
        using ManagementObject? partition = StorageObjects.FindPartition(drive);

        if (partition?["AccessPaths"] is not string[] paths)
        {
            return false;
        }

        string wanted = Path.TrimEndingDirectorySeparator(folder);
        return paths.Any(path => string.Equals(Path.TrimEndingDirectorySeparator(path), wanted, StringComparison.OrdinalIgnoreCase));
    }

    private static string AsFolderPath(string folder) =>
        Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;

    /// <summary>Adds or takes away one access path of the partition on this run's disk.</summary>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    private static uint? ChangeAccessPath(string method, OurDrive drive, Action<ManagementBaseObject> fill)
    {
        using ManagementObject? partition = StorageObjects.FindPartition(drive);
        if (partition is null)
        {
            return null;
        }

        try
        {
            return StorageObjects.Invoke(partition, method, fill) ?? UnknownAssignmentFailure;
        }
        catch (Exception failure) when (StorageObjects.IsManagementFailure(failure))
        {
            return UnknownAssignmentFailure;
        }
    }

    /// <summary>
    /// The drive letter a disk's partition actually carries, or null when it has none.
    /// </summary>
    /// <remarks>
    /// 🔴 READ BACK RATHER THAN ECHOED, and for the same reason the file system name is:
    /// with "auto" nobody knows the answer in advance, and with a named letter the
    /// assignment can have failed. A report repeating what was asked for would state the
    /// wrong thing on exactly the runs where it matters.
    ///
    /// The property is Char16 and is NULL when unassigned. It arrives here as a char, as
    /// a number, or as nothing at all depending on how the provider marshals it, so all
    /// three are handled and a zero character counts as no letter.
    /// </remarks>
    public static char? ReadDriveLetter(OurDrive drive)
    {
        using ManagementObject? partition = StorageObjects.FindPartition(drive);

        object? value = partition?["DriveLetter"];

        char letter = value switch
        {
            char c => c,
            ushort u => (char)u,
            _ => '\0',
        };

        return letter == '\0' ? null : letter;
    }

    /// <summary>Turns the system's read only attribute on or off for one disk.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE HALF OF write-protect THAT ACTUALLY BITES, and the split is
    /// measured rather than designed. The write protect bit the target sets in its
    /// MODE SENSE answer makes the medium SAY it is protected, and Get-Disk believes
    /// it - but writes keep landing, because a mounted volume decided whether it was
    /// read only when it mounted and never asks again. Measured on 2026-09-06: twenty
    /// nine writes reached the medium across two runs with that bit set, surviving a
    /// UNIT ATTENTION, a forced rescan, an offline and online cycle, and a drive letter
    /// removed and re added. This attribute refuses on the first attempt.
    ///
    /// SetAttributes rather than the Set-Disk cmdlet, and that is not a stylistic
    /// choice. The cmdlet was measured first, and "a cmdlet works" is a different claim
    /// from "the method this code calls works" - so the method and its parameter name
    /// were read out of Get-CimClass and measured on their own arm. Return value 0,
    /// read back True, an application write refused with ERROR_WRITE_PROTECT 19, and
    /// reversible.
    ///
    /// Reached ONLY through the guarded executor, like the raw write above, and like it the
    /// disk object it acts through has to report this run's serial first. 🔴 THIS IS THE
    /// CALL W16 CAUGHT ON A FOREIGN DISK: the teardown took the attribute off a disk that had
    /// taken our number after our device went, because the object was found by number alone.
    /// </remarks>
    /// <returns><c>true</c> when the system accepted the change.</returns>
    public static bool SetDiskReadOnly(OurDrive drive, bool readOnly)
    {
        try
        {
            ManagementScope scope = StorageObjects.Connect();

            using ManagementObject? disk = StorageObjects.FindDisk(scope, drive);
            if (disk is null)
            {
                return false;
            }

            // Anything but zero is reported as a refusal rather than swallowed - a fault the
            // system declined to apply must not be described as armed.
            return StorageObjects.Invoke(disk, "SetAttributes", arguments => arguments["IsReadOnly"] = readOnly) == 0;
        }
        catch (Exception failure) when (StorageObjects.IsManagementFailure(failure))
        {
            return false;
        }
    }

    /// <summary>Asks the system whether it now holds this disk as read only.</summary>
    /// <remarks>
    /// 🔴 A SECOND QUESTION, NOT A RESTATEMENT OF THE FIRST. SetDiskReadOnly returns
    /// what the call answered. This returns what the system believes afterwards, and a
    /// report may only rest on the second. The difference is the one this project
    /// already paid for on hardware, where a release reported success without asking
    /// and left a disk attached.
    ///
    /// Null when the disk cannot be found or the storage service cannot be reached,
    /// which is deliberately not false. "I could not ask" and "the answer is no" call
    /// for different sentences, and collapsing them would let an unreachable service
    /// read as a fault that failed to arm.
    /// </remarks>
    public static bool? ReadDiskIsReadOnly(OurDrive drive)
    {
        try
        {
            ManagementScope scope = StorageObjects.Connect();

            using ManagementObject? disk = StorageObjects.FindDisk(scope, drive);
            if (disk is null)
            {
                return null;
            }

            return disk["IsReadOnly"] as bool?;
        }
        catch (Exception failure) when (StorageObjects.IsManagementFailure(failure))
        {
            return null;
        }
    }

    /// <summary>What the system reports for a disk, or that it could not be asked.</summary>
    /// <remarks>
    /// 🔴 DOES NOT GO THROUGH FindPartition, AND THAT IS THE POINT OF THIS METHOD. That
    /// helper collapses a failed query into null, which its callers correctly read as "no
    /// partition". Here the difference matters: a device with no partition is a finding
    /// about the device, while a query that failed is a finding about this tool, and the
    /// caller has three answers precisely so the two never merge. This is the same
    /// distinction W5 drew for the volume list.
    ///
    /// THE STYLE IS NAMED THE WAY AN OPERATOR SEES IT. The stored value is a number and
    /// zero is documented as Unknown, but every tool a reader will compare this against
    /// prints RAW for it. A report using the other word would send somebody looking for
    /// a difference that is not there. An unrecognised number stays null rather than
    /// being guessed at.
    ///
    /// A number that holds no disk of ours is "could not be asked" rather than an empty
    /// layout: the layout of whatever disk answers instead would be evidence about the wrong
    /// medium (W16).
    /// </remarks>
    public static ObservedLayout ReadObservedLayout(OurDrive drive)
    {
        try
        {
            ManagementScope scope = StorageObjects.Connect();

            using ManagementObject? disk = StorageObjects.FindDisk(scope, drive);
            if (disk is null)
            {
                return ObservedLayout.Unknown;
            }

            string? style = StyleName(disk["PartitionStyle"]);

            using ManagementObject? partition = StorageObjects.FindPartitionOf(scope, drive.Number, disk);

            // No match is an answer rather than a failure: this disk carries no partition
            // the system will admit to.
            return partition is null
                ? ObservedLayout.Read(style, null, null)
                : ObservedLayout.Read(style, AsLong(partition["Offset"]), AsLong(partition["Size"]));
        }
        catch (Exception failure) when (StorageObjects.IsManagementFailure(failure))
        {
            return ObservedLayout.Unknown;
        }
    }

    /// <summary>The partition style under the name every operator tool prints for it.</summary>
    private static string? StyleName(object? value)
    {
        ushort style = value switch
        {
            ushort raw => raw,
            uint raw when raw <= ushort.MaxValue => (ushort)raw,
            int raw when raw is >= 0 and <= ushort.MaxValue => (ushort)raw,
            _ => ushort.MaxValue,
        };

        return style switch
        {
            0 => "RAW",
            1 => "MBR",
            2 => "GPT",
            _ => null,
        };
    }

    /// <summary>A management value as a signed length, or null when it is not one.</summary>
    private static long? AsLong(object? value) => value switch
    {
        ulong raw when raw <= long.MaxValue => (long)raw,
        long raw => raw,
        uint raw => raw,
        int raw => raw,
        _ => null,
    };
}
