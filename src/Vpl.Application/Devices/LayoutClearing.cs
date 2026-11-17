using Vpl.Core.Devices;

namespace Vpl.Application.Devices;

/// <summary>Writes zeroes over the ranges a fresh device has to have cleared.</summary>
/// <remarks>
/// Through whatever executor it is given, which for both use cases is the guarded one: our own
/// bytes go the same way as everybody else's, so inviolable rule 17 covers the one write that
/// would otherwise be invisible to it.
/// </remarks>
internal static class LayoutClearing
{
    public static WriteOutcome ClearLayout(
        IDeviceExecutor executor, DeviceId device, DeviceProperties properties)
    {
        WriteOutcome outcome = WriteOutcome.Success();

        foreach ((long offset, long length) in DeviceLayout.RangesToClearAfterPartitioning(properties.SizeBytes!.Value, properties.WillCarryAFileSystem))
        {
            outcome = executor.Write(device, offset, new byte[length]);

            if (!outcome.Succeeded)
            {
                return outcome;
            }
        }

        return outcome;
    }
}
