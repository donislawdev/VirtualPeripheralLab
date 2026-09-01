using Vpl.Core;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// What counts as a person saying yes to starting somebody else's program.
/// </summary>
/// <remarks>
/// 🔴 THE ANSWERS THAT MATTER ARE THE ONES NOBODY TYPES. End of input, an empty line and
/// a line of spaces are what actually arrive when the question is asked where nobody is
/// looking, and each has to mean no. A prompt that treated any of them as agreement would
/// be collecting consent from the absence of a person, which is the exact failure D19
/// point 4 exists to prevent.
/// </remarks>
public sealed class LaunchAnswerTests
{
    [Theory]
    [InlineData("y")]
    [InlineData("Y")]
    [InlineData("yes")]
    [InlineData("YES")]
    [InlineData("Yes")]
    [InlineData("  yes  ")]
    public void TheTwoWordsThatMeanYesAreUnderstoodWhateverTheirCase(string typed) =>
        Assert.True(LaunchAnswer.MeansYes(typed), $"'{typed}' was not read as a yes.");

    /// <summary>
    /// 🔴 The branch a person testing by hand can never produce: input that ended.
    /// </summary>
    /// <remarks>
    /// A redirected pipeline hands the reader null on the first attempt. Anything that
    /// treated that as agreement would start the program in exactly the place where
    /// nobody could have agreed to it.
    /// </remarks>
    [Fact]
    public void TheEndOfInputIsNotAnAnswerAndThereforeMeansNo() =>
        Assert.False(LaunchAnswer.MeansYes(null));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\r\n")]
    public void AnEmptyAnswerMeansNoRatherThanTheDefault(string typed) =>
        Assert.False(LaunchAnswer.MeansYes(typed), $"'{typed}' was read as a yes.");

    /// <summary>Everything unrecognised is a no, including the near misses.</summary>
    /// <remarks>
    /// "yeah" and "ok" are here on purpose. A set of accepted words that grows towards
    /// what people might plausibly type is a set that eventually accepts something typed
    /// by accident, and this is the last gate before a program runs with our rights.
    /// "tak" is here for the same reason from the other direction: the command line is
    /// English only (inviolable rule 8), so a Polish yes is a person guessing at what
    /// the tool understands, and a guess is answered no.
    /// </remarks>
    [Theory]
    [InlineData("n")]
    [InlineData("no")]
    [InlineData("ok")]
    [InlineData("sure")]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("yeah")]
    [InlineData("tak")]
    [InlineData("y y")]
    [InlineData("yes please")]
    public void AnythingElseMeansNo(string typed) =>
        Assert.False(LaunchAnswer.MeansYes(typed), $"'{typed}' was read as a yes.");
}

/// <summary>
/// What a launch attempt reports, and the difference between never and cleanly.
/// </summary>
/// <remarks>
/// The two tests below are a pair and neither is worth much alone. One says a launch that
/// did not happen carries no exit code, the other says a launch that ended with zero does
/// carry one. Together they make the nullable meaningful: without the second, an
/// implementation returning null for everything would pass.
/// </remarks>
public sealed class LaunchOutcomeTests
{
    /// <summary>🔴 Nothing started, so there is no code to report.</summary>
    /// <remarks>
    /// Reporting zero here would be indistinguishable from an application that ran and
    /// ended cleanly, and it is the worst available direction because zero reads as
    /// success to every pipeline on earth.
    /// </remarks>
    [Fact]
    public void ALaunchThatNeverHappenedCarriesNoApplicationExitCode()
    {
        LaunchOutcome outcome = LaunchOutcome.CouldNotStart("error.launch.someKey");

        Assert.False(outcome.Started);
        Assert.Null(outcome.ApplicationExitCode);

        // A failure to carry out a well formed profile is DATA, not CONFIG. The profile
        // was understood, and what failed was doing what it said.
        Assert.Equal(ExitCode.Data, outcome.FailureExitCode);
    }

    [Fact]
    public void AnApplicationThatEndedCleanlyReportsZeroRatherThanNothing()
    {
        LaunchOutcome outcome = LaunchOutcome.Ran(0);

        Assert.True(outcome.Started);
        Assert.Equal(0, outcome.ApplicationExitCode);
    }

    /// <summary>The application's code travels whole, including the awkward ones.</summary>
    /// <remarks>
    /// Negative and large values are real: a process killed by an unhandled exception
    /// reports a large negative number on Windows. Clamping or discarding it would throw
    /// away the evidence a verdict rule is going to be asked to judge.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(21)]
    [InlineData(255)]
    [InlineData(-1073741819)]
    public void WhateverTheApplicationEndedWithIsCarriedUnchanged(int code) =>
        Assert.Equal(code, LaunchOutcome.Ran(code).ApplicationExitCode);
}
