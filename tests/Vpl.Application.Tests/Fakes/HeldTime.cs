namespace Vpl.Application.Tests.Fakes;

/// <summary>A clock that stands still until a test moves it.</summary>
internal sealed class HeldTime : TimeProvider
{
    private long ticks = 1;

    /// <inheritdoc/>
    public override long TimestampFrequency => 1000;

    /// <inheritdoc/>
    public override long GetTimestamp() => ticks;

    /// <summary>Lets this much time pass.</summary>
    public void Pass(double seconds) => ticks += (long)(seconds * TimestampFrequency);
}
