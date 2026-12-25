namespace Vpl.Core.Observation;

/// <summary>Follows who uses the device of a manual session, and which errors it gives them - deviceUse in the glossary.</summary>
/// <remarks>
/// A run picks one application out of the machine and judges it (<see cref="MonitorEvidenceBuilder"/>). Here a
/// person may open any program at any moment, so everybody counts except this program itself.
///
/// Fed on one thread and read from another. A session may last for hours, so programs and errors have a limit and
/// what goes over it is counted. Files are kept as long as in a run, one record for each on our volume.
/// </remarks>
/// <param name="ourProcess">This process. What it does on the device is not somebody using it.</param>
/// <param name="nameOf">Asks Windows which program a process runs, or gives null when it has ended. Asked once for each process.</param>
public sealed class DeviceUse(int ourProcess, Func<int, string?> nameOf) : IFileEvents
{
    /// <summary>The most programs kept. Nobody reads a longer list.</summary>
    public const int ProgramLimit = 200;

    /// <summary>The most different errors kept.</summary>
    public const int TroubleLimit = 500;

    /// <summary>The process Windows does its own work in, and its name in every list of processes.</summary>
    private const int SystemProcess = 4;
    private const string SystemName = "System";

    private const string ProgramExtension = ".exe";

    private readonly Lock gate = new();
    private readonly FilesByName files = new(new FlushLog());

    /// <summary>Which program each process runs. A number that comes back is told anew when the process starts.</summary>
    private readonly Dictionary<int, string?> names = [];
    private readonly Dictionary<string, Tally> programs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<TroubleKey, Trouble> known = [];
    private readonly List<Trouble> troubles = [];
    private long errorsSoFar;
    private long notListed;

    /// <inheritdoc/>
    public void Started(in ProcessStart start)
    {
        lock (gate)
        {
            names[start.ProcessId] = WithoutExtension(MonitorEvidenceBuilder.FileNameOf(start.Image));
        }
    }

    /// <inheritdoc/>
    /// <remarks>Its name stays, because Windows may still report what it did.</remarks>
    public void Ended(in ProcessEnd end)
    {
    }

    /// <inheritdoc/>
    public bool Follows(int processId) => processId != SystemProcess && processId != ourProcess;

    /// <inheritdoc/>
    public void Observed(in IoEvent operation)
    {
        if (operation.DevicePath is not { } path || operation.ProcessId == ourProcess)
        {
            return;
        }

        lock (gate)
        {
            if (OperationStatus.Succeeded(operation.Status))
            {
                Did(files.At(path), operation);
            }
            else if (DeviceErrors.CodeOf(operation.Status) is { } code && OperationStatus.Failed(operation))
            {
                WentWrong(files.At(path), operation, code);
            }
        }
    }

    /// <inheritdoc/>
    public void Deleted(int processId, string devicePath)
    {
        lock (gate)
        {
            files.At(devicePath).Deleted = true;
        }
    }

    /// <inheritdoc/>
    public void DeletionTakenBack(string devicePath)
    {
        lock (gate)
        {
            files.At(devicePath).Deleted = false;
        }
    }

    /// <inheritdoc/>
    public bool Renamed(int processId, string? fromDevicePath, string toDevicePath)
    {
        lock (gate)
        {
            files.Rename(fromDevicePath, toDevicePath, out bool folder).Deleted = false;
            return folder;
        }
    }

    /// <summary>What is known so far.</summary>
    /// <param name="missedSome">Whether Windows could not hand over everything.</param>
    public DeviceUseReading Read(bool missedSome)
    {
        lock (gate)
        {
            return new DeviceUseReading(
                IsWatching: true,
                missedSome,
                Problem: string.Empty,
                [
                    .. programs
                        .Select(each => new ProgramOnDevice(
                            each.Key.Length == 0 ? null : each.Key, each.Value.Written, each.Value.Read, each.Value.Failed))
                        .OrderByDescending(program => program.BytesWritten + program.BytesRead)
                        .ThenBy(program => program.Name, StringComparer.OrdinalIgnoreCase),
                ],
                [.. troubles.Where(trouble => !(trouble.Key.Later && trouble.File.ProgramWasTold)).Select(trouble => trouble.Tell())],
                notListed);
        }
    }

    /// <summary>The files programs wrote to and nobody deleted: the ones a person expects to find on the device.</summary>
    public IReadOnlyList<string> FilesThatShouldBeThere()
    {
        lock (gate)
        {
            return [.. files.All.Where(file => file.HoldsWhatAProgramWrote).Select(file => file.Path)];
        }
    }

    /// <summary>These files are known to be gone, so nobody expects them any more.</summary>
    /// <param name="gone">Their paths, as this gave them.</param>
    public void Forget(IReadOnlyCollection<string> gone)
    {
        ArgumentNullException.ThrowIfNull(gone);

        lock (gate)
        {
            foreach (string path in gone)
            {
                files.At(path).Deleted = true;
            }
        }
    }

    private void Did(FileRecord file, in IoEvent operation)
    {
        if (operation.Operation == IoOperation.Open)
        {
            // Opened after it was deleted, it is a new file under the old name.
            if (file.Deleted)
            {
                file.LastWrittenBy = null;
            }

            file.Deleted = false;
            file.Folder |= operation.Folder;
            return;
        }

        // Windows moving pages is nobody's request, and the same bytes were counted when they were asked for.
        if (operation.Route == IoRoute.Paging || operation.Operation is not (IoOperation.Read or IoOperation.Write))
        {
            return;
        }

        string name = NameOf(operation.ProcessId);
        long bytes = MonitorEvidenceBuilder.Bytes(operation);

        if (operation.Operation == IoOperation.Write)
        {
            file.LastWrittenBy = name;
            file.ProgramWasTold = false;
        }

        if (TallyOf(name) is { } tally)
        {
            tally.Written += operation.Operation == IoOperation.Write ? bytes : 0;
            tally.Read += operation.Operation == IoOperation.Read ? bytes : 0;
        }
    }

    private void WentWrong(FileRecord file, in IoEvent operation, int code)
    {
        if (file.IsWindowsOwn)
        {
            return;
        }

        if (operation.Route == IoRoute.Paging)
        {
            CouldNotStore(file, operation, code);
            return;
        }

        // Windows tidying up after a volume that is gone. No program asked for it.
        if (operation.ProcessId == SystemProcess)
        {
            return;
        }

        string program = NameOf(operation.ProcessId);
        file.ProgramWasTold |= operation.Operation is not (IoOperation.Open or IoOperation.Read);

        if (TallyOf(program) is { } tally)
        {
            tally.Failed++;
        }

        Remember(file, program, operation.Operation, code, later: false);
    }

    /// <summary>Windows could not move what a file holds from its memory to the device.</summary>
    /// <remarks>
    /// 🔴 THE PROGRAM WAS TOLD "WRITTEN" LONG BEFORE THIS, whichever process it happens in. Measured 2026-12-24 with
    /// write-error on a fixed disk: robocopy and copy reported success while every one of their pages was refused,
    /// on exFAT in their own processes and on NTFS partly in System. A program that asks for a flush gets the
    /// refusal as its answer, and then nothing was kept from it - <see cref="FileRecord.ProgramWasTold"/>.
    ///
    /// A file nobody asked to write to was written through a mapping. In the process that mapped it this is the
    /// answer to its own flush.
    /// </remarks>
    private void CouldNotStore(FileRecord file, in IoEvent operation, int code)
    {
        // A read is answered with the refusal, and a folder is Windows' own book-keeping.
        if (operation.Operation != IoOperation.Write || file.IsRoot || file.Folder)
        {
            return;
        }

        bool mapped = file.LastWrittenBy is null && operation.ProcessId != SystemProcess;

        Remember(
            file,
            mapped ? NameOf(operation.ProcessId) : file.LastWrittenBy ?? string.Empty,
            IoOperation.Write,
            code,
            later: !mapped);
    }

    private void Remember(FileRecord file, string program, IoOperation operation, int code, bool later)
    {
        errorsSoFar++;
        var key = new TroubleKey(program, file.Path, operation, code, later);

        if (known.TryGetValue(key, out Trouble? again))
        {
            again.Times++;
            again.Latest = errorsSoFar;
            return;
        }

        if (troubles.Count >= TroubleLimit)
        {
            notListed++;
            return;
        }

        var first = new Trouble(key, file, troubles.Count + 1) { Times = 1, Latest = errorsSoFar };
        known[key] = first;
        troubles.Add(first);
    }

    /// <summary>The way Windows names a running process, so that one that ran before and one that started later are alike.</summary>
    private static string WithoutExtension(string image) =>
        image.EndsWith(ProgramExtension, StringComparison.OrdinalIgnoreCase) ? image[..^ProgramExtension.Length] : image;

    /// <summary>The program a process runs, or nothing when it ended before anybody could ask.</summary>
    private string NameOf(int processId)
    {
        if (!names.TryGetValue(processId, out string? name))
        {
            name = processId == SystemProcess ? SystemName : nameOf(processId);
            names[processId] = name;
        }

        return name ?? string.Empty;
    }

    private Tally? TallyOf(string program)
    {
        if (programs.TryGetValue(program, out Tally? tally))
        {
            return tally;
        }

        if (programs.Count >= ProgramLimit)
        {
            notListed++;
            return null;
        }

        return programs[program] = new Tally();
    }

    private sealed class Tally
    {
        public long Written { get; set; }

        public long Read { get; set; }

        public long Failed { get; set; }
    }

    private readonly record struct TroubleKey(string Program, string File, IoOperation Operation, int Code, bool Later);

    private sealed class Trouble(TroubleKey key, FileRecord file, int number)
    {
        public TroubleKey Key { get; } = key;

        public FileRecord File { get; } = file;

        public long Times { get; set; }

        public long Latest { get; set; }

        public DeviceTrouble Tell() => new(
            Key.Program.Length == 0 ? null : Key.Program, File.Path, Key.Operation, Key.Code, Key.Later, Times, number, Latest);
    }
}
