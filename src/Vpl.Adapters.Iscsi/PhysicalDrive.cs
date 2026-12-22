using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Iscsi;

/// <summary>Finds this run's disk among the machine's, and reads and writes it below the file system.</summary>
[SupportedOSPlatform("windows")]
internal static class PhysicalDrive
{
    /// <summary>Tells Windows to answer this handle from the device, not from its cache.</summary>
    /// <remarks>
    /// 🔴 THE ONE FLAG THIS PRODUCT CANNOT DO WITHOUT, and it is here because of a
    /// measurement rather than a preference. The same content read from the same device
    /// gave 0 differing bytes through the file system and 8 through a raw sector read
    /// carrying this flag - the cache masked a fault we had injected ourselves (ADR-2).
    /// </remarks>
    private const uint FileFlagNoBuffering = 0x20000000;

    /// <summary>
    /// Alignment the buffer of an unbuffered read must satisfy.
    /// </summary>
    /// <remarks>
    /// 4096 rather than 512, because it covers both sector sizes this product supports
    /// and over aligning costs nothing on a buffer allocated once per verifying read.
    ///
    /// ⚠️ THE PROBE GOT AWAY WITHOUT THIS AND THAT IS NOT A REASON TO SKIP IT. The
    /// ADR-2 probe read into an ordinary managed array and worked, which proves the
    /// mechanism and not that an unaligned buffer is safe: Windows documents alignment
    /// as a requirement of this flag, and the failure it produces is ERROR_INVALID_
    /// PARAMETER - a failure that would read as "the unbuffered path does not work"
    /// rather than as "the buffer moved".
    /// </remarks>
    private const int UnbufferedAlignment = 4096;

    /// <summary>Highest physical drive number this adapter will look at.</summary>
    /// <remarks>
    /// A bound rather than an enumeration, and since W19 that is a measured choice rather
    /// than a missing dependency. Measured 2026-11-03 on the test machine: all sixty four
    /// numbers with no match cost 0.08 to 0.15 ms, a number with no disk behind it failing to
    /// open in under a microsecond, while listing the disk numbers through the storage
    /// management classes cost 19 to 27 ms. Named here rather than left implicit: a device
    /// that lands above this number is NOT FOUND rather than silently missed, and not found
    /// is refused by the guard.
    /// </remarks>
    private const int HighestDriveNumberSearched = 63;

    /// <summary>
    /// Finds the physical drive whose unit serial number matches, or -1.
    /// </summary>
    /// <remarks>
    /// Identity is the per run serial and nothing else - decided as ADR-18. The
    /// alternatives were measured and rejected: a friendly name is what a stranger
    /// says about itself, and the field literally called a unique identifier COLLIDES
    /// between different devices because it is built from vendor, product, enumeration
    /// key and host name rather than from anything about this run.
    ///
    /// Every drive is opened for READING ONLY and only to ask for a descriptor. No
    /// handle here is ever opened for write - the writing path is separate, and it is
    /// the one the rule 17 guard stands in front of.
    ///
    /// Returns -1 when nothing matches, and -1 must be reported as "I do not know"
    /// rather than turned into a guess. A previous run's abandoned device is exactly
    /// the case that produces it.
    /// </remarks>
    public static int FindBySerial(string serial) => FindBySerial(serial, lookHereFirst: -1);

    /// <summary>
    /// The same search, told where the answer was last time.
    /// </summary>
    /// <remarks>
    /// 🔴 IT OPENS HANDLES ON THE USER'S PHYSICAL DISKS, AND THE COUNT IS THE POINT.
    /// Sixty four per scan, and the scan runs after a device is put down to check that it
    /// really went. Asking the number this run already knows turns that scan into one
    /// open in the ordinary case, and the ordinary case is the one that happens on every
    /// release.
    ///
    /// ⚠️ IT IS A HINT AND NEVER AN ANSWER. A wrong or stale number falls through to the
    /// full search, because a device that moved is exactly the situation where guessing
    /// would be worst - and because the answer here decides whether a run reports the
    /// device as still attached.
    /// </remarks>
    public static int FindBySerial(string serial, int lookHereFirst)
    {
        ArgumentNullException.ThrowIfNull(serial);

        if (lookHereFirst >= 0
            && lookHereFirst <= HighestDriveNumberSearched
            && TryReadSerial(lookHereFirst) is { } hinted
            && string.Equals(hinted, serial, StringComparison.Ordinal))
        {
            return lookHereFirst;
        }

        for (int number = 0; number <= HighestDriveNumberSearched; number++)
        {
            string? found = TryReadSerial(number);

            if (found is not null && string.Equals(found, serial, StringComparison.Ordinal))
            {
                return number;
            }
        }

        return -1;
    }

    /// <summary>Reads one drive's unit serial number, or null when it has none or cannot be opened.</summary>
    public static string? TryReadSerial(int driveNumber)
    {
        using SafeFileHandle handle = DeviceHandle.Open($@"\\.\PhysicalDrive{driveNumber}", DeviceHandle.Read);
        return handle.IsInvalid ? null : DeviceHandle.SerialOf(handle);
    }

    /// <summary>
    /// Opens this run's disk by number, and hands the handle back only if it reports this
    /// run's serial.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SERIAL IS READ ON THE HANDLE THAT IS RETURNED, NOT ON ONE OPENED BEFORE IT.
    /// Checking a number and then opening it again leaves the gap W16 measured: the number
    /// can pass to another disk in between, and a second handle opened by number would
    /// reach that disk. A handle does not change which device it refers to once it is open.
    ///
    /// This is not a second rule 17 guard and must not be read as one. The guard decides
    /// whether the caller may touch the device at all, by asking our own claim. This can
    /// only refuse, and it answers something the guard cannot know: whether the number this
    /// run remembered still points at the device it found.
    /// </remarks>
    /// <exception cref="IOException">The disk could not be opened, carrying the system's code.</exception>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    private static SafeFileHandle OpenOurDrive(
        OurDrive drive, uint access, uint flags, string openFailure)
    {
        SafeFileHandle handle = DeviceHandle.Open($@"\\.\PhysicalDrive{drive.Number}", access, flags);

        if (handle.IsInvalid)
        {
            // Built before the handle is released, because releasing it can overwrite the
            // error the open left behind.
            IOException failure = LastErrorAsIoException(openFailure);
            handle.Dispose();
            throw failure;
        }

        if (!DriveIdentity.IsOurs(DeviceHandle.SerialOf(handle), drive.Serial))
        {
            handle.Dispose();
            throw new NotOurDriveException();
        }

        return handle;
    }

    /// <summary>Writes bytes to this run's disk at a sector aligned offset.</summary>
    /// <remarks>
    /// Reached ONLY through the guarded executor. The rule 17 mechanism is one object
    /// standing between the caller and this call, and it stays that way - what happens here
    /// first is <see cref="OpenOurDrive"/> refusing a disk that is no longer ours, which can
    /// narrow what the guard allowed and never widen it.
    ///
    /// A stream over the confirmed handle rather than over a path, because a stream opened
    /// by path would be a second, unconfirmed open of whatever holds the number by then.
    /// </remarks>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static void Write(OurDrive drive, long offset, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        using SafeFileHandle handle = OpenOurDrive(
            drive, DeviceHandle.Read | DeviceHandle.Write, flags: 0,
            "Opening the device for writing failed.");

        using var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 1);

        stream.Seek(offset, SeekOrigin.Begin);
        stream.Write(data, 0, data.Length);
        stream.Flush();
    }

    /// <summary>Asks the system to flush a physical drive, the way an application's Flush(true) does.</summary>
    /// <remarks>
    /// ⚠️ Flush(true) IS NOT Flush(). The stream's own Flush empties the .NET buffer and
    /// stops there - Write above calls it and sends nothing to the device. The
    /// flushToDisk form calls FlushFileBuffers, which the disk class driver turns into
    /// SYNCHRONIZE CACHE for a device that advertises a write cache. Measured 2026-09-22
    /// on a freshly opened handle, which is what this is.
    ///
    /// Reached ONLY through the guarded executor, like the write above it, and through a
    /// handle confirmed the same way.
    /// </remarks>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static void Flush(OurDrive drive)
    {
        using SafeFileHandle handle = OpenOurDrive(
            drive, DeviceHandle.Read | DeviceHandle.Write, flags: 0,
            "Opening the device for a flush failed.");

        using var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 1);

        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Reads bytes back from a physical drive WITHOUT the system cache in the way.
    /// </summary>
    /// <remarks>
    /// 🔴 THE WHOLE POINT IS THE ROUTE, NOT THE BYTES. An ordinary read of this device
    /// can be answered from the system's own cache, and when it is, an injected
    /// corruption is invisible - measured on our own device: 0 differing bytes that
    /// way, 8 this way. Anything built on the assumption that a read reaches the medium
    /// is built on a measurement that came out the other way (ADR-2).
    ///
    /// Written with the raw API rather than a FileStream because the flag has to be on
    /// the handle and the buffer has to be aligned, and neither is expressible through
    /// the stream constructor.
    ///
    /// Offset and length must both be multiples of the sector size. They are NOT
    /// checked here: Windows refuses them with ERROR_INVALID_PARAMETER, which reaches
    /// the caller as a failed read carrying that code, and a second check here would
    /// invite the caller's own alignment to be dropped as redundant.
    /// </remarks>
    /// <exception cref="IOException">The device refused the read, carrying its code.</exception>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static byte[] Read(OurDrive drive, long offset, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        using SafeFileHandle handle = OpenOurDrive(
            drive, DeviceHandle.Read, FileFlagNoBuffering,
            "Opening the device for an unbuffered read failed.");

        if (!SetFilePointerEx(handle, offset, IntPtr.Zero, FileBegin))
        {
            throw LastErrorAsIoException("Seeking to the verifying read offset failed.");
        }

        // Over allocated by one alignment and then rounded up inside the block, which
        // is the whole trick: the runtime gives no alignment guarantee and this flag
        // demands one. Plain allocation plus pointer arithmetic keeps the method free
        // of unsafe code, so the project's compiler settings do not have to change for
        // one read.
        IntPtr allocated = Marshal.AllocHGlobal(length + UnbufferedAlignment);

        try
        {
            IntPtr buffer = AlignUp(allocated, UnbufferedAlignment);

            if (!ReadFile(handle, buffer, (uint)length, out uint read, IntPtr.Zero))
            {
                throw LastErrorAsIoException("The unbuffered read failed.");
            }

            // A short read comes back as the bytes that ARRIVED rather than padded out
            // to the length asked for. Padding would hand the comparison above a buffer
            // that looks complete, and "the device returned less than it was asked for"
            // is a finding rather than a detail to smooth over.
            var result = new byte[read];
            Marshal.Copy(buffer, result, 0, (int)read);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(allocated);
        }
    }

    /// <summary>Rounds a pointer up to the next multiple of an alignment.</summary>
    private static IntPtr AlignUp(IntPtr pointer, int alignment)
    {
        long value = pointer.ToInt64();
        return new IntPtr((value + alignment - 1) & ~((long)alignment - 1));
    }

    /// <summary>The last Win32 error as an exception carrying its code.</summary>
    /// <remarks>
    /// The code has to survive the trip. The caller turns it into the delivered error
    /// code of the outcome, and evidence that says only "it failed" takes away the
    /// evaluation's ability to tell causes apart.
    /// </remarks>
    private static IOException LastErrorAsIoException(string message) =>
        new(message, Marshal.GetHRForLastWin32Error());

    private const uint FileBegin = 0;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFilePointerEx(
        SafeFileHandle file,
        long distanceToMove,
        IntPtr newFilePointer,
        uint moveMethod);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(
        SafeFileHandle file,
        IntPtr buffer,
        uint bytesToRead,
        out uint bytesRead,
        IntPtr overlapped);
}
