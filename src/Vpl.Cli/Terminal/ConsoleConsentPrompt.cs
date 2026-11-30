using Vpl.Application.Consent;
using Vpl.Core.Runs;

namespace Vpl.Cli.Terminal;

/// <summary>The consent prompt of the command line: the command on the diagnostic channel, the answer from input.</summary>
/// <remarks>
/// It shows and asks, and decides nothing - the decision is in the core and the order in the
/// use case (architecture 1d, 4f).
/// </remarks>
internal sealed class ConsoleConsentPrompt : IConsentPrompt
{
    /// <summary>Whether there is a person here who could answer a question.</summary>
    /// <remarks>
    /// 🔴 MEASURED FROM THE CHANNELS, NEVER FROM Environment.UserInteractive. That
    /// property is true in a redirected pipeline as well, so anything relying on it would
    /// print a question nobody can see and then read end of input - which LaunchAnswer
    /// correctly treats as no, but only after having hung a build waiting for it.
    ///
    /// Both channels, and the diagnostic one is not a courtesy: a session where the
    /// question cannot be SEEN is a session where consent cannot be given, even if
    /// something could still be typed into it.
    /// </remarks>
    public bool CanAskAPerson => !Console.IsInputRedirected && !Console.IsErrorRedirected;

    /// <summary>Shows every part of the command on its own, in three forms, before anything runs.</summary>
    /// <remarks>
    /// 🔴 S02 - ONE PART AT A TIME, NEVER ONE LINE. A line joined with spaces showed the
    /// profile ["a b"] and the profile ["a", "b"] identically, and no form of a joined line,
    /// the byte form included, can bring back a boundary lost before it. So the program,
    /// each argument by number and the working directory are each a value of their own, and
    /// what the screen says is exactly what LaunchRequest hands to the system: the same
    /// values, in the same order, with nothing in between (D19 point 3, ADR-30).
    ///
    /// A working directory the profile does not name is said out loud, because then the
    /// application starts in whatever directory this tool was started from - measured, and
    /// that is a choice the person should see rather than infer.
    /// </remarks>
    public void ShowTheCommand(LaunchProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandHeading));

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandProgram));
        ShowInThreeForms(profile.Executable);

        int count = profile.Arguments.Count;

        if (count == 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandNoArguments));
        }

        for (int index = 0; index < count; index++)
        {
            string argument = profile.Arguments[index];

            // An empty argument is a real one - the program receives it - and three empty
            // forms under a plain heading would read like a fault in this screen.
            Console.Error.WriteLine(Messages.Render(
                argument.Length == 0 ? Messages.LaunchCommandArgumentEmpty : Messages.LaunchCommandArgument,
                index + 1,
                count));
            ShowInThreeForms(argument);
        }

        if (profile.NamesAWorkingDirectory)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandWorkingDirectory));
            ShowInThreeForms(profile.WorkingDirectory);
        }
        else
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandNoWorkingDirectory));
        }

        // ADR-64: a folder on this machine the run will change, so it is shown before the
        // question, in the same three forms.
        if (profile.NamesAMountPath)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandMountPath));
            ShowInThreeForms(profile.MountPath);
        }

        // The working directory counts only when it is shown. A blank one made of tabs is
        // not named, and a warning about a value nobody can see would send the reader
        // looking for it.
        string?[] parts =
        [
            profile.Executable,
            .. profile.Arguments,
            profile.NamesAWorkingDirectory ? profile.WorkingDirectory : null,
            profile.NamesAMountPath ? profile.MountPath : null,
        ];

        if (parts.Any(VerbatimDisplay.LooksHostile))
        {
            // Said out loud rather than left for the reader to notice by comparing three
            // lines. Somebody scanning output is exactly who this is aimed at.
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandLooksHostile));
        }
    }

    /// <summary>Puts the question to the person at the terminal and reads the answer.</summary>
    public bool Ask()
    {
        // Write rather than WriteLine: the answer is typed on the same line as
        // the question, which is what a person expects of a prompt.
        Console.Error.Write(Messages.Render(Messages.LaunchConsentQuestion));

        return LaunchAnswer.MeansYes(Console.ReadLine());
    }

    /// <summary>The three forms of one part of the command, under its heading.</summary>
    private static void ShowInThreeForms(string? value)
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(value);

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandSource, forms.Source));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandRevealed, forms.Revealed));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandBytes, forms.Bytes));
    }
}
