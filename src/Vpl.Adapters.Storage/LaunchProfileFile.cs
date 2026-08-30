using Vpl.Core.Scenarios;

namespace Vpl.Adapters.Storage;

/// <summary>
/// Reads a local launch profile off the disk.
/// </summary>
/// <remarks>
/// 🔴 THE SAME INTAKE AS A SCENARIO, AND NOT THE SAME SHAPE GUARD. That one difference
/// is the whole type, so it is worth stating from both ends.
///
/// The intake applies because it is about the FILE: size, depth, anchors, aliases and
/// type tags are ways a document attacks whoever reads it, and a hostile file is
/// hostile whatever it claims to be. ADR-30 settled that a local file is not a trusted
/// one - this tool runs elevated, and any unprivileged process on the machine can write
/// a file.
///
/// The shape guard does NOT apply, because it refuses exactly the field names a profile
/// is made of. Same list, opposite sign, decided by which artifact the user pointed at
/// (ADR-31).
///
/// ⚠️ FOUND BY RUNNING IT, NOT BY READING IT. The first version of this slice sent the
/// profile through the scenario loader, and every profile came back refused - the guard
/// at the end of that path was doing its job on a document that needs the opposite
/// answer. It read as "the profile could not be read", which sends somebody to look at
/// their file rather than at the loader.
/// </remarks>
public static class LaunchProfileFile
{
    /// <summary>Loads a launch profile document, or says what stopped it.</summary>
    /// <remarks>
    /// Returns the same result type a scenario load returns, so the caller reports both
    /// with one set of branches. What it never returns is a forbidden field refusal -
    /// there is no shape a profile is forbidden to have, and the fields it does need are
    /// judged by the core once the document is in hand.
    /// </remarks>
    public static ScenarioLoadResult Load(string path) => ScenarioFile.ReadDocument(path);
}
