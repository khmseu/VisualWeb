namespace VisualWeb.Engine.Dom;

/// <summary>Immutable boundary points over the node types represented by Engine.Dom.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-staticrange"/>.
/// Boundary validity is evaluated against the current tree and may change after mutation.</remarks>
public sealed class DomStaticRange
{
    /// <summary>Create a static range without normalizing its boundary points.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-staticrange-staticrange"/>.</remarks>
    public DomStaticRange(DomNode startContainer, uint startOffset, DomNode endContainer, uint endOffset)
    {
        ArgumentNullException.ThrowIfNull(startContainer);
        ArgumentNullException.ThrowIfNull(endContainer);
        if (startContainer is DomDocumentType || endContainer is DomDocumentType)
        { throw new DomException(DomError.InvalidNodeType, "A doctype cannot be a StaticRange boundary container."); }
        StartContainer = startContainer;
        StartOffset = startOffset;
        EndContainer = endContainer;
        EndOffset = endOffset;
    }

    /// <summary>The unchanged start boundary container.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-startcontainer"/>.</remarks>
    public DomNode StartContainer { get; }

    /// <summary>The unchanged start boundary offset.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-startoffset"/>.</remarks>
    public uint StartOffset { get; }

    /// <summary>The unchanged end boundary container.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-endcontainer"/>.</remarks>
    public DomNode EndContainer { get; }

    /// <summary>The unchanged end boundary offset.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-endoffset"/>.</remarks>
    public uint EndOffset { get; }

    /// <summary>Whether the two stored boundary points are identical.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-collapsed"/>.</remarks>
    public bool Collapsed => ReferenceEquals(StartContainer, EndContainer) && StartOffset == EndOffset;

    /// <summary>Check whether the stored boundaries are valid in the current tree.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#staticrange-valid"/>.</remarks>
    public bool IsValid(CancellationToken cancellationToken = default)
    {
        var budget = new DomNodeIterator.MutationBudget(cancellationToken);
        if (StartOffset > Length(StartContainer) || EndOffset > Length(EndContainer)
            || !DomRange.SameRoot(StartContainer, EndContainer, budget))
        { return false; }
        return DomRange.CompareForMutation(StartContainer, (int)StartOffset, EndContainer, (int)EndOffset, budget) <= 0;
    }

    private static int Length(DomNode node)
        => node is DomCharacterData data ? data.Length : node.ChildNodes.Count;
}
