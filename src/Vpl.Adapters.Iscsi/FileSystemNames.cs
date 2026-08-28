namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Translates the scenario's file system vocabulary into what the format API takes,
/// and back again to check what was really created.
/// </summary>
/// <remarks>
/// PURE MAPPING, no operating system in it, so it is unit testable on any machine -
/// the same split as ScsiAnswers and PartitionTableBytes.
///
/// 🔴 THE TWO VOCABULARIES ARE NOT THE SAME SIZE, and that asymmetry is the reason
/// this type exists rather than a dictionary inline. The scenario distinguishes
/// FAT12 from FAT16. The format API does not: it takes "FAT" and chooses the width
/// from the volume size, because that choice is not free - the number of clusters a
/// volume has decides how many bits a FAT entry needs. So a scenario asking for
/// FAT12 on a device big enough for FAT16 gets FAT16, and no argument to the API
/// changes that.
///
/// The product's answer is to ASK AFTERWARDS what was created and report the
/// difference, rather than to pretend the request was honoured or to refuse a
/// request that is nearly always satisfiable. Inviolable rule 1 covers the case
/// where an operation succeeds and still did not do what was asked.
/// </remarks>
public static class FileSystemNames
{
    /// <summary>The value that means "leave it unformatted".</summary>
    public const string Raw = "RAW";

    /// <summary>What to hand the format API for a scenario's file system, if anything.</summary>
    /// <remarks>
    /// Null for RAW and for anything outside the vocabulary. The core has already
    /// refused values outside it, so the second case is defence in depth rather than
    /// a path anybody reaches - and it fails towards NOT FORMATTING, which is the
    /// direction that destroys nothing.
    /// </remarks>
    public static string? ToApiName(string? scenarioValue) => scenarioValue switch
    {
        // Both FAT widths go to the same API name. Which one appears is decided by
        // the volume size, and that is what ToleratesReported below is about.
        "FAT12" or "FAT16" => "FAT",
        "FAT32" => "FAT32",
        "exFAT" => "exFAT",
        "NTFS" => "NTFS",
        _ => null,
    };

    /// <summary>
    /// Whether what Windows reports is what the scenario asked for.
    /// </summary>
    /// <remarks>
    /// Compared case insensitively, because the reported spelling is Windows' own and
    /// has changed between versions - "exFAT" and "ExFAT" are the same answer, and a
    /// tool reporting a mismatch over capitalisation would cry wolf.
    ///
    /// 🔴 FAT12 AND FAT16 ARE EACH OTHER'S NEAR MISS, deliberately NOT tolerated.
    /// Asking for FAT12 and getting FAT16 is a real difference to an application
    /// under test: the cluster width changes the maximum file count and the failure
    /// modes near the volume's limits, which is the whole reason somebody would name
    /// one of them in a scenario.
    /// </remarks>
    public static bool Matches(string? scenarioValue, string? reported)
    {
        if (scenarioValue is null || reported is null)
        {
            return false;
        }

        return string.Equals(scenarioValue, reported, StringComparison.OrdinalIgnoreCase);
    }
}
