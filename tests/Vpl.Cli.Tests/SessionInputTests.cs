using System.Runtime.Versioning;
using Vpl.Application.Sessions;
using Vpl.Cli.Terminal;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>The lines `vpl device hold` reads, without the device it would make.</summary>
[SupportedOSPlatform("windows")]
public sealed class SessionInputTests
{
    [Fact]
    public void EveryLineIsARequestAndTheEndOfTheInputClosesTheInbox()
    {
        SessionCommand[] read = ReadAll("write-error oneIn=3\r\n\nsave \"C:/za\u017c\u00f3\u0142\u0107.yaml\"\nrelease");

        Assert.Equal(
            [SessionRequest.SwitchOn, SessionRequest.Nothing, SessionRequest.Save, SessionRequest.Release],
            read.Select(command => command.Request));
        Assert.Equal(3, read[0].Fault?.Frequency.OneIn);
        Assert.Equal("C:/za\u017c\u00f3\u0142\u0107.yaml", read[2].Path);
    }

    /// <summary>The longest line there may be is read, and one character more is refused without losing the next line.</summary>
    [Fact]
    public void ALineTooLongIsRefusedAndTheNextOneIsRead()
    {
        string longest = "save " + new string('a', SessionInput.LongestLine - 5);

        SessionCommand[] read = ReadAll($"{longest}\n{longest}a\n{new string('x', 3 * SessionInput.LongestLine)}\nstatus\n");

        Assert.Equal(
            [SessionRequest.Save, SessionRequest.Refused, SessionRequest.Refused, SessionRequest.Status],
            read.Select(command => command.Request));
        Assert.Equal(SessionRefusalKeys.LineTooLong, read[1].Refusal?.MessageKey);
        Assert.Equal(["4096"], read[2].Refusal!.Arguments);
    }

    /// <summary>An input that never ends a line costs no more memory than the longest line.</summary>
    [Fact]
    public void AnInputWithoutAnEndOfLineIsNotKept()
    {
        using var endless = new Endless(20_000_000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var inbox = new SessionInbox();

        SessionInput.ReadAll(endless, SessionDevice.Usual, inbox);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1_000_000);
        Assert.Equal(SessionRequest.Refused, inbox.Next(TimeSpan.Zero, CancellationToken.None)?.Request);
    }

    [Fact]
    public void AnInputThatBreaksOffEndsTheRequests()
    {
        using var broken = new Broken();
        using var inbox = new SessionInbox();

        SessionInput.ReadAll(broken, SessionDevice.Usual, inbox);

        Assert.True(inbox.IsOver);
    }

    [Fact]
    public void NothingIsReadOnceTheSessionIsOver()
    {
        var inbox = new SessionInbox();
        inbox.Dispose();
        var input = new StringReader("status\nstatus\n");

        SessionInput.ReadAll(input, SessionDevice.Usual, inbox);

        Assert.Equal("status", input.ReadLine());
    }

    private static SessionCommand[] ReadAll(string text)
    {
        using var inbox = new SessionInbox();
        SessionInput.ReadAll(new StringReader(text), SessionDevice.Usual, inbox);
        var read = new List<SessionCommand>();

        while (inbox.Next(TimeSpan.Zero, CancellationToken.None) is { } command)
        {
            read.Add(command);
        }

        Assert.True(inbox.IsOver);
        return [.. read];
    }

    private sealed class Endless(int characters) : TextReader
    {
        private int left = characters;

        public override int Read() => left-- > 0 ? 'a' : -1;
    }

    private sealed class Broken : TextReader
    {
        public override int Read() => throw new IOException("The pipe has been ended.");
    }
}
