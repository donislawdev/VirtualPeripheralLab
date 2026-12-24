namespace Vpl.Core.Devices;

/// <summary>Looks at what a person would find after unplugging the device and plugging it in again - reconnectCheck in the glossary.</summary>
/// <remarks>
/// 🔴 A PORT OF ITS OWN - ADR-75. The executor's port is about operations a scenario asks for and
/// <see cref="IDeviceReadings"/> about numbers that cost nothing to read. This one dismounts the volume, so it
/// belongs to neither, and it goes through a guard like everything else that acts on a device.
///
/// It collects and never judges. Which files were lost is worked out in the core, from what this hands over.
///
/// It never throws for something it could not do. What went wrong is in the reading.
/// </remarks>
public interface IReconnectCheck
{
    /// <summary>
    /// Writes out what Windows still holds, and when the device did not keep everything it was given, maps the
    /// files, dismounts the volume, lets Windows mount it again and maps them once more. A device the
    /// scenario pulled out is put back first, and its files are mapped once.
    /// </summary>
    /// <param name="target">The device to check.</param>
    /// <param name="stop">Ends the check early. The reading then says it was not made.</param>
    ReconnectReading Check(DeviceId target, CancellationToken stop);
}

/// <summary>What the check after reconnecting collected.</summary>
/// <param name="Needed">
/// False when the device kept every byte it was given and turned no write away, so there was nothing to look for.
/// </param>
/// <param name="Divergence">Where the medium did not hold what it was sent, or null when nobody asked it.</param>
/// <param name="Before">
/// The files before the dismount, or null when the check did not get that far or the device had been pulled out.
/// </param>
/// <param name="After">The files after Windows mounted the volume again, or null when the check did not get that far.</param>
/// <param name="Problems">What kept the check from being made or from being whole. Empty when nothing did.</param>
public sealed record ReconnectReading(
    bool Needed,
    MediumDivergence? Divergence,
    FileMap? Before,
    FileMap? After,
    IReadOnlyList<MediumCheckReason> Problems)
{
    /// <summary>A device that kept everything, so there was nothing to check.</summary>
    public static ReconnectReading NotNeeded { get; } = new(false, null, null, null, []);

    /// <summary>The files on a device the scenario had pulled out, once it was put back - ADR-76.</summary>
    /// <remarks>There is no first map: nobody can read the files of a device that is about to disappear.</remarks>
    public static ReconnectReading AfterThePull(MediumDivergence? divergence, FileMap after) =>
        new(true, divergence, null, after, [MediumCheckReason.PulledOut]);

    /// <summary>A check that was needed and not made.</summary>
    public static ReconnectReading NotMade(MediumCheckReason why, MediumDivergence? divergence = null) =>
        new(true, divergence, null, null, [why]);
}

/// <summary>Why the check after reconnecting was not made, or did not cover everything - a closed list, in the report by name.</summary>
/// <remarks>The order here is the order the report lists them in.</remarks>
public enum MediumCheckReason
{
    /// <summary>The run was asked to end, and the device had to be let go of first.</summary>
    RunInterrupted,

    /// <summary>The device has no file system Windows can read, so there are no files to compare.</summary>
    NoFileSystem,

    /// <summary>The volume could not be dismounted, or did not come back afterwards.</summary>
    VolumeDidNotComeBack,

    /// <summary>There were more files than the check goes through.</summary>
    TooManyFiles,

    /// <summary>A file or a folder could not be looked at.</summary>
    FilesUnreadable,

    /// <summary>A file the application left was not there any more before the volume was mounted again.</summary>
    /// <remarks>
    /// Windows had read its folder from the device once more, after the device gave the file up - measured
    /// 2026-12-23 with a folder renamed under `unflushed-write-cache`. What that file was cannot be told then.
    /// </remarks>
    FileGoneBeforeCheck,

    /// <summary>The device lost data in more places than could be remembered.</summary>
    TooManyPlaces,

    /// <summary>The scenario pulled the device out, so what its files held just before that was never read.</summary>
    /// <remarks>
    /// A file the application wrote and that is gone can still be named (ADR-76). Whether one that is there
    /// holds all it should cannot be told.
    /// </remarks>
    PulledOut,
}

/// <summary>Lets the check reach the device this run created and no other.</summary>
/// <remarks>
/// The same mechanism as <see cref="GuardedDeviceExecutor"/> and for the same reason: a dismount cuts every
/// program off from the files it has open, so it must not reach a disk this run did not make. Refused
/// before delegating - what stands behind this never hears about it.
/// </remarks>
public sealed class GuardedReconnectCheck(
    IReconnectCheck inner, RunId currentRun, IReadOnlyCollection<DeviceClaim> claims) : IReconnectCheck
{
    /// <inheritdoc/>
    public ReconnectReading Check(DeviceId target, CancellationToken stop) =>
        TargetGuard.Evaluate(target, currentRun, claims).IsAllowed
            ? inner.Check(target, stop)
            : throw new InvalidOperationException(
                "The check after reconnecting was asked about a device this run did not create.");
}
