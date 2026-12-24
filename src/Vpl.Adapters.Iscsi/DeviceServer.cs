using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using ISCSI.Server;

namespace Vpl.Adapters.Iscsi;

/// <summary>Serves one device over loopback to whoever connects.</summary>
/// <remarks>
/// The port and every connection are this program's, and the library gets what has been read from them. Why is
/// said in <see cref="DeviceConnection"/>. The library's own way to listen is never used.
/// </remarks>
internal sealed class DeviceServer : IDisposable
{
    /// <summary>How many connections of the device's user the library may fail on before the program gives up.</summary>
    /// <remarks>
    /// A limit, because Windows repeats a command it got no answer to. If that command is the one the library
    /// fails on, connecting again would go on for ever while the application under test waits.
    /// </remarks>
    private const int MostBroken = 5;

    /// <summary>How many connections may wait to be accepted. One is usual.</summary>
    private const int WaitingToBeAccepted = 16;

    /// <summary>How long one connection gets to end, which takes milliseconds, before the next look.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    /// <summary>How many looks, over all connections, until they are left to end by themselves.</summary>
    private const int EndLooks = 20;

    private readonly ISCSIServer _library = new();
    private readonly CommandQueue _commands;
    private readonly IPEndPoint _address;
    private readonly Socket _port = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

    private readonly Action<Exception> _giveUp;

    private readonly Lock _gate = new();
    private readonly List<DeviceConnection> _connections = [];
    private bool _closed;
    private int _broken;

    /// <param name="targetName">The name Windows logs in to.</param>
    /// <param name="device">What is behind it.</param>
    /// <param name="address">Where to answer.</param>
    /// <param name="giveUp">What to do instead of ending the program, for a test.</param>
    public DeviceServer(string targetName, VplScsiTarget device, IPEndPoint address, Action<Exception>? giveUp = null)
    {
        // Nobody catches what is thrown here, so the last resort of the program releases the device and says what
        // happened.
        _giveUp = giveUp ?? ExceptionDispatchInfo.Throw;
        _commands = new CommandQueue(new PullableTarget(device, device.Presence));
        _library.AddTarget(DeviceFront.For(targetName, _commands));
        _address = address;
    }

    /// <summary>Whether a connection of the device's user was closed because the library failed on what came over it.</summary>
    public bool ConnectionWasRebuilt => Volatile.Read(ref _broken) > 0;

    /// <summary>Starts answering.</summary>
    /// <exception cref="SocketException">The address is taken.</exception>
    public void Start()
    {
        _port.Bind(_address);
        _port.Listen(WaitingToBeAccepted);
        _commands.Start(CannotAnswer);
        new Thread(Accept) { IsBackground = true, Name = "vpl device port" }.Start();
    }

    /// <summary>Stops answering. Everything still connected is cut off.</summary>
    public void Dispose()
    {
        DeviceConnection[] open;

        lock (_gate)
        {
            _closed = true;
            open = [.. _connections];
        }

        _port.Dispose();
        _commands.Close();
        Array.ForEach(open, connection => connection.CutOff());

        for (int look = 0; look < EndLooks && Array.Exists(open, connection => !connection.IsOverWithin(Pause)); look++)
        {
            // The look itself waits.
        }
    }

    private void Accept()
    {
        while (true)
        {
            try
            {
                Take(_port.Accept());
            }
            catch (Exception missed) when (missed is SocketException or ObjectDisposedException)
            {
                if (IsClosed())
                {
                    return;
                }

                // Whoever was connecting has gone before being accepted. The next one is not concerned. The pause is
                // for a failure that would come back at once, when the machine has run out of something.
                Thread.Sleep(Pause);
            }
        }
    }

    private bool IsClosed()
    {
        lock (_gate)
        {
            return _closed;
        }
    }

    private void Take(Socket socket)
    {
        var connection = new DeviceConnection(_library, socket, OnEnded);

        lock (_gate)
        {
            if (_closed)
            {
                socket.Dispose();
                return;
            }

            _connections.Add(connection);
            connection.Start();
        }
    }

    private void CannotAnswer(object? record, Exception failure)
    {
        lock (_gate)
        {
            _connections.Find(connection => connection.IsKnownAs(record))?.CutOff(failure);
        }
    }

    private void OnEnded(DeviceConnection connection)
    {
        lock (_gate)
        {
            _ = _connections.Remove(connection);

            // A stranger's connection costs nobody but the stranger, so it is neither counted nor told.
            if (_closed || connection.Failure is null || !connection.UsesTheDevice)
            {
                return;
            }
        }

        if (Interlocked.Increment(ref _broken) > MostBroken)
        {
            _giveUp(connection.Failure);
        }
    }
}
