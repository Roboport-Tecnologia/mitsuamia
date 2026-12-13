using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>A node of a kind this layer has no class for: an extension's (a
/// platform's native view), made through <c>Mitsuamia.Interop</c>. It takes what
/// every node does, and is added and laid out as any.</summary>
public sealed class ForeignNode : Node
{
    /// <summary>Adopts a node made through <c>Mitsuamia.Interop</c>: it's this layer's
    /// from now on, events included.</summary>
    public ForeignNode(MimiNode handle)
        : base(handle) { }
}
