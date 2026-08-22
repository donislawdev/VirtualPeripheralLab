using Vpl.Adapters.Storage;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// Checks that the parser hands the core a document faithful to the file.
/// </summary>
/// <remarks>
/// The guard downstream is only as good as what it is shown. A reader that loses
/// a duplicate key, flattens nesting or swallows a malformed file would leave the
/// guard inspecting something other than what is on disk, and the guard would
/// still report green.
/// </remarks>
public sealed class YamlScenarioReaderTests
{
    [Fact]
    public void DuplicateKeys_BothSurviveIntoTheDocument()
    {
        // The property the whole shape guard rests on. A dictionary based reader would
        // silently keep one of these, and a forbidden field hidden behind a duplicate
        // would never be seen.
        DocumentNode? document = YamlScenarioReader.TryRead("apply: write-error\ncommand: app.exe\n");

        var map = Assert.IsType<DocumentMap>(document);
        Assert.Equal(2, map.Fields.Count);
        Assert.False(ScenarioShapeGuard.Inspect(map).IsAccepted);
    }

    [Fact]
    public void NestedStructure_IsPreservedRatherThanFlattened()
    {
        const string yaml = """
            timeline:
              - apply: write-error
                with:
                  command: app.exe
            """;

        DocumentNode? document = YamlScenarioReader.TryRead(yaml);

        Assert.NotNull(document);
        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);
        Assert.False(decision.IsAccepted);
        Assert.Equal("command", decision.OffendingField);
    }

    [Fact]
    public void MalformedYaml_IsAnAnswerRatherThanACrash()
    {
        Assert.Null(YamlScenarioReader.TryRead("timeline:\n  - apply: [unclosed\n"));
    }

    [Fact]
    public void EmptyFile_ReadsAsAnEmptyDocument()
    {
        // Not null. An empty file is a file we understood and that asks for nothing,
        // which is different from a file we could not read.
        DocumentNode? document = YamlScenarioReader.TryRead(string.Empty);

        var map = Assert.IsType<DocumentMap>(document);
        Assert.Empty(map.Fields);
    }

    [Fact]
    public void CommentsDoNotBecomeFields()
    {
        DocumentNode? document = YamlScenarioReader.TryRead("# command: app.exe\napply: no-space\n");

        Assert.NotNull(document);
        // A commented out forbidden field is not a field. Refusing it would make the
        // guard fire on a file that asks for nothing.
        Assert.True(ScenarioShapeGuard.Inspect(document).IsAccepted);
    }

    [Theory]
    [InlineData("apply: write-error\n", 1)]
    [InlineData("timeline:\n  - apply: a\n  - apply: b\n  - apply: c\n", 3)]
    [InlineData("device:\n  sizeBytes: 1\n", 0)]
    public void RequestedFaults_AreCountedWhereverTheySit(string yaml, int expected)
    {
        DocumentNode? document = YamlScenarioReader.TryRead(yaml);

        Assert.NotNull(document);
        Assert.Equal(expected, RequestedFaults.Count(document));
    }
}
