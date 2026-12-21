namespace Vpl.Tests;

/// <summary>How long a test may spend matching one regular expression before it gives up.</summary>
/// <remarks>
/// These patterns run over our own files, so nothing hostile reaches them. The limit is here so a
/// mistake in a pattern reddens the run instead of hanging it, because a run that never ends
/// reports nothing at all. Generous on purpose: the job is to stop a hang, not to time anything.
///
/// One file linked into every test project that matches text, so the number is written once.
/// </remarks>
internal static class RegexLimit
{
    /// <summary>The limit as an attribute can take it, for a generated expression.</summary>
    internal const int Milliseconds = 5000;

    /// <summary>The same limit, for an expression built while the test runs.</summary>
    internal static readonly TimeSpan Time = TimeSpan.FromMilliseconds(Milliseconds);
}
