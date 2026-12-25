namespace Vpl.Core.Observation;

/// <summary>What the kernel's events are told to, once each of them has been put together from its parts.</summary>
/// <remarks>
/// Called on one thread, in the order things ended. A run turns them into its evidence and a manual session into
/// what a person watches, and neither of them has to know how the events were read.
/// </remarks>
public interface IFileEvents
{
    /// <summary>A process started somewhere on the machine.</summary>
    void Started(in ProcessStart start);

    /// <summary>A process ended somewhere on the machine.</summary>
    void Ended(in ProcessEnd end);

    /// <summary>Whether it matters which files this process opened, because Windows may copy them on its behalf.</summary>
    bool Follows(int processId);

    /// <summary>A file operation ended somewhere on the machine.</summary>
    void Observed(in IoEvent operation);

    /// <summary>A file on our volume was deleted.</summary>
    void Deleted(int processId, string devicePath);

    /// <summary>A deletion asked for before was taken back, so the file stays with everything it holds.</summary>
    void DeletionTakenBack(string devicePath);

    /// <summary>A file or a folder on our volume was renamed. The old name is null when it was never seen.</summary>
    /// <returns>Whether it was a folder, so names from inside it that are kept elsewhere can follow.</returns>
    bool Renamed(int processId, string? fromDevicePath, string toDevicePath);
}
