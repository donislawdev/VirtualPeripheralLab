using Vpl.Application.Sessions;
using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A person at a manual session: lines they type, and what happens while they type nothing.</summary>
internal sealed class ScriptedInbox(DeviceProperties device) : ISessionInbox
{
    private readonly Queue<Func<SessionCommand?>> turns = [];

    /// <inheritdoc/>
    public bool IsOver => turns.Count == 0;

    /// <summary>The person types a line, read the way both surfaces read one.</summary>
    public ScriptedInbox Types(string line) => Turn(() => SessionCommand.Parse(line, device));

    /// <summary>Nobody types anything, and this happens in the meantime.</summary>
    public ScriptedInbox Meanwhile(Action happens) => Turn(() =>
    {
        happens();
        return null;
    });

    /// <inheritdoc/>
    public SessionCommand? Next(TimeSpan patience, CancellationToken stop) =>
        turns.TryDequeue(out Func<SessionCommand?>? turn) ? turn() : null;

    private ScriptedInbox Turn(Func<SessionCommand?> turn)
    {
        turns.Enqueue(turn);
        return this;
    }
}
