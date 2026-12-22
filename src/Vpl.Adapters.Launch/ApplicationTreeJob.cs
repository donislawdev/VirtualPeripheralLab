using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Launch;

/// <summary>
/// A Windows job object holding the application's whole tree, so that a stop can end all of it.
/// </summary>
/// <remarks>
/// 🔴 WHY A JOB AND NOT ONLY Kill(entireProcessTree) - OBS-113, measured 2026-12-01 with
/// tools/sondy/s2-sierota on this machine and on the test machine. Kill walks the tree from the
/// top by parent process number, so a process the application started through a program that has
/// already ended is nobody's child and is never found. Such a process inherits the application's
/// output, and the launcher's wait for that output then lasts until it ends by itself: 17.5 s and
/// 18.3 s after the stop for an orphan living 20 s, minutes in the report that found it. Every
/// process the application starts joins its job unless it is created outside it, so ending the
/// job ends the orphan too: 0.04 to 0.09 s on both machines.
///
/// 🔴 THE APPLICATION IS CREATED INSIDE THE JOB, NEVER PUT INTO IT LATER - ADR-70, OBS-128. The job
/// comes first and <see cref="ApplicationProcess"/> hands it to Windows with the start request, so
/// there is no moment in which the application runs and is not held.
///
/// ⚠️ NO KILL-ON-CLOSE, deliberately. Only a stop ends the job. An application that ends by itself
/// leaves whatever it left running exactly as before this type existed, because what a run should
/// do with such leftovers is a different question from what a stop has to do.
///
/// Nested jobs are supported from Windows 8, so this works when the tool itself already runs
/// inside one - measured on the test machine inside the job of an ssh session.
/// </remarks>
internal sealed class ApplicationTreeJob : IDisposable
{
    /// <summary>
    /// The code every process in the job ends with when a stop ends it - the same code
    /// Process.Kill leaves, so the report reads the same whichever of the two reached a process.
    /// </summary>
    private const uint EndedByStop = uint.MaxValue;

    private readonly SafeJobHandle? job;

    private ApplicationTreeJob(SafeJobHandle? job, string notHeld)
    {
        this.job = job;
        NotHeld = notHeld;
    }

    /// <summary>Why the tree is not held, in the system's own words, or empty when it is.</summary>
    public string NotHeld { get; }

    /// <summary>The job for the start request, or zero when there is none.</summary>
    /// <remarks>Valid while this object is alive, which has to be longer than the start.</remarks>
    public IntPtr Handle => this.job?.DangerousGetHandle() ?? IntPtr.Zero;

    /// <summary>Makes an empty job for an application about to start.</summary>
    /// <remarks>
    /// Never throws. When Windows refuses the job the application still runs, a stop walks its tree
    /// from the top instead, and the reason is kept for the moment a stop needs it.
    /// </remarks>
    public static ApplicationTreeJob Create()
    {
        SafeJobHandle created = CreateJobObjectW(IntPtr.Zero, null);
        if (!created.IsInvalid)
        {
            return new ApplicationTreeJob(created, string.Empty);
        }

        string why = LastError();
        created.Dispose();
        return Refused(why);
    }

    /// <summary>The answer when there is no job, with the reason.</summary>
    internal static ApplicationTreeJob Refused(string why) => new(null, why);

    /// <summary>Ends every process in the job.</summary>
    /// <returns>The system's own words when it refused, otherwise empty.</returns>
    /// <remarks>Never throws: it runs on whichever thread asked for the stop.</remarks>
    public string EndAll()
    {
        if (this.job is null)
        {
            return string.Empty;
        }

        return TerminateJobObject(this.job, EndedByStop) ? string.Empty : LastError();
    }

    /// <inheritdoc/>
    public void Dispose() => this.job?.Dispose();

    private static string LastError() => new Win32Exception(Marshal.GetLastPInvokeError()).Message;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeJobHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(SafeJobHandle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>The handle of a job object, closed once.</summary>
    /// <remarks>
    /// CreateJobObjectW answers NULL rather than INVALID_HANDLE_VALUE when it fails, and the base
    /// class counts both as invalid.
    /// </remarks>
    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => CloseHandle(this.handle);
    }
}
