using Vpl.Application.Consent;
using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A consent prompt with a scripted person behind it, or nobody.</summary>
internal sealed class ScriptedConsentPrompt(EventLog log, bool somebodyIsThere, bool answersYes) : IConsentPrompt
{
    public bool CanAskAPerson => somebodyIsThere;

    public void ShowTheCommand(LaunchProfile profile) => log.Add("prompt:show");

    public bool Ask()
    {
        log.Add("prompt:ask");
        return answersYes;
    }
}
