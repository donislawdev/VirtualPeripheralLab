using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Gives one device the drive letter the scenario asked for, and keeps what the system answered.</summary>
/// <remarks>One per attempt to create a device, so an answer is never read as another attempt's.</remarks>
[SupportedOSPlatform("windows")]
internal sealed class DeviceDriveLetter
{
    /// <summary>
    /// Leaves the device with the letter the scenario asked for, or with none when it asked
    /// for none, or names why it could not.
    /// </summary>
    /// <remarks>
    /// The status codes come from the storage provider and each one is a different
    /// repair for whoever reads the report: the letter is taken, the letter is not a
    /// letter, this process may not assign one. Collapsing them into "it failed" would
    /// hand a person a dead end.
    ///
    /// ⚠️ The letter being free was already checked before any of this was created, and
    /// this is still here: between that answer and this call, any process on the machine
    /// can take it. The early check buys a cheap refusal and a good message, this one
    /// buys correctness, and neither replaces the other.
    ///
    /// 🔴 A LETTER THAT WILL NOT COME OFF A NONE DEVICE IS A NOTE, NOT A FAILURE - owner's
    /// decision for W18. Nothing is pointed at that letter, so the application under test
    /// and the fault evidence are untouched, and the report names the letter the device
    /// really carries. A named letter that cannot be given stays a failure, because an
    /// application pointed at it would write somewhere else entirely.
    ///
    /// ⚠️ WHAT TAKING IT AWAY LEAVES ON THE MACHINE, measured for W18: a removable device of
    /// ours comes back as the same volume every run, and Windows remembers that it was left
    /// without a letter - the next run of ANY version then gets none from Windows. A fixed
    /// device comes back as a new volume every run and is given a letter again each time.
    /// Neither touches anything but our own device, and a request for a letter is still
    /// answered, because it asks for one rather than waiting to be given one.
    /// </remarks>
    /// <param name="notes">Where a letter that would not come off is named.</param>
    /// <returns>A message key when it failed, or null when the device carries what was asked for.</returns>
    public string? Settle(OurDrive drive, RequestedDriveLetter wanted, List<string> notes)
    {
        char? named = wanted.Kind == DriveLetterKind.Specific ? wanted.Letter : null;
        WasAskedFor = wanted.WantsOne;

        // 🔴 WINDOWS MAY HAVE GOT THERE FIRST, and this whole branch exists because of a
        // measurement rather than a design. A device asking for a named letter failed
        // with status 42012, "cannot assign multiple drive letters to a partition": the
        // system had already given the fresh volume a letter of its own choosing before
        // the tool asked for one. A version that only ever ADDS an access path can
        // therefore never honour a scenario that names a letter - nor one that names none.
        char? already = WindowsStorage.ReadDriveLetter(drive);
        BeforeAssignment = already;

        // "auto" with any letter, a named letter that is already there, none with nothing
        // there. Taking a letter away to put an identical request in its place would be
        // work with no observable difference and one more way to fail.
        if (wanted.IsSatisfiedBy(already))
        {
            return null;
        }

        if (already is { } existing)
        {
            // What is there has to go: none asked for nothing, and a named letter that
            // differs has to REPLACE it. The scenario named it, and a device answering on a
            // different letter is a device the application under test will not find.
            uint? removed = WindowsStorage.RemoveDriveLetter(drive, existing);
            LastRemovalStatus = removed;

            if (removed != 0)
            {
                if (!wanted.WantsOne)
                {
                    notes.Add(AdapterMessageKeys.DriveLetterNotRemoved);
                    return null;
                }

                return AdapterMessageKeys.DriveLetterNotAssigned;
            }
        }

        if (!wanted.WantsOne)
        {
            return null;
        }

        uint? code = WindowsStorage.AssignDriveLetter(drive, named);

        // 🔴 KEPT WHATEVER IT WAS, and this line exists because of a real measurement.
        // The first version reported "the storage layer did not say why" for a code the
        // storage layer HAD given - the sentence was about our own switch not naming it,
        // and it sent the reader looking for a fault in the wrong place. A number that
        // can be looked up in the documentation is evidence, and the sentence that says
        // "no reason given" has to be reserved for when there really is none.
        LastStatus = code;

        return code switch
        {
            0 => null,
            null => AdapterMessageKeys.DriveLetterPartitionMissing,
            DriveLetterAlreadyInUse => AdapterMessageKeys.DriveLetterAlreadyInUse,
            DriveLetterNotValid => AdapterMessageKeys.DriveLetterNotValid,
            AccessDenied => AdapterMessageKeys.DriveLetterAccessDenied,
            InvalidParameter => AdapterMessageKeys.DriveLetterNotValid,
            _ => AdapterMessageKeys.DriveLetterNotAssigned,
        };
    }

    /// <summary>
    /// The status the storage provider last gave for ADDING a drive letter, or null when
    /// it was never asked.
    /// </summary>
    /// <remarks>
    /// Raw evidence, in the same spirit as the initiator transcript: our sentence says
    /// what happened in words a person can act on, and this says exactly what the system
    /// answered so that the words can be checked against the documentation.
    ///
    /// 🔴 ONLY THE ADDING, SINCE W18. A failed removal used to land here too, and the
    /// sentence printed beside it sends the reader to the AddAccessPath table - the wrong
    /// table for that number. The removal has its own property below.
    /// </remarks>
    public uint? LastStatus { get; private set; }

    /// <summary>
    /// The status the storage provider last gave for TAKING a drive letter away, or null
    /// when nothing was taken away.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="LastStatus"/> because the two calls answer from
    /// two different tables, and a number is only evidence beside the right one.
    /// </remarks>
    public uint? LastRemovalStatus { get; private set; }

    /// <summary>
    /// The letter Windows had already given the volume before we asked, or null.
    /// </summary>
    /// <remarks>
    /// Evidence for the one thing this slice measured and did not expect: the system
    /// assigns a letter to a freshly formatted removable volume on its own, and it does
    /// it before the tool gets a chance to. A report that only showed the final letter
    /// would hide whether the tool chose it or merely accepted it.
    ///
    /// Read for every request since W18, none included, so on a none device this is the
    /// letter that was taken away.
    /// </remarks>
    public char? BeforeAssignment { get; private set; }

    /// <summary>Whether the device was to have a letter, so that one missing after a return is worth waiting for.</summary>
    public bool WasAskedFor { get; private set; }

    /// <summary>Status codes MSFT_Partition.AddAccessPath answers with.</summary>
    /// <remarks>
    /// Named rather than written as numbers at the comparison, because a bare 42002 in a
    /// switch is a number nobody can check against the documentation without leaving the
    /// file. Values from the AddAccessPath reference.
    /// </remarks>
    private const uint InvalidParameter = 5;

    private const uint AccessDenied = 40001;

    private const uint DriveLetterAlreadyInUse = 42002;

    private const uint DriveLetterNotValid = 42007;
}
