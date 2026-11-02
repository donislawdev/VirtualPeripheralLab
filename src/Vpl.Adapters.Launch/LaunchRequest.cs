using System.Diagnostics;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Launch;

/// <summary>
/// Turns a launch profile into the exact request the operating system will be given.
/// </summary>
/// <remarks>
/// 🔴 SEPARATED FROM STARTING SO THAT IT CAN BE CHECKED WITHOUT STARTING ANYTHING. The
/// dangerous half of a launch is not the call that runs it - it is the shaping that
/// happens first, because that is where an argument silently becomes two, or where the
/// shell gets handed a decision it was never meant to make. Shaping is a pure function
/// of the profile, so it is one here and every awkward value can be asserted on directly.
///
/// This is the same split the iSCSI adapter makes between deriving INQUIRY bytes and
/// talking to Windows, and for the same reason: the derivation is testable everywhere,
/// the live path only on the measurement machine.
/// </remarks>
public static class LaunchRequest
{
    /// <summary>Builds the start request for a profile, without starting anything.</summary>
    public static ProcessStartInfo For(LaunchProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var request = new ProcessStartInfo(profile.Executable ?? string.Empty)
        {
            // 🔴 NEVER THE SHELL, and this line is the whole reason the type is public
            // enough to be asserted on. With the shell in the way, the operating system
            // stops running the program named in the profile and starts running whatever
            // the shell decides that name means - a file association, a batch file, a
            // document handler. The person was just shown a command in three forms and
            // asked to approve it, so what runs has to be that command and not the
            // shell's interpretation of it.
            UseShellExecute = false,

            // Both captured so that the application's own output does not land on our
            // data channel. The machine report is a contract a pipeline parses, and a
            // child process writing into the middle of it would break that parser with
            // nobody at fault.
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // 🔴 ONE ARGUMENT PER ITEM, ALL THE WAY DOWN. Nothing joins these into a line, not
        // even for display - the consent screen shows each one on its own (W17), because a
        // joined line is exactly where a value containing a space becomes two arguments and
        // one containing a quote becomes something nobody wrote. The profile format asks for
        // a list precisely so the boundaries belong to the author rather than to a parser.
        // ⚠️ They hold only for a real program: a batch file hands them to cmd.exe, which
        // reads them again by its own rules, and ADR-61 refuses one before it gets here.
        foreach (string argument in profile.Arguments)
        {
            request.ArgumentList.Add(argument);
        }

        // Left untouched when the profile does not name one, rather than filled in with
        // the tool's own directory. A default here would be this tool choosing where
        // somebody else's program runs, which changes what relative paths inside that
        // program mean - and it would do it invisibly.
        if (profile.NamesAWorkingDirectory)
        {
            request.WorkingDirectory = profile.WorkingDirectory;
        }

        return request;
    }
}
