namespace Vpl.Adapters.Iscsi;

/// <summary>The disk Windows gave this run's device: the number it goes by, and the serial that proves it is ours.</summary>
/// <remarks>
/// 🔴 ALWAYS THE TWO TOGETHER - W16. A disk number belongs to the system and moves to the next disk once
/// ours is gone, so nothing may act on the number without the serial beside it.
///
/// Without a serial it matches nothing (<see cref="DriveIdentity"/>), so an operation that arrives after
/// the teardown refuses rather than acting on whatever holds the number.
/// </remarks>
internal readonly record struct OurDrive(int Number, string Serial)
{
    /// <summary>Whether Windows has shown this run a disk.</summary>
    public bool Appeared => Number >= 0;
}
