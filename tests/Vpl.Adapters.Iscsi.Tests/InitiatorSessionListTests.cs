using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Finding a session id in the initiator's printed list, in any interface language.
/// </summary>
/// <remarks>
/// 🔴 THESE TESTS EXIST BECAUSE A DEFECT LIVED HERE FOR AS LONG AS THE ADAPTER HAS,
/// AND NOTHING COULD HAVE CAUGHT IT. The parse used to compare the text to the LEFT of
/// the colon against "Session Id" and "Target Name". Every live proof this project has
/// ever run was on an English machine, so the comparison always matched and releasing a
/// device always logged out. On a Polish machine it never matched, never logged out,
/// and reported the release as done.
///
/// 🔴 THE POLISH SAMPLE BELOW IS MEASURED OUTPUT, NOT INVENTED TEXT, captured on
/// 2026-09-03 from a real initiator. It is foreign data under test rather than words
/// this project wrote, which is why it is the one string here that is not English -
/// translating it would leave the test asserting nothing.
///
/// ⚠️ ONE THING IN IT WAS CHANGED: the initiator node name carried the real machine
/// name and this file lives in the repository, so the host part reads "testhost". The
/// shape - an initiator name that ALSO begins with "iqn." - is the part under test and
/// is untouched.
/// </remarks>
public sealed class InitiatorSessionListTests
{
    /// <summary>Two sessions, Polish labels, exactly as the initiator prints them.</summary>
    private const string PolishTwoSessions = """
        Inicjator iSCSI firmy Microsoft: wersja 10.0, kompilacja 26200

        Całkowita liczba sesji: 2

        Identyfikator sesji                    : ffff928b6828f010-400001370000000e
        Nazwa węzła inicjatora                 : iqn.1991-05.com.microsoft:testhost
        Nazwa węzła obiektu docelowego         : (null)
        Nazwa obiektu docelowego               : iqn.2026-08.dev.vpl:vpl641123be1d9f4
        Identyfikator SID inicjatora           : 40 00 01 37 00 00
        Identyfikator SID obiektu docelowego   : 02 00
        Liczba połączeń                        : 0

        Identyfikator sesji                    : ffff928b6828f010-4000013700000012
        Nazwa węzła inicjatora                 : iqn.1991-05.com.microsoft:testhost
        Nazwa węzła obiektu docelowego         : (null)
        Nazwa obiektu docelowego               : iqn.2026-08.dev.vpl:vplf1cab489ffc84
        Identyfikator SID inicjatora           : 40 00 01 37 00 00
        Identyfikator SID obiektu docelowego   : 02 00
        Liczba połączeń                        : 0

        Operacja ukończona pomyślnie.
        """;

    /// <summary>The same two sessions with the labels the tool prints in English.</summary>
    private const string EnglishTwoSessions = """
        Microsoft iSCSI Initiator Version 10.0 Build 26200

        Total of 2 sessions

        Session Id                 : ffff928b6828f010-400001370000000e
        Initiator Node Name        : iqn.1991-05.com.microsoft:testhost
        Target Node Name           : (null)
        Target Name                : iqn.2026-08.dev.vpl:vpl641123be1d9f4
        ISID                       : 40 00 01 37 00 00
        TSIH                       : 02 00
        Number Connections         : 0

        Session Id                 : ffff928b6828f010-4000013700000012
        Initiator Node Name        : iqn.1991-05.com.microsoft:testhost
        Target Node Name           : (null)
        Target Name                : iqn.2026-08.dev.vpl:vplf1cab489ffc84
        ISID                       : 40 00 01 37 00 00
        TSIH                       : 02 00
        Number Connections         : 0

        The operation completed successfully.
        """;

    private const string FirstTarget = "iqn.2026-08.dev.vpl:vpl641123be1d9f4";
    private const string SecondTarget = "iqn.2026-08.dev.vpl:vplf1cab489ffc84";
    private const string FirstSession = "ffff928b6828f010-400001370000000e";
    private const string SecondSession = "ffff928b6828f010-4000013700000012";

    /// <summary>
    /// 🔴 THE TEST THE OLD PARSE FAILS. Nothing else in this file matters as much.
    /// </summary>
    [Fact]
    public void TheSessionIsFoundWhenTheInitiatorPrintsItsLabelsInAnotherLanguage()
    {
        Assert.Equal(FirstSession, InitiatorSessionList.SessionIdFor(PolishTwoSessions, FirstTarget));
    }

    /// <summary>
    /// The other half of the same guard: the language that already worked still works.
    /// </summary>
    /// <remarks>
    /// Without this a repair aimed only at the broken language could pass by breaking
    /// the one every live proof was run on, and nothing would say so.
    /// </remarks>
    [Fact]
    public void TheSessionIsStillFoundWhenTheLabelsAreEnglish()
    {
        Assert.Equal(FirstSession, InitiatorSessionList.SessionIdFor(EnglishTwoSessions, FirstTarget));
    }

    /// <summary>
    /// 🔴 THE ID HAS TO COME FROM THE BLOCK THAT NAMES THE TARGET, not from the list.
    /// </summary>
    /// <remarks>
    /// A parse that simply remembered the FIRST session id it saw would pass every other
    /// test in this file and log out somebody else's session here. With two devices
    /// attached - which is the ordinary state of a machine running these tests - that
    /// mistake disconnects the wrong one.
    /// </remarks>
    [Theory]
    [InlineData(FirstTarget, FirstSession)]
    [InlineData(SecondTarget, SecondSession)]
    public void EachTargetGetsTheSessionIdFromItsOwnBlock(string target, string expected)
    {
        Assert.Equal(expected, InitiatorSessionList.SessionIdFor(PolishTwoSessions, target));
        Assert.Equal(expected, InitiatorSessionList.SessionIdFor(EnglishTwoSessions, target));
    }

    /// <summary>
    /// 🔴 A NAME THAT MERELY LOOKS LIKE A TARGET GETS NOTHING - the answer comes from
    /// the value being EXACT, not from it having the shape of an address.
    /// </summary>
    /// <remarks>
    /// This is the trap that rules out the obvious language independent repair, "match
    /// the value that looks like a target name": every block prints the INITIATOR node
    /// name too, it also begins with "iqn.", and it comes first. A parse working from
    /// shape would answer with the wrong session half the time.
    ///
    /// ⚠️ WHAT THIS TEST DOES NOT CLAIM, and the difference is worth having written
    /// down: the parse does not know which LABEL a value sat under, because reading
    /// labels is the thing that broke. Handing it the initiator node name - a value that
    /// really is in the list - returns the session id above it. That is not guarded here
    /// and does not need to be: the only caller passes an IQN it composed itself from a
    /// serial only this run knows, so the question can never be asked. The guard is the
    /// caller's contract, in the same way the target guard's question is a closed one.
    /// </remarks>
    [Fact]
    public void ANameThatOnlyLooksLikeATargetGetsNoSession()
    {
        Assert.Null(InitiatorSessionList.SessionIdFor(
            PolishTwoSessions, "iqn.1991-05.com.microsoft:someoneelse"));

        Assert.Null(InitiatorSessionList.SessionIdFor(
            PolishTwoSessions, "iqn.2026-08.dev.vpl:"));
    }

    /// <summary>A target that is not attached has no session, and that is not an error.</summary>
    /// <remarks>
    /// The failure to guard against is answering with the last id seen. A caller handed
    /// a stranger's session id logs out a device it never created.
    /// </remarks>
    [Fact]
    public void ATargetThatIsNotInTheListHasNoSession()
    {
        Assert.Null(InitiatorSessionList.SessionIdFor(
            PolishTwoSessions, "iqn.2026-08.dev.vpl:vplnothinglikethis"));
    }

    /// <summary>
    /// An empty name is refused rather than matched against an empty value.
    /// </summary>
    [Fact]
    public void AnEmptyTargetNameMatchesNothing()
    {
        Assert.Null(InitiatorSessionList.SessionIdFor(PolishTwoSessions, string.Empty));
    }

    /// <summary>
    /// 🔴 THE NEGATIVE CONTROL. A list carrying the name but no session id at all must
    /// answer null rather than something that looks like an id.
    /// </summary>
    /// <remarks>
    /// Without this the suite could pass on a parse that returns any hexadecimal looking
    /// value it happened to walk past.
    /// </remarks>
    [Fact]
    public void ATargetNamedWithNoSessionIdAboveItHasNoSession()
    {
        const string noIds = """
            Całkowita liczba sesji: 1

            Nazwa obiektu docelowego               : iqn.2026-08.dev.vpl:vpl641123be1d9f4
            Liczba połączeń                        : 0
            """;

        Assert.Null(InitiatorSessionList.SessionIdFor(noIds, FirstTarget));
    }

    /// <summary>
    /// The list reads the same whichever line ending it arrives with.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED ELSEWHERE IN THIS PROJECT AND THE REASON THIS TEST EXISTS: a
    /// multi line fragment compared against text that changed line endings stopped
    /// matching silently, and the tool that depended on it reported no faults. Reading
    /// another process's output is the same exposure.
    /// </remarks>
    [Fact]
    public void TheLineEndingDoesNotChangeTheAnswer()
    {
        string carriageReturns = PolishTwoSessions.Replace("\n", "\r\n", StringComparison.Ordinal);

        Assert.Equal(FirstSession, InitiatorSessionList.SessionIdFor(carriageReturns, FirstTarget));
    }

    /// <summary>🔴 Every session of ours, once, in either language, and nobody else's between them.</summary>
    [Fact]
    public void OurPrefixFindsEverySessionOfOursAndNoOther()
    {
        const string prefix = "iqn.2026-08.dev.vpl:";
        const string somebodyElses = """
            Session Id                 : ffff928b6828f010-4000013700000099
            Initiator Node Name        : iqn.1991-05.com.microsoft:testhost
            Target Node Name           : (null)
            Target Name                : iqn.2001-05.com.example:storage.iqn.2026-08.dev.vpl:x
            Number Connections         : 1

            """;

        Assert.Equal([FirstSession, SecondSession], InitiatorSessionList.SessionIdsUnder(PolishTwoSessions, prefix));
        Assert.Equal([FirstSession, SecondSession], InitiatorSessionList.SessionIdsUnder(somebodyElses + EnglishTwoSessions, prefix));
        Assert.Empty(InitiatorSessionList.SessionIdsUnder(somebodyElses, prefix));
    }

    /// <summary>An empty prefix would match every session on the machine, so it matches none.</summary>
    [Theory]
    [InlineData(PolishTwoSessions, "")]
    [InlineData("", "iqn.2026-08.dev.vpl:")]
    [InlineData("iqn.2026-08.dev.vpl:", "iqn.2026-08.dev.vpl:")]
    public void NothingIsFoundWithoutAPrefixOrASession(string output, string prefix)
    {
        Assert.Empty(InitiatorSessionList.SessionIdsUnder(output, prefix));
    }

    /// <summary>Output with nothing in it answers null instead of throwing.</summary>
    /// <remarks>
    /// The caller is sometimes the cleanup path, where an exception abandons the steps
    /// that follow. Empty output is what a tool that failed to start hands back.
    /// </remarks>
    [Theory]
    [InlineData("")]
    [InlineData("\n\n\n")]
    [InlineData("no colon anywhere in this line")]
    [InlineData(":")]
    public void OutputWithNothingUsableInItAnswersNull(string output)
    {
        Assert.Null(InitiatorSessionList.SessionIdFor(output, FirstTarget));
    }

    /// <summary>Neither argument may be null, and saying so beats a null answer.</summary>
    [Fact]
    public void NullArgumentsAreRefusedRatherThanTreatedAsEmpty()
    {
        Assert.Throws<ArgumentNullException>(
            () => InitiatorSessionList.SessionIdFor(null!, FirstTarget));

        Assert.Throws<ArgumentNullException>(
            () => InitiatorSessionList.SessionIdFor(PolishTwoSessions, null!));
    }
}
