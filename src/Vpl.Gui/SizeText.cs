using System.Globalization;

namespace Vpl.Gui;

/// <summary>An amount of bytes as a person reads it at a glance: 512 MB, 3.4 KB.</summary>
/// <remarks>
/// For numbers that move while somebody watches, where 536870912 says nothing. The journal and the report keep the
/// exact bytes. Counted in steps of 1024, as Windows counts them and as <c>ByteAmount</c> reads what is typed.
/// </remarks>
public static class SizeText
{
    private const long Step = 1024;

    private static readonly string[] Units = ["B", "KB", "MB", "GB"];

    /// <summary>The amount, with one digit after the point below ten of a unit, where a whole number would hide half of it.</summary>
    /// <param name="bytes">How many bytes.</param>
    /// <param name="culture">The language of the window, which has its own decimal sign.</param>
    public static string Of(long bytes, string culture)
    {
        double amount = bytes;
        int unit = 0;

        while (amount >= Step && unit < Units.Length - 1)
        {
            amount /= Step;
            unit++;
        }

        // Cut rather than rounded: 1023.9 KB read as 1024 KB would be a size this scale never writes.
        double shown = amount < 10 ? Math.Floor(amount * 10) / 10 : Math.Floor(amount);
        string number = shown.ToString("0.#", CultureInfo.InvariantCulture)
            .Replace(".", UiStrings.Render(ManualStrings.DecimalSign, culture), StringComparison.Ordinal);

        return $"{number} {Units[unit]}";
    }
}
