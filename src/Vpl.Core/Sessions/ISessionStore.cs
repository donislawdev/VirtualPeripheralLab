namespace Vpl.Core.Sessions;

/// <summary>Where the scenario of a manual session is written.</summary>
/// <remarks>
/// Behind a port because the two surfaces answer one question differently. The window asks a person before it
/// replaces a file, and the command has nobody to ask, so it never replaces one.
/// </remarks>
public interface ISessionStore
{
    /// <summary>Writes the scenario, whole or not at all.</summary>
    /// <param name="path">The file a person named.</param>
    /// <param name="scenario">The scenario.</param>
    SaveOutcome Save(string path, string scenario);
}

/// <summary>Whether the scenario was written.</summary>
/// <param name="Saved">Whether it was.</param>
/// <param name="Detail">Where it is, as a full path, or what the system said against it.</param>
public sealed record SaveOutcome(bool Saved, string Detail);
