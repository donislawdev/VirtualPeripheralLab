using System.Text;
using Vpl.Core;

namespace Vpl.Cli;

/// <summary>
/// The help screen, including the table of exit codes.
/// </summary>
/// <remarks>
/// Asking for help is a success, not a usage error, so this text goes to standard
/// output and the run ends with zero. A error code is reserved for invocations a
/// person actually got wrong, and help is the first thing every newcomer reaches for.
///
/// The table of exit codes is built from the ExitCode enum rather than typed out
/// here. The codes are a contract other people's pipelines branch on, and a second
/// hand written copy of a contract drifts from the first one within weeks - that has
/// already happened in this project's documents, by two entries.
/// </remarks>
internal static class Help
{
    public static void WriteTo(TextWriter output)
    {
        output.WriteLine(Messages.Render(Messages.HelpSummary));
        output.WriteLine();
        output.WriteLine(Messages.Render(Messages.HelpUsageHeading));
        output.WriteLine("  " + Messages.Render(Messages.HelpUsageRun));
        output.WriteLine("  " + Messages.Render(Messages.HelpUsageDevicePreview));
        output.WriteLine("  " + Messages.Render(Messages.HelpUsageHelp));
        output.WriteLine();
        output.WriteLine(Messages.Render(Messages.HelpExitCodesHeading));

        ExitCode[] codes = Enum.GetValues<ExitCode>();

        // Padded to the longest name rather than to a constant, so that adding a code
        // cannot quietly produce a ragged table.
        int width = codes.Max(code => ContractName(code).Length);

        foreach (ExitCode code in codes)
        {
            string number = ((int)code).ToString(null as IFormatProvider).PadLeft(3);
            string name = ContractName(code).PadRight(width);
            output.WriteLine($"  {number}  {name}  {Messages.Render(Messages.ExitCodeDescription(code))}");
        }
    }

    /// <summary>
    /// The name people see in the documents and match on in a pipeline, derived from
    /// the enum member so the two cannot disagree.
    /// </summary>
    private static string ContractName(ExitCode code)
    {
        string name = code.ToString();
        var builder = new StringBuilder(name.Length + 4);

        for (int index = 0; index < name.Length; index++)
        {
            if (index > 0 && char.IsUpper(name[index]))
            {
                builder.Append('_');
            }

            builder.Append(char.ToUpperInvariant(name[index]));
        }

        return builder.ToString();
    }
}
