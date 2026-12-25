using Vpl.Core.Devices;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Core.Tests.Sessions;

/// <summary>What a person gets who asks for a device and says nothing else about it.</summary>
public sealed class SessionDeviceTests
{
    [Fact]
    public void TheUsualDeviceCanBeCreatedAndAProgramCanFindIt()
    {
        Assert.Empty(SessionDevice.Usual.MissingForCreation);
        Assert.Equal(VolumeReach.ByPath, SessionDevice.Usual.VolumeReach);
        Assert.Null(SessionDevice.Usual.DeclaredSizeBytes);
    }

    /// <summary>The list people choose from holds every fault there is, each once.</summary>
    [Fact]
    public void EveryFaultIsInTheList()
    {
        FaultKind[] named = [.. FaultNames.All.Select(name => FaultNames.TryResolve(name, out FaultKind kind) ? kind : FaultKind.None)];

        Assert.Equal(Enum.GetValues<FaultKind>().Where(kind => kind != FaultKind.None).Order(), named.Order());
    }
}
