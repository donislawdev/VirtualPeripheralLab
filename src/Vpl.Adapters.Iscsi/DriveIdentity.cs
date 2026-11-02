using System.Text;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Whether the disk an operation is about to act through is still this run's device.
/// </summary>
/// <remarks>
/// 🔴 A DISK NUMBER BELONGS TO THE SYSTEM, NOT TO US, AND IT MOVES - W16, measured
/// 2026-10-28. Our device's session was logged out, and a disk attached two and a half
/// seconds later took the same number. The release that followed took the read only
/// attribute off THAT disk, because every operation after finding our device went by the
/// number alone. The serial was checked once, when the device was found, and the chain the
/// comments described held at that moment and at no later one.
///
/// So the question is asked again, of the very handle or management object the operation is
/// about to use. An open handle cannot change which device it refers to, so a serial read on
/// it is the serial of whatever the operation will reach.
///
/// ⚠️ IT ONLY EVER REFUSES. A disk answering with our serial does not become ours by saying
/// so - the claim and the target guard decide what is allowed. This answers the narrower
/// question of whether the number still points where it did when the device was found.
///
/// A class of its own because it is pure, like <see cref="InitiatorSessionList"/>: byte
/// arithmetic and a string comparison, testable without a device and without Windows.
/// </remarks>
internal static class DriveIdentity
{
    /// <summary>Where STORAGE_DEVICE_DESCRIPTOR keeps the offset of its serial number.</summary>
    private const int SerialNumberOffsetField = 24;

    /// <summary>
    /// The unit serial number inside a storage device descriptor, or null when it carries none.
    /// </summary>
    /// <remarks>
    /// Zero in the offset field means the device reports no serial at all. That is a real
    /// answer and not an error - it is what most devices we did not create look like. An
    /// offset pointing past the bytes the query reported is the same answer rather than a
    /// read into whatever the buffer happened to hold.
    ///
    /// Trimmed, because the descriptor pads some serials with spaces and the comparison below
    /// has to see the same string whichever source it came from.
    /// </remarks>
    /// <param name="descriptor">The buffer the property query filled.</param>
    /// <param name="length">How many bytes of it the query reported as written.</param>
    public static string? SerialFrom(byte[] descriptor, int length)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        int written = Math.Clamp(length, 0, descriptor.Length);
        if (written < SerialNumberOffsetField + sizeof(uint))
        {
            return null;
        }

        uint offset = BitConverter.ToUInt32(descriptor, SerialNumberOffsetField);
        if (offset == 0 || offset >= written)
        {
            return null;
        }

        int start = (int)offset;
        int end = start;
        while (end < written && descriptor[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(descriptor, start, end - start).Trim();
    }

    /// <summary>Whether a serial a disk reported is this run's serial.</summary>
    /// <remarks>
    /// 🔴 BOTH SIDES TRIMMED, AND THAT IS A MEASUREMENT. The management classes return the
    /// serial as the device sent it, padding included - measured on the owner's machine,
    /// where a USB disk reports four trailing spaces there and none through the descriptor.
    /// Our own serials have a fixed length and arrived unpadded on the test machine, which is
    /// exactly why an untrimmed comparison would have passed every proof and failed on the
    /// first device that pads.
    ///
    /// Nothing reported, or nothing expected, is never a match. An empty value matching an
    /// empty value would let a disk with no serial at all stand in for ours.
    /// </remarks>
    public static bool IsOurs(string? reported, string? expected) =>
        !string.IsNullOrWhiteSpace(reported)
        && !string.IsNullOrWhiteSpace(expected)
        && string.Equals(reported.Trim(), expected.Trim(), StringComparison.Ordinal);
}

/// <summary>The disk under a remembered number no longer reports this run's serial.</summary>
/// <remarks>
/// Its own type and deliberately NOT an IOException. Every caller turns an IOException into
/// "the device refused the operation", with the code it carried - and this is not our device
/// refusing anything, it is our device not being there. Reporting it through that branch
/// would describe a foreign disk as a failed write to ours.
/// </remarks>
internal sealed class NotOurDriveException : Exception
{
    public NotOurDriveException()
        : base("The disk under this number does not report this run's serial number.")
    {
    }
}
