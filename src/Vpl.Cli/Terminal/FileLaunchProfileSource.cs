using Vpl.Adapters.Storage;
using Vpl.Application.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Cli.Terminal;

/// <summary>The launch profile at the path the person typed after --launch-profile.</summary>
/// <remarks>
/// 🔴 ONLY BECAUSE THE PERSON NAMED IT (ADR-31). Nothing looks beside the scenario: then
/// unpacking somebody's download would be enough to hand them execution.
/// </remarks>
internal sealed class FileLaunchProfileSource(string path) : ILaunchProfileSource
{
    public string Location { get; } = path;

    public ScenarioLoadResult Load() => LaunchProfileFile.Load(Location);
}
