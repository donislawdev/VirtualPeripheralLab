namespace Vpl.Core.Observation;

/// <summary>What is known about the process that wrote a file on our device.</summary>
public enum FileWriter
{
    /// <summary>A process of the application that had ended when the device's evidence closed, so nothing more could come from it.</summary>
    Ended,

    /// <summary>A process of the application that was still running then, and could still have gone on with the file.</summary>
    StillRunning,

    /// <summary>
    /// Nobody asked to write: the bytes came from a file mapped into memory, which the system moves
    /// for whoever mapped it. The application had the file open, and that is all that is known.
    /// </summary>
    Unknown,
}
