using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Showing a value in a way that cannot lie about what it is.
/// </summary>
/// <remarks>
/// 🔴 EVERY HOSTILE VALUE HERE IS BUILT FROM A NUMBER, never typed as the character.
/// A test file about invisible characters that carries them literally is unreadable for
/// the next person and unreviewable for anyone approving it - and, measured while
/// writing this, a codepoint written as an escape can be turned back into the character
/// by a tool somewhere along the way. Numbers survive that.
/// </remarks>
public sealed class VerbatimDisplayTests
{
    /// <summary>The escape that starts an ANSI colour sequence.</summary>
    private const char Escape = (char)0x1B;

    /// <summary>Right-to-left override. Reorders everything after it.</summary>
    private const char RightToLeftOverride = (char)0x202E;

    /// <summary>Left-to-right mark. Invisible and not a control character.</summary>
    private const char LeftToRightMark = (char)0x200E;

    private const char Placeholder = (char)0xFFFD;

    [Fact]
    public void AnOrdinaryValuePassesThroughUnchanged()
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of("vpl.exe --run");

        Assert.Equal("vpl.exe --run", forms.Source);
        Assert.Equal("vpl.exe --run", forms.Revealed);
        Assert.False(VerbatimDisplay.LooksHostile("vpl.exe --run"));
    }

    [Fact]
    public void AControlCharacterNeverReachesTheSourceForm()
    {
        string hostile = "ok" + Escape + "[32m";

        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(hostile);

        // The form meant to be printed carries a visible stand in, never the escape.
        Assert.DoesNotContain(Escape, forms.Source);
        Assert.Contains(Placeholder, forms.Source);
    }

    [Fact]
    public void AControlCharacterIsSpelledOutInTheRevealedForm()
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of("ok" + Escape);

        Assert.Contains("\\u001B", forms.Revealed);
        Assert.DoesNotContain(Escape, forms.Revealed);
    }

    /// <summary>
    /// 🔴 The one a naive check misses, and the one that was measured doing damage.
    /// </summary>
    /// <remarks>
    /// A right-to-left override is NOT a control character in the C0 sense, so anything
    /// built on char.IsControl alone lets it straight through. It is the codepoint that
    /// visually scrambled an editor - including the editor somebody was reading the
    /// report about it in.
    /// </remarks>
    [Theory]
    [InlineData(0x202E)]
    [InlineData(0x200E)]
    [InlineData(0x200F)]
    [InlineData(0x202A)]
    [InlineData(0x2066)]
    [InlineData(0x2069)]
    public void AnInvisibleReorderingCharacterIsCaughtThoughItIsNotAControlCharacter(int codepoint)
    {
        var character = (char)codepoint;

        // The premise of this test, asserted rather than assumed: these are NOT control
        // characters. If that ever stops being true the test still passes, but for a
        // reason other than the one it was written for.
        Assert.False(char.IsControl(character));

        Assert.True(
            VerbatimDisplay.LooksHostile("name" + character + "txt"),
            $"Codepoint 0x{codepoint:X4} passed as harmless.");
    }

    [Fact]
    public void TheThreeFormsDisagreeWhenTheValueIsHostile()
    {
        // If they were equal, two of them would be decoration. The whole point is that
        // a reader can compare them and see that something is hidden.
        VerbatimDisplay.ThreeForms forms =
            VerbatimDisplay.Of("report" + RightToLeftOverride + "fdp.exe");

        Assert.NotEqual(forms.Source, forms.Revealed);
        Assert.NotEqual(forms.Revealed, forms.Bytes);
        Assert.NotEqual(forms.Source, forms.Bytes);
    }

    /// <summary>
    /// The byte form settles the argument, so it has to be exact rather than pretty.
    /// </summary>
    [Fact]
    public void TheByteFormIsTheUtf8BytesInOrder()
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of("Ab");

        Assert.Equal("41 62", forms.Bytes);
    }

    [Fact]
    public void TheByteFormShowsAnInvisibleCharacterThatTheOtherFormsCanOnlyHintAt()
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(LeftToRightMark.ToString());

        // U+200E is E2 80 8E in UTF-8. A reader with a broken editor has this and
        // nothing else to go on.
        Assert.Equal("E2 80 8E", forms.Bytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AnAbsentValueRendersEmptyRatherThanThrowing(string? value)
    {
        // This runs on the way to warning somebody about what is going to happen. An
        // exception here would replace a readable warning with a stack trace.
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(value);

        Assert.Equal(string.Empty, forms.Source);
        Assert.Equal(string.Empty, forms.Revealed);
        Assert.Equal(string.Empty, forms.Bytes);
        Assert.False(VerbatimDisplay.LooksHostile(value));
    }

    /// <summary>
    /// The readable forms never grow shorter than the value they describe.
    /// </summary>
    /// <remarks>
    /// Deletion instead of substitution is the tempting simplification, and it is the
    /// dangerous one: a hostile value and an innocent one would then render identically,
    /// which is the exact failure this type exists to prevent.
    /// </remarks>
    [Fact]
    public void HostileCharactersAreReplacedRatherThanDropped()
    {
        string hostile = "a" + Escape + RightToLeftOverride + "b";

        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(hostile);

        Assert.Equal(hostile.Length, forms.Source.Length);
    }
}
