using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Storage;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Cli;

/// <summary>
/// The walking skeleton: a complete path from a scenario file to an exit code.
/// </summary>
/// <remarks>
/// Not a layer but a whole path. Every element that is not built yet returns an
/// official "I do not know" using the same vocabulary the finished product will use
/// for real uncertainty, rather than a placeholder that quietly looks like success.
///
/// Because of that the system never passes through a period in which it appears
/// ready while pretending to have checked something.
///
/// Channels are separated and that separation is contract. Machine readable data
/// goes to standard output, everything a person reads goes to standard error, so a
/// pipeline can consume one without the other. Help is the one deliberate exception
/// and not a hole in the rule: it is the requested result of a successful run, so it
/// is data on standard output rather than a note about a run that went wrong.
/// </remarks>
internal static class Program
{
    private static int Main(string[] args)
    {
        // Checked before anything else. Asking for help is a success, so it must not
        // fall through into the branch that reports a badly written invocation.
        if (IsHelpRequest(args))
        {
            Help.WriteTo(Console.Out);
            return (int)ExitCode.Ok;
        }

        // Dispatch reads the catalogue rather than a chain of branches, and that is
        // the whole point rather than a tidy up. Help renders the same array, so the
        // two cannot advertise different sets of commands - which they did, measured.
        CommandEntry? command = CommandCatalogue.Match(args);

        if (command is null)
        {
            // The list comes from the catalogue rather than the message. Until
            // 2026-08-22 this answered every unknown command with the usage line of
            // ONE command, so "vpl device" was told about "vpl run".
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageUnknownCommand, CommandCatalogue.KnownCommands()));
            return (int)ExitCode.Usage;
        }

        string[] remaining = args[command.Words.Length..];

        if (remaining.Length < 1)
        {
            // The command was recognised and its argument is missing, which is a
            // different mistake from typing a command that does not exist. Saying so
            // with that command's own usage line beats naming an unrelated one.
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageMissingArgument, CommandCatalogue.Invocation(command)));
            return (int)ExitCode.Usage;
        }

        return command.Run(remaining);
    }

    /// <summary>
    /// Runs a scenario and reports what the run proved.
    /// </summary>
    /// <remarks>
    /// Reached through the catalogue rather than called from a branch, so that the
    /// list of commands has exactly one copy.
    /// </remarks>
    internal static int RunScenario(string[] remaining)
    {
        CommandOptions options = CommandOptions.From(remaining);

        if (options.MalformedOptionMessageKey is { } malformed)
        {
            Console.Error.WriteLine(Messages.Render(malformed));
            return (int)CommandOptions.MalformedCode;
        }

        if (options.Arguments.Length == 0)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.UsageMissingArgument, CommandCatalogue.UsageOf(["run"])));
            return (int)ExitCode.Usage;
        }

        string path = options.Arguments[0];

        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        Console.Error.WriteLine(Messages.Render(Messages.ScenarioAccepted));

        // 🔴 THE PROFILE IS READ ONLY BECAUSE THE USER NAMED IT, never found. Searching
        // beside the scenario would let an archive carry one along, and then unpacking
        // somebody's download would be enough to hand them execution (ADR-31).
        if (options.LaunchProfilePath is { } profilePath
            && ShowLaunchProfile(profilePath) is { } profileFailure)
        {
            return (int)profileFailure;
        }

        // 🔴 SAYING WHY, not only that nothing happened. Until now this command
        // reported "3 requested, 0 injected" and left the reader to guess whether the
        // faults were unknown, the triggers unsupported, or the tool simply broken.
        // Reading the timeline turns that silence into a named reason per step.
        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        ReportTimelineRefusals(timeline);

        // Nothing runs a fault yet, and nothing judges a rule yet. Both say so in the
        // product's own words rather than by returning an empty result that reads like
        // success.
        var outcome = new RunOutcome
        {
            FaultsRequested = RequestedFaults.Count(document),
            FaultsInjected = 0,
            AssertionsFailed = 0,
            RulesBlocked = VerdictRuleCount,
            RulesPassed = 0,
        };

        ExitCode code = ExitCodePrecedence.Resolve(outcome);

        // The single sentence names every category of incomplete success, not only the
        // one the exit code carries. A sentence listing just the loudest category is
        // true and still leaves a false impression of how much was examined.
        Console.Error.WriteLine(Messages.Render(Messages.ScenarioProvedNothing));

        WriteMachineReport(outcome, code);

        return (int)code;
    }

    /// <summary>
    /// Shows what a device described by a scenario WILL be, creating nothing.
    /// </summary>
    /// <remarks>
    /// The preview exists because one property refuses to stay a detail: removability
    /// decides whether the operating system keeps write caching on, which decides how
    /// the unflushed-write-cache fault behaves. That is one dependency and not two
    /// switches, and the plan has to say so before the run rather than after it.
    /// </remarks>
    internal static int PreviewDevice(string[] remaining)
    {
        string path = remaining[0];

        // The same one path every command takes, including the shape guard - a preview
        // that skipped it would read a scenario the run would refuse.
        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceSectionMissing));
            return (int)ExitCode.Config;
        }

        if (!read.IsAccepted)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.DeviceFieldNotUnderstood,
                read.OffendingField ?? string.Empty,
                read.OffendingValue ?? string.Empty));
            return (int)ExitCode.Config;
        }

        DeviceProperties device = read.Properties!;
        WriteDevicePreview(device);

        // The unspecified ones are listed in the plan above. Naming here, on the
        // diagnostic channel, the ones that CREATING would refuse over is the whole
        // point of a preview: the difference between reading a scenario and acting on
        // it should be discovered before the run, not from its exit code.
        if (device.MissingForCreation.Count > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                AdapterMessageKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
        }

        // The dependency is prose because it is a warning about consequence, not a
        // field of the plan. It goes to the diagnostic channel so a pipeline reading
        // the plan is not handed a sentence in the middle of its data.
        // Only when the scenario actually said so. Unknown stays silent rather than
        // warning about a dependency nobody asked for.
        if (device.WriteCachingDisabled == true)
        {
            Console.Error.WriteLine(Messages.Render(Messages.RemovableDisablesWriteCaching));
        }

        if (device.ReportsFalseCapacity)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceReportsFalseCapacity));
        }

        return (int)ExitCode.Ok;
    }

    /// <summary>
    /// Creates the device a scenario describes, proves it exists, and releases it.
    /// </summary>
    /// <remarks>
    /// The first command in this product that changes anything outside its own
    /// process, so what it does and does NOT do is written out rather than inferred.
    ///
    /// IT WRITES TO THE DEVICE IT CREATES, and that is not optional. Measured: a
    /// device that has never been written to appears to Windows as an MBR disk with a
    /// partition on it, and only a write clears that. Since 2026-08-23 the device is
    /// left with a partition table and, when the scenario names one, a file system -
    /// so it is no longer empty of structure either.
    ///
    /// The initialising write goes through the SAME GUARD as any other write rather
    /// than happening inside the adapter. Our own bytes are on the same path as
    /// everybody else's, so inviolable rule 17 covers the one write that would
    /// otherwise be invisible to it.
    ///
    /// It releases what it created before returning. A command that left a device
    /// attached would leave one behind on every failure, and this version has no
    /// scenario run to hand it to.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static int CreateDevice(string[] remaining)
    {
        DeviceReadOutcome read = ReadDeviceFromScenario(remaining[0]);
        if (read.Properties is null)
        {
            return (int)read.ExitCode;
        }

        DeviceProperties device = read.Properties;

        // Refused before anything is started, and it names every missing property at
        // once rather than one per run.
        if (device.MissingForCreation.Count > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                AdapterMessageKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
            return (int)ExitCode.Data;
        }

        var runId = new RunId(Guid.NewGuid());
        using var executor = new IscsiDeviceExecutor();

        CreateOutcome created = executor.Create(device);

        foreach (string leftover in created.LeftoverMessageKeys)
        {
            Console.Error.WriteLine(Messages.Render(leftover));
        }

        if (!created.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            // Evidence after the sentence, never instead of it. A failure that says
            // only "it did not work" cannot be acted on by the person it happened to.
            if (!string.IsNullOrWhiteSpace(executor.InitiatorTranscript))
            {
                Console.Error.WriteLine(executor.InitiatorTranscript);
            }

            return (int)created.ExitCode;
        }

        // The claim is minted HERE, from what the system reported, and the guard is
        // built around it. Everything below this line is checked against it.
        var claim = new DeviceClaim(runId, created.Device);
        var guarded = new GuardedDeviceExecutor(executor, runId, [claim]);

        WriteOutcome cleared = ClearLayout(guarded, created.Device, device);

        // 🔴 THE FAULT GOES IN AFTER THE PROVING WRITE, and the order IS the evidence.
        // The write above had to succeed; the identical write below has to fail. One
        // address, one operation, two results, and the only thing that changed between
        // them is the injection - so a failure here has no other explanation available.
        //
        // Without the first write, "the write failed" would also be consistent with a
        // device that never came up properly. Positive control before negative control.
        FaultProof proof = ProveFaultReachesTheDevice(
            guarded, created.Device, device, read.Document, cleared.Succeeded);

        // 🔴 READ BEFORE THE RELEASE, and the order is the whole point. Releasing tears
        // the backing store down, after which this number reads as -1 - which means
        // "nothing was ever written". The one field in the report whose job is to prove
        // the write LANDED would have said the opposite of the truth on every
        // successful run.
        long highestSectorWritten = executor.HighestSectorWritten;

        // Read before the release for the same reason as the line above: releasing
        // tears the device down, and afterwards there is no volume left to ask.
        string? createdFileSystem = executor.CreatedFileSystem;

        ReleaseOutcome released = guarded.Release(created.Device);

        WriteCreateReport(created, cleared, released, highestSectorWritten, createdFileSystem, proof);

        foreach (string residue in released.ResidueMessageKeys)
        {
            Console.Error.WriteLine(Messages.Render(residue));
        }

        if (!cleared.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(cleared.MessageKey ?? string.Empty));
            return (int)cleared.ExitCode;
        }

        // A release that did not release ends the run as a failure. Reporting success
        // here would be the tool leaving a device behind and saying it did not.
        if (!released.Succeeded)
        {
            return (int)released.ExitCode;
        }

        Console.Error.WriteLine(Messages.Render(Messages.DeviceCreatedAndReleased));

        // 🔴 A FAULT THAT WAS ARMED AND DID NOTHING ENDS THE RUN AS PROVING NOTHING.
        // The device was created and released correctly, so every other check passes -
        // and reporting success here would be the tool saying it injected a fault on
        // the strength of having asked for one. That is the exact failure the walking
        // skeleton was built to make impossible.
        // The verdict lives in the core, where it can be exercised without a device.
        // It answers "asked and not proven", never "armed and not proven" - a run
        // refused before arming has proved just as little.
        ExitCode faultVerdict = proof.Verdict;
        if (faultVerdict != ExitCode.Ok)
        {
            // Two instruments, two sentences. Saying "the device accepted a write
            // anyway" about silent-corruption would be true of every run of it,
            // including the ones where it worked - the fault accepts every write by
            // definition, and the whole finding is in the content.
            if (proof.Armed && proof.RestsOnReading)
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.FaultArmedButContentUnchanged, proof.FaultName ?? "-"));
            }
            else if (proof.Armed)
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.FaultArmedButNotProvoked, proof.FaultName ?? "-"));
            }

            return (int)faultVerdict;
        }

        if (proof.Provoked && proof.RestsOnReading)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultProvenByContent,
                proof.FaultName ?? "-",
                proof.ProofLength,
                proof.DifferingBytes,
                proof.ProofOffset));
        }
        else if (proof.Provoked)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultProven, proof.FaultName ?? "-", proof.DeliveredErrorCode));
        }

        return (int)ExitCode.Ok;
    }

    /// <summary>
    /// Reads the launch profile the user named and shows what it would run.
    /// </summary>
    /// <remarks>
    /// 🔴 SHOWN BEFORE ANYTHING ELSE HAPPENS TO IT, which is the ordering ADR-30 fixed:
    /// the display exists before the execution, for the same reason masking exists
    /// before the generator it protects. Building it afterwards would leave a version in
    /// which a command can be started without having been shown.
    ///
    /// ⚠️ THIS VERSION STARTS NOTHING, and says so rather than implying it. The consent
    /// gate that will stand between the profile and a process lives in the core already
    /// and is exercised there - it is deliberately NOT wired here, because a gate that
    /// refused a launch this version would never perform would be reporting a decision
    /// nobody faced.
    ///
    /// The profile goes through the same intake as a scenario. It is a local file and
    /// the trust model is one person's own machine, but ADR-30 settled that local is not
    /// trusted: this tool runs elevated, and any unprivileged process on the machine can
    /// write a file.
    /// </remarks>
    /// <returns>An exit code when the run must stop, or null when it may carry on.</returns>
    private static ExitCode? ShowLaunchProfile(string path)
    {
        ScenarioLoadResult loaded = LaunchProfileFile.Load(path);

        if (loaded.Document is not { } document)
        {
            // One sentence naming the file, rather than the scenario wording. A message
            // saying "scenario file not found" about a launch profile sends the reader
            // to the wrong file, and they would go.
            Console.Error.WriteLine(Messages.Render(Messages.LaunchProfileNotUsable, path));
            return loaded.Failure == ScenarioLoadFailure.Refused
                ? ExitCode.InputRefused
                : ExitCode.Config;
        }

        LaunchProfile profile = LaunchProfileReading.From(document);

        if (!profile.CanStartAnything)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchProfileIncomplete, path));
            return ExitCode.Config;
        }

        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(profile.CommandForDisplay);

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandHeading));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandSource, forms.Source));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandRevealed, forms.Revealed));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandBytes, forms.Bytes));

        if (VerbatimDisplay.LooksHostile(profile.CommandForDisplay))
        {
            // Said out loud rather than left for the reader to notice by comparing three
            // lines. Somebody scanning output is exactly who this is aimed at.
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandLooksHostile));
        }

        Console.Error.WriteLine(Messages.Render(Messages.LaunchNotPerformedByThisVersion));
        return null;
    }

    /// <summary>Names, step by step, why nothing on the timeline could run.</summary>
    /// <remarks>
    /// Diagnostic channel, never the data channel. The machine report carries counts
    /// a pipeline can act on; this is the sentence a person needs, and mixing them
    /// would put prose where a parser is reading (rule 09 section 7).
    ///
    /// Every reason for every step, rather than the first problem found. A person
    /// fixing one blocker per run learns the next one only after rerunning, and the
    /// signature scenario carries a step that trips three at once.
    /// </remarks>
    private static void ReportTimelineRefusals(IReadOnlyList<TimelineStep> timeline)
    {
        if (timeline.Count == 0)
        {
            return;
        }

        int refused = timeline.Count(step => !step.IsCarriable);
        if (refused == 0)
        {
            return;
        }

        Console.Error.WriteLine(Messages.Render(
            Messages.TimelineStepsRefused, refused, timeline.Count));

        for (int i = 0; i < timeline.Count; i++)
        {
            TimelineStep step = timeline[i];
            foreach (string reason in step.RefusalKeys)
            {
                // The step's own number, counted from one, because that is how a person
                // reads a list in a file. The fault name is quoted as the SCENARIO
                // spelled it - quoting anything else would send them hunting for a line
                // they never wrote.
                Console.Error.WriteLine(Messages.Render(reason, i + 1, step.FaultName ?? "-"));
            }
        }
    }

    /// <summary>
    /// Arms the fault a scenario asks for and proves it reaches the device.
    /// </summary>
    /// <remarks>
    /// 🔴 TWO FAULTS, TWO INSTRUMENTS, AND THE SECOND ONE IS NOT THE FIRST ONE WITH A
    /// DIFFERENT NAME. write-error is proven by an operation that FAILS: the same write
    /// succeeds before the injection and is refused after it. silent-corruption never
    /// fails at anything - the write is accepted, the read completes, no error is
    /// delivered - so the only thing left to compare is the content, and comparing it
    /// takes a read that reaches the device rather than the system cache (ADR-2).
    ///
    /// What both share is the shape of the evidence: ONE ADDRESS, the same operation
    /// twice, and the injection as the only difference between the two results. A
    /// different address could differ for reasons of its own - past the end, inside a
    /// mounted volume - and then the finding would be about geography.
    /// </remarks>
    internal static FaultProof ProveFaultReachesTheDevice(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        DocumentNode? document,
        bool provingWriteSucceeded)
    {
        if (document is null)
        {
            return FaultProof.NothingAsked();
        }

        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        ReportTimelineRefusals(timeline);

        // A scenario that named steps ASKED for something, even when none of them can
        // run here. Treating that as "no fault requested" is what let a refused run
        // exit 0.
        bool anyAsked = timeline.Count > 0;

        TimelineStep? carriable = timeline.FirstOrDefault(step => step.IsCarriable);
        if (carriable is null)
        {
            return anyAsked
                ? FaultProof.AskedAndFailed(timeline[0].FaultName)
                : FaultProof.NothingAsked();
        }

        // Nothing to write into means nothing to prove with. A formatted device has no
        // cleared range - the volume covers it and Windows refuses raw writes there -
        // so the honest answer is that this device cannot carry the proof, not that the
        // fault failed.
        var ranges = DeviceLayout.RangesToClearAfterPartitioning(
            properties.SizeBytes!.Value, properties.WillCarryAFileSystem);

        if (!provingWriteSucceeded || ranges.Count == 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.FaultCannotBeProvenHere));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        return carriable.Kind == FaultKind.SilentCorruption
            ? ProveByContent(guarded, target, properties, carriable)
            : ProveByRefusedWrite(guarded, target, ranges[0], carriable);
    }

    /// <summary>Proves a fault whose evidence is an operation the device refuses.</summary>
    private static FaultProof ProveByRefusedWrite(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = guarded.InjectFault(target, carriable.Kind);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        WriteOutcome afterInjection = guarded.Write(target, range.Offset, new byte[range.Length]);

        return new FaultProof(
            carriable.FaultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: !afterInjection.Succeeded,
            guarded.RefusedOperations,
            afterInjection.DeliveredErrorCode,
            // No read is owed. The error code IS the evidence, and marking this Missing
            // would send an answered question to the not evaluable pile.
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            range.Offset,
            range.Length);
    }

    /// <summary>
    /// The bytes written before the injection, so that a difference afterwards is
    /// visible rather than inferred.
    /// </summary>
    /// <remarks>
    /// A fixed value, because the run has to be repeatable. Not zero: the range is
    /// zeroed on creation anyway, so writing zeroes would leave "the write landed" and
    /// "the write did nothing" looking identical.
    /// </remarks>
    private const byte ProvingByte = 0x5A;

    /// <summary>Proves a fault whose evidence is the content the device returns.</summary>
    /// <remarks>
    /// 🔴 FOUR STEPS AND NONE OF THEM IS OPTIONAL. Write a known pattern; read it back
    /// BEFORE arming anything and require it to match; arm; read the same address again
    /// and require it to differ.
    ///
    /// The third step is the one a reader will want to drop as redundant. It is the
    /// positive control: without it, "the bytes came back different" is equally
    /// consistent with the write never having landed and with the read being broken -
    /// and both of those would be reported as a working fault injection.
    /// </remarks>
    private static FaultProof ProveByContent(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        TimelineStep carriable)
    {
        // From the core, and the same call the executor makes when it arms the fault.
        // Two derivations of one decision rather than two decisions - if this drifted
        // from that one, the proof would read an address the fault never touches and
        // report a working injection as dead.
        if (DeviceLayout.SilentCorruptionRange(
                properties.SizeBytes!.Value,
                properties.SectorSize!.Value.LogicalBytes()) is not { } where)
        {
            Console.Error.WriteLine(Messages.Render(Messages.FaultCannotBeProvenHere));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        var pattern = new byte[where.Length];
        Array.Fill(pattern, ProvingByte);

        WriteOutcome placed = guarded.Write(target, where.Offset, pattern);
        if (!placed.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(placed.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 POSITIVE CONTROL, BEFORE ANYTHING IS ARMED. A disagreement here is our
        // instrument failing, not the device, and the two must not end in the same
        // report - so this earns not evaluable rather than "the fault did not bite".
        ReadOutcome control = guarded.Read(target, where.Offset, pattern.Length);
        if (!control.Succeeded || !control.Bytes.Span.SequenceEqual(pattern))
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultControlReadDisagrees, carriable.FaultName ?? "-"));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: false,
                Provoked: false,
                RefusedOperations: 0,
                control.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length);
        }

        InjectOutcome injected = guarded.InjectFault(target, carriable.Kind);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        ReadOutcome after = guarded.Read(target, where.Offset, pattern.Length);
        if (!after.Succeeded)
        {
            // Armed, and then the verifying read did not happen. Not evaluable: the
            // device was never asked the question this proof rests on.
            Console.Error.WriteLine(Messages.Render(after.MessageKey ?? string.Empty));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: true,
                Provoked: false,
                RefusedOperations: 0,
                after.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length);
        }

        return FaultProof.FromContentComparison(
            carriable.FaultName, pattern, after.Bytes, after.Path, where.Offset);
    }

    /// <summary>Writes zeroes over the ranges a fresh device has to have cleared.</summary>
    private static WriteOutcome ClearLayout(
        IDeviceExecutor executor, DeviceId device, DeviceProperties properties)
    {
        WriteOutcome outcome = WriteOutcome.Success();

        foreach ((long offset, long length) in DeviceLayout.RangesToClearAfterPartitioning(properties.SizeBytes!.Value, properties.WillCarryAFileSystem))
        {
            outcome = executor.Write(device, offset, new byte[length]);

            if (!outcome.Succeeded)
            {
                return outcome;
            }
        }

        return outcome;
    }

    private static void WriteCreateReport(
        CreateOutcome created,
        WriteOutcome cleared,
        ReleaseOutcome released,
        long highestSectorWritten,
        string? createdFileSystem,
        FaultProof proof)
    {
        // Hand written for the same reason the other two reports are: the output
        // format is a public contract with its own schema version and it does not
        // exist yet.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"deviceId\": {Quoted(created.Device.Value)},");
        Console.Out.WriteLine($"  \"created\": {Lower(created.Succeeded)},");
        Console.Out.WriteLine($"  \"layoutCleared\": {Lower(cleared.Succeeded)},");

        // 🔴 READ FROM THE VOLUME, never echoed from the request. FAT12 and FAT16 share
        // one name in the format API and the width is chosen by volume size, so a
        // report repeating what was asked for would state the wrong thing on exactly
        // the runs where it matters.
        Console.Out.WriteLine($"  \"fileSystem\": {Quoted(createdFileSystem)},");

        // Proof the write LANDED rather than proof the call returned. Those are two
        // different claims and this project has already paid for confusing them.
        Console.Out.WriteLine($"  \"highestSectorWritten\": {highestSectorWritten},");
        Console.Out.WriteLine($"  \"leftoversFound\": {created.LeftoverMessageKeys.Count},");

        // 🔴 Taken from the outcome, never written as a constant. This line said "true"
        // unconditionally in the first version, and the first live run printed it while
        // the device was still attached. A field that is always true reports nothing
        // and reads like proof.
        Console.Out.WriteLine($"  \"released\": {Lower(released.Succeeded)},");
        Console.Out.WriteLine($"  \"residue\": {released.ResidueMessageKeys.Count},");

        // 🔴 THREE SEPARATE FIELDS BECAUSE THEY ARE THREE SEPARATE CLAIMS, and one
        // boolean covering all of them would be the report this project keeps warning
        // about: asked is not armed, and armed is not proven. A run can arm a fault the
        // device then ignores, and that run has to look different from one where the
        // fault bit.
        Console.Out.WriteLine($"  \"faultRequested\": {Quoted(proof.FaultName)},");
        Console.Out.WriteLine($"  \"faultArmed\": {Lower(proof.Armed)},");
        Console.Out.WriteLine($"  \"faultRefusedOperations\": {proof.RefusedOperations},");

        // The code the system ACTUALLY delivered. Asking for a specific one was removed
        // from the scenario format because the storage stack collapses sense data, but
        // removing the ability to order a code never removed the duty to report the one
        // that arrived.
        Console.Out.WriteLine($"  \"faultDeliveredErrorCode\": {proof.DeliveredErrorCode},");

        // 🔴 WHERE, ALWAYS. ADR-29 chose a default range for silent-corruption because
        // the format has no sectorRange yet, and a stand in that the report does not
        // name would read as a scope somebody chose. The verdict rule that will judge
        // this fault is required to carry the offset and length of the corruption.
        Console.Out.WriteLine($"  \"faultRangeOffset\": {proof.ProofOffset},");
        Console.Out.WriteLine($"  \"faultRangeLength\": {proof.ProofLength},");
        Console.Out.WriteLine($"  \"faultDifferingBytes\": {proof.DifferingBytes},");

        // 🔴 THE ROUTE TRAVELS WITH THE FINDING (architecture 5b). The same content read
        // two ways gave 0 differing bytes and 8, so a report stating the count without
        // stating how it was taken hands the reader a number it cannot weigh.
        Console.Out.WriteLine($"  \"faultReadPath\": {Quoted(WireName(proof.ProofReadPath))}");
        Console.Out.WriteLine("}");
    }

    /// <summary>The name a read path goes by in the machine report.</summary>
    /// <remarks>
    /// Written out rather than taken from the enum. These are keys of a public contract
    /// and renaming a C# member is not supposed to be able to break somebody's pipeline.
    /// </remarks>
    private static string WireName(ReadPath path) => path switch
    {
        ReadPath.NotNeeded => "not-needed",
        ReadPath.Missing => "missing",
        ReadPath.SystemBuffered => "system-buffered",
        ReadPath.DeviceDirect => "device-direct",
        _ => "unknown",
    };

    /// <summary>The device block, plus the document it came out of.</summary>
    /// <remarks>
    /// The whole document travels alongside the properties because the timeline lives
    /// OUTSIDE the device block, and a create that only received the device block
    /// would have no way to learn which fault the scenario asked for.
    /// </remarks>
    private readonly record struct DeviceReadOutcome(
        DeviceProperties? Properties, DocumentNode? Document, ExitCode ExitCode);

    /// <summary>
    /// Reads a scenario file down to its device properties, or says why it could not.
    /// </summary>
    /// <remarks>
    /// Shared by the preview and by creation on purpose. Two copies of this sequence
    /// would let one of them skip the shape guard, and the shape guard is the thing
    /// that keeps a scenario from carrying a command.
    /// </remarks>
    /// <summary>A document, or the code to exit with instead.</summary>
    private readonly record struct ScenarioReadOutcome(DocumentNode? Document, ExitCode ExitCode);

    /// <summary>
    /// Loads a scenario and turns whatever stopped it into a sentence.
    /// </summary>
    /// <remarks>
    /// The SEQUENCE lives in the storage adapter and the exit codes live in the core.
    /// What is left here is the only part that belongs to this surface: choosing the
    /// words. A screen looking at the same result says different words about it, which
    /// is exactly why the two were separated on 2026-08-23.
    ///
    /// The switch below is exhaustive by throwing rather than by a default sentence. A
    /// refusal added later and given no words would otherwise reach a person as a blank
    /// line, which is the quietest way for this tool to break its first rule.
    /// </remarks>
    private static ScenarioReadOutcome ReadScenario(string path)
    {
        ScenarioLoadResult result = ScenarioFile.Load(path);

        if (result.Document is { } document)
        {
            return new ScenarioReadOutcome(document, ExitCode.Ok);
        }

        string? sentence = result.Failure switch
        {
            ScenarioLoadFailure.NotFound =>
                Messages.Render(Messages.ScenarioFileNotFound, path),

            // Reading failed on the file itself. The operating system already said why
            // on its own channel, and repeating a guess here would be inventing detail.
            ScenarioLoadFailure.Unreadable => null,

            ScenarioLoadFailure.Refused => result.Intake switch
            {
                IntakeVerdict.TooLarge => Messages.Render(
                    Messages.ScenarioTooLarge, path, result.SizeBytes, ScenarioIntake.MaxSizeBytes),
                IntakeVerdict.TooDeep => Messages.Render(
                    Messages.ScenarioTooDeep, path, ScenarioIntake.MaxDepth),
                IntakeVerdict.UsesAnchor => Messages.Render(Messages.ScenarioUsesAnchor, path),
                IntakeVerdict.UsesAlias => Messages.Render(Messages.ScenarioUsesAlias, path),
                IntakeVerdict.UsesTypeTag => Messages.Render(Messages.ScenarioUsesTypeTag, path),
                _ => throw new InvalidOperationException(
                    $"No message for intake verdict {result.Intake}."),
            },

            ScenarioLoadFailure.NotParseable => Messages.Render(
                result.Problem!.Kind switch
                {
                    ScenarioReadProblemKind.UnsupportedKey => Messages.ScenarioKeyNotSupported,
                    ScenarioReadProblemKind.MultipleDocuments => Messages.ScenarioHasSeveralDocuments,
                    ScenarioReadProblemKind.Malformed => Messages.ScenarioNotParseable,
                    _ => throw new InvalidOperationException(
                        $"No message for read problem {result.Problem.Kind}."),
                },
                path,
                result.Problem.Line,
                result.Problem.Column),

            ScenarioLoadFailure.ForbiddenField => Messages.Render(
                Messages.CommandFieldNotAllowed, result.OffendingField ?? string.Empty),

            _ => throw new InvalidOperationException($"No message for failure {result.Failure}."),
        };

        if (sentence is not null)
        {
            Console.Error.WriteLine(sentence);
        }

        return new ScenarioReadOutcome(null, result.ExitCode);
    }

    private static DeviceReadOutcome ReadDeviceFromScenario(string path)
    {
        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return new DeviceReadOutcome(null, null, scenario.ExitCode);
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceSectionMissing));
            return new DeviceReadOutcome(null, null, ExitCode.Config);
        }

        if (!read.IsAccepted)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.DeviceFieldNotUnderstood,
                read.OffendingField ?? string.Empty,
                read.OffendingValue ?? string.Empty));
            return new DeviceReadOutcome(null, null, ExitCode.Config);
        }

        return new DeviceReadOutcome(read.Properties!, document, ExitCode.Ok);
    }

    private static void WriteDevicePreview(DeviceProperties device)
    {
        // Hand written for the same reason the run report is: the output format is a
        // public contract with its own schema version and it does not exist yet.
        //
        // A property the scenario did not state is printed as null and listed under
        // unspecified. It is NOT filled in with a default - the format contract does
        // not say which of these fields are mandatory, so any default here would be
        // this tool quietly writing a contract nobody agreed to.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"sizeBytes\": {Number(device.SizeBytes)},");
        Console.Out.WriteLine($"  \"reportedSizeBytes\": {Number(device.ReportedSizeBytes)},");
        Console.Out.WriteLine($"  \"sectorSize\": {Quoted(device.SectorSize?.ToScenarioValue())},");
        Console.Out.WriteLine($"  \"logicalSectorBytes\": {Number(device.SectorSize?.LogicalBytes())},");
        Console.Out.WriteLine($"  \"physicalSectorBytes\": {Number(device.SectorSize?.PhysicalBytes())},");
        Console.Out.WriteLine($"  \"fileSystem\": {Quoted(device.FileSystem)},");

        // Derived, never read from the scenario - ADR-25. Shown anyway, because the
        // preview's job is to say what the device WILL be, and the layout is part of
        // that whether the scenario chose it or not.
        Console.Out.WriteLine($"  \"partitionLayout\": {Quoted(device.PartitionLayout.ToString())},");
        Console.Out.WriteLine($"  \"removable\": {Flag(device.Removable)},");
        Console.Out.WriteLine($"  \"volumeLabel\": {Quoted(device.VolumeLabel)},");
        Console.Out.WriteLine($"  \"vendor\": \"{device.Vendor}\",");
        Console.Out.WriteLine($"  \"product\": \"{device.Product}\",");
        Console.Out.WriteLine($"  \"revision\": \"{device.Revision}\",");
        Console.Out.WriteLine($"  \"writeCachingDisabled\": {Flag(device.WriteCachingDisabled)},");
        Console.Out.WriteLine($"  \"reportsFalseCapacity\": {Lower(device.ReportsFalseCapacity)},");
        Console.Out.WriteLine($"  \"unspecified\": [{string.Join(", ", device.UnspecifiedProperties.Select(Quoted))}]");
        Console.Out.WriteLine("}");
    }

    private static string Number(long? value) => value?.ToString(null as IFormatProvider) ?? "null";

    private static string Flag(bool? value) => value is null ? "null" : Lower(value.Value);

    private static string Lower(bool value) => value ? "true" : "false";

    private static string Quoted(string? value) => value is null ? "null" : $"\"{value}\"";

    /// <summary>
    /// The three ways a person asks for help: either flag, or the tool with nothing
    /// after it. All three are the documented set, and none of them is an error.
    /// </summary>
    private static bool IsHelpRequest(string[] args) =>
        args.Length == 0
        || string.Equals(args[0], "-h", StringComparison.Ordinal)
        || string.Equals(args[0], "--help", StringComparison.Ordinal);

    /// <summary>
    /// Rules in the verdict catalogue. Every one of them is unjudgeable while nothing
    /// collects evidence, and reporting them as blocked is what stops an empty run
    /// from looking like a clean one.
    /// </summary>
    private const int VerdictRuleCount = 9;

    private static void WriteMachineReport(RunOutcome outcome, ExitCode code)
    {
        // Hand written rather than serialized. The report format is a public contract
        // with its own schema version, and it does not exist yet - inventing one here
        // as a side effect of the skeleton would freeze a shape nobody designed.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"exitCode\": {(int)code},");
        Console.Out.WriteLine($"  \"faultsRequested\": {outcome.FaultsRequested},");
        Console.Out.WriteLine($"  \"faultsInjected\": {outcome.FaultsInjected},");
        Console.Out.WriteLine($"  \"rulesPassed\": {outcome.RulesPassed},");
        Console.Out.WriteLine($"  \"assertionsFailed\": {outcome.AssertionsFailed},");
        Console.Out.WriteLine($"  \"rulesBlocked\": {outcome.RulesBlocked},");
        Console.Out.WriteLine($"  \"anythingUnexamined\": {outcome.AnythingUnexamined.ToString().ToLowerInvariant()}");
        Console.Out.WriteLine("}");
    }
}
