using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>Finds the storage management objects of this machine that stand for our device, and calls their methods.</summary>
[SupportedOSPlatform("windows")]
internal static class StorageObjects
{
    /// <summary>A connection to the storage management service of this machine.</summary>
    public static ManagementScope Connect()
    {
        var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
        scope.Connect();
        return scope;
    }

    /// <summary>Whether a failure came from the management service rather than from us.</summary>
    /// <remarks>
    /// 🔴 THREE TYPES, NOT ONE, AND THE OTHER TWO ARE THE POINT. Catching only the
    /// management exception reads as complete and is not: connecting to a scope throws
    /// an access failure when the account may not, and a COM failure when the service
    /// itself is unwell. Both used to travel all the way out.
    ///
    /// Named rather than repeated in each catch clause, so the three stay one list.
    /// </remarks>
    public static bool IsManagementFailure(Exception failure) =>
        failure is ManagementException or UnauthorizedAccessException or COMException;

    /// <summary>Calls one method of an object and gives back the status it answered with, or null when it gave none.</summary>
    /// <remarks>
    /// Zero is success for this family of methods. A missing status is a failure rather than a
    /// success: reading it as zero would report a formatted device or an assigned letter on every call
    /// that answered nothing.
    /// </remarks>
    /// <param name="target">The object.</param>
    /// <param name="method">Its method.</param>
    /// <param name="fill">Sets the arguments, each as a typed property.</param>
    public static uint? Invoke(ManagementObject target, string method, Action<ManagementBaseObject> fill)
    {
        using ManagementBaseObject arguments = target.GetMethodParameters(method);
        fill(arguments);

        using ManagementBaseObject? result = target.InvokeMethod(method, arguments, null);
        return result?["ReturnValue"] as uint?;
    }

    /// <summary>The storage management object for a volume path, or null.</summary>
    public static ManagementObject? FindVolume(string volumePath)
    {
        try
        {
            return First(Connect(), "MSFT_Volume", candidate =>
                string.Equals(candidate["Path"]?.ToString(), volumePath, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            // The management service can be unavailable, and that is a failure to
            // create the file system rather than a crash. The caller reports it.
            return null;
        }
    }

    /// <summary>The storage management object for the first partition of this run's disk, or null.</summary>
    /// <remarks>
    /// Null for a failed query and for a disk that is not ours alike, which its callers read
    /// as "no partition" - the right answer for both, since neither leaves a letter to touch.
    /// </remarks>
    public static ManagementObject? FindPartition(OurDrive drive)
    {
        try
        {
            ManagementScope scope = Connect();

            using ManagementObject? disk = FindDisk(scope, drive);
            return disk is null ? null : FindPartitionOf(scope, drive.Number, disk);
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return null;
        }
    }

    /// <summary>The first partition on a disk already confirmed as ours, or null when it has none.</summary>
    /// <remarks>
    /// 🔴 MATCHED TO THE DISK OBJECT, NOT ONLY TO ITS NUMBER - W16. A partition carries the
    /// number of the disk it sits on and the path of that disk, and the path is the one this
    /// run's disk object answered with when its serial was confirmed. Measured 2026-10-28:
    /// only the partition of our disk carried our disk's path, and asking the disk object for
    /// its partitions directly cost about three times as much (109 to 116 ms warm, 574 cold,
    /// against 34 to 41 ms for this one query) for the same binding.
    ///
    /// Throws when the query fails rather than answering null. Both callers catch, and only
    /// one of them collapses the failure - the other one has to tell it apart.
    /// </remarks>
    public static ManagementObject? FindPartitionOf(ManagementScope scope, int driveNumber, ManagementObject disk)
    {
        if (disk["Path"] is not string diskPath || diskPath.Length == 0)
        {
            return null;
        }

        return First(scope, "MSFT_Partition", candidate =>
            candidate["DiskNumber"] is uint number && number == (uint)driveNumber
            && string.Equals(candidate["DiskId"] as string, diskPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The storage object for this run's disk, or null when the number holds no disk of ours.</summary>
    /// <remarks>
    /// Shared by every method that acts on a disk object so that they cannot come to
    /// disagree about which disk they mean. Reaching the end of the enumeration without a
    /// match is an answer, and it is told apart from a failure to enumerate by the caller's
    /// catch rather than by a value that means both.
    ///
    /// 🔴 THE NUMBER FINDS A CANDIDATE AND THE SERIAL DECIDES - W16. A disk that took our
    /// number after our device went answers to the number exactly as ours did, and an
    /// operation on it is an operation on somebody else's disk. Measured 2026-10-28: the
    /// management classes report our serial exactly as the descriptor does, and pad other
    /// devices' serials with spaces, which <see cref="DriveIdentity.IsOurs"/> allows for.
    ///
    /// EVERY OBJECT FETCHED AND FILTERED HERE, NOT A WHERE CLAUSE, and the same holds for the
    /// partition and volume lookups. Measured 2026-11-03 on the test machine (W19, R16): the
    /// filtered query cost what the full one did for disks and partitions (21 to 40 ms either
    /// way) and more for volumes (54 to 72 ms against 45 to 59), because the time goes to the
    /// connection and the provider rather than to the objects. ⚠️ Measured with one disk and
    /// four volumes - a machine with hundreds of volumes has not been measured.
    /// </remarks>
    public static ManagementObject? FindDisk(ManagementScope scope, OurDrive drive) =>
        First(scope, "MSFT_Disk", candidate =>
            candidate["Number"] is uint number && number == (uint)drive.Number
            && DriveIdentity.IsOurs(candidate["SerialNumber"] as string, drive.Serial));

    /// <summary>The first object of a class that matches, or null when none does.</summary>
    /// <remarks>
    /// Every object is fetched and matched in code. A WQL filter would mean building a query string around
    /// a value, and it measured no faster - <see cref="FindDisk"/> has the numbers. Whatever does not match
    /// is released at once, and so is the collection.
    /// </remarks>
    private static ManagementObject? First(ManagementScope scope, string className, Func<ManagementObject, bool> matches)
    {
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM " + className));
        using ManagementObjectCollection found = searcher.Get();

        foreach (ManagementObject candidate in found.Cast<ManagementObject>())
        {
            if (matches(candidate))
            {
                return candidate;
            }

            candidate.Dispose();
        }

        return null;
    }
}
