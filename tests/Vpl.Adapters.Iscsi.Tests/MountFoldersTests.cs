using System.Diagnostics;
using System.Runtime.Versioning;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// What a folder named for the device is, and what the run may do with it - ADR-64.
/// </summary>
/// <remarks>
/// The decision is tested as a table over facts, so every state is reached without a volume. The
/// facts themselves are read from real folders in this test's temporary directory for every state
/// that needs no administrator and no volume: missing, parent missing, empty, with content, a
/// junction. A live and a dead mount point need a volume, and are proved on `test`
/// (tools/sondy/m1-mountpath and the live run). What tells them apart - the list of volumes present -
/// is tested here on its pure part and on this machine's real list.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class MountFoldersTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "vpl-mount-" + Guid.NewGuid().ToString("N"));

    public MountFoldersTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private static MountFolderFacts Local(
        bool exists = true, bool parent = true, bool directory = true, bool reparse = false,
        bool volume = false, bool present = false, bool entries = false) =>
        new(true, exists, parent, directory, reparse, volume, present, entries);

    public static TheoryData<string, MountFolderFacts, MountFolderState> States => new()
    {
        { "not a local NTFS drive", default, MountFolderState.NotOnALocalNtfsDrive },
        { "missing, parent there", Local(exists: false), MountFolderState.Missing },
        { "missing, parent missing", Local(exists: false, parent: false), MountFolderState.ParentMissing },
        { "a file", Local(directory: false), MountFolderState.NotAPlainFolder },
        { "a junction", Local(reparse: true), MountFolderState.NotAPlainFolder },
        { "a live mount point", Local(reparse: true, volume: true, present: true), MountFolderState.LiveMountPoint },
        { "a dead mount point", Local(reparse: true, volume: true, present: false), MountFolderState.DeadMountPoint },
        { "a folder with files", Local(entries: true), MountFolderState.FolderWithContent },
        { "an empty folder", Local(), MountFolderState.EmptyFolder },
    };

    [Theory]
    [MemberData(nameof(States))]
    public void EachShapeOfFolderIsTheStateItIs(string shape, MountFolderFacts facts, MountFolderState expected)
    {
        Assert.True(expected == MountFolders.Classify(facts), $"{shape} was classified as {MountFolders.Classify(facts)}.");
    }

    /// <summary>
    /// 🔴 THE CANARY: the two states the run acts on by itself - creating a folder and clearing a mount
    /// point - must not be reached by anything that belongs to somebody else.
    /// </summary>
    [Fact]
    public void NothingThatBelongsToSomebodyElseIsCreatedOrCleared()
    {
        MountFolderFacts[] somebodyElses =
        [
            Local(entries: true),
            Local(reparse: true),
            Local(reparse: true, volume: true, present: true),
            Local(directory: false),
        ];

        foreach (MountFolderFacts facts in somebodyElses)
        {
            MountFolderState state = MountFolders.Classify(facts);
            Assert.NotEqual(MountFolderState.Missing, state);
            Assert.NotEqual(MountFolderState.DeadMountPoint, state);
            Assert.NotEqual(MountFolderState.EmptyFolder, state);
        }
    }

    public static TheoryData<string, string?> Substitutes => new()
    {
        { @"\??\Volume{4439e79e-0000-0000-0000-010000000000}\", @"\\?\Volume{4439e79e-0000-0000-0000-010000000000}\" },
        { @"\??\Volume{4439e79e-0000-0000-0000-010000000000}", @"\\?\Volume{4439e79e-0000-0000-0000-010000000000}\" },
        { @"\??\volume{4439e79e-0000-0000-0000-010000000000}\", @"\\?\volume{4439e79e-0000-0000-0000-010000000000}\" },
        { @"\??\C:\vpl-probe\m2\cel", null },
        { @"\??\C:\Volume{4439e79e}", null },
        { @"Volume{4439e79e-0000-0000-0000-010000000000}\", null },
        { string.Empty, null },
    };

    /// <summary>A volume mount point names a volume, a junction names a folder - even a folder called Volume{...}.</summary>
    [Theory]
    [MemberData(nameof(Substitutes))]
    public void TheVolumeIsReadFromTheSubstituteNameOfAVolumeMountPointOnly(string substitute, string? expected) =>
        Assert.Equal(expected, MountFolders.VolumeFromSubstitute(substitute));

    /// <summary>
    /// 🔴 THE CANARY for clearing: a volume is gone only when the list was read in full and it is not on
    /// it. Measured on `test` 2026-11-30 - a gone volume still has a name, so the list is the only
    /// witness, and a list that could not be read must lead to a refusal, never to clearing.
    /// </summary>
    [Fact]
    public void AVolumeIsGoneOnlyWhenAListReadInFullLeavesItOut()
    {
        const string Volume = @"\\?\Volume{4439e79e-0000-0000-0000-010000000000}\";
        string[] listed = [@"\\?\Volume{11111111-0000-0000-0000-000000000000}\", @"\\?\VOLUME{4439E79E-0000-0000-0000-010000000000}\"];

        Assert.False(MountFolders.IsGone(Volume, present: null), "A list that could not be read was taken as the volume being gone.");
        Assert.False(MountFolders.IsGone(Volume, listed), "A listed volume, written in other case, was taken as gone.");
        Assert.False(MountFolders.IsGone(Volume.TrimEnd('\\'), listed), "A volume named without its trailing separator was taken as gone.");
        Assert.True(MountFolders.IsGone(Volume, [listed[0]]), "A volume missing from a complete list was taken as still there.");
        Assert.True(MountFolders.IsGone(Volume, []), "A volume missing from an empty complete list was taken as still there.");
    }

    /// <summary>
    /// The list is read from this machine in full and holds the volume of the system drive. A list that
    /// always failed would turn every dead mount point into a refusal, and only the live proof would
    /// see it. Read only - nothing is mounted or opened.
    /// </summary>
    [Fact]
    public void TheListOfVolumesIsReadInFullAndHoldsTheSystemDrive()
    {
        string systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        var name = new System.Text.StringBuilder(64);
        Assert.True(GetVolumeNameForVolumeMountPointW(systemRoot, name, name.Capacity), "The system drive has no volume name to compare with.");

        List<string>? present = MountFolders.PresentVolumes();

        Assert.NotNull(present);
        Assert.Contains(name.ToString(), present!, StringComparer.OrdinalIgnoreCase);
        Assert.False(MountFolders.IsGone(name.ToString(), present));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetVolumeNameForVolumeMountPointW(string mountPoint, System.Text.StringBuilder volumeName, int bufferLength);

    [Fact]
    public void AMissingFolderWhoseParentIsThereIsMissing() =>
        Assert.Equal(MountFolderState.Missing, MountFolders.Inspect(Path.Combine(this.directory, "new")));

    [Fact]
    public void AMissingFolderWhoseParentIsMissingIsRefused() =>
        Assert.Equal(MountFolderState.ParentMissing, MountFolders.Inspect(Path.Combine(this.directory, "a", "b")));

    [Fact]
    public void AnEmptyFolderIsEmptyAndAFolderWithAHiddenFileIsNot()
    {
        string empty = Directory.CreateDirectory(Path.Combine(this.directory, "empty")).FullName;
        string full = Directory.CreateDirectory(Path.Combine(this.directory, "full")).FullName;
        string hidden = Path.Combine(full, "desktop.ini");
        File.WriteAllText(hidden, "x");
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);

        Assert.Equal(MountFolderState.EmptyFolder, MountFolders.Inspect(empty));
        Assert.Equal(MountFolderState.FolderWithContent, MountFolders.Inspect(full));
    }

    /// <summary>A junction is never followed and never mounted in, even when what it points to is empty.</summary>
    [Fact]
    public void AJunctionToAnEmptyFolderIsNotAPlainFolder()
    {
        string target = Directory.CreateDirectory(Path.Combine(this.directory, "target")).FullName;
        string junction = Path.Combine(this.directory, "junction");

        using (Process made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!)
        {
            made.WaitForExit(10_000);
        }

        try
        {
            Assert.True(Directory.Exists(junction), "The junction this test needs was not made.");
            Assert.Equal(MountFolderState.NotAPlainFolder, MountFolders.Inspect(junction));
        }
        finally
        {
            // Taken away by its own name, because the recursive delete in Dispose asks Windows to
            // unmount a volume there first, and without administrator rights that is refused -
            // DeleteVolumeMountPoint on a junction, code 5, measured 2026-12-21.
            Directory.Delete(junction);
        }
    }

    [Fact]
    public void AFileIsNotAPlainFolder()
    {
        string file = Path.Combine(this.directory, "file.txt");
        File.WriteAllText(file, "x");

        Assert.Equal(MountFolderState.NotAPlainFolder, MountFolders.Inspect(file));
    }
}
