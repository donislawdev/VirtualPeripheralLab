using Vpl.Core.Sessions;

namespace Vpl.Application.Tests.Fakes;

/// <summary>Keeps what a session saves, or refuses to.</summary>
internal sealed class ScriptedStore : ISessionStore
{
    /// <summary>What was saved last.</summary>
    public string Scenario { get; private set; } = string.Empty;

    /// <summary>What the system says against the file, when it is to be refused.</summary>
    public string? RefuseWith { get; set; }

    /// <inheritdoc/>
    public SaveOutcome Save(string path, string scenario)
    {
        if (RefuseWith is { } problem)
        {
            return new SaveOutcome(false, problem);
        }

        Scenario = scenario;
        return new SaveOutcome(true, path);
    }
}
