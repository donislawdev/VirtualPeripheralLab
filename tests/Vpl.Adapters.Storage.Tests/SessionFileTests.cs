using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>The file a manual session is saved to. It is the person's, so nothing of theirs is lost over it.</summary>
public sealed class SessionFileTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("vpl-session-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void AnExistingFileIsReplacedOnlyByWhoeverMay()
    {
        string file = Path.Combine(folder, "mine.yaml");
        File.WriteAllText(file, "mine");

        SaveOutcome refused = new SessionFile(mayReplace: false).Save(file, "new");
        Assert.False(refused.Saved);
        Assert.NotEmpty(refused.Detail);
        Assert.Equal("mine", File.ReadAllText(file));

        Assert.Equal(new SaveOutcome(true, file), new SessionFile(mayReplace: true).Save(file, "new"));
        Assert.Equal("new", File.ReadAllText(file));
        Assert.Single(Directory.GetFiles(folder));
    }

    /// <summary>A person can type anything after `save`, and each of these is an answer and not the end of the program.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("no-such-folder/a.yaml")]
    [InlineData("a|b?.yaml")]
    [InlineData("a\0b.yaml")]
    [InlineData("NUL/a.yaml")]
    [InlineData(".")]
    public void APathNothingCanBeWrittenToIsRefusedWithAReason(string name)
    {
        SaveOutcome outcome = new SessionFile(mayReplace: true).Save(name.Length == 0 ? name : folder + "/" + name, "new");

        Assert.False(outcome.Saved, outcome.Detail);
        Assert.NotEmpty(outcome.Detail);
        Assert.Empty(Directory.GetFiles(folder));
    }
}
