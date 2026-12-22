using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Vpl.Adapters.Launch;

/// <summary>
/// The extra instructions Windows takes when it creates a process: the job it is born in and the
/// only handles it may inherit.
/// </summary>
/// <remarks>
/// Both are documented for UpdateProcThreadAttribute, the job list from Windows 10 on. The memory
/// behind each value has to stay in place until the list itself is deleted, which is why this type
/// owns both and frees them together.
/// </remarks>
internal sealed class StartAttributes : IDisposable
{
    /// <summary>PROC_THREAD_ATTRIBUTE_HANDLE_LIST.</summary>
    private const nint InheritedHandles = 0x00020002;

    /// <summary>PROC_THREAD_ATTRIBUTE_JOB_LIST.</summary>
    private const nint JobsToJoin = 0x0002000D;

    /// <summary>The two attributes above. Room in the list is asked for by number.</summary>
    private const int MostAttributes = 2;

    private readonly List<IntPtr> values = [];
    private bool initialized;

    private StartAttributes()
    {
    }

    /// <summary>The list, as the start request points at it.</summary>
    public IntPtr List { get; private set; }

    /// <summary>Builds the list.</summary>
    /// <param name="job">The job the process is created in, or zero for none.</param>
    /// <param name="inherited">The handles the process receives. Every other handle of ours stays ours.</param>
    /// <exception cref="Win32Exception">Windows refused one of the steps.</exception>
    public static StartAttributes For(IntPtr job, IReadOnlyList<IntPtr> inherited)
    {
        var attributes = new StartAttributes();

        try
        {
            attributes.Reserve();
            attributes.Set(InheritedHandles, inherited);

            if (job != IntPtr.Zero)
            {
                attributes.Set(JobsToJoin, [job]);
            }

            return attributes;
        }
        catch (Win32Exception)
        {
            attributes.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (this.initialized)
        {
            DeleteProcThreadAttributeList(this.List);
            this.initialized = false;
        }

        foreach (IntPtr value in this.values)
        {
            Marshal.FreeHGlobal(value);
        }

        this.values.Clear();
        Marshal.FreeHGlobal(this.List);
        this.List = IntPtr.Zero;
    }

    /// <summary>Asks how much memory the list needs, takes it and prepares it.</summary>
    /// <remarks>The first call always refuses. It is how Windows says the size.</remarks>
    private void Reserve()
    {
        nuint size = 0;
        if (!InitializeProcThreadAttributeList(IntPtr.Zero, MostAttributes, 0, ref size) && size == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        this.List = Marshal.AllocHGlobal((nint)size);
        this.initialized = InitializeProcThreadAttributeList(this.List, MostAttributes, 0, ref size);

        if (!this.initialized)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private void Set(nint attribute, IReadOnlyList<IntPtr> handles)
    {
        IntPtr value = Marshal.AllocHGlobal(handles.Count * IntPtr.Size);
        this.values.Add(value);
        Marshal.Copy([.. handles], 0, value, handles.Count);

        if (!UpdateProcThreadAttribute(
                this.List, 0, attribute, value, (nuint)(handles.Count * IntPtr.Size), IntPtr.Zero, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, uint flags, ref nuint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateProcThreadAttribute(
        IntPtr list, uint flags, nint attribute, IntPtr value, nuint size, IntPtr previous, IntPtr returnedSize);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(IntPtr list);
}
