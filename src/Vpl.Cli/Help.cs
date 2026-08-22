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

        // Built from the catalogue rather than typed out, for the same reason the exit
        // code table below is built from the enum. Measured 2026-08-20: with the two
        // hand written, removing a dispatch branch left help advertising a command the
        // tool no longer knew, and the test watching for it stayed green.
        //
        // Asking for help is appended rather than living in the catalogue. It is not a
        // command in the same sense - the parity registry records it as not a product
        // function - but a person still has to be told how to get here.
        List<(string Invocation, string DescriptionKey)> usage =
        [
            .. CommandCatalogue.All.Select(entry =>
                (CommandCatalogue.Invocation(entry), entry.DescriptionKey)),
            ("vpl --help", Messages.HelpUsageHelp),
        ];

        // Padded to the longest invocation rather than to a constant, so that adding a
        // command cannot quietly produce a ragged block. It already had: the device
        // preview line broke the column the other two established.
        int usageWidth = usage.Max(line => line.Invocation.Length);

        foreach ((string invocation, string descriptionKey) in usage)
        {
            output.WriteLine($"  {invocation.PadRight(usageWidth)}  {Messages.Render(descriptionKey)}");
        }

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
