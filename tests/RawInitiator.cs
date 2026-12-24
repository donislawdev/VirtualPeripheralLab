using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Vpl.Tests;

/// <summary>Speaks iSCSI to our server byte by byte, so a test can send what no well behaved initiator would.</summary>
/// <remarks>Only ever to this machine: the address is not a parameter.</remarks>
internal sealed class RawInitiator : IDisposable
{
    public const int HeaderBytes = 48;

    /// <summary>The length of the data is three bytes at this place in every header.</summary>
    private const int DataLengthAt = 4;

    private readonly TcpClient _connection = new() { NoDelay = true, ReceiveTimeout = 5_000 };

    private static int _made;

    /// <summary>
    /// What tells this one from the others, as Windows numbers its sessions. Two with the same number are one that
    /// came back, and the library ends the first.
    /// </summary>
    private readonly ushort _number = (ushort)Interlocked.Increment(ref _made);

    /// <summary>Taken once, because the client gives it out only while the other side keeps the connection.</summary>
    private readonly NetworkStream _stream;

    public RawInitiator(int port)
    {
        _connection.Connect(IPAddress.Loopback, port);
        _stream = _connection.GetStream();
    }

    /// <summary>A port nobody listens on at this moment.</summary>
    public static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    /// <summary>Whether a new connection gets in and a command on it is answered.</summary>
    public static bool IsServed(int port, string targetName)
    {
        using RawInitiator? next = GetIn(port, targetName, static inside => inside.IsAnswered());
        return next is not null;
    }

    /// <summary>A new connection that is let in.</summary>
    /// <param name="port">Where the device answers.</param>
    /// <param name="targetName">The device.</param>
    /// <param name="more">Further settings, each written as name=value.</param>
    public static RawInitiator LetIn(int port, string targetName, params string[] more) =>
        GetIn(port, targetName, static _ => true, more) ?? throw new TimeoutException("The device let nobody in.");

    /// <summary>
    /// Tries until it is let in. The device takes one user at a time, and for a moment whoever has just left still
    /// counts as inside: measured, 27 of 400 were turned away that way. The server may also be giving an old
    /// connection up.
    /// </summary>
    private static RawInitiator? GetIn(int port, string targetName, Func<RawInitiator, bool> suits, params string[] more)
    {
        for (long started = Environment.TickCount64; Environment.TickCount64 - started < 15_000;)
        {
            RawInitiator? next = null;

            try
            {
                next = new RawInitiator(port);

                if (LetsIn(next.LogIn(targetName, more)) && suits(next))
                {
                    return next;
                }
            }
            catch (Exception notNow) when (notNow is SocketException or IOException)
            {
                // Nobody listens at this moment, or whoever did has just been stopped.
            }

            next?.Dispose();
            Thread.Sleep(50);
        }

        return null;
    }

    /// <summary>Whether the first command on this connection, after logging in, is carried out.</summary>
    public bool IsAnswered()
    {
        try
        {
            Send(Command(0, [], new byte[16]));
            return Answer() is [0x21, _, _, 0, ..];
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Says that nothing more will come and gives the other side a moment to read what did.</summary>
    public void Finish(int milliseconds)
    {
        _connection.Client.Shutdown(SocketShutdown.Send);
        _connection.ReceiveTimeout = milliseconds;

        while (Answer() is not null)
        {
            // Whatever it says to that.
        }
    }

    /// <summary>Asks to be let in and returns the answer's header.</summary>
    /// <param name="targetName">The device.</param>
    /// <param name="more">Further settings, each written as name=value.</param>
    public byte[]? LogIn(string targetName, params string[] more)
    {
        SendLogin(targetName, more);
        return Answer();
    }

    /// <summary>Asks to be let in, in one step, and does not wait for the answer.</summary>
    /// <param name="targetName">The device, or null to ask only which devices there are.</param>
    /// <param name="more">Further settings, each written as name=value.</param>
    public void SendLogin(string? targetName, params string[] more)
    {
        var header = new byte[HeaderBytes];
        header[0] = 0x43;
        header[1] = 0x87;
        header[8] = 0x40;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(12), _number);
        string[] settings = ["InitiatorName=iqn.2026-08.dev.vpl.tests:raw", .. targetName is null ? (string[])["SessionType=Discovery"] : ["SessionType=Normal", "TargetName=" + targetName],
            .. more, "DefaultTime2Wait=0", "DefaultTime2Retain=0"];

        Send(header, Encoding.ASCII.GetBytes(string.Join('\0', settings) + '\0'));
    }

    /// <summary>Whether the header answers a login and says yes.</summary>
    public static bool LetsIn(byte[]? answer) => answer is [0x23, ..] && answer[36] == 0;

    /// <summary>A command, which is numbered from zero in every session.</summary>
    public static byte[] Command(uint number, ReadOnlySpan<byte> unit, ReadOnlySpan<byte> command, uint expectedBytes = 0, byte flags = 0x80)
    {
        var header = new byte[HeaderBytes];
        header[0] = 0x01;
        header[1] = flags;
        unit.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), number + 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20), expectedBytes);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(24), number);
        command.CopyTo(header.AsSpan(32));
        return header;
    }

    /// <summary>Sends one message. The length of the data is written into the header here.</summary>
    public void Send(byte[] header, ReadOnlySpan<byte> data = default)
    {
        var message = new byte[HeaderBytes + ((data.Length + 3) & ~3)];
        header.CopyTo(message, 0);
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(DataLengthAt), data.Length | (header[DataLengthAt] << 24));
        data.CopyTo(message.AsSpan(HeaderBytes));
        _stream.Write(message);
    }

    /// <summary>Sends several messages without data in one go, so that they arrive together.</summary>
    public void SendTogether(params byte[][] headers) => _stream.Write([.. headers.SelectMany(header => header)]);

    /// <summary>The header of the next answer, or null when the server closed the connection.</summary>
    public byte[]? Answer()
    {
        try
        {
            var header = new byte[HeaderBytes];

            if (_stream.ReadAtLeast(header, HeaderBytes, throwOnEndOfStream: false) < HeaderBytes)
            {
                return null;
            }

            int data = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(DataLengthAt)) & 0xFFFFFF;

            // Asking for nothing is not nothing: on a connection that has just been closed it fails.
            if (data > 0)
            {
                _stream.ReadExactly(new byte[(data + 3) & ~3]);
            }

            return header;
        }
        catch (IOException failure) when (failure.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted })
        {
            return null;
        }
    }

    public void Dispose() => _connection.Dispose();
}
