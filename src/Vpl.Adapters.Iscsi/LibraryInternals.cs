using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using ISCSI;
using ISCSI.Server;
using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>Every place this program reaches into the iSCSI library past what the library offers.</summary>
/// <remarks>
/// 🔴 WHY AT ALL. The library reads each connection on threads of its own and catches none of its own failures
/// there, and it offers no way to read a message before it does (<see cref="DeviceConnection"/>). So the program
/// reads, and hands the library only what it is good at, which is the protocol.
///
/// IN ONE FILE, so that a new version of the library is checked in one place. Its version is fixed, and every
/// name here is used by each connection a test makes, so a name that is gone fails at once.
/// </remarks>
internal static class LibraryInternals
{
    private const string Connection = "ISCSI.Server.ConnectionState, ISCSI";

    private const string Session = "ISCSI.Server.ISCSISession, ISCSI";

    private const string Latch = "Utilities.CountdownLatch, ISCSI";

    /// <summary>The most the standard allows for either of the two waits - RFC 7143, 13.15 and 13.16.</summary>
    private const int LongestWaitSeconds = 3600;

    /// <summary>Its type is hidden, and an accessor cannot give out a field of a hidden type.</summary>
    private static readonly FieldInfo CommandsInProgressField =
        Type.GetType(Connection, throwOnError: true)!.GetField("RunningSCSICommands")
        ?? throw new MissingFieldException(Connection, "RunningSCSICommands");

    /// <summary>The library's own record of one connection.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    [return: UnsafeAccessorType(Connection)]
    public static extern object NewConnection();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "ClientSocket")]
    public static extern ref Socket SocketOf([UnsafeAccessorType(Connection)] object connection);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "ReceiveBuffer")]
    public static extern ref ISCSIConnectionReceiveBuffer ReceivedBy([UnsafeAccessorType(Connection)] object connection);

    /// <summary>Reads the message that has been received and does what it says.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ProcessConnectionBuffer")]
    public static extern void ReadMessage(ISCSIServer server, [UnsafeAccessorType(Connection)] object connection);

    /// <summary>Sends the answers of one connection until it ends.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ProcessSendQueue")]
    public static extern void SendAnswers(ISCSIServer server, [UnsafeAccessorType(Connection)] object connection);

    /// <summary>
    /// Forgets a connection that has ended, once its commands in progress are over, and its session if nobody
    /// comes back to it in time.
    /// </summary>
    /// <remarks>
    /// 🔴 HOW LONG THAT IS WAS SAID BY WHOEVER CONNECTED, AND THE LIBRARY BELIEVES ANY NUMBER. It waits on a thread
    /// of its own, for the sum of two numbers of seconds turned into milliseconds. From about two million seconds the
    /// result is negative, the wait fails, and nothing catches that. So both are brought into the standard's range.
    /// </remarks>
    public static void Forget(ISCSIServer server, object connection)
    {
        SettleTheCount(CommandsInProgress(connection));

        if (SessionOf(connection) is { } session)
        {
            WaitBefore(session) = Math.Clamp(WaitBefore(session), 0, LongestWaitSeconds);
            WaitAfter(session) = Math.Clamp(WaitAfter(session), 0, LongestWaitSeconds);
        }

        ForgetIt(server, connection);
    }

    /// <summary>Whether whoever is on this connection was let in to the device.</summary>
    public static bool UsesTheDevice(object connection) => SessionOf(connection) is { } session && TargetOf(session) is not null;

    /// <summary>What the library counts the commands of one connection with.</summary>
    public static object CommandsInProgress(object connection) =>
        CommandsInProgressField.GetValue(connection) ?? throw new MissingFieldException(Connection, "RunningSCSICommands");

    /// <summary>Puts back the sign that no command is in progress, when none is.</summary>
    /// <remarks>
    /// 🔴 THE LIBRARY TAKES THE SIGN AWAY AND NEVER GIVES IT BACK. For a write whose data are still on their way
    /// it adds zero commands to its count, which removes the sign that there are none. If the data never come,
    /// everybody who waits for that sign waits for ever: the end of the connection, a logout, and the next login of
    /// the same Windows. Measured 2026-12-23, and read in the library.
    ///
    /// Only for the thread that reads the connection, because nobody else adds commands to the count.
    /// </remarks>
    public static void SettleTheCount(object commandsInProgress)
    {
        if (Volatile.Read(ref CountOf(commandsInProgress)) == 0)
        {
            _ = SignOf(commandsInProgress).Set();
        }
    }

    /// <summary>Ends the thread the library starts for every target of its own, which nothing else ends.</summary>
    /// <remarks>
    /// The thread holds the target with every byte of the device. Measured 2026-12-24: after five runs in one
    /// process all five devices were still in memory. The window is such a process.
    /// </remarks>
    public static void EndCommands(SCSITarget target)
    {
        object waiting = typeof(SCSITarget).GetField("m_commandQueue", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target)
            ?? throw new MissingFieldException(nameof(SCSITarget), "m_commandQueue");
        MethodInfo abort = waiting.GetType().GetMethod("Abort") ?? throw new MissingMethodException(waiting.GetType().FullName, "Abort");
        _ = abort.Invoke(waiting, null);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "HandleConnectionTermination")]
    private static extern void ForgetIt(ISCSIServer server, [UnsafeAccessorType(Connection)] object connection);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "DefaultTime2Wait")]
    private static extern ref int WaitBefore([UnsafeAccessorType(Session)] object session);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "DefaultTime2Retain")]
    private static extern ref int WaitAfter([UnsafeAccessorType(Session)] object session);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_Session")]
    [return: UnsafeAccessorType(Session)]
    private static extern object? SessionOf([UnsafeAccessorType(Connection)] object connection);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Target")]
    private static extern ref ISCSITarget? TargetOf([UnsafeAccessorType(Session)] object session);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_count")]
    private static extern ref int CountOf([UnsafeAccessorType(Latch)] object latch);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "m_waitHandle")]
    private static extern ref EventWaitHandle SignOf([UnsafeAccessorType(Latch)] object latch);
}
