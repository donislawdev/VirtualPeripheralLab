using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Launch;

/// <summary>
/// The application under test as one running process, created inside its job.
/// </summary>
/// <remarks>
/// 🔴 WHY NOT Process.Start - ADR-70, OBS-128. .NET 10 can only start a process and put it into a
/// job afterwards. Whatever the application starts in between stays outside the job, so a stop
/// never reaches it and it goes on writing to a device the run has put down. Seen once on GitHub
/// and every time with a 1.2 s delay placed in that gap. Windows can create a process already
/// inside a job, and this type asks it to.
///
/// What .NET did for a redirected start is done here the same way: two pipes, the caller's own
/// standard input passed through, the environment inherited, no window flag of our own.
/// </remarks>
internal sealed class ApplicationProcess : IDisposable
{
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint UseStandardHandles = 0x00000100;
    private const uint DuplicateSameAccess = 0x00000002;
    private const int StandardInputHandle = -10;
    private const uint WaitForEver = 0xFFFFFFFF;
    private const uint WaitSucceeded = 0;

    private readonly AnonymousPipeServerStream output = new(PipeDirection.In, HandleInheritability.Inheritable);
    private readonly AnonymousPipeServerStream errors = new(PipeDirection.In, HandleInheritability.Inheritable);
    private SafeProcessHandle process = new();

    private ApplicationProcess()
    {
    }

    /// <summary>The process id. It stays this process's own for as long as this object is alive.</summary>
    public int Id { get; private set; }

    /// <summary>Starts the program a request describes.</summary>
    /// <exception cref="Win32Exception">Windows would not start it. The message is the system's own.</exception>
    /// <exception cref="InvalidOperationException">The request cannot be written as a command line.</exception>
    public static ApplicationProcess Start(ProcessStartInfo request, ApplicationTreeJob tree)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(tree);

        var application = new ApplicationProcess();

        try
        {
            application.CreateInside(tree, request);
            return application;
        }
        catch
        {
            application.Dispose();
            throw;
        }
    }

    private void CreateInside(ApplicationTreeJob tree, ProcessStartInfo request)
    {
        // Windows may write into the line it is given, so it gets a buffer and never a string.
        char[] commandLine = [.. WindowsCommandLine.For(request), '\0'];
        string? directory = request.WorkingDirectory.Length > 0 ? request.WorkingDirectory : null;

        using SafeFileHandle input = OurStandardInput();
        using var inputEnd = new LentHandle(input);
        using var outputEnd = new LentHandle(this.output.ClientSafePipeHandle);
        using var errorsEnd = new LentHandle(this.errors.ClientSafePipeHandle);
        using LentHandle? job = tree.Lend();

        using StartAttributes attributes = StartAttributes.For(
            job?.Value ?? IntPtr.Zero,
            input.IsInvalid ? [outputEnd.Value, errorsEnd.Value] : [inputEnd.Value, outputEnd.Value, errorsEnd.Value]);

        var startup = new StartupInfoEx
        {
            Size = Marshal.SizeOf<StartupInfoEx>(),
            Flags = UseStandardHandles,
            StandardInput = inputEnd.Value,
            StandardOutput = outputEnd.Value,
            StandardError = errorsEnd.Value,
            Attributes = attributes.List,
        };

        // 🔴 THE PROGRAM IS NAMED ON ITS OWN, so Windows runs that file and searches for nothing
        // (ADR-61). Left to the line alone it would read the first word and go looking.
        bool created = CreateProcessW(
            request.FileName, commandLine, IntPtr.Zero, IntPtr.Zero, inheritHandles: true,
            ExtendedStartupInfoPresent, IntPtr.Zero, directory, ref startup, out ProcessInformation started);
        int refusal = Marshal.GetLastPInvokeError();

        // Our copies of the ends the application writes to. While one is open the pipe has a
        // writer, and reading it to the end would never finish. They close when the loans above
        // end, which is before anything here reads.
        this.output.DisposeLocalCopyOfClientHandle();
        this.errors.DisposeLocalCopyOfClientHandle();

        if (!created)
        {
            throw new Win32Exception(refusal);
        }

        // Closed at once: nothing here needs the first thread.
        new SafeWaitHandle(started.Thread, ownsHandle: true).Dispose();

        this.process.Dispose();
        this.process = new SafeProcessHandle(started.Process, ownsHandle: true);
        Id = started.ProcessId;
    }

    /// <summary>
    /// Hands on both channels line by line, and waits until the process has ended and both channels
    /// have closed.
    /// </summary>
    /// <remarks>
    /// 🔴 BOTH CHANNELS AT ONCE, ON TWO THREADS. Read one after the other, a program that fills the
    /// second stops and waits for us while we wait for it.
    ///
    /// 🔴 THE CHANNELS ARE PART OF THE WAIT. A process that ended can still have lines in its pipe,
    /// and the last lines before a failure are the ones a person needs. A channel closes when
    /// everything holding it has ended, which a stop makes sure of by ending the whole job.
    /// </remarks>
    /// <param name="deliver">Takes one line. Called on two threads, and must not throw.</param>
    /// <param name="lost">Takes the system's reason when the rest of a channel cannot be read.</param>
    /// <returns>The code the process ended with.</returns>
    public int RelayUntilTheEnd(Action<string> deliver, Action<string> lost)
    {
        ArgumentNullException.ThrowIfNull(deliver);
        ArgumentNullException.ThrowIfNull(lost);

        Encoding encoding = ConsoleEncoding();
        Thread[] readers = [ReaderOf(this.output, encoding, deliver, lost), ReaderOf(this.errors, encoding, deliver, lost)];

        if (WaitForSingleObject(this.process, WaitForEver) != WaitSucceeded
            || !GetExitCodeProcess(this.process, out uint exitCode))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        foreach (Thread reader in readers)
        {
            reader.Join();
        }

        return unchecked((int)exitCode);
    }

    /// <summary>Ends the process and what it started, found by walking the tree from the top.</summary>
    /// <remarks>
    /// Only for a tree no job holds. It misses whatever was started through a program that has
    /// already ended, which is why the job is the ordinary way.
    /// </remarks>
    public void KillByWalkingTheTree()
    {
        using Process top = Process.GetProcessById(Id);
        top.Kill(entireProcessTree: true);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        this.process.Dispose();

        // Asked for by name, because a pipe whose other end was handed out does not close that end
        // itself. After an ordinary start both are closed already and this does nothing.
        this.output.DisposeLocalCopyOfClientHandle();
        this.errors.DisposeLocalCopyOfClientHandle();
        this.output.Dispose();
        this.errors.Dispose();
    }

    private static Thread ReaderOf(Stream channel, Encoding encoding, Action<string> deliver, Action<string> lost)
    {
        var reader = new Thread(() => ReadToTheEnd(channel, encoding, deliver, lost)) { IsBackground = true };
        reader.Start();
        return reader;
    }

    private static void ReadToTheEnd(Stream channel, Encoding encoding, Action<string> deliver, Action<string> lost)
    {
        var lines = new OutputLines(deliver);
        using var text = new StreamReader(channel, encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        char[] characters = new char[4096];

        try
        {
            for (int read = text.Read(characters); read > 0; read = text.Read(characters))
            {
                lines.Add(characters.AsSpan(0, read));
            }
        }
        catch (IOException broken)
        {
            // On this thread an exception ends the whole program with the device attached. The rest
            // of the channel cannot be read any more, and the run says so.
            lost(broken.Message);
        }

        lines.End();
    }

    /// <summary>The encoding a console program writes in here.</summary>
    /// <remarks>
    /// 🔴 TWO CASES, AND THE SECOND IS THE WINDOW. A console program writes in the code page of its
    /// console. Started from the command line it shares ours, so ours is asked. The window has no
    /// console, the program gets a new one of its own, and a new console starts in the system's OEM
    /// code page - 852 on a Polish Windows, where reading it any other way breaks every Polish letter.
    /// </remarks>
    private static Encoding ConsoleEncoding()
    {
        uint ours = GetConsoleOutputCP();
        int codePage = (int)(ours != 0 ? ours : GetOEMCP());

        return CodePagesEncodingProvider.Instance.GetEncoding(codePage)
            ?? Encoding.GetEncodings().FirstOrDefault(known => known.CodePage == codePage)?.GetEncoding()
            ?? Encoding.UTF8;
    }

    /// <summary>Our own standard input in a form the application may inherit.</summary>
    /// <remarks>
    /// Invalid when there is none, which is how a window starts a program, and also when what this
    /// program was given is not a handle at all. The application then has no input, as before.
    /// </remarks>
    private static SafeFileHandle OurStandardInput()
    {
        IntPtr ours = GetStdHandle(StandardInputHandle);
        IntPtr self = GetCurrentProcess();

        return ours != IntPtr.Zero
            && ours != new IntPtr(-1)
            && DuplicateHandle(self, ours, self, out SafeFileHandle inheritable, 0, inherit: true, DuplicateSameAccess)
            ? inheritable
            : new SafeFileHandle(IntPtr.Zero, ownsHandle: false);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(
        string program,
        [In, Out] char[] commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint flags,
        IntPtr environment,
        string? directory,
        ref StartupInfoEx startup,
        out ProcessInformation started);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int which);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(
        IntPtr sourceProcess,
        IntPtr source,
        IntPtr targetProcess,
        out SafeFileHandle target,
        uint access,
        [MarshalAs(UnmanagedType.Bool)] bool inherit,
        uint options);

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleOutputCP();

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    /// <summary>STARTUPINFOEXW. Every field is a number or a pointer, so the layout is the system's own.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int WidthInCharacters;
        public int HeightInCharacters;
        public int FillAttribute;
        public uint Flags;
        public short ShowWindow;
        public short ReservedSize;
        public IntPtr ReservedBytes;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
        public IntPtr Attributes;
    }

    /// <summary>PROCESS_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }
}
