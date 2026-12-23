using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Which cleanup steps a run owes, and what it has to admit it left behind.
/// </summary>
/// <remarks>
/// 🔴 THIS IS THE PART OF PUTTING A DEVICE DOWN THAT WAS WRONG, and until 2026-09-03 it
/// was wrong somewhere nothing could reach. Five failure paths inside creation called
/// Dispose - which stops this tool's own server and touches the machine not at all -
/// while releasing knew that a device comes down in four steps in a fixed order. Two
/// ways of putting a device down, one of which worked, and no test could tell them
/// apart because both needed a real device to run at all.
///
/// ⚠️ WHAT THESE TESTS DO NOT CLAIM: that the steps are carried out. Dismounting,
/// logging out and removing a portal all talk to Windows and are proved by running.
/// What is pinned here is which of them are OWED, which is the question that was
/// answered wrongly.
/// </remarks>
public sealed class DeviceTeardownTests
{
    /// <summary>The state a run reaches when creation succeeds all the way through.</summary>
    private static readonly DeviceTeardown FullyCreated = new(
        ServiceStarted: true, PortalAdded: true, LoginAttempted: true, DeviceAppeared: true);

    /// <summary>
    /// 🔴 THE PATH THAT USED TO LEAVE A LIVE SESSION BEHIND. Creation can fail after a
    /// successful login, and that run still owes a logout.
    /// </summary>
    /// <remarks>
    /// This is the DeviceNeverAppeared path: the initiator logged in, Windows never
    /// surfaced a disk, and the old code stopped the server and returned. Stopping the
    /// server on a live session is what makes the phantom disk this same class detects
    /// and reports as somebody else's interrupted run.
    /// </remarks>
    [Fact]
    public void ARunThatLoggedInOwesALogoutEvenWhenNoDeviceEverAppeared()
    {
        var owed = new DeviceTeardown(
            ServiceStarted: true, PortalAdded: true, LoginAttempted: true, DeviceAppeared: false);

        Assert.True(owed.LogsOut);
        Assert.True(owed.RemovesThePortal);
        Assert.False(owed.LooksForAVolume);
    }

    /// <summary>
    /// 🔴 THE NEGATIVE CONTROL FOR THE TEST ABOVE. A run that never logged in owes no
    /// logout, and that is not the same fact.
    /// </summary>
    /// <remarks>
    /// Without this, a teardown that always logged out would pass. Always logging out
    /// looks harmless and is not: the session it would find belongs to somebody else,
    /// because the only way to find one without having logged in is to match a target
    /// this run did not create.
    /// </remarks>
    [Fact]
    public void ARunThatNeverLoggedInOwesNoLogout()
    {
        var owed = new DeviceTeardown(
            ServiceStarted: true, PortalAdded: false, LoginAttempted: false, DeviceAppeared: false);

        Assert.False(owed.LogsOut);
        Assert.False(owed.RemovesThePortal);
    }

    /// <summary>
    /// A creation that failed before touching the machine owes nothing at all.
    /// </summary>
    /// <remarks>
    /// The port-in-use path reaches this: the server was assigned and never started, so
    /// there is nothing on the machine to undo. It still goes through the teardown
    /// rather than around it, because a path that skips cleanup is a path that can be
    /// wrong about whether it needed it.
    /// </remarks>
    /// <summary>
    /// 🔴 A DEVICE THAT APPEARED OWES THE READ ONLY ATTRIBUTE BACK, WHETHER OR NOT THIS
    /// RUN SET IT.
    /// </summary>
    /// <remarks>
    /// This is the widening that repairs OBS-49 and it has to be asserted as a widening,
    /// not as a detail. Windows remembers this attribute against a registry key built
    /// from the vendor and product names, and those are constants - so one run that left
    /// it set hands it to every device the product creates afterwards. Measured on the
    /// test machine: one key at Attributes=2 while seven other disk instances sat at 0,
    /// and every later run failed its clearing write with ERROR_WRITE_PROTECT until that
    /// value was set back to zero.
    ///
    /// 🔴 THE FAULT FLAG IS DELIBERATELY NOT PART OF THE QUESTION. A run that inherited
    /// the attribute never armed anything, so a teardown asking "did I arm write-protect"
    /// would clean only after the one run that did not need it and never after the ones
    /// that did. The poisoning would be permanent by construction.
    /// </remarks>
    [Fact]
    public void ADeviceThatAppearedOwesTheReadOnlyAttributeBackEvenWithNoFaultArmed()
    {
        var owed = new DeviceTeardown(
            ServiceStarted: true, PortalAdded: true, LoginAttempted: true, DeviceAppeared: true);

        Assert.True(
            owed.ClearsTheReadOnlyAttribute,
            "A run whose device appeared does not owe the read only attribute back. It may "
            + "have inherited the attribute rather than set it, and a teardown that cleans "
            + "only after itself leaves the machine poisoned for every later run.");
    }

    /// <summary>
    /// 🔴 THE NEGATIVE CONTROL. No disk means no attribute to take off, and asking the
    /// machine anyway would be reaching for a drive number this run never had.
    /// </summary>
    [Fact]
    public void ARunWhoseDeviceNeverAppearedOwesNoAttributeBack()
    {
        var owed = new DeviceTeardown(
            ServiceStarted: true, PortalAdded: true, LoginAttempted: true, DeviceAppeared: false);

        Assert.False(owed.ClearsTheReadOnlyAttribute);
    }

    /// <summary>
    /// ADR-76: once the scenario has pulled the device out there is no volume to put down and no disk to
    /// ask, and the session it leaves behind is still owed a logout.
    /// </summary>
    [Fact]
    public void ADeviceThatHasGoneOwesOnlyWhatIsNotOnIt()
    {
        var there = new DeviceTeardown(
            ServiceStarted: true, PortalAdded: true, LoginAttempted: true, DeviceAppeared: true);
        DeviceTeardown gone = there with { DeviceHasGone = true };

        Assert.True(there.LooksForAVolume);
        Assert.False(gone.LooksForAVolume);
        Assert.False(gone.ClearsTheReadOnlyAttribute);
        Assert.True(gone.LogsOut);
        Assert.True(gone.RemovesThePortal);
        Assert.Equal(there.Residue, gone.Residue);
    }

    /// <summary>
    /// 🔴 DISARMING IS OWED IN EVERY STATE THIS RECORD CAN BE IN.
    /// </summary>
    /// <remarks>
    /// Until 2026-09-07 the disarm sat inside the read only attribute branch and
    /// inherited its condition by accident. That was harmless while write-protect was the
    /// only fault needing to be lifted, because "a disk appeared" happened to cover every
    /// case where lifting mattered. latency broke it: a run whose disk never appeared
    /// still has a target on a socket, and a target left holding operations back makes
    /// the logout itself slow.
    ///
    /// ONE QUESTION AND NOT ONE FOR EACH STATE, because the answer is static: it cannot read
    /// any of the flags this record carries, and the compiler is what refuses to let it.
    /// </remarks>
    [Fact]
    public void DisarmingIsOwedWhateverElseTheRunDidOrDidNot() => Assert.True(
        DeviceTeardown.DisarmsTheFault, "The target would be released still behaving as a fault.");

    [Fact]
    public void ARunThatTouchedNothingOwesNothingAndAdmitsToNothing()
    {
        Assert.False(DeviceTeardown.Nothing.LogsOut);
        Assert.False(DeviceTeardown.Nothing.RemovesThePortal);
        Assert.False(DeviceTeardown.Nothing.LooksForAVolume);
        Assert.False(DeviceTeardown.Nothing.ClearsTheReadOnlyAttribute);

        // ⚠️ DisarmsTheFault IS DELIBERATELY NOT IN THIS LIST, and the omission would
        // otherwise read as an oversight. Everything above reaches out to the MACHINE,
        // so owing it after touching nothing would mean reaching for a disk this run
        // never had. Disarming reaches only our own target object, costs nothing when
        // there is none, and is owed in every state - which the test above pins.
        Assert.True(
            DeviceTeardown.Nothing.Residue.Count == 0,
            "A run that never reached the machine claimed to have left something on it: "
            + string.Join(", ", DeviceTeardown.Nothing.Residue));
    }

    /// <summary>A device that appeared is looked for as a mounted volume.</summary>
    /// <remarks>
    /// Owed whether or not a file system was asked for, because the run cannot know from
    /// its own state whether Windows mounted anything onto the partition.
    /// </remarks>
    [Fact]
    public void ARunWhoseDeviceAppearedLooksForAVolumeToUnmount()
    {
        Assert.True(FullyCreated.LooksForAVolume);
    }

    /// <summary>
    /// 🔴 THE RESIDUE IS CLAIMED ONLY FOR WHAT THIS RUN CAUSED.
    /// </summary>
    /// <remarks>
    /// Both of these are true after a successful run and neither is true after a
    /// creation that failed at the first step. Reporting them unconditionally would tell
    /// somebody who never reached the initiator that a target entry of theirs is lying
    /// around on the machine, which sends them looking for something that is not there.
    /// </remarks>
    [Fact]
    public void AFullyCreatedRunAdmitsToBothThingsItCannotCleanUp()
    {
        IReadOnlyList<string> residue = FullyCreated.Residue;

        Assert.Contains(AdapterMessageKeys.TargetEntryRemains, residue);
        Assert.Contains(AdapterMessageKeys.InitiatorServiceLeftRunning, residue);
        Assert.True(
            residue.Count == 2,
            "Expected exactly the two known leftovers and got: " + string.Join(", ", residue));
    }

    /// <summary>
    /// The two admissions are independent, and each follows its own cause.
    /// </summary>
    /// <remarks>
    /// A run that started the service and then failed to bind its port leaves the
    /// service running and no target entry. Collapsing the two into one condition would
    /// be right on the success path and wrong on every failure path, which is exactly
    /// how the original defect survived.
    /// </remarks>
    [Theory]
    [InlineData(true, false, new[] { AdapterMessageKeys.InitiatorServiceLeftRunning })]
    [InlineData(false, true, new[] { AdapterMessageKeys.TargetEntryRemains })]
    public void EachAdmissionFollowsItsOwnCause(
        bool serviceStarted, bool portalAdded, string[] expected)
    {
        var owed = new DeviceTeardown(
            serviceStarted, portalAdded, LoginAttempted: false, DeviceAppeared: false);

        Assert.Equal(expected, owed.Residue);
    }
}
