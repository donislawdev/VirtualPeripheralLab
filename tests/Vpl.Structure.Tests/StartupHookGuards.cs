using System.Text.Json;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Neither program runs code named in the DOTNET_STARTUP_HOOKS variable before its own.
/// </summary>
/// <remarks>
/// Creating a device needs administrator rights, and a program started as administrator gets the
/// variables of the account that started it. With hooks on, a planted assembly ran before the
/// first line of the command line program (measured 2026-12-21).
///
/// This reads the settings file the runtime reads, beside each built program. That the runtime
/// honours it is asked of the running command line program in StartupHookTests. A published
/// program is one file with the same settings inside, and is not read here.
///
/// NOT CLOSED BY THIS: a profiler is loaded from variables too (CORECLR_ENABLE_PROFILING), and
/// the runtime has no setting that refuses one.
/// </remarks>
public sealed class StartupHookGuards
{
    private const string Switch = "System.StartupHookProvider.IsSupported";

    [Theory]
    [InlineData("Vpl.Cli")]
    [InlineData("Vpl.Gui")]
    public void TheProgramsAreBuiltWithStartupHooksOff(string project)
    {
        string settings = Path.ChangeExtension(ProjectGraph.BuiltPath(project), ".runtimeconfig.json");

        Assert.Equal("False", ReadSwitch(File.ReadAllText(settings)));

        // The .NET 11 SDK writes this one beside a Debug build, and the runtime prefers it.
        Assert.False(File.Exists(Path.ChangeExtension(settings, ".dev.json")), $"{project} has a second settings file, which the runtime reads over the first.");
    }

    [Theory]
    [InlineData("{\"runtimeOptions\":{\"configProperties\":{\"System.StartupHookProvider.IsSupported\":true}}}", "True")]
    [InlineData("{\"runtimeOptions\":{\"configProperties\":{}}}", "not set")]
    [InlineData("{\"runtimeOptions\":{}}", "not set")]
    public void ASwitchLeftOnOrLeftOutIsSeen(string settings, string expected) => Assert.Equal(expected, ReadSwitch(settings));

    private static string ReadSwitch(string settings)
    {
        using JsonDocument document = JsonDocument.Parse(settings);
        return document.RootElement.GetProperty("runtimeOptions").TryGetProperty("configProperties", out JsonElement properties)
            && properties.TryGetProperty(Switch, out JsonElement value)
                ? value.ToString()
                : "not set";
    }
}
