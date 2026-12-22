using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Launch;

/// <summary>One of the application's two output channels: the pipe, and the thread that reads it.</summary>
/// <remarks>
/// 🔴 THE APPLICATION ENDING AND ITS OUTPUT ENDING ARE TWO EVENTS - ADR-72, OBS-133. A pipe closes when
/// everything holding its other end has ended, and a program the application left running may hold
/// it for hours. So a reader can be told to leave: what was read until then has been handed on, and
/// nothing later is.
///
/// ⚠️ A READER THAT WAS LEFT KEEPS READING AND THROWS THE REST AWAY, on purpose. Closing our end would
/// make the next write of the program left running fail, which is a fault nobody asked for in a
/// program nobody is testing. It ends with that program, or with this one.
/// </remarks>
internal sealed class OutputChannel : IDisposable
{
    /// <summary>
    /// More characters than a pipe of the system's default size can still hold when the application ends.
    /// </summary>
    private const int MoreThanThePipeHolds = 64 * 1024;

    /// <summary>
    /// How long a reader has to wait for the next characters before the pipe counts as empty. A
    /// reader that has something to take is held up by nothing but a busy machine.
    /// </summary>
    private static readonly TimeSpan NothingCameFor = TimeSpan.FromMilliseconds(200);

    private readonly AnonymousPipeServerStream pipe = new(PipeDirection.In, HandleInheritability.Inheritable);
    private readonly Lock handingOn = new();
    private Thread? reader;
    private OutputLines? lines;

    /// <summary>Whether nobody waits for this channel any more. Guarded by the lock above.</summary>
    private bool left;

    /// <summary>When the reader began to wait for more, or zero while it hands something on.</summary>
    private long waitingSince;

    private long charactersHandedOn;

    /// <summary>The end the application writes to, for handing over at the start.</summary>
    public SafePipeHandle ApplicationsEnd => this.pipe.ClientSafePipeHandle;

    /// <summary>How much has been handed on so far, to compare with later.</summary>
    public long HandedOn => Interlocked.Read(ref this.charactersHandedOn);

    /// <summary>Closes our copy of the application's end, without which the pipe would never close.</summary>
    public void CloseOurCopyOfTheApplicationsEnd() => this.pipe.DisposeLocalCopyOfClientHandle();

    /// <summary>Starts handing on, line by line, on a thread of its own.</summary>
    /// <param name="encoding">What the application writes in.</param>
    /// <param name="deliver">Takes one line. Must not throw.</param>
    /// <param name="lost">Takes the system's reason when the rest cannot be read.</param>
    public void StartReading(Encoding encoding, Action<string> deliver, Action<string> lost)
    {
        this.lines = new OutputLines(deliver);
        this.reader = new Thread(() => this.ReadToTheEnd(encoding, this.lines, lost)) { IsBackground = true };
        this.reader.Start();
    }

    /// <summary>Waits for the channel to close.</summary>
    /// <returns>Whether it closed in that time.</returns>
    public bool WaitUntilItCloses(TimeSpan atMost) => this.reader is not { } reading || reading.Join(atMost);

    /// <summary>Whether everything that was in the channel at an earlier moment has been handed on.</summary>
    /// <remarks>
    /// A pipe gives back what was written in the order it was written. So either the reader found the
    /// pipe empty since then, or it has taken out more than the pipe could have held - which is how a
    /// program left behind and printing without a pause is told from the application's last lines.
    /// </remarks>
    /// <param name="handedOnThen">What <see cref="HandedOn"/> said at that moment.</param>
    public bool HasHandedOnWhatWasThere(long handedOnThen)
    {
        long since = Interlocked.Read(ref this.waitingSince);
        bool foundItEmpty = since != 0 && Stopwatch.GetElapsedTime(since) >= NothingCameFor;

        return foundItEmpty || this.HandedOn - handedOnThen > MoreThanThePipeHolds;
    }

    /// <summary>Stops handing on. A line that never got its ending is handed on first.</summary>
    public void Leave()
    {
        lock (this.handingOn)
        {
            if (!this.left)
            {
                this.left = true;
                this.lines?.End();
            }
        }
    }

    /// <summary>Closes the pipe, unless a reader is still in it. That one closes it when it ends.</summary>
    public void Dispose()
    {
        // Asked for by name, because a pipe whose other end was handed out does not close that end
        // itself. After an ordinary start it is closed already and this does nothing.
        this.pipe.DisposeLocalCopyOfClientHandle();

        if (this.reader is null)
        {
            this.pipe.Dispose();
        }
    }

    private void ReadToTheEnd(Encoding encoding, OutputLines into, Action<string> lost)
    {
        using AnonymousPipeServerStream closedAtTheEnd = this.pipe;
        using var text = new StreamReader(this.pipe, encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        char[] characters = new char[4096];

        try
        {
            for (int read = this.ReadMore(text, characters); read > 0; read = this.ReadMore(text, characters))
            {
                lock (this.handingOn)
                {
                    if (!this.left)
                    {
                        into.Add(characters.AsSpan(0, read));
                    }
                }

                Interlocked.Add(ref this.charactersHandedOn, read);
            }
        }
        catch (IOException broken)
        {
            // On this thread an exception ends the whole program with the device attached. The rest
            // of the channel cannot be read any more, and the run says so.
            lock (this.handingOn)
            {
                if (!this.left)
                {
                    lost(broken.Message);
                }
            }
        }

        this.Leave();
    }

    private int ReadMore(StreamReader text, char[] into)
    {
        Interlocked.Exchange(ref this.waitingSince, Stopwatch.GetTimestamp());
        int read = text.Read(into);
        Interlocked.Exchange(ref this.waitingSince, 0);
        return read;
    }
}
