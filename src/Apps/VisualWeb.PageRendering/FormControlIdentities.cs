using System.Runtime.CompilerServices;
using VisualWeb.Engine.Dom;
using VisualWeb.Ipc.Contracts;

namespace VisualWeb.PageRendering;

/// <summary>Assigns lifetime-bounded control identities without retaining detached elements.</summary>
internal sealed class FormControlIdentities
{
    private sealed record Identity(int Value);
    private readonly ConditionalWeakTable<DomElement, Identity> identities = new();
    private readonly Dictionary<int, WeakReference<DomElement>> elements = [];
    private int allocated;

    public int Get(DomElement element)
    {
        if (identities.TryGetValue(element, out var identity)) { return identity.Value; }
        if (allocated >= RendererProtocol.MaxFormControlIdsPerDocument)
        { throw new PageNavigationException("Per-document form-control identity limit exceeded."); }
        var id = checked(allocated + 1);
        identities.Add(element, new(id));
        elements.Add(id, new(element));
        allocated = id;
        return id;
    }

    public bool TryGetElement(int id, out DomElement? element)
    {
        element = null;
        return elements.TryGetValue(id, out var weak) && weak.TryGetTarget(out element);
    }
}
