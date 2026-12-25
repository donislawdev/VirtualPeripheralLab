using System.Runtime.Versioning;
using Vpl.Adapters.Iscsi;
using Vpl.Application.Devices;

namespace Vpl.Cli.Commands;

/// <summary>The one place the command line makes a device executor.</summary>
/// <remarks>
/// 🔴 ONE COMPOSITION POINT FOR BOTH COMMANDS THAT CREATE A DEVICE. The use cases decide WHEN
/// an executor exists - after consent and every refusal, never before (ADR-33) - and this
/// decides WHICH. InterruptionWiringTests holds it to a single construction, so a third command
/// creating devices goes through here or reddens that guard.
///
/// Windows only, like the executor it makes.
/// </remarks>
internal static class DeviceExecutors
{
    [SupportedOSPlatform("windows")]
    public static ExecutorHandle Create()
    {
#pragma warning disable CA2000 // the handle owns it, and the use case disposes the handle
        var executor = new IscsiDeviceExecutor();
#pragma warning restore CA2000
        return new ExecutorHandle(executor, executor, executor, executor.ByHand, executor);
    }
}
