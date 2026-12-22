using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Core.Tests.Observation;

/// <summary>Kernel events written by hand, in the shape the adapter delivers them.</summary>
internal static class RecordedEvents
{
    public const int Host = 900;

    private const uint Success = 0;

    public static MonitorSessionFacts Listened { get; } =
        new(new RunInstant(1), new RunInstant(10_000), EventsLost: 0, BuffersLost: 0, Reasons: []);

    public static MonitorConclusion Ran(int processId, long requested = 100, long ended = 5_000) =>
        new(new LaunchedProcess(processId, new RunInstant(requested), new RunInstant(ended)),
            EvidenceClosedAt: new RunInstant(6_000), ReleasedAt: new RunInstant(7_000));

    public static ProcessStart Start(long at, int id, long number, int parent, long parentNumber, string image = "app.exe") =>
        new(new RunInstant(at), id, number, parent, parentNumber, image);

    public static ProcessEnd End(long at, int id, long number, int code = 0) => new(new RunInstant(at), id, number, code);

    public static IoEvent On(
        long at, int id, IoOperation operation, string path, long bytes = 0, uint status = Success, IoRoute route = IoRoute.Cached) =>
        new(new RunInstant(at), id, operation, path, bytes, status, route);

    public static IoEvent Elsewhere(
        long at, int id, IoOperation operation, long bytes = 0, uint status = Success, IoRoute route = IoRoute.Cached) =>
        new(new RunInstant(at), id, operation, null, bytes, status, route);

    /// <summary>The host's application, numbered 11, with id 1000.</summary>
    public static MonitorEvidenceBuilder WithApplication(out MonitorConclusion run)
    {
        var builder = new MonitorEvidenceBuilder(Host);
        builder.Started(Start(200, 1000, 11, Host, 1));
        run = Ran(1000);
        return builder;
    }
}
