using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>What the application printed arrives as the lines it printed, as soon as each one ends.</summary>
public sealed class OutputLinesTests
{
    [Theory]
    [InlineData("one\r\ntwo\r\n", new[] { "one", "two" })]
    [InlineData("one\ntwo\n", new[] { "one", "two" })]
    [InlineData("10%\r20%\r", new[] { "10%", "20%" })]
    [InlineData("one\r\n\r\nthree\r\n", new[] { "one", "", "three" })]
    [InlineData("one\n\nthree", new[] { "one", "", "three" })]
    [InlineData("no ending at all", new[] { "no ending at all" })]
    [InlineData("", new string[0])]
    public void TheSameLinesArriveHoweverTheStreamIsCut(string printed, string[] expected)
    {
        Assert.Equal(expected, LinesOf([printed]));

        // One character at a time, which puts every cut inside an ending as well as beside it.
        Assert.Equal(expected, LinesOf([.. printed.Select(character => character.ToString())]));
    }

    /// <summary>🔴 A progress line reaches the person when it is printed, not when the next one is.</summary>
    [Fact]
    public void ALineEndingInACarriageReturnIsHandedOnAtOnce()
    {
        var seen = new List<string>();
        var lines = new OutputLines(seen.Add);

        lines.Add("50%\r");

        Assert.Equal(["50%"], seen);
    }

    private static List<string> LinesOf(string[] pieces)
    {
        var seen = new List<string>();
        var lines = new OutputLines(seen.Add);

        foreach (string piece in pieces)
        {
            lines.Add(piece);
        }

        lines.End();
        return seen;
    }
}
