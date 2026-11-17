using Xunit;

namespace Vpl.Application.Tests;

/// <summary>The use cases register with LastResort, which is one static slot per process.</summary>
/// <remarks>
/// Two tests registering at once would release each other's devices, so every test that drives a
/// use case runs in this collection, one at a time. That is the product's own shape: one run per
/// process, and the last resort is how a failure on another thread reaches it.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class UseCaseCollection
{
    public const string Name = "use cases share the last resort";
}
