namespace Vpl.Core.Observation;

/// <summary>What the status an operation ended with means to the program that asked for it.</summary>
/// <remarks>
/// 🔴 THE SEVERITY ALONE GETS IT WRONG BOTH WAYS, and each name here was met in a real run. A program
/// asking whether a file is there gets an error that is an answer (OBS-119), and a device that was
/// taken away answers with a warning that reaches the program as an error (OBS-122).
/// </remarks>
internal static class OperationStatus
{
    /// <summary>
    /// A filter turned down the fast route for a read or a write, after which the system asks again
    /// the ordinary way.
    /// </summary>
    /// <remarks>
    /// 🔴 NOT A FAILURE. Measured in the reconnaissance of 2026-09-23 (M1): one write of the
    /// application can arrive as two operations, the first ending with this status and the second
    /// doing the work. Counting it would report a failure on every such file.
    /// </remarks>
    private const uint FastIoDisallowed = 0xC01C0004;

    /// <summary>There is no such file, and no such folder on the way to it.</summary>
    private const uint ObjectNameNotFound = 0xC0000034;
    private const uint ObjectPathNotFound = 0xC000003A;

    /// <summary>The read started where the file ends.</summary>
    private const uint EndOfFile = 0xC0000011;

    /// <summary>The medium may have changed under the open file, or did - what a program gets as Win32 error 1110.</summary>
    private const uint VerifyRequired = 0x80000016;
    private const uint MediaChanged = 0x8000001C;

    /// <summary>The device is off, or out of reach - what a program gets as Win32 error 21.</summary>
    private const uint DevicePoweredOff = 0x8000000F;
    private const uint DeviceOffLine = 0x80000010;

    /// <summary>Whether the operation did what it was asked - success and information, not warnings.</summary>
    public static bool Succeeded(uint status) => (status & 0x80000000) == 0;

    /// <summary>Whether the operation failed for the program that asked.</summary>
    /// <remarks>
    /// Opening what is not there is not a failure: nearly every program looks for a file before it
    /// makes one, and the count is read as errors the application met. The same status from any other
    /// operation still is one.
    ///
    /// Reading at the end of a file is not a failure either: it is how a program learns that it has read
    /// all of it. Windows documents that no error occurs there ("Reading From and Writing to Files").
    /// Measured 2026-12-22: an application that read its own file back without a single error was
    /// reported with one failed operation.
    ///
    /// Of the warnings only those with which a device refuses count. Most warnings are ordinary
    /// answers - the end of a folder's listing is one, and so is a buffer too small for the reply.
    /// </remarks>
    public static bool Failed(in IoEvent operation) => operation.Status switch
    {
        FastIoDisallowed => false,
        ObjectNameNotFound or ObjectPathNotFound => operation.Operation != IoOperation.Open,
        EndOfFile => operation.Operation != IoOperation.Read,
        VerifyRequired or MediaChanged or DevicePoweredOff or DeviceOffLine => true,
        _ => (operation.Status & 0xC0000000) == 0xC0000000,
    };
}
