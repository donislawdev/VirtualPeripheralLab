using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// What a scenario is allowed to write where a drive letter goes.
/// </summary>
/// <remarks>
/// 🔴 THE REFUSALS MATTER MORE THAN THE ACCEPTANCES HERE. A parser that quietly took
/// "E:" or "e" would be widening a public contract by accident, and a contract widened
/// by accident can never be narrowed again without breaking somebody's scenario
/// (rule 15 section 1). So the awkward spellings are asserted as refused, one by one,
/// rather than left to whatever the implementation happens to do with them.
/// </remarks>
public sealed class RequestedDriveLetterTests
{
    [Fact]
    public void SayingNothingIsNotTheSameAsSayingNone()
    {
        // The type's own default is none, so a device record that never had the field
        // set behaves as though the scenario had said none - which is the decision.
        // What the two do NOT share is what a report may claim the scenario asked for,
        // and that difference is carried by the nullable on DeviceProperties.
        Assert.Equal(DriveLetterKind.None, RequestedDriveLetter.None.Kind);
        Assert.False(RequestedDriveLetter.None.WantsOne);
        Assert.Equal(default, RequestedDriveLetter.None);
    }

    [Fact]
    public void NoneIsARequestForNoLetter()
    {
        RequestedDriveLetter? read = RequestedDriveLetter.TryParse("none");

        Assert.Equal(DriveLetterKind.None, read?.Kind);
        Assert.False(read?.WantsOne);
    }

    [Fact]
    public void AutoIsARequestForWhateverIsFree()
    {
        RequestedDriveLetter? read = RequestedDriveLetter.TryParse("auto");

        Assert.Equal(DriveLetterKind.Auto, read?.Kind);
        Assert.True(read?.WantsOne);
    }

    /// <summary>Every letter of the alphabet, including the two nobody expects.</summary>
    /// <remarks>
    /// A and B were floppy drives thirty years ago and Windows assigns them like any
    /// other letter now. Refusing them would be this tool inventing a rule the format
    /// does not have, on the strength of a convention that outlived its hardware.
    /// </remarks>
    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("E")]
    [InlineData("Z")]
    public void AnyUpperCaseLetterIsARequestForThatLetter(string text)
    {
        RequestedDriveLetter? read = RequestedDriveLetter.TryParse(text);

        Assert.Equal(DriveLetterKind.Specific, read?.Kind);
        Assert.Equal(text[0], read?.Letter);
        Assert.True(read?.WantsOne);
    }

    /// <summary>
    /// 🔴 Everything else is refused, and each of these is a plausible thing to type.
    /// </summary>
    /// <remarks>
    /// "E:" and "E:\" are how a person writes a drive in every other context, so they
    /// are the likeliest mistakes - and taking them would mean the format quietly has
    /// three spellings for one value. Lower case is refused for the same reason and can
    /// be accepted later if it ever turns out to be a real obstacle. The empty value is
    /// here because a YAML key with nothing after it produces exactly that.
    /// </remarks>
    [Theory]
    [InlineData("e")]
    [InlineData("E:")]
    [InlineData("E:\\")]
    [InlineData("EE")]
    [InlineData("5")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" E")]
    [InlineData("E ")]
    [InlineData("AUTO")]
    [InlineData("Auto")]
    [InlineData("NONE")]
    [InlineData("[")]
    public void EverythingElseIsRefusedRatherThanGuessedAt(string text) =>
        Assert.Null(RequestedDriveLetter.TryParse(text));

    /// <summary>
    /// The bracket above is not decoration: it is the character after Z.
    /// </summary>
    /// <remarks>
    /// An off by one in the range check would accept it, and a device asked for drive
    /// "[" would fail somewhere much further down, on a machine, with a message about
    /// storage rather than about a scenario.
    /// </remarks>
    [Theory]
    [InlineData("@")]
    [InlineData("[")]
    public void TheCharactersEitherSideOfTheAlphabetAreNotLetters(string text) =>
        Assert.Null(RequestedDriveLetter.TryParse(text));

    /// <summary>Every accepted value writes back exactly as it was written.</summary>
    /// <remarks>
    /// A round trip rather than three separate assertions about spelling. This is the
    /// value a preview prints, so a drift between what a scenario says and what the
    /// plan shows would make the preview describe a different device from the run.
    /// </remarks>
    [Theory]
    [InlineData("none")]
    [InlineData("auto")]
    [InlineData("A")]
    [InlineData("E")]
    [InlineData("Z")]
    public void WhatWasReadIsWrittenBackTheSameWay(string text) =>
        Assert.Equal(text, RequestedDriveLetter.TryParse(text)?.ToScenarioValue());

    /// <summary>
    /// 🔴 None is held only by a device with no letter at all - W18, B07.
    /// </summary>
    /// <remarks>
    /// Windows gives a fresh volume a letter of its own. A none that counted as held
    /// whatever the device carried is exactly the request nothing used to check, and the
    /// report then named a letter the scenario had refused.
    /// </remarks>
    [Fact]
    public void NoneIsHeldOnlyWithoutALetter()
    {
        Assert.True(RequestedDriveLetter.None.IsSatisfiedBy(null));
        Assert.False(RequestedDriveLetter.None.IsSatisfiedBy('E'));
    }

    /// <summary>Auto is held by any letter and only by a letter.</summary>
    [Fact]
    public void AutoIsHeldByAnyLetter()
    {
        Assert.True(RequestedDriveLetter.Auto.IsSatisfiedBy('E'));
        Assert.True(RequestedDriveLetter.Auto.IsSatisfiedBy('Z'));
        Assert.False(RequestedDriveLetter.Auto.IsSatisfiedBy(null));
    }

    /// <summary>A named letter is held by that letter, in either case, and by nothing else.</summary>
    /// <remarks>
    /// Lower case is here because the letter read back from the system is not ours to
    /// constrain, even though the parser refuses it in a scenario.
    /// </remarks>
    [Theory]
    [InlineData('T', true)]
    [InlineData('t', true)]
    [InlineData('E', false)]
    [InlineData('U', false)]
    public void ANamedLetterIsHeldOnlyByThatLetter(char present, bool held) =>
        Assert.Equal(held, RequestedDriveLetter.Exactly('T').IsSatisfiedBy(present));

    [Fact]
    public void ANamedLetterIsNotHeldWithoutALetter() =>
        Assert.False(RequestedDriveLetter.Exactly('T').IsSatisfiedBy(null));
}
