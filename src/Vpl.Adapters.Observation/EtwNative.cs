using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Observation;

/// <summary>The trace session's structures and calls, as the Windows headers declare them.</summary>
/// <remarks>
/// 🔴 CHECKED AT EVERY START, NOT TRUSTED - probe A2. A structure laid out wrongly still hands the
/// system a pointer, and the events that come back look real. <see cref="LayoutProblem"/> compares
/// sizes and offsets with values worked out from the Windows SDK 10.0.28000 headers (evntrace.h,
/// evntcons.h, tdh.h, wmistr.h), measured on the real structures by pointer arithmetic rather than
/// by Marshal.OffsetOf, which measures the marshalled copy and not what the system is given.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static unsafe class EtwNative
{
    public const uint RealTimeMode = 0x100;

    /// <summary>EVENT_TRACE_SYSTEM_LOGGER_MODE, without which the system's own providers cannot be enabled.</summary>
    public const uint SystemLoggerMode = 0x02000000;

    public const uint TracedGuid = 0x00020000;
    public const uint ControlQuery = 0;
    public const uint ControlStop = 1;
    public const uint ControlFlush = 3;
    public const uint EnableProvider = 1;
    public const uint ProcessTraceRealTime = 0x100;
    public const uint ProcessTraceRawTimestamp = 0x1000;
    public const uint ProcessTraceEventRecord = 0x10000000;
    public const ushort ExtendedInfo = 0x1;
    public const uint ErrorAccessDenied = 5;
    public const uint ErrorInsufficientBuffer = 122;
    public const uint ErrorAlreadyExists = 183;
    public const ulong InvalidTrace = ulong.MaxValue;

    /// <summary>The query performance counter as the session's clock.</summary>
    public const uint QueryPerformanceCounterClock = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_TRACE_HEADER
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint Version;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public ulong ProcessorTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_TRACE
    {
        public EVENT_TRACE_HEADER Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public IntPtr MofData;
        public uint MofLength;
        public uint ClientContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEMTIME
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TIME_ZONE_INFORMATION
    {
        public int Bias;
        public fixed ushort StandardName[32];
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        public fixed ushort DaylightName[32];
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACE_LOGFILE_HEADER
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public IntPtr LoggerName;
        public IntPtr LogFileName;
        public TIME_ZONE_INFORMATION TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_TRACE_LOGFILEW
    {
        public IntPtr LogFileName;
        public IntPtr LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EVENT_TRACE CurrentEvent;
        public TRACE_LOGFILE_HEADER LogfileHeader;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_DESCRIPTOR
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_HEADER
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EVENT_DESCRIPTOR EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_RECORD
    {
        public EVENT_HEADER EventHeader;
        public uint BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public IntPtr ExtendedData;
        public IntPtr UserData;
        public IntPtr UserContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EVENT_PROPERTY_INFO
    {
        public uint Flags;
        public uint NameOffset;
        public ushort InType;
        public ushort OutType;
        public uint MapNameOffset;
        public ushort Count;
        public ushort Length;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACE_EVENT_INFO
    {
        public Guid ProviderGuid;
        public Guid EventGuid;
        public EVENT_DESCRIPTOR EventDescriptor;
        public uint DecodingSource;
        public uint ProviderNameOffset;
        public uint LevelNameOffset;
        public uint ChannelNameOffset;
        public uint KeywordsNameOffset;
        public uint TaskNameOffset;
        public uint OpcodeNameOffset;
        public uint EventMessageOffset;
        public uint ProviderMessageOffset;
        public uint BinaryXMLOffset;
        public uint BinaryXMLSize;
        public uint EventNameOffset;
        public uint EventAttributesOffset;
        public uint PropertyCount;
        public uint TopLevelPropertyCount;
        public uint Flags;
        public EVENT_PROPERTY_INFO FirstProperty;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint StartTraceW(out ulong traceHandle, string instanceName, EVENT_TRACE_PROPERTIES* properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint ControlTraceW(ulong traceHandle, string? instanceName, EVENT_TRACE_PROPERTIES* properties, uint controlCode);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    public static extern uint EnableTraceEx2(
        ulong traceHandle, Guid* providerId, uint controlCode, byte level, ulong matchAnyKeyword,
        ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern ulong OpenTraceW(EVENT_TRACE_LOGFILEW* logfile);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    public static extern uint ProcessTrace(ulong* handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    public static extern uint CloseTrace(ulong traceHandle);

    [DllImport("tdh.dll", ExactSpelling = true)]
    public static extern uint TdhGetEventInformation(
        EVENT_RECORD* record, uint contextCount, IntPtr context, TRACE_EVENT_INFO* buffer, uint* bufferSize);

    /// <summary>The first structure whose layout differs from the headers, or null when every one matches.</summary>
    public static string? LayoutProblem()
    {
        EVENT_TRACE_PROPERTIES properties;
        byte* p0 = (byte*)&properties;
        EVENT_TRACE_LOGFILEW logfile;
        byte* l0 = (byte*)&logfile;
        EVENT_HEADER header;
        byte* h0 = (byte*)&header;
        EVENT_RECORD record;
        byte* r0 = (byte*)&record;
        TRACE_EVENT_INFO info;
        byte* t0 = (byte*)&info;

        (string Name, long Got, long Want)[] checks =
        [
            ("IntPtr.Size", IntPtr.Size, 8),
            ("sizeof WNODE_HEADER", sizeof(WNODE_HEADER), 48),
            ("sizeof EVENT_TRACE_PROPERTIES", sizeof(EVENT_TRACE_PROPERTIES), 120),
            ("EVENT_TRACE_PROPERTIES.EventsLost", (byte*)&properties.EventsLost - p0, 88),
            ("EVENT_TRACE_PROPERTIES.RealTimeBuffersLost", (byte*)&properties.RealTimeBuffersLost - p0, 100),
            ("EVENT_TRACE_PROPERTIES.LoggerThreadId", (byte*)&properties.LoggerThreadId - p0, 104),
            ("EVENT_TRACE_PROPERTIES.LoggerNameOffset", (byte*)&properties.LoggerNameOffset - p0, 116),
            ("sizeof EVENT_TRACE_HEADER", sizeof(EVENT_TRACE_HEADER), 48),
            ("sizeof EVENT_TRACE", sizeof(EVENT_TRACE), 88),
            ("sizeof TIME_ZONE_INFORMATION", sizeof(TIME_ZONE_INFORMATION), 172),
            ("sizeof TRACE_LOGFILE_HEADER", sizeof(TRACE_LOGFILE_HEADER), 280),
            ("sizeof EVENT_TRACE_LOGFILEW", sizeof(EVENT_TRACE_LOGFILEW), 448),
            ("EVENT_TRACE_LOGFILEW.ProcessTraceMode", (byte*)&logfile.ProcessTraceMode - l0, 28),
            ("EVENT_TRACE_LOGFILEW.CurrentEvent", (byte*)&logfile.CurrentEvent - l0, 32),
            ("EVENT_TRACE_LOGFILEW.LogfileHeader", (byte*)&logfile.LogfileHeader - l0, 120),
            ("EVENT_TRACE_LOGFILEW.BufferCallback", (byte*)&logfile.BufferCallback - l0, 400),
            ("EVENT_TRACE_LOGFILEW.EventsLost", (byte*)&logfile.EventsLost - l0, 416),
            ("EVENT_TRACE_LOGFILEW.EventRecordCallback", (byte*)&logfile.EventRecordCallback - l0, 424),
            ("EVENT_TRACE_LOGFILEW.Context", (byte*)&logfile.Context - l0, 440),
            ("sizeof EVENT_HEADER", sizeof(EVENT_HEADER), KernelEvents.HeaderLength),
            ("EVENT_HEADER.Flags", (byte*)&header.Flags - h0, 4),
            ("EVENT_HEADER.ProcessId", (byte*)&header.ProcessId - h0, 12),
            ("EVENT_HEADER.TimeStamp", (byte*)&header.TimeStamp - h0, 16),
            ("EVENT_HEADER.ProviderId", (byte*)&header.ProviderId - h0, 24),
            ("EVENT_HEADER.EventDescriptor", (byte*)&header.EventDescriptor - h0, 40),
            ("sizeof EVENT_RECORD", sizeof(EVENT_RECORD), 112),
            ("EVENT_RECORD.UserDataLength", (byte*)&record.UserDataLength - r0, 86),
            ("EVENT_RECORD.UserData", (byte*)&record.UserData - r0, 96),
            ("EVENT_RECORD.UserContext", (byte*)&record.UserContext - r0, 104),
            ("sizeof EVENT_PROPERTY_INFO", sizeof(EVENT_PROPERTY_INFO), 24),
            ("TRACE_EVENT_INFO.ProviderNameOffset", (byte*)&info.ProviderNameOffset - t0, 52),
            ("TRACE_EVENT_INFO.PropertyCount", (byte*)&info.PropertyCount - t0, 100),
            ("TRACE_EVENT_INFO.TopLevelPropertyCount", (byte*)&info.TopLevelPropertyCount - t0, 104),
            ("TRACE_EVENT_INFO.EventPropertyInfoArray", (byte*)&info.FirstProperty - t0, 112),
        ];

        foreach ((string name, long got, long want) in checks)
        {
            if (got != want)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{name} is {got}, the headers say {want}");
            }
        }

        return null;
    }
}
