using System.Collections;

namespace VisualWeb.Engine.Dom;

/// <summary>
/// Transaction-local child sequence with linear-time prefix draining. Cursor
/// repair still sees each logical removal, without copying the remaining suffix.
/// ICollection lets commit copy into already-reserved native storage without
/// allocating an enumerator after the final cancellation check.
/// </summary>
internal sealed class DomProjectedChildList : IReadOnlyList<DomNode>, ICollection<DomNode>
{
    private readonly List<DomNode> nodes = [];
    private int first;

    public int Count => nodes.Count - first;
    internal DomNode? LastChild => Count == 0 ? null : nodes[^1];
    public DomNode this[int index] => (uint)index < (uint)Count
        ? nodes[first + index] : throw new ArgumentOutOfRangeException(nameof(index));
    public bool IsReadOnly => false;

    public void Add(DomNode node) => nodes.Add(node);
    public void Clear() { nodes.Clear(); first = 0; }
    public bool Contains(DomNode node) => nodes.IndexOf(node, first) >= 0;
    public void CopyTo(DomNode[] array, int arrayIndex) => nodes.CopyTo(first, array, arrayIndex, Count);

    internal int RemovalWork(int index)
        => index == 0 ? Count == 1 ? nodes.Count : 1 : Count - index;

    internal void RemoveAt(int index)
    {
        if (index != 0) { nodes.RemoveAt(first + index); }
        else if (Count == 1) { Clear(); }
        else { nodes[first++] = null!; }
    }

    internal int InsertionWork(int index, int count)
        => checked(count + (count > nodes.Capacity - nodes.Count ? nodes.Count : Count - index));

    internal void InsertRange(int index, DomNode[] inserted) => nodes.InsertRange(first + index, inserted);

    public bool Remove(DomNode node)
    {
        var index = nodes.IndexOf(node, first);
        if (index < 0) { return false; }
        RemoveAt(index - first);
        return true;
    }

    public IEnumerator<DomNode> GetEnumerator()
    {
        for (var index = first; index < nodes.Count; index++) { yield return nodes[index]; }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
