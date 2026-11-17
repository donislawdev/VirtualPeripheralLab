using Vpl.Application.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A launch profile source that hands back one prepared result and notes when it was read.</summary>
internal sealed class FixedProfileSource(EventLog log, ScenarioLoadResult result) : ILaunchProfileSource
{
    public string Location => "C:\\profiles\\app.yaml";

    public ScenarioLoadResult Load()
    {
        log.Add("profile:load");
        return result;
    }

    /// <summary>A profile that starts a program named in full, with one argument.</summary>
    public static ScenarioLoadResult Valid() =>
        ScenarioLoadResult.Loaded(new DocumentMap(
        [
            new DocumentField("executable", new DocumentScalar("C:\\Tools\\app.exe")),
            new DocumentField("arguments", DocumentSequence.Of(new DocumentScalar("--go"))),
        ]));
}
