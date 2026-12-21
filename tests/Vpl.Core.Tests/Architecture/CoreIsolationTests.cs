using System.Reflection;
using Xunit;

namespace Vpl.Core.Tests.Architecture;

/// <summary>
/// Holds the layering rule that erodes most easily: the core does not know the
/// interface exists.
/// </summary>
/// <remarks>
/// This rule erodes one reasonable looking exception at a time, and every single
/// one of them looks defensible on the day it is made. That is exactly why it is
/// kept by a test rather than by good intentions.
///
/// What this test sees and what it does not. It reads the assemblies the core
/// ACTUALLY uses, which is what the compiler recorded, not what the project file
/// declares. A reference that is declared and never used does not appear here -
/// and that is the more useful reading, because an unused reference cannot break
/// the layering while a used one already has.
///
/// The consequence is worth stating plainly: adding a project reference to the
/// core will not turn this test red on its own. Writing a single line that uses it
/// will. The mutation that proves the test works is therefore a line of code, not
/// a line of project file.
/// </remarks>
public sealed class CoreIsolationTests
{
    private static readonly Assembly Core = typeof(ExitCode).Assembly;

    /// <summary>
    /// Anything that would mean the core learned about a layer above it, or about
    /// the outside world at all.
    /// </summary>
    private static readonly string[] ForbiddenPrefixes =
    [
        // Layers above the core.
        "Vpl.Cli",
        "Vpl.Gui",
        "Vpl.Adapters",

        // The interface toolkit. A core that touches this stops working wherever
        // there is no desktop, which is half of every continuous integration setup.
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Windows",
        "System.Xaml",
        "Wpf.Ui",

        // Third party libraries in general. The architecture puts them on the far
        // side of a port, so their names have no business in here.
        "YamlDotNet",
        "ISCSI",
        "DiskAccessLibrary",
    ];

    /// <summary>
    /// The floor under the three assertions below.
    /// </summary>
    /// <remarks>
    /// Every one of them ends in Assert.Empty, and an empty set has no violations in it - so a
    /// scan that found NOTHING passes all three and looks exactly like a clean core. Added
    /// 2026-08-21 after the same hole was measured in two of the project's document guards: one
    /// reported "WSZYSTKIE TRAFIAJA" having read zero files, the other reported the bridge to
    /// the specification as CHECKED with an empty register in front of it.
    ///
    /// The numbers are floors rather than exact counts on purpose. An exact count would have to
    /// be edited every time the core grows a type, and a number edited that often stops being
    /// read - which is the same reason the reference counts are called information rather than
    /// expectation everywhere else in this project.
    /// </remarks>
    [Fact]
    public void TheGuardIsLookingAtSomethingRealBeforeItFindsNothingWrong()
    {
        Assert.NotEmpty(Core.GetReferencedAssemblies());

        Type[] published = Core.GetTypes().Where(type => type.IsPublic).ToArray();
        Assert.NotEmpty(published);

        MethodInfo[] surface = published
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(method => method.DeclaringType?.Assembly == Core)
            .ToArray();
        Assert.NotEmpty(surface);
    }

    [Fact]
    public void Core_DoesNotUseAnyLayerAboveIt()
    {
        string[] used = Core.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToArray();

        string[] violations = used
            .Where(name => ForbiddenPrefixes.Any(
                forbidden => name.StartsWith(forbidden, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_UsesNothingBeyondTheRuntimeItself()
    {
        // Stated as its own assertion rather than folded into the list above. The
        // architecture says the core has no external dependencies at all, and a rule
        // phrased as "nothing except the runtime" survives somebody adding a library
        // nobody thought to put on a forbidden list.
        string[] outsiders = Core.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name =>
                !name.StartsWith("System", StringComparison.Ordinal) &&
                !name.Equals("netstandard", StringComparison.Ordinal) &&
                !name.Equals("mscorlib", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(outsiders);
    }

    [Fact]
    public void Core_DoesNotReachTheFileSystemOrTheClock()
    {
        // The core is pure: no input, no output, no time, no global randomness. A
        // type that mentions any of these in its public shape has already left the
        // layer it belongs to. What a method does INSIDE does not show here, and
        // CorePurityGuards in the structure suite reads that from the built file.
        string[] leaks = Core.GetTypes()
            .Where(type => type.IsPublic)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Where(method => method.DeclaringType?.Assembly == Core)
            .SelectMany(method => method.GetParameters()
                .Select(parameter => parameter.ParameterType)
                .Append(method.ReturnType))
            .Select(type => type.FullName ?? string.Empty)
            .Where(name =>
                name.StartsWith("System.IO.", StringComparison.Ordinal) ||
                name.Equals("System.DateTime", StringComparison.Ordinal) ||
                name.Equals("System.Random", StringComparison.Ordinal))
            .Distinct()
            .ToArray();

        Assert.Empty(leaks);
    }
}
