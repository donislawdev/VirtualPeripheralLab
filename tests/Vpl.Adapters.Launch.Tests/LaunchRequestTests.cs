using System.Diagnostics;
using Vpl.Adapters.Launch;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>
/// The shaping half of a launch, checked without starting anything.
/// </summary>
/// <remarks>
/// 🔴 THIS IS WHERE A LAUNCH GOES WRONG, not in the call that runs it. An argument that
/// silently becomes two, or a shell handed the decision of what a name means, are both
/// settled here - before any process exists. Shaping is a pure function of the profile,
/// so every awkward value can be asserted on directly rather than inferred from what a
/// started program happened to do.
/// </remarks>
public sealed class LaunchRequestTests
{
    /// <summary>🔴 The shell never gets to decide what the named program is.</summary>
    /// <remarks>
    /// With the shell in the way, "report.txt" can start a document handler and
    /// "backup.bat" can start a script - so what runs stops being the command the person
    /// was just shown in three forms and approved. This single flag is what keeps the
    /// display and the execution the same thing.
    /// </remarks>
    [Fact]
    public void TheShellIsNeverAskedToInterpretTheProgram()
    {
        ProcessStartInfo request = LaunchRequest.For(new LaunchProfile { Executable = "app.exe" });

        Assert.False(request.UseShellExecute);
    }

    /// <summary>
    /// 🔴 One argument per item, whatever is inside it.
    /// </summary>
    /// <remarks>
    /// The values here are the ones that break a joined command line: a space splits an
    /// argument in two, a quote ends one early, and a trailing backslash before a quote
    /// is the classic Windows escaping trap. Nothing in the product joins them any more -
    /// the consent screen shows each on its own since W17 - and this test is the assertion
    /// that the launcher does not start doing it either.
    /// </remarks>
    [Fact]
    public void EveryArgumentTravelsAsOneItemWhateverItContains()
    {
        string[] awkward =
        [
            "a b",
            "--path=C:\\Program Files\\App",
            "he said \"no\"",
            "trailing\\",
            string.Empty,
        ];

        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = "app.exe", Arguments = awkward });

        Assert.Equal(awkward.Length, request.ArgumentList.Count);

        for (int index = 0; index < awkward.Length; index++)
        {
            Assert.Equal(awkward[index], request.ArgumentList[index]);
        }

        // The count is asserted first and the values second on purpose: a request built
        // by splitting the joined display line would carry nine items rather than five,
        // and it would fail on the count before any value was compared - which reads as
        // the right sentence in the failure message.
    }

    [Fact]
    public void TheProgramItselfIsThePathTheProfileNamedAndNothingElse()
    {
        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = "C:\\tools\\app.exe" });

        Assert.Equal("C:\\tools\\app.exe", request.FileName);
    }

    /// <summary>Both of the application's channels are captured, never inherited.</summary>
    /// <remarks>
    /// Not tidiness. The machine report on our data channel is a contract somebody's
    /// pipeline parses, and a child process printing into the middle of it would break
    /// that parser with nobody at fault and nothing to see in the code.
    /// </remarks>
    [Fact]
    public void TheApplicationsOwnOutputIsCapturedRatherThanLandingOnOurChannels()
    {
        ProcessStartInfo request = LaunchRequest.For(new LaunchProfile { Executable = "app.exe" });

        Assert.True(request.RedirectStandardOutput);
        Assert.True(request.RedirectStandardError);
    }

    /// <summary>
    /// A profile that names no working directory does not get one invented for it.
    /// </summary>
    /// <remarks>
    /// A default here would be this tool choosing where somebody else's program runs,
    /// which silently changes what every relative path inside that program means.
    /// </remarks>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoWorkingDirectoryIsInventedWhenTheProfileNamesNone(string? given)
    {
        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = "app.exe", WorkingDirectory = given });

        Assert.Equal(string.Empty, request.WorkingDirectory);
    }

    [Fact]
    public void AWorkingDirectoryTheProfileNamesIsPassedOnUnchanged()
    {
        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = "app.exe", WorkingDirectory = "C:\\work dir" });

        Assert.Equal("C:\\work dir", request.WorkingDirectory);
    }
}
