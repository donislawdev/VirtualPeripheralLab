using Vpl.Core.Scenarios;

namespace Vpl.Application.Runs;

/// <summary>Where the launch profile the person named comes from.</summary>
/// <remarks>
/// A port rather than a path, so the use case reads it at the moment its order requires -
/// after the scenario's own refusals and before the device section - without knowing about
/// files. ⚠️ ONLY EVER THE PROFILE THE PERSON NAMED (ADR-31): no source looks beside the
/// scenario, because then unpacking somebody's download would be enough to hand them execution.
/// </remarks>
public interface ILaunchProfileSource
{
    /// <summary>How the person named it, for the sentences that refuse it.</summary>
    string Location { get; }

    /// <summary>Reads it through the same intake as a scenario (ADR-30).</summary>
    ScenarioLoadResult Load();
}
