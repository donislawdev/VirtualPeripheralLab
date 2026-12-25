namespace Vpl.Core.Observation;

/// <summary>Who has used the device of a manual session so far, and what went wrong for them.</summary>
/// <param name="IsWatching">Whether Windows is telling this. When it is not, the lists hold what was known until then, or nothing.</param>
/// <param name="MissedSome">Whether some of what happened was not heard, so the numbers may be too small.</param>
/// <param name="Problem">Why nothing is heard, in the words of Windows. Empty when it is.</param>
/// <param name="Programs">The programs, the ones that moved most bytes first.</param>
/// <param name="Troubles">The errors, in the order they first came.</param>
/// <param name="NotListed">How many programs and errors are missing from the two lists because there were too many.</param>
public sealed record DeviceUseReading(
    bool IsWatching,
    bool MissedSome,
    string Problem,
    IReadOnlyList<ProgramOnDevice> Programs,
    IReadOnlyList<DeviceTrouble> Troubles,
    long NotListed)
{
    /// <summary>Nothing is watched.</summary>
    /// <param name="problem">Why.</param>
    public static DeviceUseReading NotWatching(string problem) => new(false, true, problem, [], [], 0);
}

/// <summary>What one program did on the device. Two processes of the same program are one here.</summary>
/// <param name="Name">Its name without the ending .exe, as Task Manager and Windows itself give it, or null when it ended before anybody could ask Windows for it.</param>
/// <param name="BytesWritten">How much it wrote.</param>
/// <param name="BytesRead">How much it read.</param>
/// <param name="Failed">How many times the device refused it something.</param>
public sealed record ProgramOnDevice(string? Name, long BytesWritten, long BytesRead, long Failed);

/// <summary>An error the device gave a program.</summary>
/// <param name="Program">The program, or null when nobody knows which.</param>
/// <param name="File">The file, from the root of the device, under the name it has now.</param>
/// <param name="Operation">What the program was doing with it.</param>
/// <param name="Code">The number Windows gives this error.</param>
/// <param name="CameLater">
/// Whether Windows had told the program that the data was written, and only then could not store it. The program
/// does not know.
/// </param>
/// <param name="Times">How many times it happened. Windows tries again on its own, so this says little when it came later.</param>
/// <param name="Number">Which error of the session it is, counted from one. It stays the same when the file is renamed.</param>
/// <param name="Latest">The place of its last occurrence among all the errors of the session. A larger one than before says that it happened again.</param>
public sealed record DeviceTrouble(
    string? Program, string File, IoOperation Operation, int Code, bool CameLater, long Times, int Number, long Latest)
{
    /// <summary>Whether it is about the folder every file of the device is in, which has no name of its own.</summary>
    public bool IsAboutTheRoot => File == FileRecord.Root;
}
