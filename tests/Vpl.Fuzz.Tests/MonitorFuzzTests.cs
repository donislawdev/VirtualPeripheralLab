using System.Buffers.Binary;
using CsCheck;
using Vpl.Adapters.Observation;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>What the kernel reports, in any bytes and in any order.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class MonitorFuzzTests
{
    private const int Host = 10;

    /// <summary>Every kind of event the monitor reads, with a header the system wrote and any data after it.</summary>
    [Fact]
    public void AnEventIsDecodedOrTurnedAwayWhateverItCarries() =>
        Gen.Select(Gen.Bool, Gen.UShort[0, 40], Gen.Byte.Array[0, 120]).Holds(
            10_000,
            drawn =>
            {
                (bool ofAProcess, ushort id, byte[] data) = drawn;
                var copied = new byte[KernelEvents.HeaderLength + data.Length];
                (ofAProcess ? KernelEvents.ProcessClass : KernelEvents.KernelFile).TryWriteBytes(copied.AsSpan(24));
                BinaryPrimitives.WriteUInt16LittleEndian(copied.AsSpan(40), id);
                copied[45] = (byte)id;
                data.CopyTo(copied, KernelEvents.HeaderLength);

                if (KernelEvents.LayoutOf(copied, out _, out _, out _, out _) is { } layout
                    && KernelEvents.TryDecode(layout, copied, out KernelRecord record))
                {
                    Assert.Equal(layout.Kind, record.Kind);
                    Assert.False(record.Name.Contains('\0'), "a name runs past its end");
                }
            },
            drawn => $"{(drawn.Item1 ? "process" : "file")} event {drawn.Item2} with {Inputs.Show(drawn.Item3)}");

    /// <summary>Every byte written is somebody's: the application's or somebody else's, and never both.</summary>
    [Fact]
    public void WrittenBytesAreCountedOnceWhateverTheOrderOfEvents() =>
        Step.Array[0, 40].Holds(3_000, steps => CountedOnce(steps), steps => string.Join(", ", steps));

    private static void CountedOnce(MonitorStep[] steps)
    {
        var builder = new MonitorEvidenceBuilder(Host);
        builder.Started(new ProcessStart(new RunInstant(1), 1, 1, Host, 0, "app.exe"));
        long written = 0;
        long at = 2;

        foreach (MonitorStep step in steps)
        {
            written += Feed(builder, step, new RunInstant(at++));
        }

        var end = new RunInstant(at);
        MonitorEvidence evidence = builder.Conclude(
            new MonitorSessionFacts(new RunInstant(0), end, 0, 0, []),
            new MonitorConclusion(new LaunchedProcess(1, new RunInstant(0), end), end, end));

        long ofTheApplication = evidence.Files.Sum(file => file.BytesWrittenByApplication);
        Assert.Equal(written, ofTheApplication + evidence.Files.Sum(file => file.BytesWrittenByOthers));
        Assert.Equal(ofTheApplication, evidence.OnDevice.BytesWritten);
    }

    /// <summary>Hands one step to the builder and says how many bytes it wrote.</summary>
    private static long Feed(MonitorEvidenceBuilder builder, in MonitorStep step, RunInstant now)
    {
        switch (step.Kind)
        {
            case 0:
                builder.Started(new ProcessStart(now, step.Process, step.Number, step.Other, step.Other, "child.exe"));
                return 0;
            case 1:
                builder.Ended(new ProcessEnd(now, step.Process, step.Number, 0));
                return 0;
            case 2:
                builder.Renamed(step.Process, step.Other == 0 ? null : Path(step.Other), Path(step.Number));
                return 0;
            case 3:
                builder.Observed(new IoEvent(now, step.Process, IoOperation.Flush, Path(step.Number), 0, 0));
                return 0;
            case 4:
                builder.Deleted(step.Process, Path(step.Number));
                return 0;
            case 5:
                builder.DeletionTakenBack(Path(step.Number));
                return 0;
            case 6:
                builder.Observed(new IoEvent(now, step.Process, IoOperation.Open, Path(step.Number), 0, 0));
                return 0;
            default:
                builder.Observed(new IoEvent(now, step.Process, IoOperation.Write, Path(step.Number), step.Bytes, 0));
                return step.Bytes;
        }
    }

    private static string Path(int number) => $@"\file{number}.bin";

    private static readonly Gen<MonitorStep> Step = Gen.Select(
        Gen.Int[0, 11], Gen.Int[1, 4], Gen.Int[1, 5], Gen.Int[0, 5], Gen.Int[0, 5_000],
        (kind, process, number, other, bytes) => new MonitorStep(kind, process, number, other, bytes));

    private readonly record struct MonitorStep(int Kind, int Process, int Number, int Other, int Bytes)
    {
        public override string ToString() => this.Kind switch
        {
            0 => $"process {this.Process} number {this.Number} started by number {this.Other}",
            1 => $"process {this.Process} number {this.Number} ended",
            2 => $"process {this.Process} renamed {this.Other} to {this.Number}",
            3 => $"process {this.Process} flushed {this.Number}",
            4 => $"process {this.Process} deleted {this.Number}",
            5 => $"the deletion of {this.Number} was taken back",
            6 => $"process {this.Process} opened {this.Number}",
            _ => $"process {this.Process} wrote {this.Bytes} to {this.Number}",
        };
    }
}
