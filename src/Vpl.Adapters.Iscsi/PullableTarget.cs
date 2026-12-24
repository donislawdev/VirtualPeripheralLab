using SCSI;

namespace Vpl.Adapters.Iscsi;

/// <summary>The device as the initiator sees it, with a cable that can be pulled - ADR-68.</summary>
/// <remarks>
/// 🔴 WINDOWS REFUSES TO REMOVE A DISK A PROGRAM HOLDS OPEN, AND CANNOT REFUSE ONE THAT HAS GONE. While
/// the device is there this passes every command on untouched. After it has gone, every answer says
/// that there is no such device, and Windows notices on its next look - which
/// <see cref="StorageRescan"/> asks for.
///
/// It stands in front of <see cref="VplScsiTarget"/> rather than inside it, because what a device does
/// and whether it is there are two questions. Two things take it away: the release, when Windows
/// keeps refusing, and abrupt-disconnect (ADR-76). On the hot path it costs two reads of a field and
/// one call.
/// </remarks>
/// <param name="device">What answers while the device is there.</param>
/// <param name="presence">Whether it is.</param>
internal sealed class PullableTarget(SCSITarget device, DevicePresence presence) : SCSITarget
{
    private volatile bool _closed;

    /// <summary>Passes nothing on from now on, because Windows has another way in (<see cref="DeviceFront"/>).</summary>
    public void Close() => _closed = true;

    /// <inheritdoc/>
    public override SCSIStatusCodeName ExecuteCommand(
        byte[] commandBytes, LUNStructure lun, byte[] data, out byte[] response) =>
        presence.IsGone || _closed
            ? AnswerAsAbsent(commandBytes, out response)
            : device.ExecuteCommand(commandBytes, lun, data, out response);

    /// <summary>What a device that is gone answers.</summary>
    /// <remarks>
    /// The two commands Windows finds devices with get the standard's own "nothing here", as an answer.
    /// Everything else is refused as LOGICAL UNIT NOT SUPPORTED, an empty command block included - the
    /// bytes come from any process on the machine.
    /// </remarks>
    private static SCSIStatusCodeName AnswerAsAbsent(byte[] commandBytes, out byte[] response)
    {
        switch (commandBytes)
        {
            case [ScsiAnswers.ReportLunsOpcode, ..]:
                response = ScsiAnswers.NoUnits();
                return SCSIStatusCodeName.Good;
            case [ScsiAnswers.InquiryOpcode, ..]:
                response = ScsiAnswers.InquiryForAnAbsentUnit();
                return SCSIStatusCodeName.Good;
            default:
                response = SenseDataParameter.GetIllegalRequestInvalidLUNSenseData().GetBytes();
                return SCSIStatusCodeName.CheckCondition;
        }
    }
}
