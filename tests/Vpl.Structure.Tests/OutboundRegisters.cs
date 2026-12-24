namespace Vpl.Structure.Tests;

/// <summary>
/// What the outbound guard allows and refuses, with the reason for every entry. Kept apart from
/// the assertions in <see cref="OutboundGuards"/> so that changing what is allowed is an edit to
/// a list with a sentence beside it, never to the logic that applies the list.
/// </summary>
/// <remarks>
/// 🔴 EVERY ALLOWANCE HERE IS EXACT, AND A STALE ONE IS REFUSED. An entry that stopped being
/// used reads as a permission still being given, so the guard turns red on it and asks for the
/// line to go. The lists only ever say what the code does today.
///
/// Growing a list is a decision about the product's promise to never talk to the network
/// (docs/zasady/14-BEZPIECZENSTWO.md section 3, README "Does it need the internet?"). It belongs
/// in the change that needs it, with its reason, and in front of the owner.
/// </remarks>
internal static class OutboundRegisters
{
    /// <summary>
    /// The namespace every managed network API of .NET lives under: sockets, HTTP, DNS, mail,
    /// ping, web sockets, network information.
    /// </summary>
    /// <remarks>
    /// One prefix is enough on purpose. A library that talks to the network from managed code
    /// references this namespace in its OWN metadata, and every library that ships is read here
    /// as well as our own assemblies - so a client hidden behind somebody else's type is still
    /// found, one file further down. What does not pass through here is a native call, which the
    /// module lists below hold, and COM, which <see cref="Doors"/> holds.
    /// </remarks>
    public const string NetworkNamespace = "System.Net";

    /// <summary>Whether a type name sits in <see cref="NetworkNamespace"/> or under it.</summary>
    public static bool IsNetworkType(string type) =>
        type.StartsWith(NetworkNamespace + ".", StringComparison.Ordinal);

    /// <summary>
    /// The network types our own assemblies may name, exactly, per project.
    /// </summary>
    /// <remarks>
    /// The iSCSI adapter is the only one, because it is the only part of the product with a socket
    /// at all (ADR-9, ADR-10, docs/model-zagrozen.md section 5b, W7). It listens at an address of
    /// this machine and reads what comes, because the library that did both ended the program on a
    /// message it could not read. It never names a client or a resolver.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string[]> OwnNetworkTypes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Vpl.Adapters.Iscsi"] =
        [
            "System.Net.EndPoint",
            "System.Net.IPAddress",
            "System.Net.IPEndPoint",
            "System.Net.Sockets.AddressFamily",
            "System.Net.Sockets.ProtocolType",
            "System.Net.Sockets.Socket",
            "System.Net.Sockets.SocketException",
            "System.Net.Sockets.SocketType",
        ],
    };

    /// <summary>
    /// The members our own assemblies may call or read on a network type, exactly, per project.
    /// </summary>
    /// <remarks>
    /// The address is the loopback field and nothing else. <c>IPAddress.Any</c> or a parsed
    /// address would put the virtual device on the local network, which is the one way this
    /// product could become a way in to somebody else's machine (docs/zasady/00-ODSTEPSTWA.md
    /// category B). LoopbackBindingTests holds the same rule over the source text, and this
    /// holds it over what the compiler built, so a name assembled in a way the text scan cannot
    /// read still shows up here as a member nobody allowed.
    ///
    /// 🔴 OF A SOCKET, WHAT WAITS FOR SOMEBODY TO COME AND NOTHING THAT GOES TO ANYBODY. Connect is
    /// not here, and neither is any way of sending: the library answers on the connection it was given.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string[]> OwnNetworkMembers = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Vpl.Adapters.Iscsi"] =
        [
            "System.Net.IPAddress::Loopback",
            "System.Net.IPEndPoint::.ctor(System.Net.IPAddress,System.Int32)",
            "System.Net.Sockets.Socket::.ctor(System.Net.Sockets.AddressFamily,System.Net.Sockets.SocketType,System.Net.Sockets.ProtocolType)",
            "System.Net.Sockets.Socket::Accept()",
            "System.Net.Sockets.Socket::Bind(System.Net.EndPoint)",
            "System.Net.Sockets.Socket::Dispose()",
            "System.Net.Sockets.Socket::Listen(System.Int32)",
            "System.Net.Sockets.Socket::Receive(System.Span`1<System.Byte>)",
            "System.Net.Sockets.Socket::set_NoDelay(System.Boolean)",
        ],
    };

    /// <summary>
    /// Every native function our own assemblies declare, exactly, per project - module!entry.
    /// </summary>
    /// <remarks>
    /// 🔴 BY FUNCTION, NOT BY MODULE, because the modules this product needs are the same ones a
    /// network call would come from. advapi32 holds the event tracing the monitor reads AND the
    /// call that opens the registry of another machine. kernel32 holds the volume calls AND the
    /// named pipe a remote host answers. An allowance for a module would let either second half
    /// in without a line changing here. So a new native call is a line on this list, with the
    /// reason for its project already written above it.
    ///
    /// ⚠️ WHAT THIS CANNOT SEE: CreateFileW given a path like \\server\share opens a file on
    /// another machine through the redirector. That is a path, not a function, and it is the
    /// surface docs/model-zagrozen.md section 5a describes - a path from the user may be a
    /// network path. It is held where paths are read, not here.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string[]> OwnNativeImports = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        // The window: the colour of its own title bar, and the work area of the monitor it is on
        // so that it opens inside the screen (OBS-109).
        ["Vpl.Gui"] =
        [
            "dwmapi.dll!DwmSetWindowAttribute",
            "user32.dll!GetMonitorInfo",
            "user32.dll!GetWindowRect",
            "user32.dll!MonitorFromWindow",
        ],

        // The device adapter: opening and reading our own disk by its number, flushing it, the
        // volumes and mount points Windows gives it, and the ballast file that fills it for
        // no-space (ADR-65). Local handles only.
        ["Vpl.Adapters.Iscsi"] =
        [
            "kernel32.dll!CreateFileW",
            "kernel32.dll!DeleteVolumeMountPointW",
            "kernel32.dll!DeviceIoControl",
            "kernel32.dll!FindFirstVolumeW",
            "kernel32.dll!FindNextVolumeW",
            "kernel32.dll!FindVolumeClose",
            "kernel32.dll!FlushFileBuffers",
            "kernel32.dll!GetDiskFreeSpaceExW",
            "kernel32.dll!GetDiskFreeSpaceW",
            "kernel32.dll!QueryDosDeviceW",
            "kernel32.dll!ReadFile",
            "kernel32.dll!SetFileInformationByHandle",
            "kernel32.dll!SetFilePointerEx",
        ],

        // The launcher: the job object that holds the application under test and everything it
        // starts, so that Stop ends the whole tree (ADR-57), and the start itself, because only
        // CreateProcessW can create a process inside a job (ADR-70). The rest is what a start needs:
        // the list of what the new process gets, our own standard input for it, the wait for its end
        // with its exit code, the code page it prints in, and the list of what is still in our own
        // job, so that a run can name what the application left running (ADR-72). All of it is
        // about this machine.
        ["Vpl.Adapters.Launch"] =
        [
            "kernel32.dll!CloseHandle",
            "kernel32.dll!CreateJobObjectW",
            "kernel32.dll!CreateProcessW",
            "kernel32.dll!DeleteProcThreadAttributeList",
            "kernel32.dll!DuplicateHandle",
            "kernel32.dll!GetConsoleOutputCP",
            "kernel32.dll!GetCurrentProcess",
            "kernel32.dll!GetExitCodeProcess",
            "kernel32.dll!GetOEMCP",
            "kernel32.dll!GetStdHandle",
            "kernel32.dll!InitializeProcThreadAttributeList",
            "kernel32.dll!QueryInformationJobObject",
            "kernel32.dll!TerminateJobObject",
            "kernel32.dll!UpdateProcThreadAttribute",
            "kernel32.dll!WaitForSingleObject",
        ],

        // The monitor: a real-time session of the kernel's own event tracing, and the decoder of
        // its events (ADR-62). Local sessions, read in this process.
        ["Vpl.Adapters.Observation"] =
        [
            "advapi32.dll!CloseTrace",
            "advapi32.dll!ControlTraceW",
            "advapi32.dll!EnableTraceEx2",
            "advapi32.dll!OpenTraceW",
            "advapi32.dll!ProcessTrace",
            "advapi32.dll!StartTraceW",
            "tdh.dll!TdhGetEventInformation",
        ],
    };

    /// <summary>
    /// Calls that reach code no reference names: a library loaded by a string, a COM class made
    /// from a string, a function pointer turned into a call. Refused in our own assemblies.
    /// </summary>
    /// <remarks>
    /// Each of these is how a network call could arrive without any line above changing -
    /// WinHTTP has a COM class, and a library loaded by name has every export it likes. None is
    /// used by the product today, measured 2026-12-21 on the build of commit eaeae62. The window
    /// does name Activator.CreateInstance and Type.InvokeMember, and those are left alone: the
    /// WPF markup compiler writes them into every window project, and on their own they create
    /// only a type somebody already has.
    /// </remarks>
    public static readonly IReadOnlyList<string> Doors =
    [
        "System.Runtime.InteropServices.NativeLibrary::",
        "System.Type::GetTypeFromProgID(",
        "System.Type::GetTypeFromCLSID(",
        "System.Runtime.InteropServices.Marshal::BindToMoniker(",
        "System.Runtime.InteropServices.Marshal::GetDelegateForFunctionPointer",
    ];

    /// <summary>
    /// The library that understands iSCSI, and the two parts of it our code never uses.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED 2026-12-21 AND THE REASON THESE TWO ENTRIES EXIST. ISCSI 1.5.6 carries a client
    /// as well as the target: ISCSI.Client.ISCSIClient.Connect calls Socket.Connect, which is an
    /// outgoing connection, and it ships inside both programs. It is allowed in the library only
    /// because our code never names anything in that namespace, and that is checked here.
    ///
    /// The server has four ways to start listening, and our code calls none. Start() and Start(int)
    /// bind to IPAddress.Any inside the library - one edit to the adapter would put the device on the
    /// network without any address in our source changing, which is what a text scan looks for
    /// (OutboundGuards says what that was measured to miss). And whichever one it was, the library
    /// would read the messages itself again, and one it cannot read would end the program.
    /// </remarks>
    public const string LibraryClientNamespace = "ISCSI.Client";

    /// <summary>The prefix of every start of the library's listener, whatever its parameters.</summary>
    public const string LibraryStartPrefix = "ISCSI.Server.ISCSIServer::Start(";

    /// <summary>
    /// The network types a shipped library of somebody else's may name, exactly, per file.
    /// </summary>
    /// <remarks>
    /// One library, the one that IS the iSCSI target. Our adapter lets it send on a connection made to
    /// this machine, and nothing more. The listener and the client it also carries are kept out of
    /// reach by the entry above. Any other library naming a network type turns this red,
    /// and so does this one naming a type it did not name when this was measured.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string[]> LibraryNetworkTypes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["ISCSI.dll"] =
        [
            "System.Net.EndPoint",
            "System.Net.IPAddress",
            "System.Net.IPEndPoint",
            "System.Net.Sockets.AddressFamily",
            "System.Net.Sockets.IOControlCode",
            "System.Net.Sockets.ProtocolType",
            "System.Net.Sockets.Socket",
            "System.Net.Sockets.SocketException",
            "System.Net.Sockets.SocketFlags",
            "System.Net.Sockets.SocketOptionLevel",
            "System.Net.Sockets.SocketOptionName",
            "System.Net.Sockets.SocketShutdown",
            "System.Net.Sockets.SocketType",
        ],
    };

    /// <summary>
    /// Native modules no shipped library may import, each with what it is for. The same list the
    /// owner's Better Windows Services holds, measured there.
    /// </summary>
    /// <remarks>
    /// A DENY list for libraries of somebody else's, where our own assemblies get an allow list,
    /// and the asymmetry is deliberate: we do not choose what a library calls for its own
    /// purposes, so we refuse what would make it a client rather than list what it may do.
    /// Measured 2026-12-21: the libraries that ship import kernel32, advapi32, ole32, user32,
    /// gdi32, comctl32, dwmapi, uxtheme and two WinRT API sets, and none of these.
    /// </remarks>
    public static readonly IReadOnlyDictionary<string, string> NetworkingModules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ws2_32.dll"] = "Winsock, which is what a socket is on Windows",
        ["wsock32.dll"] = "the older Winsock",
        ["mswsock.dll"] = "the Winsock service provider",
        ["winhttp.dll"] = "WinHTTP, the Windows HTTP stack",
        ["wininet.dll"] = "WinINet, the other Windows HTTP stack",
        ["urlmon.dll"] = "URLDownloadToFile lives here - one call, one download",
        ["httpapi.dll"] = "the HTTP Server API",
        ["dnsapi.dll"] = "a name lookup, which is a network round trip",
        ["iphlpapi.dll"] = "the IP helper API - nothing in this product has any use for it",
        ["netapi32.dll"] = "network management, including listing somebody else's shares",
        ["mpr.dll"] = "WNetAddConnection, which is how a network share gets mounted",
        ["rasapi32.dll"] = "dial-up and VPN",
        ["winsta.dll"] = "the session manager, which reaches other sessions and other hosts",
    };
}
