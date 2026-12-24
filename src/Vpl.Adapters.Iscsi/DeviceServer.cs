using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using ISCSI.Server;
using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>Serves one device over loopback, and keeps serving it when the library itself fails.</summary>
/// <remarks>
/// 🔴 THE LIBRARY THROWS ON ITS OWN THREADS, where nobody can catch it, and that ends the process in the
/// middle of a run. Measured 2026-12-23: one command whose logical unit number is not a plain number ended a
/// probe, and the library had wanted that number for a line of its log. What arrives at the port is not ours
/// to choose. Windows sends it, and any program on this machine can (threat model 5b).
///
/// So after a failure that is the library's own the server is made again, with the same device behind it.
/// Windows connects to it by itself and repeats what was not answered.
///
/// 🔴 THE WHOLE SERVER AND NOT THE ONE CONNECTION. The library can read the first message inside the call that
/// accepts connections, and a failure there ends the accepting too. Measured 2026-12-23 with only the
/// connection closed: the port stayed open and nobody was ever let in again.
///
/// A FAILURE WITH OUR CODE ON THE STACK IS NEVER TAKEN HERE. That one is a defect of this program, and the
/// last resort of the program releases the device and says so.
/// </remarks>
internal sealed class DeviceServer : IDisposable
{
    /// <summary>How many times the server of one device is made again before the program gives up on it.</summary>
    /// <remarks>
    /// A limit, because Windows repeats a command it got no answer to. If that command is the one the library
    /// fails on, connecting again would go on for ever while the application under test waits.
    /// </remarks>
    private const int MostRebuilds = 5;

    /// <summary>How long a server gets to finish the commands in progress, which take milliseconds, before each look.</summary>
    private static readonly TimeSpan StopPause = TimeSpan.FromMilliseconds(100);

    /// <summary>How many looks until it is left to end by itself.</summary>
    private const int StopLooks = 20;

    /// <summary>How long whoever is logging in gets to finish, which takes milliseconds, before a failed server is stopped.</summary>
    private static readonly TimeSpan UsualLoginTime = TimeSpan.FromMilliseconds(100);

    private const string OurAssemblies = "Vpl.";

    /// <summary>
    /// The library's server this code runs in. The library's threads and callbacks inherit it from the call that
    /// started them.
    /// </summary>
    private static readonly AsyncLocal<ISCSIServer?> RunningIn = new();

    /// <summary>
    /// Which server an exception was thrown in, noted at the throw. By the time nobody has caught it the thread no
    /// longer knows.
    /// </summary>
    private static readonly ConditionalWeakTable<Exception, ISCSIServer> ThrownIn = [];

    private static readonly Lock Gate = new();
    private static readonly List<DeviceServer> Serving = [];
    private static bool _handlerIsSet;

    /// <summary>Held while the server is made, made again or stopped, so that nothing starts after the end.</summary>
    private readonly Lock _making = new();
    private readonly Func<ISCSITarget> _newTarget;
    private readonly IPEndPoint _address;
    private readonly Action _waitForLogins;
    private volatile ISCSIServer? _server;

    /// <summary>What <see cref="_server"/> serves.</summary>
    private ISCSITarget? _target;

    /// <summary>The last server that failed, so that a second failure of the same one is not counted again.</summary>
    private ISCSIServer? _failed;
    private int _rebuilds;

    /// <param name="newTarget">
    /// Makes what Windows logs in to. Asked again for every new server (<see cref="DeviceFront.Open"/>).
    /// </param>
    /// <param name="address">Where to answer.</param>
    /// <param name="waitForLogins">For a test, which cannot count on a busy machine answering in the usual time.</param>
    public DeviceServer(Func<ISCSITarget> newTarget, IPEndPoint address, Action? waitForLogins = null)
    {
        _newTarget = newTarget;
        _address = address;
        _waitForLogins = waitForLogins ?? (static () => Thread.Sleep(UsualLoginTime));
    }

    /// <summary>Whether the server had to be made again because the library failed on what came to it.</summary>
    public bool WasRebuilt => Volatile.Read(ref _rebuilds) > 0;

    /// <summary>Starts answering.</summary>
    /// <exception cref="SocketException">The address is taken.</exception>
    public void Start()
    {
        lock (Gate)
        {
            WatchForFailures();
            Serving.Add(this);
        }

        lock (_making)
        {
            Serve();
        }
    }

    /// <summary>Asks to hear of every failure nobody catches. Once in the life of the process, because the system takes only one.</summary>
    private static void WatchForFailures()
    {
        if (!_handlerIsSet)
        {
            AppDomain.CurrentDomain.FirstChanceException += static (_, thrown) => NoteWhereItWasThrown(thrown.Exception);
            ExceptionHandling.SetUnhandledExceptionHandler(TakeOver);
            _handlerIsSet = true;
        }
    }

    /// <summary>Stops answering. Everything still connected is cut off.</summary>
    public void Dispose()
    {
        lock (Gate)
        {
            _ = Serving.Remove(this);
        }

        lock (_making)
        {
            if (_server is not null)
            {
                Stop(_server);
                _server = null;
                EndCommands((SCSITarget)_target!.SCSITarget);
            }
        }
    }

    /// <summary>Makes a server and has it answer.</summary>
    private void Serve()
    {
        var server = new ISCSIServer();
        ISCSIServer? outside = RunningIn.Value;
        RunningIn.Value = server;

        try
        {
            _target = _newTarget();

            // Before it answers, because it can fail on the first message, and a failure of a server nobody knows
            // is not repaired.
            _server = server;
            server.AddTarget(_target);
            server.Start(_address);
        }
        catch (SocketException)
        {
            _server = null;
            EndCommands((SCSITarget)_target!.SCSITarget);
            throw;
        }
        finally
        {
            RunningIn.Value = outside;
        }
    }

    private static void NoteWhereItWasThrown(Exception thrown)
    {
        if (RunningIn.Value is { } server)
        {
            _ = ThrownIn.TryAdd(thrown, server);
        }
    }

    /// <summary>Asked by the system about every exception nobody caught, on the thread that threw it.</summary>
    /// <returns><c>true</c> to go on, <c>false</c> to let the program end the way it always did.</returns>
    private static bool TakeOver(Exception failure)
    {
        if (!IsTheLibrarysOwn(failure))
        {
            return false;
        }

        DeviceServer[] serving;

        lock (Gate)
        {
            serving = [.. Serving];
        }

        if (!ThrownIn.TryGetValue(failure, out ISCSIServer? origin))
        {
            return serving.All(server => server.MayGoOn(server._server));
        }

        // 🔴 ONLY THE SERVER IT WAS THROWN IN. A failure can come after its server has been given up, when the one
        // of the next run answers already. Until 2026-12-23 that one was made again in its place, and whoever was
        // logging in to it was cut off. With nobody serving from the origin nothing depends on it any more.
        return Array.Find(serving, server => ReferenceEquals(server._server, origin)) is not { } owner || owner.MayGoOn(origin);
    }

    /// <summary>Whether the library threw this with none of our code involved.</summary>
    private static bool IsTheLibrarysOwn(Exception failure)
    {
        List<Assembly> onTheStack = [.. new StackTrace(failure).GetFrames()
            .Select(frame => frame.GetMethod()?.DeclaringType?.Assembly)
            .OfType<Assembly>()];

        return onTheStack.Contains(typeof(ISCSIServer).Assembly)
            && !onTheStack.Exists(assembly => assembly.GetName().Name!.StartsWith(OurAssemblies, StringComparison.Ordinal));
    }

    /// <summary>Has the server made again on another thread, because this one is still inside the failed call.</summary>
    /// <param name="failed">The server that failed, or null when the device has been released in the meantime.</param>
    /// <returns><c>false</c> when this has happened too often to be worth repeating.</returns>
    private bool MayGoOn(ISCSIServer? failed) =>
        failed is null
        || ReferenceEquals(Interlocked.Exchange(ref _failed, failed), failed)
        || (Interlocked.Increment(ref _rebuilds) <= MostRebuilds
            && ThreadPool.UnsafeQueueUserWorkItem(static server => server.MakeTheServerAgain(), this, preferLocal: false));

    /// <summary>Puts a new server in the place of the one that failed.</summary>
    /// <remarks>
    /// A port that was not given back is thrown from here, with our code on the stack, so the program ends as it
    /// does after any failure it cannot repair, and the device is released.
    /// </remarks>
    private void MakeTheServerAgain()
    {
        lock (_making)
        {
            if (_server is not null)
            {
                LetNobodyMoreIn(_server);
                Stop(_server);
                EndCommands((SCSITarget)_target!.SCSITarget);
                Serve();
            }
        }
    }

    /// <summary>Stops a server, and does not wait for that without end.</summary>
    /// <remarks>
    /// 🔴 THE LIBRARY'S OWN STOP MAY NEVER RETURN. Before it closes a connection it waits for the commands in
    /// progress, and a write whose data were still on their way leaves that wait with nothing to end it.
    /// Measured 2026-12-23, and read in the library: it adds zero commands to its count, which takes back the
    /// sign that there are none. The other side would then never learn that its connection is over.
    ///
    /// A failure of the stop is one more failure of the library, and ends where they all do.
    /// </remarks>
    private static void Stop(ISCSIServer server)
    {
        var stopping = new Thread(server.Stop) { IsBackground = true, Name = "vpl stopping a server" };
        stopping.Start();

        for (int look = 0; look < StopLooks && !stopping.Join(StopPause); look++)
        {
            ForgetCommandsInProgress(server);
        }
    }

    /// <summary>Accepts no more connections, and gives whoever is logging in the time to finish.</summary>
    /// <remarks>
    /// 🔴 THE LIBRARY FORGETS THEM. Its stop closes the connections that are logged in and reads nothing more from
    /// the others, which then get neither an answer nor an end. Measured 2026-12-23. If that is Windows, it waits
    /// for its own limit, and the application under test waits with it.
    ///
    /// Closing the port cuts off at once whoever Windows has not handed to the library yet. One moment is left
    /// uncovered: between that and the library taking the connection over, which is a wait for a free thread. Such a
    /// connection hears nothing until its memory is collected. Measured 2026-12-24, with every thread kept busy on
    /// purpose. The library gives nobody a way to reach it.
    ///
    /// Only before a server is made again. At the release Windows has logged out, and nobody is on the way in.
    /// </remarks>
    private void LetNobodyMoreIn(ISCSIServer server)
    {
        ((IDisposable)Private(server, "m_listenerSocket")).Dispose();
        _waitForLogins();
    }

    /// <summary>Puts the sign that no command is in progress on every connection.</summary>
    /// <remarks>
    /// The library has no way to do it, so this goes through its private fields. Its version is fixed, and the
    /// tests of this type fail on the day a field is not where it was.
    /// </remarks>
    private static void ForgetCommandsInProgress(ISCSIServer server)
    {
        object connections = Private(Private(server, "m_connectionManager"), "m_activeConnections");

        // The list is its own lock in the library.
        lock (connections)
        {
            foreach (object connection in (IEnumerable)connections)
            {
                ((EventWaitHandle)Private(Private(connection, "RunningSCSICommands"), "m_waitHandle")).Set();
            }
        }
    }

    /// <summary>Ends the thread that carries out what is sent to a target, and drops what still waits for it.</summary>
    /// <remarks>
    /// 🔴 THE LIBRARY STARTS ONE FOR EVERY TARGET AND NEVER ENDS IT, and the thread holds the target with every byte
    /// of the device. Measured 2026-12-24: after five runs in one process all five devices were still in memory. The
    /// window is such a process.
    /// </remarks>
    public static void EndCommands(SCSITarget target)
    {
        object waiting = Private(target, "m_commandQueue", typeof(SCSITarget));
        MethodInfo abort = waiting.GetType().GetMethod("Abort") ?? throw new MissingMethodException(waiting.GetType().FullName, "Abort");
        _ = abort.Invoke(waiting, null);
    }

    /// <param name="owner">What holds the field.</param>
    /// <param name="field">Its name in the library.</param>
    /// <param name="declaredBy">The type that declares it, when that is not the type of <paramref name="owner"/>.</param>
    private static object Private(object owner, string field, Type? declaredBy = null) =>
        (declaredBy ?? owner.GetType()).GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(owner)
        ?? throw new MissingFieldException((declaredBy ?? owner.GetType()).FullName, field);
}
