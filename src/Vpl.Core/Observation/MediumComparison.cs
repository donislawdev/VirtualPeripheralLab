using Vpl.Core.Devices;

namespace Vpl.Core.Observation;

/// <summary>Works out which files the device lost, from what the check after reconnecting collected.</summary>
/// <remarks>
/// 🔴 A PURE FUNCTION OF RECORDED EVIDENCE, like the verdicts (architecture 5), so every answer can be tested
/// without a device.
///
/// 🔴 THE TWO MAPS AND THE REGISTER ANSWER DIFFERENT QUESTIONS - measured 2026-12-23. A rename the device
/// lost leaves no mark in any sector of the file, so only the second map shows it. Content overwritten in
/// place and lost leaves both maps the same, so only the register shows it.
/// </remarks>
public static class MediumComparison
{
    /// <summary>What the report says about the device, and the rule judges on.</summary>
    /// <param name="reading">What the check collected.</param>
    /// <param name="monitor">What the monitor saw, for whose files they are. Null when it was never started.</param>
    public static MediumEvidence Conclude(ReconnectReading reading, MonitorEvidence? monitor)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (!reading.Needed)
        {
            return new MediumEvidence(MediumCheck.NotNeeded, [], 0, []);
        }

        var reasons = new SortedSet<MediumCheckReason>(reading.Problems);
        long notKept = reading.Divergence is { } lost ? (long)lost.Sectors.Count * lost.BytesPerSector : 0;

        return reading switch
        {
            { Before: { } before, After: { } after, Divergence: { } divergence } =>
                Compare(before, after, divergence, monitor, reasons, notKept),
            { Before: null, After: { } left } => LookForWhatIsGone(left, monitor, reasons, notKept),
            _ => new MediumEvidence(MediumCheck.NotMade, [.. reasons], notKept, []),
        };
    }

    /// <summary>What two maps of the files say, one from before the reconnection and one from after it.</summary>
    private static MediumEvidence Compare(
        FileMap before,
        FileMap after,
        MediumDivergence divergence,
        MonitorEvidence? monitor,
        SortedSet<MediumCheckReason> reasons,
        long notKept)
    {
        reasons.UnionWith(before.Gaps);
        reasons.UnionWith(after.Gaps);

        if (!divergence.Complete)
        {
            reasons.Add(MediumCheckReason.TooManyPlaces);
        }

        // A folder already damaged before the dismount hides files nobody can compare. One damaged after it
        // is the finding itself: whatever was in there is gone.
        if (before.Damaged)
        {
            reasons.Add(MediumCheckReason.FilesUnreadable);
        }

        Dictionary<string, ApplicationFile> written = WrittenByTheApplication(monitor);
        bool sawEverything = monitor is { Coverage: MonitorCoverage.Complete };

        Dictionary<string, MappedFile> then = ByPath(before);

        if (sawEverything && written.Values.Any(file => !file.WasTold && !then.ContainsKey(WithoutStream(file.Path))))
        {
            reasons.Add(MediumCheckReason.FileGoneBeforeCheck);
        }

        MediumFile[] files = Changed(before, then, after, divergence)
            .Select(file => WithItsWriter(
                file, written.GetValueOrDefault(file.Path), sawEverything, monitor?.FilesOfOthers.Contains(file.Path) == true))
            .OrderByDescending(file => file.WrittenByApplication == true)
            .ThenBy(file => file.State)
            .ThenBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();

        return new MediumEvidence(
            reasons.Count == 0 ? MediumCheck.Complete : MediumCheck.Incomplete, [.. reasons], notKept, files);
    }

    /// <summary>What one map says about a device the scenario pulled out: which of the application's files are gone - ADR-76.</summary>
    /// <remarks>
    /// 🔴 THE MONITOR STANDS IN FOR THE FIRST MAP, and only for names: it knows which files the application
    /// wrote and did not delete, never what they held. So a file that is gone is named, and one that is
    /// there is not called whole - the reason beside the list says that.
    ///
    /// No answer at all when the monitor missed events, because it may have missed the file being deleted,
    /// or when the map is cut short, because the file may be in the part nobody read. An empty list would
    /// read as "none is missing".
    /// </remarks>
    private static MediumEvidence LookForWhatIsGone(
        FileMap left, MonitorEvidence? monitor, SortedSet<MediumCheckReason> reasons, long notKept)
    {
        reasons.UnionWith(left.Gaps);

        if (monitor is not { Coverage: MonitorCoverage.Complete } || left.Gaps.Count > 0)
        {
            return new MediumEvidence(MediumCheck.NotMade, [.. reasons], notKept, []);
        }

        Dictionary<string, MappedFile> now = ByPath(left);

        MediumFile[] gone = WrittenByTheApplication(monitor).Values
            .Where(file => !now.ContainsKey(WithoutStream(file.Path)))
            .Select(file => WithItsWriter(
                new MediumFile(file.Path, MediumFileState.Missing, null, null, null), file, sawEverything: true, ofOthers: false))
            .OrderByDescending(file => file.WrittenByApplication == true)
            .ThenBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();

        return new MediumEvidence(MediumCheck.Incomplete, [.. reasons], notKept, gone);
    }

    /// <summary>Every file that is not what it was, without saying whose it is.</summary>
    /// <remarks>
    /// Windows ignores case in names, and so does this. A map cut short proves nothing about a file it does
    /// not hold, so "missing" and "came back" need the other map whole.
    /// </remarks>
    private static IEnumerable<MediumFile> Changed(
        FileMap before, Dictionary<string, MappedFile> then, FileMap after, MediumDivergence divergence)
    {
        Dictionary<string, MappedFile> now = ByPath(after);
        Dictionary<long, int> lost = divergence.Sectors.ToDictionary(sector => sector.Index, sector => sector.FirstDifference);

        foreach (MappedFile was in then.Values)
        {
            if (now.TryGetValue(was.Path, out MappedFile? found))
            {
                if (StateOf(was, found, lost, divergence.BytesPerSector) is { } state)
                {
                    yield return new MediumFile(was.Path, state.State, state.FirstLostByte, null, null);
                }
            }
            else if (after.Gaps.Count == 0)
            {
                yield return new MediumFile(was.Path, MediumFileState.Missing, null, null, null);
            }
        }

        if (before.Gaps.Count > 0 || before.Damaged)
        {
            yield break;
        }

        foreach (MappedFile found in now.Values.Where(file => !then.ContainsKey(file.Path)))
        {
            yield return new MediumFile(found.Path, MediumFileState.CameBack, null, null, null);
        }
    }

    /// <summary>The file a stream of it belongs to. The map holds files, and a write to a stream names both.</summary>
    private static string WithoutStream(string path) =>
        path.IndexOf(':', StringComparison.Ordinal) is > 0 and var end ? path[..end] : path;

    private static Dictionary<string, MappedFile> ByPath(FileMap map)
    {
        var files = new Dictionary<string, MappedFile>(map.Files.Count, StringComparer.OrdinalIgnoreCase);

        // NTFS can hold two names that differ only in case. The later one wins, and both are still compared
        // with a file of that name.
        foreach (MappedFile file in map.Files)
        {
            files[file.Path] = file;
        }

        return files;
    }

    /// <summary>What became of a file present in both maps, or null when nothing did.</summary>
    private static (MediumFileState State, long? FirstLostByte)? StateOf(
        MappedFile was, MappedFile found, Dictionary<long, int> lost, int bytesPerSector)
    {
        // Damaged already while the application ran, so there is nothing to compare it with. The map says so.
        if (was.Runs is not { } runs)
        {
            return null;
        }

        if (found.Runs is not { } runsNow)
        {
            return (MediumFileState.Damaged, 0);
        }

        if (was.Size != found.Size || !runs.SequenceEqual(runsNow) || !SameInline(was.Inline, found.Inline))
        {
            return (MediumFileState.OtherVersion, null);
        }

        return FirstLostByte(runs, was.Size, lost, bytesPerSector) is { } first
            ? (MediumFileState.Damaged, first)
            : null;
    }

    private static bool SameInline(IReadOnlyList<byte>? was, IReadOnlyList<byte>? now) =>
        was is null ? now is null : now is not null && was.SequenceEqual(now);

    /// <summary>The first byte of the file the device does not hold, or null when it holds them all.</summary>
    /// <remarks>
    /// 🔴 A DIFFERENCE PAST THE END OF THE FILE IS NOT DAMAGE. The last sector is written whole and holds
    /// whatever was in memory after the file's last byte.
    /// </remarks>
    private static long? FirstLostByte(
        IReadOnlyList<SectorRun> runs, long size, Dictionary<long, int> lost, int bytesPerSector)
    {
        if (lost.Count == 0)
        {
            return null;
        }

        long position = 0;

        foreach (SectorRun run in runs)
        {
            if (run.First == SectorRun.Nowhere)
            {
                position += run.Count * bytesPerSector;
                continue;
            }

            for (long sector = run.First; sector < run.First + run.Count && position < size; sector++)
            {
                if (lost.TryGetValue(sector, out int within) && position + within < size)
                {
                    return position + within;
                }

                position += bytesPerSector;
            }
        }

        return null;
    }

    private static Dictionary<string, ApplicationFile> WrittenByTheApplication(MonitorEvidence? monitor)
    {
        var files = new Dictionary<string, ApplicationFile>(StringComparer.OrdinalIgnoreCase);

        foreach (ApplicationFile file in monitor?.ApplicationFiles ?? [])
        {
            files[file.Path] = file;
        }

        return files;
    }

    /// <summary>The same file with what the monitor knows about it.</summary>
    /// <param name="file">The file that changed.</param>
    /// <param name="written">The monitor's record of the application writing it, or null when there is none.</param>
    /// <param name="sawEverything">Whether what the monitor did not see did not happen.</param>
    /// <param name="ofOthers">Whether the monitor saw somebody else write it.</param>
    private static MediumFile WithItsWriter(MediumFile file, ApplicationFile? written, bool sawEverything, bool ofOthers) =>
        file with
        {
            Writer = written?.Writer,
            WrittenByApplication = written switch
            {
                { Writer: FileWriter.Unknown } => null,
                not null => true,
                _ => sawEverything && ofOthers ? false : null,
            },

            // An error the monitor saw was there. One it did not see may be among what it missed.
            ApplicationWasTold = written switch
            {
                { WasTold: true } => true,
                _ => sawEverything ? false : null,
            },
        };
}
