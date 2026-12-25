using System.Globalization;

namespace Vpl.Core.Sessions;

/// <summary>Reads an amount of bytes the way a person writes it: 5000, 500KB, 5 MB, 1gb.</summary>
/// <remarks>
/// Only for what a person types. A scenario takes plain bytes, because a file is read years later by somebody who
/// would have to know whether a MB was a thousand or 1024 of something. Here it is 1024 at every step, as Windows
/// counts them.
/// </remarks>
public static class ByteAmount
{
    /// <summary>The units, each with how many bytes it stands for. The longest first, because every one ends in B.</summary>
    private static readonly (string Unit, long Bytes)[] Units =
        [("KB", 1L << 10), ("MB", 1L << 20), ("GB", 1L << 30), ("B", 1)];

    /// <summary>Reads a whole number, with a unit after it or without.</summary>
    /// <param name="text">What was typed.</param>
    /// <param name="bytes">How many bytes that is.</param>
    /// <returns>False when it is not such an amount, or is more than a number can hold.</returns>
    public static bool TryRead(string text, out long bytes)
    {
        ArgumentNullException.ThrowIfNull(text);

        bytes = 0;
        string number = text.Trim();
        long unit = 1;

        foreach ((string name, long size) in Units)
        {
            if (number.EndsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                number = number[..^name.Length].TrimEnd();
                unit = size;
                break;
            }
        }

        if (!long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out long count) || count > long.MaxValue / unit)
        {
            return false;
        }

        bytes = count * unit;
        return true;
    }
}
