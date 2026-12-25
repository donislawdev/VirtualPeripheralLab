using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using static Vpl.Adapters.Observation.EtwNative;

namespace Vpl.Adapters.Observation;

/// <summary>One kernel trace session: it starts, delivers what happens to files and processes, and stops.</summary>
/// <remarks>
/// What the events mean is not known here. They go to a join, and whoever owns that decides what to keep of them:
/// a run its evidence (<see cref="EtwIoMonitorSession"/>), a manual session what a person watches
/// (<see cref="EtwDeviceWatch"/>).
///
/// Three threads touch it. The system calls back on the thread that runs ProcessTrace, and the
/// callback only hands the event to <see cref="KernelEventReading"/>, which decodes it on a thread of
/// its own. The owner starts and stops it from one thread at a time.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed unsafe class KernelSession
{
    /// <summary>Kilobytes per buffer, as in A2.</summary>
    private const uint BufferKilobytes = 256;

    private const uint MinimumBuffers = 64;
    private const uint MaximumBuffers = 256;

    /// <summary>Seconds between the session's own flushes.</summary>
    private const uint FlushSeconds = 1;

    /// <summary>Characters reserved for each name the system writes after the properties block.</summary>
    private const int NameRoom = 1024;

    /// <summary>How long the last events are waited for: one flush of the session's own and half a second more (A2).</summary>
    private static readonly TimeSpan LastEventsPatience =
        TimeSpan.FromSeconds(FlushSeconds) + TimeSpan.FromMilliseconds(500);

    /// <summary>How long a start waits for the first event before letting the run go on.</summary>
    private static readonly TimeSpan FirstEventPatience = TimeSpan.FromSeconds(5);

    /// <summary>How often a start hands the session's buffers over while it waits for the first event.</summary>
    private static readonly TimeSpan FirstEventFlushStep = TimeSpan.FromMilliseconds(50);

    /// <summary>How long a stop waits for the system to return from ProcessTrace, and for the decoder to finish.</summary>
    private static readonly TimeSpan StopPatience = TimeSpan.FromSeconds(15);

    private readonly string name;
    private readonly KernelEventReading reading;

    /// <summary>What this side found wrong. The reading keeps its own findings, merged once it has stopped.</summary>
    private readonly SortedSet<MonitorCoverageReason> reasons = [];

    private EVENT_TRACE_PROPERTIES* properties;
    private int propertiesSize;
    private EVENT_TRACE_LOGFILEW* logfile;
    private GCHandle self;
    private ulong session;
    private ulong trace = InvalidTrace;
    private bool sessionRunning;
    private Thread? reader;
    private volatile bool readerReturned;
    private RunInstant? startedAt;
    private RunInstant? stoppedAt;
    private string problem = string.Empty;
    private bool released;

    private KernelSession(string name, KernelFileJoin join)
    {
        this.name = name;
        reading = new KernelEventReading(join, StopPatience, DescribedAsMeasured);
    }

    /// <summary>Whether it was started, not stopped yet, and Windows still delivers to it.</summary>
    public bool IsListening => sessionRunning && startedAt is not null && !readerReturned;

    /// <summary>What Windows said when it did not start, in its own words. Empty when it did.</summary>
    public string Problem => problem;

    /// <summary>Starts a session. Never throws: what went wrong is kept and said by <see cref="Finish"/>.</summary>
    /// <param name="name">What Windows calls it.</param>
    /// <param name="join">Where the events go, on a thread of this session.</param>
    public static KernelSession Begin(string name, KernelFileJoin join)
    {
        var started = new KernelSession(name, join);

        try
        {
            started.Open();
        }
#pragma warning disable CA1031 // everything: watching never ends the work it watches, and what went wrong is kept
        catch (Exception unexpected)
#pragma warning restore CA1031
        {
            started.NotStarted(MonitorCoverageReason.SessionNotStarted, unexpected.Message);
        }

        return started;
    }

    /// <summary>Whether anything was lost so far, on the way here or in the reading of it. Asked while it listens.</summary>
    public bool MissedSome()
    {
        if (reading.MissedSome)
        {
            return true;
        }

        // A session that is over has given its block back, and there is nobody left to ask.
        if (!sessionRunning)
        {
            return false;
        }

        Reset();
        return ControlTraceW(session, null, properties, ControlQuery) == 0
            && (properties->EventsLost > 0 || properties->RealTimeBuffersLost > 0);
    }

    /// <summary>Waits until everything that has happened until now was read, or as long as a stop would wait for it.</summary>
    /// <remarks>
    /// Events come in the order of time, so one later than the question says that all before it are here. The
    /// machine raises them all the time, and one that is quite still is only waited out.
    /// </remarks>
    public void CatchUp()
    {
        long asked = Stopwatch.GetTimestamp();
        Stopwatch waited = Stopwatch.StartNew();

        while (sessionRunning && reading.ReadUpTo < asked && waited.Elapsed < LastEventsPatience)
        {
            Reset();
            _ = ControlTraceW(session, null, properties, ControlFlush);
            Thread.Sleep(FirstEventFlushStep);
        }
    }

    /// <summary>Stops the session once its last events have arrived, and says how well it listened.</summary>
    public MonitorSessionFacts Finish()
    {
        (long eventsLost, long buffersLost) = sessionRunning ? StopTheSession(flushFirst: true) : (0, 0);
        reading.Finish();
        reasons.UnionWith(reading.Reasons);

        var facts = new MonitorSessionFacts(
            startedAt, stoppedAt, eventsLost + reading.NotRead, buffersLost, reasons)
        {
            Problem = MonitorProblem.Join(problem, reading.Problem),
        };

        Release();
        return facts;
    }

    /// <summary>Stops the session without waiting for its last events, where nobody is going to read them.</summary>
    public void Abandon()
    {
        // Evidence asked for afterwards must not claim that it heard the rest.
        if (sessionRunning)
        {
            _ = StopTheSession(flushFirst: false);
            reasons.Add(MonitorCoverageReason.SessionEndedEarly);
        }

        reading.Abandon();
        Release();
    }

    private void Open()
    {
        if (LayoutProblem() is { } wrongLayout)
        {
            NotStarted(MonitorCoverageReason.SessionNotStarted, wrongLayout);
            return;
        }

        if (StartTheSession() is { } refused)
        {
            NotStarted(refused == ErrorAccessDenied ? MonitorCoverageReason.AccessDenied : MonitorCoverageReason.SessionNotStarted, SystemWords(refused));
            return;
        }

        if (EnableTheProviders() is { } notEnabled)
        {
            GiveUp(notEnabled);
            return;
        }

        // Listening from here: the kernel logs into the session's buffers from the moment both
        // providers are on, and the reader below takes them over.
        startedAt = new RunInstant(Stopwatch.GetTimestamp());
        reading.Start();

        if (OpenTheTrace() is { } notOpened)
        {
            GiveUp(notOpened);
            return;
        }

        // 🔴 THE SESSION'S CLOCK MUST BE THE RUN'S - architecture 5e. Equal in all six arms of A2, and
        // read here every time, because instants on another clock would put the application's files
        // before its own start.
        if (logfile->LogfileHeader.PerfFreq != Stopwatch.Frequency)
        {
            reasons.Add(MonitorCoverageReason.ClockMismatch);
        }

        StartTheReader();
        WaitForTheFirstEvent();
    }

    /// <summary>Starts the kernel session, stopping one left behind by a run that was killed.</summary>
    /// <returns>The system's error, or null when the session runs.</returns>
    private uint? StartTheSession()
    {
        // Room for the session's name and a file name after the block, as A2 measured it: the system
        // writes the names back into the block on every query and stop.
        propertiesSize = sizeof(EVENT_TRACE_PROPERTIES) + (2 * NameRoom * sizeof(char));
        properties = (EVENT_TRACE_PROPERTIES*)NativeMemory.AllocZeroed((nuint)propertiesSize);

        Reset();
        uint status = StartTraceW(out session, name, properties);

        // The orphan of a run that was killed, since a living one would hold the run lock (A2, R4).
        if (status == ErrorAlreadyExists)
        {
            Reset();
            _ = ControlTraceW(0, name, properties, ControlStop);
            Reset();
            status = StartTraceW(out session, name, properties);
        }

        sessionRunning = status == 0;
        return sessionRunning ? null : status;
    }

    /// <summary>Asks for the events of files and of processes.</summary>
    /// <returns>The system's error, or null when both are on.</returns>
    private uint? EnableTheProviders()
    {
        Guid file = KernelEvents.KernelFile;
        Guid process = KernelEvents.SystemProcess;
        uint fileEnabled = EnableTraceEx2(session, &file, EnableProvider, KernelEvents.Level, KernelEvents.KernelFileKeywords, 0, 0, IntPtr.Zero);
        uint processEnabled = EnableTraceEx2(session, &process, EnableProvider, KernelEvents.Level, KernelEvents.SystemProcessKeywords, 0, 0, IntPtr.Zero);

        if (fileEnabled != 0)
        {
            return fileEnabled;
        }

        return processEnabled != 0 ? processEnabled : null;
    }

    /// <summary>Opens the session for reading.</summary>
    /// <returns>The system's error, or null when it is open.</returns>
    private uint? OpenTheTrace()
    {
        self = GCHandle.Alloc(this);
        logfile = (EVENT_TRACE_LOGFILEW*)NativeMemory.AllocZeroed((nuint)sizeof(EVENT_TRACE_LOGFILEW));
        logfile->LoggerName = Marshal.StringToHGlobalUni(name);
        logfile->ProcessTraceMode = ProcessTraceRealTime | ProcessTraceEventRecord | ProcessTraceRawTimestamp;
        logfile->EventRecordCallback = (IntPtr)(delegate* unmanaged<EVENT_RECORD*, void>)&OnEvent;
        logfile->Context = GCHandle.ToIntPtr(self);

        trace = OpenTraceW(logfile);

        return trace == InvalidTrace ? (uint)Marshal.GetLastWin32Error() : null;
    }

    private void StartTheReader()
    {
        ulong handle = trace;
        reader = new Thread(() =>
        {
            ulong local = handle;
            _ = ProcessTrace(&local, 1, IntPtr.Zero, IntPtr.Zero);
            readerReturned = true;
        })
        {
            IsBackground = true,
            Name = "vpl-monitor-reader",
        };
        reader.Start();
    }

    private void WaitForTheFirstEvent()
    {
        // The machine raises file events all the time, but on its own the session hands a buffer over
        // only once per FlushTimer, so the first event reached this reader about 1.1 s after the start
        // (measured 2026-12-15, ETW trace of a run, tools/sondy/czas-tworzenia). A flush hands the
        // buffers over at once (ControlTrace, EVENT_TRACE_CONTROL_FLUSH): it changes when events
        // arrive, never which - a session keeps what it buffered until a consumer takes it. Measured
        // 2026-12-16 with the product monitor on a real kernel session (tools/sondy/a4b2-monitor, three
        // runs): the start took 121-692 ms instead of 1.03 s, with every floor held and nothing lost.
        // A quiet machine does not stop the run: the application's own start proves the session heard it.
        Stopwatch waited = Stopwatch.StartNew();
        do
        {
            Reset();
            _ = ControlTraceW(session, null, properties, ControlFlush);
        }
        while (!reading.HeardSomethingWithin(FirstEventFlushStep) && waited.Elapsed < FirstEventPatience);
    }

    /// <summary>Flushes, waits for the last events, reads the statistics and stops the session.</summary>
    /// <returns>Events and buffers lost, from the session's statistics - the only count that tells the truth (A2, R3).</returns>
    private (long EventsLost, long BuffersLost) StopTheSession(bool flushFirst)
    {
        bool endedEarly = readerReturned;
        long eventsLost = 0;
        long buffersLost = 0;

        if (flushFirst)
        {
            // Without the wait the last events never arrive (A2): the session hands buffers over on
            // its own timer.
            Reset();
            _ = ControlTraceW(session, null, properties, ControlFlush);
            Thread.Sleep(LastEventsPatience);

            Reset();
            if (ControlTraceW(session, null, properties, ControlQuery) == 0)
            {
                eventsLost = properties->EventsLost;
                buffersLost = properties->RealTimeBuffersLost;
            }
        }

        Reset();
        uint stopped = ControlTraceW(session, null, properties, ControlStop);
        stoppedAt = new RunInstant(Stopwatch.GetTimestamp());
        sessionRunning = false;

        if (stopped == 0)
        {
            eventsLost = Math.Max(eventsLost, properties->EventsLost);
            buffersLost = Math.Max(buffersLost, properties->RealTimeBuffersLost);
        }

        if (reader is not null && !reader.Join(StopPatience))
        {
            problem = MonitorProblem.Join(problem, "The system did not stop delivering events within 15 seconds.");
        }

        if (trace != InvalidTrace)
        {
            _ = CloseTrace(trace);
            trace = InvalidTrace;
        }

        if (flushFirst && endedEarly)
        {
            reasons.Add(MonitorCoverageReason.SessionEndedEarly);
        }

        return (eventsLost, buffersLost);
    }

    /// <summary>Asks the system to describe one kind of event from each source, so that it answers at once later.</summary>
    public static void LearnTheKinds()
    {
        foreach ((byte[] blank, KernelLayout layout) in KernelLayouts.OneOfEachSource())
        {
            _ = DescribedAsMeasured(blank, blank.Length, layout);
        }
    }

    /// <summary>Whether TDH describes this kind of event with the fields the decoder was measured on.</summary>
    private static bool DescribedAsMeasured(byte[] buffer, int length, KernelLayout layout)
    {
        // The pointers below are taken inside what Copy wrote, and this says so rather than trusting it.
        if (length < KernelEvents.HeaderLength || length > buffer.Length)
        {
            return false;
        }

        fixed (byte* copied = buffer)
        {
            EVENT_RECORD record = default;
            record.EventHeader = *(EVENT_HEADER*)copied;
            record.EventHeader.Flags = (ushort)(record.EventHeader.Flags & ~ExtendedInfo);
            record.UserDataLength = (ushort)(length - KernelEvents.HeaderLength);
            record.UserData = (IntPtr)(copied + KernelEvents.HeaderLength);

            uint size = 0;

            if (TdhGetEventInformation(&record, 0, IntPtr.Zero, null, &size) != ErrorInsufficientBuffer)
            {
                return false;
            }

            var info = (TRACE_EVENT_INFO*)NativeMemory.Alloc(size);

            try
            {
                if (TdhGetEventInformation(&record, 0, IntPtr.Zero, info, &size) != 0)
                {
                    return false;
                }

                EVENT_PROPERTY_INFO* fields = &info->FirstProperty;
                var described = new List<KernelField>((int)info->TopLevelPropertyCount);

                for (int index = 0; index < info->TopLevelPropertyCount; index++)
                {
                    string fieldName = new((char*)((byte*)info + fields[index].NameOffset));

                    // A structure has no input type of its own, and none of ours is one.
                    ushort inType = (fields[index].Flags & 1) != 0 ? (ushort)0 : fields[index].InType;
                    described.Add(new KernelField(fieldName, inType));
                }

                return KernelLayouts.Matches(layout, described);
            }
            finally
            {
                NativeMemory.Free(info);
            }
        }
    }

    /// <summary>Called by the system for every event, on the thread running ProcessTrace. Only copies.</summary>
    [UnmanagedCallersOnly]
    private static void OnEvent(EVENT_RECORD* record)
    {
        // Nothing may leave this method as an exception: it would end the process with the device attached.
        try
        {
            if (GCHandle.FromIntPtr(record->UserContext).Target is KernelSession owner)
            {
                owner.reading.Take(
                    record->EventHeader, new ReadOnlySpan<byte>((void*)record->UserData, record->UserDataLength));
            }
        }
#pragma warning disable CA1031 // everything: called by the system, and a throw would end the process with the device attached
        catch (Exception)
#pragma warning restore CA1031
        {
            // Only a handle that no longer leads to its session gets here. Take counts its own failures.
        }
    }

    /// <summary>Stops a session that started and cannot be listened to.</summary>
    private void GiveUp(uint error)
    {
        _ = StopTheSession(flushFirst: false);
        NotStarted(MonitorCoverageReason.SessionNotStarted, SystemWords(error));
    }

    private void NotStarted(MonitorCoverageReason reason, string words)
    {
        reasons.Add(reason);
        problem = MonitorProblem.Join(problem, words);
        startedAt = null;
    }

    /// <summary>Frees what the system was given, once nothing of the system's can call back into it.</summary>
    /// <remarks>
    /// 🔴 ONLY AFTER THE READING THREAD HAS RETURNED. The callback reaches this object through the
    /// handle in the logfile, so freeing either while ProcessTrace may still call would end the
    /// process. A reader that never returned keeps them - a leak, in a process that is ending anyway.
    /// </remarks>
    private void Release()
    {
        if (released || (reader is not null && reader.IsAlive))
        {
            return;
        }

        released = true;

        if (logfile is not null)
        {
            Marshal.FreeHGlobal(logfile->LoggerName);
            NativeMemory.Free(logfile);
            logfile = null;
        }

        if (self.IsAllocated)
        {
            self.Free();
        }

        if (properties is not null)
        {
            NativeMemory.Free(properties);
            properties = null;
        }

        reading.Dispose();
    }

    /// <summary>Clears the properties block and fills in what every control call needs.</summary>
    private void Reset()
    {
        NativeMemory.Clear(properties, (nuint)propertiesSize);
        properties->Wnode.BufferSize = (uint)propertiesSize;
        properties->Wnode.Flags = TracedGuid;
        properties->Wnode.ClientContext = QueryPerformanceCounterClock;
        properties->BufferSize = BufferKilobytes;
        properties->MinimumBuffers = MinimumBuffers;
        properties->MaximumBuffers = MaximumBuffers;
        properties->LogFileMode = RealTimeMode | SystemLoggerMode;
        properties->FlushTimer = FlushSeconds;
        properties->LoggerNameOffset = (uint)sizeof(EVENT_TRACE_PROPERTIES);
    }

    private static string SystemWords(uint status) => new Win32Exception((int)status).Message;

}
