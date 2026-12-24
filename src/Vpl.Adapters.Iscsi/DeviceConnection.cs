using System.Net.Sockets;
using ISCSI;
using ISCSI.Server;

namespace Vpl.Adapters.Iscsi;

/// <summary>One connection to the device: read by this program, understood by the library.</summary>
/// <remarks>
/// 🔴 READ HERE, BECAUSE THE LIBRARY CATCHES NONE OF ITS OWN FAILURES. What arrives is not ours to choose. Windows
/// sends it, and any program on this machine can (threat model 5b). Left to the library, one message it cannot
/// read ends the process in the middle of a run (measured 2026-12-23). Read here, it ends the connection it came
/// on, and nobody else notices.
///
/// A CONNECTION ENDS IN ONE PLACE, on the thread that reads it. Whoever wants it over closes the socket.
/// </remarks>
internal sealed class DeviceConnection
{
    /// <summary>How long the answer to a logout gets to be sent, which takes less than a millisecond.</summary>
    private static readonly TimeSpan LastAnswer = TimeSpan.FromMilliseconds(250);

    private readonly ISCSIServer _library;
    private readonly Socket _socket;
    private readonly Action<DeviceConnection> _ended;
    private readonly ISCSIConnectionReceiveBuffer _received;
    private readonly object _commandsInProgress;
    private readonly Thread _reading;
    private readonly Thread _answering;

    /// <summary>The library's own record of this connection.</summary>
    private readonly object _record = LibraryInternals.NewConnection();

    private Exception? _failure;

    /// <param name="library">What understands the messages.</param>
    /// <param name="socket">Where they come from. This connection closes it.</param>
    /// <param name="ended">Told on the connection's own thread that it is over.</param>
    public DeviceConnection(ISCSIServer library, Socket socket, Action<DeviceConnection> ended)
    {
        _library = library;
        _socket = socket;
        _ended = ended;
        LibraryInternals.SocketOf(_record) = socket;
        _received = LibraryInternals.ReceivedBy(_record);
        _commandsInProgress = LibraryInternals.CommandsInProgress(_record);
        _reading = new Thread(Read) { IsBackground = true, Name = "vpl device connection" };
        _answering = new Thread(Answer) { IsBackground = true, Name = "vpl device answers" };
    }

    /// <summary>What the library failed on, or null when it did not.</summary>
    public Exception? Failure => Volatile.Read(ref _failure);

    /// <summary>Whether whoever is on it was let in to the device.</summary>
    public bool UsesTheDevice => LibraryInternals.UsesTheDevice(_record);

    /// <summary>Whether this is the connection the library knows by this record.</summary>
    public bool IsKnownAs(object? record) => ReferenceEquals(_record, record);

    public void Start()
    {
        _answering.Start();
        _reading.Start();
    }

    /// <summary>Ends the connection, from any thread.</summary>
    /// <param name="failure">What the library failed on, or null when the device is being released.</param>
    public void CutOff(Exception? failure = null)
    {
        _ = Interlocked.CompareExchange(ref _failure, failure, null);
        _socket.Dispose();
    }

    /// <summary>Waits for a connection that has been cut off to be over.</summary>
    /// <returns>Whether it is.</returns>
    public bool IsOverWithin(TimeSpan patience) => _reading.Join(patience);

    private void Read()
    {
        EndIfItFails(ReadUntilItEnds);
        EndIfItFails(() => LibraryInternals.Forget(_library, _record));
        _ended(this);
    }

    private void Answer() => EndIfItFails(() => LibraryInternals.SendAnswers(_library, _record));

    private void ReadUntilItEnds()
    {
        // An answer is short and waited for, so it is sent at once and not held back to be joined with the next.
        _socket.NoDelay = true;

        while (ReceiveOneMessage() is > 0 and int length)
        {
            _received.SetNumberOfBytesReceived(length);
            LibraryInternals.ReadMessage(_library, _record);
            LibraryInternals.SettleTheCount(_commandsInProgress);

            if (MessageHeader.SaysGoodbye(_received.Buffer) && _answering.Join(LastAnswer))
            {
                return;
            }
        }
    }

    /// <summary>Waits for a whole message.</summary>
    /// <remarks>
    /// One and never more, although the socket may hold several, so that what each one did to the library's record
    /// is put right before the next is read (<see cref="LibraryInternals.SettleTheCount"/>).
    /// </remarks>
    /// <returns>Its length, or zero when the other side has said its last.</returns>
    private int ReceiveOneMessage()
    {
        byte[] message = _received.Buffer;

        if (!Receive(message.AsSpan(0, MessageHeader.Bytes)))
        {
            return 0;
        }

        int length = ISCSIPDU.GetPDULength(message);

        if (length > message.Length)
        {
            throw new InvalidDataException($"A message of {length} bytes is longer than the {message.Length} this device has said it takes.");
        }

        MessageHeader.MakeTheUnitReadable(message);
        return Receive(message.AsSpan(MessageHeader.Bytes, length - MessageHeader.Bytes)) ? length : 0;
    }

    private bool Receive(Span<byte> part)
    {
        while (!part.IsEmpty)
        {
            int count = _socket.Receive(part);

            if (count == 0)
            {
                return false;
            }

            part = part[count..];
        }

        return true;
    }

    /// <summary>Does one part of the work. Whatever it fails on ends this connection and nothing else.</summary>
    private void EndIfItFails(Action work)
    {
        try
        {
            work();
        }
        catch (Exception gone) when (gone is SocketException or ObjectDisposedException)
        {
            // The other side left, or this one closed the connection.
        }
#pragma warning disable CA1031 // everything: what arrives is not ours to choose, and a throw here would end the program
        catch (Exception failure)
#pragma warning restore CA1031
        {
            CutOff(failure);
        }
    }
}
