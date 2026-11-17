namespace Vpl.Application.Runs;

/// <summary>A launch the person asked for: the profile they named and whether they agreed in advance.</summary>
/// <remarks>
/// Consent given in advance comes from the person's own command (--allow-launch on the command
/// line), never from a file - ADR-31. A profile that could carry its own permission would be
/// consenting on behalf of the person it was downloaded by.
///
/// Not LaunchRequest, which is the launch adapter's name for what it hands to the system - the
/// program and its arguments, after consent. This is the person's request, before it.
/// </remarks>
public sealed record RequestedLaunch(ILaunchProfileSource Profile, bool ConsentGivenInAdvance);
