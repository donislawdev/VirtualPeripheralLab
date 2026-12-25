using System.Text;

namespace Vpl.Adapters.Storage;

/// <summary>Writes a file so that it ends up either as it was or whole, never half written.</summary>
/// <remarks>
/// 🔴 INVIOLABLE RULE 31: THE PERSON'S FILE IS NEVER LEFT EMPTY OR CUT SHORT. Writing straight
/// into the file truncates it first, so a full disk, a pulled network cable or a crash halfway
/// leaves a file that is neither the old one nor the new one. So the content goes into a new
/// file beside it, is flushed to the disk, and only then takes the old name in one step.
///
/// BESIDE THE TARGET, NOT IN THE TEMPORARY FOLDER, because the last step is a rename and a rename
/// is one step only within one volume. Moved across volumes it becomes a copy, and a copy can be
/// cut short like any other write.
///
/// The temporary name starts with a dot and carries a random part, so it never collides with a
/// file the person has, and a leftover - which only a process killed between the two steps can
/// leave - reads as what it is. A failure in this process removes it.
///
/// UTF-8 without a byte order mark, the encoding every text file of this product is written in
/// (inviolable rule 33).
/// </remarks>
public static class AtomicFile
{
    /// <summary>Writes text through <paramref name="write"/> and puts it at <paramref name="path"/> in one step.</summary>
    /// <exception cref="IOException">
    /// The folder is not there, the disk is full, the file is in use, or it is there already and was not to be replaced.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The folder or the file may not be written.</exception>
    /// <param name="path">Where the file goes.</param>
    /// <param name="write">Writes the content.</param>
    /// <param name="replace">
    /// Whether a file already there is replaced. The last step decides it, so a file that appears while the content
    /// is being written is safe as well.
    /// </param>
    public static void WriteText(string path, Action<TextWriter> write, bool replace = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(write);

        string target = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(target)
            ?? throw new IOException("A file cannot be written at the root of nothing: " + target);
        string temporary = Path.Combine(folder, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");

        try
        {
            // CreateNew, so a name that exists after all is refused rather than overwritten.
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                write(writer);
                writer.Flush();

                // On the disk before the rename, or a crash right after it could leave the new name
                // pointing at content the system had not written yet.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, target, overwrite: replace);
        }
        catch
        {
            TryRemove(temporary);
            throw;
        }
    }

    /// <summary>Removes what a failed write left beside the target, if anything.</summary>
    /// <remarks>
    /// Never throws: it runs while a failure is already on its way to the caller, and an exception
    /// here would replace that failure - the one that says why the file was not written.
    /// </remarks>
    private static void TryRemove(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // Left beside the target under a name that says what it is.
        }
    }
}
