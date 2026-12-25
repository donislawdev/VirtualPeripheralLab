using System.Security;
using Vpl.Core.Sessions;

namespace Vpl.Adapters.Storage;

/// <summary>Writes the scenario of a manual session to a file.</summary>
/// <param name="mayReplace">
/// Whether a file that is there may be replaced. Only a surface that asked a person says yes.
/// </param>
public sealed class SessionFile(bool mayReplace) : ISessionStore
{
    /// <inheritdoc/>
    public SaveOutcome Save(string path, string scenario)
    {
        try
        {
            string full = Path.GetFullPath(path);
            AtomicFile.WriteText(full, writer => writer.Write(scenario), mayReplace);
            return new SaveOutcome(true, full);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or SecurityException)
        {
            return new SaveOutcome(false, refused.Message);
        }
    }
}
