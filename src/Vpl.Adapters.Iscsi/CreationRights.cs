using System.Runtime.Versioning;
using System.Security.Principal;

namespace Vpl.Adapters.Iscsi;

/// <summary>The rights a process needs before it can create a device.</summary>
[SupportedOSPlatform("windows")]
internal static class CreationRights
{
    /// <summary>Whether this process holds administrator rights.</summary>
    /// <remarks>
    /// 🔴 Asked directly rather than inferred from a failure, and that is the whole
    /// point. Measured on the test machine: a process without these rights asking
    /// about the iSCSI service is told "Cannot find any service with service name
    /// 'MSiSCSI'" - the system claims the service DOES NOT EXIST. A tool that passed
    /// that message on would tell the user something false about their own computer.
    /// </remarks>
    public static bool Held()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
