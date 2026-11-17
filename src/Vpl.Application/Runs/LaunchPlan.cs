using Vpl.Core;
using Vpl.Core.Runs;

namespace Vpl.Application.Runs;

/// <summary>A profile that may be started, or the code to end the run with.</summary>
internal readonly record struct LaunchPlan(LaunchProfile? Profile, ExitCode? Stop);
