using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// What a screen does with a read whose field may have moved on while the file was read.
/// </summary>
public sealed class SettledReadTests
{
    private const string Pendrive = @"C:\scenarios\dying-pendrive.yaml";
    private const string WriteError = @"C:\scenarios\write-error-after-1mb.yaml";

    [Theory]
    [InlineData(Pendrive, Pendrive, true)]
    [InlineData(Pendrive, WriteError, false)]
    [InlineData(null, "", true)]
    [InlineData("", null, true)]

    // Ordinal on purpose: the screen compares the field with itself, not two spellings of a file.
    [InlineData(Pendrive, @"c:\scenarios\dying-pendrive.yaml", false)]
    public void AnAnswerIsShownOnlyWhileTheFieldStillNamesItsPath(string? readPath, string? fieldPath, bool expected)
    {
        Assert.Equal(expected, SettledRead.StillNamed(readPath, fieldPath));
    }

    [Theory]

    // The field moved on during the read: read what it names now.
    [InlineData(true, Pendrive, WriteError, true)]

    // The field still names what was read: nothing more to do.
    [InlineData(true, Pendrive, Pendrive, false)]

    // Refused because another read was under way, or the screen closed: that read answers for the field.
    [InlineData(false, Pendrive, WriteError, false)]
    [InlineData(false, Pendrive, Pendrive, false)]
    public void TheScreenReadsAgainOnlyAfterAnAnswerTheFieldHasMovedOnFrom(
        bool answered, string readPath, string fieldPath, bool expected)
    {
        Assert.Equal(expected, SettledRead.ReadAgain(answered, readPath, fieldPath));
    }
}
