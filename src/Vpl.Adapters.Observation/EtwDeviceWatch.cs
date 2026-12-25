using System.Runtime.Versioning;
using Vpl.Core.Observation;

namespace Vpl.Adapters.Observation;

/// <summary>Tells a manual session who uses its device, from the same kernel session a run gets its evidence from - ADR-78.</summary>
[SupportedOSPlatform("windows")]
internal sealed class EtwDeviceWatch : IDeviceWatch
{
    private readonly Lock gate = new();
    private readonly DeviceUse use;
    private readonly KernelFileJoin join;
    private readonly KernelSession kernel;

    /// <summary>Starts listening. Never throws: what went wrong is what <see cref="Read"/> answers.</summary>
    /// <param name="name">What Windows calls the kernel session.</param>
    /// <param name="volumeDeviceName">The kernel's name of our volume, or null.</param>
    /// <param name="nameOf">What a running program is called, or nothing when nobody can say.</param>
    public EtwDeviceWatch(string name, string? volumeDeviceName, Func<int, string?> nameOf)
    {
        use = new DeviceUse(Environment.ProcessId, id => nameOf(id) is { Length: > 0 } known ? known : null);
        join = new KernelFileJoin(volumeDeviceName, use);
        kernel = KernelSession.Begin(name, join);
    }

    /// <inheritdoc/>
    public void Follow(string? volumeDeviceName) => join.Follow(volumeDeviceName);

    /// <inheritdoc/>
    public DeviceUseReading Read()
    {
        lock (gate)
        {
            // What was seen before Windows stopped telling is still true, so it stays with the warning beside it.
            return kernel.IsListening
                ? use.Read(kernel.MissedSome())
                : use.Read(missedSome: true) with { IsWatching = false, Problem = kernel.Problem };
        }
    }

    /// <inheritdoc/>
    public void CatchUp()
    {
        lock (gate)
        {
            kernel.CatchUp();
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string>? FilesThatShouldBeThere()
    {
        lock (gate)
        {
            return kernel.IsListening && !kernel.MissedSome() ? use.FilesThatShouldBeThere() : null;
        }
    }

    /// <inheritdoc/>
    public void Forget(IReadOnlyCollection<string> gone) => use.Forget(gone);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (gate)
        {
            kernel.Abandon();
        }
    }
}
