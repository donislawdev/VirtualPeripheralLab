using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Vpl.Adapters.Launch;

/// <summary>A handle lent to Windows: its value, and the promise that it stays open meanwhile.</summary>
/// <remarks>
/// A start request names handles by their numbers, and Windows reads those numbers later, when it
/// creates the process. A number on its own keeps nothing open, and Windows gives the number of a
/// closed handle to the next thing opened - which the application would then inherit. The runtime
/// holds a handle this way for the length of one call. This holds it for the length of the request.
/// </remarks>
internal sealed class LentHandle : IDisposable
{
    // Not read only: the marshaller is a struct that remembers whether it has to give the handle back.
    private SafeHandleMarshaller<SafeHandle>.ManagedToUnmanagedIn lent = new();
    private bool givenBack;

    /// <summary>Takes the handle on loan. It is not closed before this is disposed, whoever asks.</summary>
    public LentHandle(SafeHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);

        this.lent.FromManaged(handle);
        Value = this.lent.ToUnmanaged();
    }

    /// <summary>The number Windows knows the handle by. Good until this is disposed.</summary>
    public IntPtr Value { get; }

    /// <summary>Gives the handle back. Closes it when its owner asked for that during the loan.</summary>
    public void Dispose()
    {
        if (!this.givenBack)
        {
            this.givenBack = true;
            this.lent.Free();
        }
    }
}
