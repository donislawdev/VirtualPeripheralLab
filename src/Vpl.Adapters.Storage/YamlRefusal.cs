using YamlDotNet.Core;

namespace Vpl.Adapters.Storage;

/// <summary>Which exceptions out of the YAML library mean that the text is broken.</summary>
/// <remarks>
/// The library has an exception of its own for broken text and does not always use it. Measured
/// 2026-12-22 on YamlDotNet 18.1.2, on four million damaged scenarios: an unclosed list with a
/// colon inside is an InvalidOperationException, and a tag with nothing in it, or an alias to
/// something without a name, is an ArgumentException. A person meeting any of them has a file to
/// repair, not a fault of this program to report.
///
/// Asked only around calls into the library, never around code of ours, so a mistake here is not
/// taken for a mistake in the file. The weekly search in tests/Vpl.Fuzz.Tests is what finds the
/// next kind, if there is one.
/// </remarks>
internal static class YamlRefusal
{
    public static bool IsAboutTheText(Exception refused) =>
        refused is YamlException or InvalidOperationException or ArgumentException;
}
