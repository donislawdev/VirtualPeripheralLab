using System.Text;

namespace Vpl.Core;

/// <summary>The name of an exit code as people match on it in a pipeline: NOT_EVALUABLE, FAULT_NOT_INJECTED.</summary>
/// <remarks>
/// Derived from the enum member so the two cannot disagree, and kept here rather than in the
/// command line because more than one artifact spells it: the help table and the JUnit report.
/// One spelling in one place is the only way those cannot drift apart.
/// </remarks>
public static class ExitCodeNames
{
    /// <summary>The contract name of <paramref name="code"/>, upper case with underscores between words.</summary>
    public static string Contract(ExitCode code)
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
