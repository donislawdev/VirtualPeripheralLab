using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>Asks Windows to look at its storage devices again.</summary>
/// <remarks>
/// 🔴 THIS IS HOW WINDOWS LEARNS THAT OUR DEVICE IS GONE - ADR-68. The device answers that it is not
/// there, and nothing asks it until somebody does. Measured 2026-12-22: Windows then removes the disk
/// after 0.06 to 1.03 s, without asking the programs that hold it.
///
/// ⚠️ IT ASKS ABOUT EVERY DISK ON THE MACHINE AND CHANGES NONE OF THEM. It is what "Rescan Disks" in
/// Disk Management does. Every device answers for itself, and only ours answers that it is gone.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class StorageRescan
{
    /// <summary>Asks once. A refusal is an answer and never an exception.</summary>
    /// <remarks>
    /// 🔴 THE CLASS IS ASKED, NOT ITS OBJECTS. The method belongs to the class, which has no objects at
    /// all, so a loop over them asks nobody and looks like success - measured 2026-12-22.
    /// </remarks>
    /// <returns>Whether Windows accepted the request.</returns>
    public static bool Ask()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(
                scope, new ObjectQuery("SELECT * FROM meta_class WHERE __CLASS = 'MSFT_StorageSetting'"));
            using ManagementObjectCollection found = searcher.Get();

            foreach (ManagementClass setting in found.OfType<ManagementClass>())
            {
                using (setting)
                {
                    using ManagementBaseObject? result = setting.InvokeMethod("UpdateHostStorageCache", null, null);
                    return result?["ReturnValue"] is uint code && code == 0;
                }
            }

            return false;
        }
        catch (Exception refused) when (refused is ManagementException or UnauthorizedAccessException or COMException)
        {
            // The disk stays, so the logout after this is refused again and the release says that the
            // device is still attached.
            return false;
        }
    }
}
