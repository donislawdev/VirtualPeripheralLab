namespace Vpl.Core.Scenarios;

/// <summary>Reads a block of a step that may carry one key and nothing else.</summary>
/// <remarks>
/// Closed, because every key inside such a block is part of what the fault does: ignoring one does not
/// degrade the experiment, it replaces it (ADR-45). The reasons per block are where each one is read.
/// </remarks>
internal static class ClosedBlock
{
    /// <summary>Why the block is refused, or null and the value of its key.</summary>
    /// <param name="block">The block as the document carries it.</param>
    /// <param name="key">The one key it may carry.</param>
    /// <param name="notAMapping">The refusal of a block that is a list or a single value.</param>
    /// <param name="otherKey">The refusal of any other key.</param>
    /// <param name="value">
    /// The value of the key, or null when the block leaves it out. That is not refused here, because
    /// leaving it out means something different in each block.
    /// </param>
    public static string? RefusalOf(DocumentNode block, string key, string notAMapping, string otherKey, out DocumentNode? value)
    {
        value = null;

        if (block is not DocumentMap map)
        {
            return notAMapping;
        }

        if (map.Fields.Any(field => !string.Equals(field.Name, key, StringComparison.Ordinal)))
        {
            return otherKey;
        }

        value = map.Find(key);
        return null;
    }
}
