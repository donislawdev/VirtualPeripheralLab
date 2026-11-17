using Vpl.Application.Tests.Fakes;
using Xunit;
using Xunit.Sdk;

namespace Vpl.Application.Tests;

/// <summary>
/// 🔴 THE CANARIES: the checks the use case tests rest on, run on a planted defect and required to fail.
/// </summary>
/// <remarks>
/// Most assertions in this suite are an order read off one shared log. A RequireInOrder that
/// passed anything would turn every one of them green while measuring nothing, so it is run here
/// on the three shapes of a wrong log - out of order, missing, twice - and has to throw on each.
/// This is the project's default proof that a test can fail (owner's rule: a canary in the test,
/// a permanent mutation entry only where a canary cannot be written).
/// </remarks>
public sealed class OrderCanaryTests
{
    private static EventLog LogOf(params string[] events)
    {
        var log = new EventLog();

        foreach (string what in events)
        {
            log.Add(what);
        }

        return log;
    }

    [Fact]
    public void TheOrderCheckPassesOnTheRightOrder() =>
        LogOf("executor:create", "app:start", "executor:release").RequireInOrder("executor:create", "app:start", "executor:release");

    [Fact]
    public void TheOrderCheckFailsWhenTheReleaseComesBeforeTheApplicationEnds() =>
        Assert.ThrowsAny<XunitException>(() =>
            LogOf("executor:create", "executor:release", "app:start").RequireInOrder("executor:create", "app:start", "executor:release"));

    [Fact]
    public void TheOrderCheckFailsWhenTheReleaseNeverHappened() =>
        Assert.ThrowsAny<XunitException>(() =>
            LogOf("executor:create", "app:start").RequireInOrder("executor:create", "app:start", "executor:release"));

    [Fact]
    public void TheOrderCheckFailsWhenTheReleaseHappenedTwice() =>
        Assert.ThrowsAny<XunitException>(() =>
            LogOf("executor:create", "app:start", "executor:release", "executor:release").RequireInOrder("executor:create", "app:start", "executor:release"));
}
