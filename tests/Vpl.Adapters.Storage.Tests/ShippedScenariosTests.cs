using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vpl.Adapters.Storage;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// Holds the scenarios this repository ships to the standard of being USABLE, not
/// merely readable.
/// </summary>
/// <remarks>
/// 🔴 WRITTEN AFTER A MEASURED FAILURE, AND THE FAILURE IS THE WHOLE ARGUMENT FOR THE
/// SHAPE OF THIS FILE. On 2026-09-07, proving the bytesWritten trigger on the
/// measurement machine, `vpl run --launch-profile` on two shipped scenarios ended with
/// exit code 4 and created nothing: `dying-pendrive.yaml` and
/// `write-error-after-1mb.yaml` never said `sectorSize`, which creating a device
/// requires. One of those two is the signature preset the E5 exit condition stands on.
///
/// ⚠️ THE TOOL WAS NOT SILENT - NOTHING LISTENED, and that distinction decides where
/// the repair belongs. `vpl device preview scenarios/dying-pendrive.yaml` has been
/// printing "The scenario does not say: sectorSize" on the diagnostic channel all
/// along, and exiting 0 while doing it. A sentence on a channel no guard reads is
/// exactly the failure mode the seventeenth rule of this project names for documents:
/// a guard written down and not existing in code is worse than one never written.
///
/// 🔴 WHY EVERY OTHER CHECK MISSED IT, stated so the next scenario does not repeat it.
/// A scenario is exercised three ways here, and all three were blind to this:
///   - `ScenarioFile.Load` proves the file PARSES, which both of them did,
///   - `device preview` deliberately allows unspecified properties, because a preview
///     is allowed to describe a device nobody has to be able to build yet,
///   - `vpl run` WITHOUT a launch profile creates nothing at all (ADR-33), so it never
///     reaches the check that refuses.
/// Creating a device happens only with a launch profile, on a machine where devices
/// may be created - which is to say, in the one place none of the automated checks run.
/// </remarks>
public sealed class ShippedScenariosTests
{
    /// <summary>The scenario library people pick from, named rather than counted.</summary>
    /// <remarks>
    /// 🔴 A LIST, NOT A COUNT, AND HELD BY EQUALITY. A guard that walks a directory
    /// proves nothing when the directory is empty or when it quietly stops being found -
    /// it passes, loudly and green, having examined zero files. Naming them means a new
    /// scenario reddens this test, which is the point: whoever adds one is made to see
    /// that shipped scenarios owe more than parsing.
    /// </remarks>
    private static readonly string[] Shipped =
    [
        "dying-pendrive.yaml",
        "locked-memory-card.yaml",
        "no-space-after-1mb.yaml",
        "plain-disk.yaml",
        "plain-pendrive.yaml",
        "pulled-out-too-early.yaml",
        "slow-pendrive.yaml",
        "write-error-after-1mb.yaml",
    ];

    /// <summary>The scenarios that prove a mechanism rather than test an application.</summary>
    /// <remarks>
    /// They live under tests/ because a program that saves files cannot find their device:
    /// none of them has a file system, so that the tool's own proving write can land twice.
    /// The tests and the measurement tools still run them, so they still owe a device that
    /// can be created - and they are held by equality for the same reason as the library.
    /// </remarks>
    private static readonly string[] ForTests =
    [
        "latency-at-start.yaml",
        "silent-corruption-at-start.yaml",
        "unflushed-write-cache-at-start.yaml",
        "write-error-at-start.yaml",
        "write-protect-at-start.yaml",
    ];

    /// <summary>The library on disk is the library this guard believes in.</summary>
    [Fact]
    public void TheScenarioLibraryHoldsExactlyTheFilesThisGuardKnows()
    {
        AssertDirectoryHolds(LibraryDirectory(), Shipped);
    }

    /// <summary>The test scenarios on disk are the ones this guard believes in.</summary>
    [Fact]
    public void TheTestScenariosHoldExactlyTheFilesThisGuardKnows()
    {
        AssertDirectoryHolds(TestScenarioDirectory(), ForTests);
    }

    /// <summary>Every scenario, in the library or for tests, states everything creating a device needs.</summary>
    /// <remarks>
    /// The properties are not judged here one by one: the core already owns that list
    /// as <c>MissingForCreation</c>, and repeating it would put a second copy of the
    /// rule in a test, where it would drift the first time the core gained a property.
    /// This asks the core the same question the executor asks before it builds anything.
    /// </remarks>
    [Fact]
    public void EveryShippedScenarioCouldCreateTheDeviceItDescribes()
    {
        var problems = new List<string>();

        foreach (string path in Shipped.Select(name => Path.Combine(LibraryDirectory(), name))
                     .Concat(ForTests.Select(name => Path.Combine(TestScenarioDirectory(), name))))
        {
            if (Device(path, problems) is { } properties && properties.MissingForCreation is { Count: > 0 } missing)
            {
                problems.Add($"{Path.GetFileName(path)}: creating a device would refuse over {string.Join(" and ", missing)}");
            }
        }

        // Assert.Empty prints the collection type and nothing a person can act on, and
        // this project has measured that costing a diagnosis. The message names the file
        // and the field, which is the whole repair.
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    /// <summary>
    /// 🔴 Every library scenario gives its device a path a program saving files finds.
    /// </summary>
    /// <remarks>
    /// Found by trying the library with real applications: a device with no file system, or
    /// with one and no drive letter or folder, is never written by a program that saves
    /// files, so every application "coped" and the run said nothing. The library is for
    /// people testing such programs, so a scenario whose device they cannot reach does not
    /// belong in it - it belongs under tests/. The question is the core's own (volumeReach),
    /// asked of the device section exactly as the run asks it before warning.
    ///
    /// The control: the same check on a scenario from tests/ has to find the problem, or
    /// this test could pass by asking nothing.
    /// </remarks>
    [Fact]
    public void EveryLibraryScenarioHasADeviceAProgramSavingFilesCanFind()
    {
        List<string> problems = UnreachableDevices(Shipped.Select(name => Path.Combine(LibraryDirectory(), name)));

        Assert.True(problems.Count == 0, string.Join("; ", problems));

        Assert.NotEmpty(UnreachableDevices([Path.Combine(TestScenarioDirectory(), "write-error-at-start.yaml")]));
    }

    private static List<string> UnreachableDevices(IEnumerable<string> paths)
    {
        var problems = new List<string>();

        foreach (string path in paths)
        {
            if (Device(path, problems) is { } properties && properties.VolumeReach != VolumeReach.ByPath)
            {
                problems.Add($"{Path.GetFileName(path)}: a program saving files cannot find its device ({properties.VolumeReach})");
            }
        }

        return problems;
    }

    /// <summary>The device section of a scenario file, or null with the reason added to the problems.</summary>
    private static DeviceProperties? Device(string path, List<string> problems)
    {
        string name = Path.GetFileName(path);
        ScenarioLoadResult loaded = ScenarioFile.Load(path);
        if (!loaded.IsLoaded)
        {
            problems.Add($"{name}: does not load at all ({loaded.Failure})");
            return null;
        }

        DeviceReadResult read = DeviceSection.Read(loaded.Document!);
        if (!read.IsAccepted)
        {
            problems.Add($"{name}: its device section was refused");
            return null;
        }

        return read.Properties;
    }

    private static void AssertDirectoryHolds(string directory, string[] expected)
    {
        string[] found = [.. Directory
            .EnumerateFiles(directory, "*.yaml")
            .Select(Path.GetFileName)
            .OfType<string>()
            .OrderBy(name => name, StringComparer.Ordinal)];

        Assert.True(
            found.SequenceEqual(expected),
            $"{directory} holds [{string.Join(", ", found)}] "
            + $"and this guard knows [{string.Join(", ", expected)}]");
    }

    /// <summary>🔴 The signature pendrive asks for a drive letter - W18.</summary>
    /// <remarks>
    /// It used to say nothing and got a letter anyway, because Windows gave its volume one of
    /// its own (B07). Since a device that asks for none is left with none, an application
    /// looking for the pendrive by its letter would find nothing - and every live proof of the
    /// preset finds the device exactly that way.
    /// </remarks>
    [Fact]
    public void TheSignaturePendriveAsksForADriveLetter()
    {
        ScenarioLoadResult loaded = ScenarioFile.Load(Path.Combine(LibraryDirectory(), "dying-pendrive.yaml"));
        Assert.True(loaded.IsLoaded);

        DeviceReadResult read = DeviceSection.Read(loaded.Document!);

        Assert.True(read.Properties?.WantsADriveLetter);
    }

    private static string LibraryDirectory() => Path.Combine(RepositoryRoot(), "scenarios");

    private static string TestScenarioDirectory() => Path.Combine(RepositoryRoot(), "tests", "scenarios");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
