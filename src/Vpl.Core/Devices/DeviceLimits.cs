namespace Vpl.Core.Devices;

/// <summary>What a device can be asked to be, and what it can never be.</summary>
/// <remarks>
/// 🔴 ONE LIMIT, DERIVED RATHER THAN CHOSEN - ADR-35. The number is not a product
/// policy and must never be replaced by a literal: it is the largest device this
/// implementation is able to back at all.
///
/// WHY THE CORE CARRIES A LIMIT THAT COMES FROM AN ADAPTER, said out loud because it
/// is a compromise rather than a clean line. The executor backs a device with a SINGLE
/// array held in memory, so the ceiling is the runtime's largest array. The core is the
/// only place that reads a scenario, and reading is where a value that can never work
/// has to be refused - before a service is started and a session exists to clean up.
/// Putting the number behind the port instead would mean needing an executor in order
/// to read a file, which the preview must be able to do without one.
///
/// MEASURED 2026-09-03 on .NET 10, probe in a temporary directory:
///   Array.MaxLength           = 2 147 483 591  allocates
///   Array.MaxLength + 1                        OutOfMemoryException
///   2 GiB and long.MaxValue                    OverflowException
/// Two different exceptions, neither of which says anything to the person holding the
/// scenario file.
///
/// ⚠️ A VALUE WITHIN THIS LIMIT IS NOT A PROMISE. The device lives in memory, so an
/// allocation can still fail on a machine that has less. That failure is reported by
/// the executor as a named refusal. This limit answers only the other question: which
/// values can never work anywhere, which is the only half that may be judged while
/// reading a file, because judging the other half would make accepting a scenario
/// depend on the machine reading it (D24, and ADR-23 for the same reason).
/// </remarks>
public static class DeviceLimits
{
    /// <summary>The largest device this implementation can put behind a scenario.</summary>
    public static long LargestBackableDeviceBytes => Array.MaxLength;
}
