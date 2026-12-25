using Vpl.Adapters.Iscsi;
using Vpl.Application.Devices;

namespace Vpl.Gui;

/// <summary>The one place the interface makes a device executor.</summary>
/// <remarks>
/// 🔴 ONE CONSTRUCTION FOR BOTH SCREENS THAT CREATE A DEVICE, the same rule the command line
/// keeps in its own DeviceExecutors. The run screen hands the use case a factory, because the
/// use case decides WHEN an executor exists - after consent and every refusal, never before
/// (ADR-33). The create screen holds one executor for the life of its window and reads what it
/// measured, so it asks for the concrete type. InterruptionWiringTests holds the interface to a
/// single construction, so a third screen creating devices goes through here or reddens that
/// guard.
/// </remarks>
internal static class DeviceExecutors
{
    /// <summary>A new executor, for a screen that holds it and reads it.</summary>
    public static IscsiDeviceExecutor NewExecutor() => new IscsiDeviceExecutor();

    /// <summary>A new executor in the shape a use case asks for, disposed by that use case.</summary>
    public static ExecutorHandle Create()
    {
#pragma warning disable CA2000 // the handle owns it, and the use case disposes the handle
        IscsiDeviceExecutor executor = NewExecutor();
#pragma warning restore CA2000
        return new ExecutorHandle(executor, executor, executor, executor.ByHand, executor);
    }
}
