using System.Collections.Concurrent;
using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>Carries out the commands of the device one after another, on a thread of its own.</summary>
/// <remarks>
/// The library has a queue like this one. It never ends its thread, which keeps the device in memory after the
/// run, and a failure while it hands an answer over ends the program (<see cref="LibraryInternals"/>).
///
/// EVERY COMMAND TAKEN IS ANSWERED, also after the end, when it is no longer carried out. The library counts what
/// it has not heard back about, and whoever ends a connection waits for that count.
/// </remarks>
/// <param name="device">What carries them out.</param>
internal sealed class CommandQueue(PullableTarget device) : SCSITargetInterface
{
    private readonly BlockingCollection<QueuedCommand> _waiting = [];

    /// <summary>
    /// Null once the device is released. What still waits is then answered at once, where a slow device would hold
    /// the release for as long as each of them takes.
    /// </summary>
    private volatile PullableTarget? _device = device;

    private Action<object?, Exception>? _cannotAnswer;

    /// <summary>One command and whom to answer.</summary>
    private readonly record struct QueuedCommand(byte[] Command, LUNStructure Unit, byte[] Data, object Task, OnCommandCompleted Answer);

    /// <inheritdoc/>
    /// <remarks>Never raised. <see cref="VplScsiTarget"/> gives the identity itself, from the scenario.</remarks>
    event EventHandler<StandardInquiryEventArgs> SCSITargetInterface.OnStandardInquiry
    {
        add { /* never raised, so nobody is remembered */ }
        remove { /* nobody was remembered */ }
    }

    /// <inheritdoc/>
    event EventHandler<UnitSerialNumberInquiryEventArgs> SCSITargetInterface.OnUnitSerialNumberInquiry
    {
        add { /* never raised, so nobody is remembered */ }
        remove { /* nobody was remembered */ }
    }

    /// <inheritdoc/>
    event EventHandler<DeviceIdentificationInquiryEventArgs> SCSITargetInterface.OnDeviceIdentificationInquiry
    {
        add { /* never raised, so nobody is remembered */ }
        remove { /* nobody was remembered */ }
    }

    /// <summary>Begins to carry out what comes.</summary>
    /// <param name="cannotAnswer">
    /// Told which of the library's connections an answer could not be handed to, and why. That connection has lost
    /// a command for good, so there is nothing left to do but close it.
    /// </param>
    public void Start(Action<object?, Exception> cannotAnswer)
    {
        _cannotAnswer = cannotAnswer;
        new Thread(CarryOut) { IsBackground = true, Name = "vpl device commands" }.Start();
    }

    /// <summary>Carries out nothing more. The command in progress is finished first, by the thread it runs on.</summary>
    public void Close()
    {
        _device = null;
        _waiting.CompleteAdding();
    }

    /// <inheritdoc/>
    void SCSITargetInterface.QueueCommand(byte[] commandBytes, LUNStructure lun, byte[] data, object task, OnCommandCompleted OnCommandCompleted)
    {
        var command = new QueuedCommand(commandBytes, lun, data, task, OnCommandCompleted);

        try
        {
            _waiting.Add(command);
        }
        catch (InvalidOperationException)
        {
            // The device is being released, and nobody is left to hear of it but the library's own count.
            Answer(command, SCSIStatusCodeName.Busy, []);
        }
    }

    /// <inheritdoc/>
    public SCSIStatusCodeName ExecuteCommand(byte[] commandBytes, LUNStructure lun, byte[] data, out byte[] response)
    {
        if (_device is { } here)
        {
            return here.ExecuteCommand(commandBytes, lun, data, out response);
        }

        response = [];
        return SCSIStatusCodeName.Busy;
    }

    private void CarryOut()
    {
        foreach (QueuedCommand command in _waiting.GetConsumingEnumerable())
        {
            // Outside of what is caught below. A failure in here is a defect of this program, and the last resort
            // of the program releases the device and says so.
            SCSIStatusCodeName status = ExecuteCommand(command.Command, command.Unit, command.Data, out byte[] response);
            Answer(command, status, response);
        }
    }

    private void Answer(QueuedCommand command, SCSIStatusCodeName status, byte[] response)
    {
        try
        {
            command.Answer(status, response, command.Task);
        }
#pragma warning disable CA1031 // everything: this is the library's code, and a throw here would end the program
        catch (Exception failure)
#pragma warning restore CA1031
        {
            _cannotAnswer?.Invoke(command.Answer.Target, failure);
        }
    }
}
