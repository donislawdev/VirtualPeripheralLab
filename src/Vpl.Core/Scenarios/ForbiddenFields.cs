namespace Vpl.Core.Scenarios;

/// <summary>
/// Field names a scenario is never allowed to carry.
/// </summary>
/// <remarks>
/// A scenario describes only what to break. How to start the application under
/// test lives in a separate local artifact that belongs to the user and never
/// travels. A scenario downloaded from the internet cannot start anything, because
/// there is nowhere in it to put that.
///
/// Two independent reasons land on the same line. Portability: the same scenario
/// has to work against any application. Security: the tool executes nothing.
///
/// A name on this list is NOT an unknown field. Unknown fields are ignored on
/// purpose, because a consumer that refuses the first field it has not seen breaks
/// every future extension of the format. A name on this list is a KNOWN and
/// REFUSED field, and it is checked before the ignore rule is applied. Getting
/// that order wrong is the whole failure mode this guard exists to prevent - a
/// loader that simply skips what it does not recognize swallows a command field
/// in silence.
/// </remarks>
public static class ForbiddenFields
{
    /// <summary>
    /// The named list. Comparison ignores case on purpose: here a looser match
    /// means MORE refusals, which is the safe direction. That is the opposite of
    /// the device identity comparison, where a looser match would widen what the
    /// tool is willing to touch.
    /// </summary>
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        // Named explicitly by the format document.
        "command",
        "exec",
        "run",
        "binary",

        // Equivalents. The format document says "or anything equivalent", and this
        // is where that sentence turns into code.
        "cmd",
        "shell",
        "script",
        "launch",
        "program",
        "executable",
        "entrypoint",
        "startCommand",
        "workingDirectory",
        "arguments",
        "args",
    };

    /// <summary>True when a scenario carrying this field name must be refused.</summary>
    public static bool Contains(string fieldName) =>
        !string.IsNullOrWhiteSpace(fieldName) && Names.Contains(fieldName.Trim());

    /// <summary>
    /// The list cannot be complete, and pretending otherwise would be the more
    /// dangerous mistake.
    /// </summary>
    /// <remarks>
    /// Somebody can always invent a name nobody listed. This list is therefore a
    /// loud early warning and defence in depth, NOT the primary defence.
    ///
    /// The primary defence is structural: there is no code path in this product
    /// that executes anything read from a scenario. A field carrying a command
    /// would be inert even if it slipped past this list. If a code path that
    /// executes anything is ever added, this comment is the one that stopped being
    /// true, and the list stops being sufficient.
    /// </remarks>
    public static IReadOnlyCollection<string> KnownNames => Names;
}
