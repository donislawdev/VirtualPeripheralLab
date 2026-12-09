using Vpl.Application.Consent;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Runs;

/// <summary>
/// Reads the launch profile the person named, shows it, and settles whether it may run.
/// </summary>
/// <remarks>
/// 🔴 THREE STEPS IN ONE PLACE AND THE ORDER IS THE POINT: show the command in three forms,
/// settle consent, only then start. ADR-30 fixed that ordering for the same reason K7 puts
/// masking before the generator it protects, and keeping the three in one place is what stops
/// a fourth way of starting something appearing beside them later. Since A4a that one place
/// serves every surface: a prompt only shows and asks (architecture 1d, 4f).
///
/// ⚠️ THE PROFILE IS ONLY EVER READ BECAUSE THE PERSON NAMED IT (ADR-31). Nothing here looks
/// beside the scenario, and nothing reads consent out of the profile.
///
/// The profile goes through the same intake as a scenario. It is a local file and the trust
/// model is one person's own machine, but ADR-30 settled that local is not trusted: this tool
/// runs elevated, and any unprivileged process can write a file.
///
/// 🔴 IT STOPS AT CONSENT AND STARTS NOTHING, and the split is the reason a refusal costs
/// nothing. Everything expensive and everything that touches the machine - creating a device,
/// opening an iSCSI session, arming a fault - happens after this returns, so a person who says
/// no leaves a machine in the state they found it.
///
/// 🔴 READING IS SEPARATE FROM SHOWING - OBS-118. Between the two the run reads the device
/// section and asks whether another run holds a device on this machine, so a person is not shown
/// a command for a scenario with no usable device, or on a machine where nothing would start.
/// </remarks>
internal sealed class LaunchPreparation(INarrator narrator, IConsentPrompt consent)
{
    /// <summary>Reads the profile and refuses what cannot be shown truthfully. Shows nothing.</summary>
    public LaunchPlan Read(ILaunchProfileSource source)
    {
        ScenarioLoadResult loaded = source.Load();

        if (loaded.Document is not { } document)
        {
            // One sentence naming the file, rather than the scenario wording. A message
            // saying "scenario file not found" about a launch profile sends the reader
            // to the wrong file, and they would go.
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchProfileNotUsable, source.Location));
            return new LaunchPlan(null, loaded.Failure == ScenarioLoadFailure.Refused
                ? ExitCode.InputRefused
                : ExitCode.Config);
        }

        // 🔴 ASKED BEFORE THE PROFILE IS READ - ADR-60. Read, a field of the wrong node kind is
        // simply absent, and the command shown for consent would be one the file does not
        // describe: no working directory, no arguments, an argument missing from the middle.
        // The field name comes from this tool's own list, so it is safe to print as it is.
        if (LaunchProfileReading.FieldOfTheWrongNodeKind(document) is { } wrongKind)
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.LaunchProfileFieldOfTheWrongNodeKind, source.Location, wrongKind));
            return new LaunchPlan(null, ExitCode.Config);
        }

        LaunchProfile profile = LaunchProfileReading.From(document);

        if (!profile.CanStartAnything)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchProfileIncomplete, source.Location));
            return new LaunchPlan(null, ExitCode.Config);
        }

        // 🔴 ADR-61, AND BEFORE THE COMMAND IS SHOWN. A screen showing "app.exe" asks a person
        // to approve a file that Windows has not chosen yet, so there is nothing true to show.
        if (profile.NotWrittenInFull.Count > 0)
        {
            NotWrittenInFull(source.Location, profile);
            return new LaunchPlan(null, ExitCode.Config);
        }

        return new LaunchPlan(profile, null);
    }

    /// <summary>Shows the command a read profile would start and settles whether it may run.</summary>
    public LaunchPlan Settle(LaunchProfile profile, bool consentGivenInAdvance)
    {
        ArgumentNullException.ThrowIfNull(profile);

        consent.ShowTheCommand(profile);

        return Agreed(consentGivenInAdvance)
            ? new LaunchPlan(profile, null)
            : new LaunchPlan(null, ExitCode.LaunchRefused);
    }

    /// <summary>Names every profile field that ADR-61 refuses, with the value it holds.</summary>
    /// <remarks>
    /// The value is quoted from a file, so it goes out in its safe form, and a value carrying
    /// hidden characters is spelled out on a line of its own - the S03 treatment.
    ///
    /// The switch throws rather than falling through: a field added to the check and given
    /// no sentence here would otherwise be refused without saying why.
    /// </remarks>
    private void NotWrittenInFull(string location, LaunchProfile profile)
    {
        foreach (string field in profile.NotWrittenInFull)
        {
            (string key, string? value) = field switch
            {
                ProfileFields.Executable => (ApplicationMessageKeys.LaunchProfileProgramNotInFull, profile.Executable),
                ProfileFields.WorkingDirectory =>
                    (ApplicationMessageKeys.LaunchProfileWorkingDirectoryNotInFull, profile.WorkingDirectory),
                ProfileFields.MountPath =>
                    (ApplicationMessageKeys.LaunchProfileMountPathNotAFolder, profile.MountPath),
                _ => throw new InvalidOperationException(
                    "A launch profile field was refused with no sentence to explain it: " + field),
            };

            narrator.Say(NarratorLine.Of(key, location, VerbatimDisplay.Of(value).Source));

            if (VerbatimDisplay.LooksHostile(value))
            {
                narrator.Say(NarratorLine.Of(
                    ApplicationMessageKeys.ScenarioValueLooksHostile, field, VerbatimDisplay.Of(value).Revealed));
            }
        }
    }

    /// <summary>Whether this run may start the program it has just shown.</summary>
    /// <remarks>
    /// The DECISION is in the core and tested there. What the prompt does is the only part
    /// that belongs to a surface: putting the question to somebody and reading the answer.
    ///
    /// 🔴 THE SWITCH THROWS RATHER THAN FALLING THROUGH. A decision added later and given
    /// no branch would otherwise take the quietest possible route - the default - and the
    /// default here would be either starting a program nobody agreed to or refusing one
    /// somebody did. Both are worse than a crash.
    /// </remarks>
    private bool Agreed(bool consentGivenInAdvance)
    {
        LaunchConsent.Decision decision = LaunchConsent.For(
            profileGiven: true,
            canAskAPerson: consent.CanAskAPerson,
            consentGivenInAdvance);

        switch (decision)
        {
            case LaunchConsent.Decision.AlreadyConsented:
                return true;

            case LaunchConsent.Decision.AskThePerson:
                if (consent.Ask())
                {
                    return true;
                }

                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchDeclined));
                return false;

            case LaunchConsent.Decision.Refused:
                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchRefusedNobodyToAsk));
                return false;

            case LaunchConsent.Decision.NothingToLaunch:
            default:
                throw new InvalidOperationException(
                    $"No branch for launch decision {decision} at the point where a "
                    + "profile has already been read.");
        }
    }
}
