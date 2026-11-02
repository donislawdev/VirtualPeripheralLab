using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Holds the code a refused arming carries, which `run` now ends with (B04).
/// </summary>
/// <remarks>
/// 🔴 UNTIL W15 NOBODY READ THIS NUMBER, AND IT WAS THE WRONG ONE. It said 11 - nothing
/// could be judged - for a fault that exists and could not be carried out here, which
/// format section 12a gives 12 and the create command answered with 12 all along. Now the
/// run stops on it before the application starts, so it is a promise and needs a test.
/// </remarks>
public sealed class InjectOutcomeTests
{
    [Fact]
    public void AFaultThatCannotBeArmedEndsTheRunAsNotInjected()
    {
        InjectOutcome outcome = InjectOutcome.NotSupported("error.any.armingRefusal");

        Assert.False(outcome.Armed);
        Assert.Equal(Vpl.Core.ExitCode.FaultNotInjected, outcome.ExitCode);
    }

    /// <summary>The control: an armed fault carries no stop at all.</summary>
    [Fact]
    public void AnArmedFaultCarriesNoStop()
    {
        InjectOutcome outcome = InjectOutcome.Success();

        Assert.True(outcome.Armed);
        Assert.Equal(Vpl.Core.ExitCode.Ok, outcome.ExitCode);
    }
}
