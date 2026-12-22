namespace Vpl.Adapters.Iscsi;

/// <summary>What the devices of this tool are called on the machine, and how our own debris is recognised by it.</summary>
internal static class DeviceNaming
{
    /// <summary>Prefix every serial this tool generates carries.</summary>
    /// <remarks>
    /// Not identity. Identity is the whole serial - a prefix is exactly the kind of
    /// thing a stranger can copy. This is only used to RECOGNISE OUR OWN DEBRIS from
    /// an interrupted run, where being approximately right is the honest best.
    /// </remarks>
    public const string SerialPrefix = "VPL";

    /// <summary>What the name of every target of ours begins with. No other product uses it.</summary>
    public const string TargetPrefix = "iqn.2026-08.dev.vpl:";

    /// <summary>A serial no other device has, drawn anew for every attempt.</summary>
    public static string NewSerial() => SerialPrefix + Guid.NewGuid().ToString("N")[..13].ToUpperInvariant();

    /// <summary>The iSCSI name of the device with this serial.</summary>
    public static string TargetName(string serial) => TargetPrefix + serial.ToLowerInvariant();

    /// <summary>
    /// A disk signature derived from the run's own serial number.
    /// </summary>
    /// <remarks>
    /// Derived rather than random, because determinism is a product promise - D24 -
    /// and a signature drawn from a random source would make two runs of the same
    /// scenario differ in a byte the user can see. The serial is already unique per
    /// run, so this inherits that without inventing a second source of uniqueness.
    ///
    /// Zero is avoided: Windows treats a disk signature of zero as uninitialised and
    /// offers to write one, which is a dialog appearing during somebody's test run.
    /// </remarks>
    public static uint DiskSignature(string serial)
    {
        uint value = 2166136261;
        foreach (char character in serial)
        {
            value = (value ^ character) * 16777619;
        }

        return value == 0 ? 1u : value;
    }
}
