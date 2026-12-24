using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>What this program reads in the header of a message before the library does.</summary>
internal static class MessageHeader
{
    /// <summary>What every message begins with, and what says how long the rest of it is.</summary>
    public const int Bytes = 48;

    private const int UnitAt = 8;

    /// <summary>The first byte of a message says in these bits what it is.</summary>
    private const byte KindMask = 0x3F;

    private const byte Command = 0x01;

    private const byte Data = 0x05;

    private const byte Logout = 0x06;

    /// <summary>The highest number written in the simplest of the standard's ways.</summary>
    private static readonly byte[] NotHere = new LUNStructure(255).GetBytes();

    /// <summary>Whether the message asks to log out, after which nothing more may come.</summary>
    /// <remarks>
    /// 🔴 WHOEVER READS STOPS HERE. The library closes the connection right after its answer. Closed while somebody
    /// waits to receive on it, the connection breaks off instead of ending, and an answer the other side has not read
    /// yet is lost. Measured 2026-12-24: whoever read 60 ms later never got it, with the library alone as well.
    /// </remarks>
    /// <param name="message">A message whose header has been received.</param>
    public static bool SaysGoodbye(byte[] message) => (message[0] & KindMask) == Logout;

    /// <summary>Makes the unit number one the library can read, in a message that has one.</summary>
    /// <remarks>
    /// 🔴 WINDOWS SENDS ONE IT CANNOT. When the device goes away in the middle of a write longer than 64 KB, Windows
    /// still sends the rest of the data, and names the unit with eight bytes of FF, because it no longer has one.
    /// The library turns that number into a plain one for a line of its log, and fails. Measured 2026-12-24 on
    /// Windows Server 2025: Windows then connected again and repeated the write, which failed the same way, for up
    /// to 441 s.
    ///
    /// THE NUMBER BECOMES ONE THAT IS NOT HERE, AND NEVER OURS. Data are matched to their command by another field,
    /// so for them it does not matter. A command would otherwise be carried out by a unit nobody asked for, and this
    /// way it gets the standard's own answer that there is no such unit (<see cref="PullableTarget"/>).
    /// </remarks>
    /// <param name="message">A message whose header has been received.</param>
    public static void MakeTheUnitReadable(byte[] message)
    {
        if ((message[0] & KindMask) is Command or Data && !new LUNStructure(message, UnitAt).IsSingleLevelLUN)
        {
            NotHere.CopyTo(message, UnitAt);
        }
    }
}
