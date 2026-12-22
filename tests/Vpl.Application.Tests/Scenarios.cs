using Vpl.Core.Scenarios;

namespace Vpl.Application.Tests;

/// <summary>Scenario documents built in memory, in the shape the YAML reader hands over.</summary>
/// <remarks>
/// Built here rather than read from a file because this suite references no adapter. The
/// field names are the format's (docs/format-scenariusza.md) and the readers in the core
/// decide what each one means, exactly as they do for a file.
/// </remarks>
internal static class Scenarios
{
    public static readonly ScenarioMeta Meta = new("test", "built in memory", 20260908);

    /// <summary>A removable 16 MiB device and one write-error step from the start.</summary>
    public static DocumentNode WriteErrorAtStart(DocumentNode? device = null, string fault = "write-error") =>
        new DocumentMap(
        [
            new DocumentField("device", device ?? Device()),
            new DocumentField("timeline", DocumentSequence.Of(new DocumentMap(
            [
                new DocumentField("on", new DocumentMap([new DocumentField("start", new DocumentScalar("true"))])),
                new DocumentField("apply", new DocumentScalar(fault)),
            ]))),
        ]);

    /// <summary>An exFAT device that withholds writes from the start, with the rule about it raised to an assertion or not.</summary>
    public static DocumentNode UnflushedAtStart(bool raised)
    {
        var scenario = (DocumentMap)WriteErrorAtStart(Device(fileSystem: "exFAT"), "unflushed-write-cache");

        return raised
            ? new DocumentMap(
                [.. scenario.Fields, new DocumentField("assertions", DocumentSequence.Of(new DocumentScalar("unflushed-completion")))])
            : scenario;
    }

    /// <summary>An exFAT device and one no-space step from the start, with freeBytes when one is given.</summary>
    public static DocumentNode NoSpaceAtStart(long? freeBytes = null)
    {
        var step = new List<DocumentField>
        {
            new("on", new DocumentMap([new DocumentField("start", new DocumentScalar("true"))])),
            new("apply", new DocumentScalar("no-space")),
        };

        if (freeBytes is { } free)
        {
            step.Add(new("with", new DocumentMap(
                [new DocumentField("freeBytes", new DocumentScalar(free.ToString(System.Globalization.CultureInfo.InvariantCulture)))])));
        }

        return new DocumentMap(
        [
            new DocumentField("device", Device(fileSystem: "exFAT")),
            new DocumentField("timeline", DocumentSequence.Of(new DocumentMap(step))),
        ]);
    }

    /// <summary>A healthy device on purpose, as plain-pendrive.yaml: exFAT, a drive letter and an empty timeline.</summary>
    public static DocumentNode NoFault() =>
        new DocumentMap(
        [
            new DocumentField("device", Device(fileSystem: "exFAT", driveLetter: "auto")),
            new DocumentField("timeline", DocumentSequence.Of()),
        ]);

    /// <summary>The device block, with a file system and a drive letter when one is named.</summary>
    public static DocumentNode Device(long sizeBytes = 16777216, string? fileSystem = null, string? driveLetter = null)
    {
        var fields = new List<DocumentField>
        {
            new("sizeBytes", new DocumentScalar(sizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            new("sectorSize", new DocumentScalar("512")),
            new("removable", new DocumentScalar("true")),
        };

        if (fileSystem is not null)
        {
            fields.Add(new("fileSystem", new DocumentScalar(fileSystem)));
        }

        if (driveLetter is not null)
        {
            fields.Add(new("driveLetter", new DocumentScalar(driveLetter)));
        }

        return new DocumentMap(fields);
    }

    /// <summary>A device block that leaves out what creating needs.</summary>
    public static DocumentNode DeviceWithoutSize() =>
        new DocumentMap([new DocumentField("removable", new DocumentScalar("true"))]);
}
