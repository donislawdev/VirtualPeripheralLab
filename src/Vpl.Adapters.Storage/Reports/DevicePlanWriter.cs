using Vpl.Core.Devices;
using static Vpl.Adapters.Storage.Reports.ReportJson;

namespace Vpl.Adapters.Storage.Reports;

/// <summary>Writes the device plan a preview shows, as the machine report of `vpl device preview`.</summary>
public static class DevicePlanWriter
{
    public static void WriteDevicePreview(TextWriter output, DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(device);

        // Hand written for the same reason the run report is: the output format is a
        // public contract with its own schema version and it does not exist yet.
        //
        // A property the scenario did not state is printed as null and listed under
        // unspecified. It is NOT filled in with a default - the format contract does
        // not say which of these fields are mandatory, so any default here would be
        // this tool quietly writing a contract nobody agreed to.
        //
        // 🔴 THE FIELDS COME FROM THE CORE'S DEVICE PLAN, the same list the screen shows,
        // and this method only writes them down. Until 2026-10-15 each field had a line of
        // its own here and the screen kept a second copy, which fell behind by a field and
        // nobody saw - OBS-69. Why each field is there, and what the kept or derived ones
        // mean, is written beside it in DevicePlan, once.
        output.WriteLine("{");

        foreach (DevicePlanField field in DevicePlan.Of(device))
        {
            output.WriteLine($"  \"{field.Name}\": {PlanValue(field)},");
        }

        output.WriteLine($"  \"unspecified\": [{string.Join(", ", device.UnspecifiedProperties.Select(Quoted))}]");
        output.WriteLine("}");
    }

    /// <summary>One plan value as JSON: a word quoted and escaped, a number or a flag bare.</summary>
    /// <remarks>
    /// 🔴 THE KIND DECIDES THE ESCAPING, NOT THE FIELD. Every word goes through Quoted, so
    /// a field added to the plan cannot skip the escaper the way vendor, product and
    /// revision once did by hand - OBS-50. A scenario carrying a hostile volumeLabel once
    /// produced a report that parsed cleanly and carried eighteen fields instead of
    /// sixteen, two of them written by the input file. ReportEscapingTests runs exactly
    /// that through the built tool.
    ///
    /// Numbers and flags are written bare because the core makes them from typed values -
    /// digits, true, false - and never from scenario text.
    ///
    /// The switch throws rather than falling through. A fourth kind given no branch would
    /// otherwise take the quietest route, which here is a value written without escaping.
    /// </remarks>
    private static string PlanValue(DevicePlanField field) => field.Kind switch
    {
        DevicePlanValueKind.Text => Quoted(field.Value),
        DevicePlanValueKind.Number or DevicePlanValueKind.Flag => field.Value ?? "null",
        _ => throw new InvalidOperationException($"No JSON form for plan value kind {field.Kind}."),
    };
}
