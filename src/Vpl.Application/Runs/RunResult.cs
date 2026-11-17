using Vpl.Core;
using Vpl.Core.Runs;

namespace Vpl.Application.Runs;

/// <summary>How a scenario run ended: the code, and the report when the run owes one.</summary>
/// <remarks>
/// 🔴 A NULL REPORT IS A DECISION, NOT A GAP. A run refused before it could describe itself -
/// assertions that name no rule, a device block that cannot be read - ends with a code and the
/// sentences that explain it, and nothing on the data channel. Every run that got as far as
/// asking for a launch owes a report, including one whose launch was refused: the scenario was
/// read and the timeline was reported, and leaving the data channel empty would make the only
/// artifact a pipeline keeps say nothing about a run that did happen (inviolable rule 1).
/// </remarks>
public sealed record RunResult(ExitCode Code, RunReport? Report);
