using System.IO;
using System.Text;

namespace Vpl.Gui;

/// <summary>
/// Where the launcher writes the application's own output while a run is on the screen: the
/// newest lines, kept until the screen takes them.
/// </summary>
/// <remarks>
/// 🔴 THE READER THREADS NEVER WAIT FOR THE SCREEN. The launcher writes each line on the thread
/// that read it from the application, and an application that prints without stopping would
/// hold the interface thread to its pace if every line were handed over on its own. So lines
/// collect here and the screen takes them in a batch on its own timer, at a rate a person can
/// read at all.
///
/// ⚠️ ONLY THE NEWEST LINES ARE KEPT, and the count of the rest travels with them, so the log
/// says how much it did not show instead of looking whole (inviolable rule 1). The screen keeps
/// no more than this either, so lines beyond it would only be built and removed again.
///
/// It touches no WPF type, so it is testable without a desktop.
/// </remarks>
public sealed class ApplicationOutputBuffer : TextWriter
{
    private readonly Lock gate = new();
    private readonly Queue<string> lines = new();
    private readonly StringBuilder partial = new();
    private readonly int capacity;
    private long dropped;

    /// <param name="capacity">How many of the newest lines are kept until the screen takes them.</param>
    public ApplicationOutputBuffer(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.capacity = capacity;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Text the screen shows, never bytes written anywhere, so the encoding names only what the
    /// lines are held as.
    /// </remarks>
    public override Encoding Encoding => Encoding.Unicode;

    /// <summary>One whole line, which is how the launcher writes.</summary>
    public override void WriteLine(string? value)
    {
        lock (this.gate)
        {
            // Anything written in pieces before this belongs to the start of the same line.
            this.partial.Append(value);
            this.Keep(this.partial.ToString());
            this.partial.Clear();
        }
    }

    /// <summary>One character, for every other way a writer can be written to.</summary>
    /// <remarks>
    /// The base writer turns every other Write into calls of this one, so a caller writing in
    /// pieces still ends up with whole lines. A carriage return is left out: Windows ends a line
    /// with two characters and the screen wants one line, not a line and an empty one.
    /// </remarks>
    public override void Write(char value)
    {
        lock (this.gate)
        {
            if (value == '\n')
            {
                this.Keep(this.partial.ToString());
                this.partial.Clear();
            }
            else if (value != '\r')
            {
                this.partial.Append(value);
            }
        }
    }

    /// <summary>Takes every line kept so far, oldest first, and how many newer ones pushed out.</summary>
    /// <remarks>
    /// A line still being written in pieces stays behind until it ends - except when the run
    /// is over, which is what <paramref name="includeUnfinished"/> is for: the application has
    /// gone, so its last words are whole however they ended.
    /// </remarks>
    public (IReadOnlyList<string> Lines, long Dropped) Take(bool includeUnfinished = false)
    {
        lock (this.gate)
        {
            if (includeUnfinished && this.partial.Length > 0)
            {
                this.Keep(this.partial.ToString());
                this.partial.Clear();
            }

            string[] taken = [.. this.lines];
            long droppedSoFar = this.dropped;

            this.lines.Clear();
            this.dropped = 0;

            return (taken, droppedSoFar);
        }
    }

    /// <summary>Keeps a line, letting the oldest go when the buffer is full. Called under the lock.</summary>
    private void Keep(string line)
    {
        this.lines.Enqueue(line);

        if (this.lines.Count > this.capacity)
        {
            _ = this.lines.Dequeue();
            this.dropped++;
        }
    }
}
