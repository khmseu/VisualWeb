namespace VisualWeb.Engine.Dom;

/// <summary>A live, renderer-local DOM Standard NodeIterator.</summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-nodeiterator"/> and
/// <see href="https://dom.spec.whatwg.org/#concept-nodeiterator-traverse"/>.
/// This native API does not expose a script binding.
/// </remarks>
public sealed class DomNodeIterator
{
    private readonly Func<DomNode, DomFilterResult>? filter;
    private readonly Registration registration;
    private NodePointer reference;
    private Candidate? candidateReference;
    private bool isFiltering;

    internal DomNodeIterator(DomNode root, uint whatToShow, Func<DomNode, DomFilterResult>? filter)
    {
        Root = root;
        reference = new NodePointer(root, PointerBefore: true);
        WhatToShow = whatToShow;
        this.filter = filter;
        registration = new Registration(this);
        root.NodeDocument.NodeIterators.Register(this);
    }

    /// <summary>The traversal root; identity is preserved while detached.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-root"/>.</remarks>
    public DomNode Root { get; }

    /// <summary>The node-type bitmask applied before invoking <see cref="Filter"/>.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-whattoshow"/>.</remarks>
    public uint WhatToShow { get; }

    /// <summary>The optional native filter; the original delegate identity is retained.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-filter"/>.</remarks>
    public Func<DomNode, DomFilterResult>? Filter => filter;

    /// <summary>The live reference node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-referencenode"/>.</remarks>
    public DomNode ReferenceNode => reference.Node;

    /// <summary>Whether the iterator's pointer is before <see cref="ReferenceNode"/>.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-pointerbeforereferencenode"/>.</remarks>
    public bool PointerBeforeReferenceNode => reference.PointerBefore;

    /// <summary>Returns the next accepted node in live tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-nextnode"/>.</remarks>
    public DomNode? NextNode() => Traverse(next: true, new TraversalBudget(int.MaxValue, default));

    /// <summary>Returns the previous accepted node in live tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-previousnode"/>.</remarks>
    public DomNode? PreviousNode() => Traverse(next: false, new TraversalBudget(int.MaxValue, default));

    /// <summary>Does nothing; retained for compatibility with the DOM Standard interface.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-nodeiterator-detach"/>.</remarks>
    public void Detach() { }

    internal DomNode? Traverse(string operation, int maxWork, TraversalWork shared,
        CancellationToken cancellationToken, Action<DomNode>? beforeCommit = null)
    {
        ArgumentNullException.ThrowIfNull(shared);
        var budget = new TraversalBudget(maxWork, cancellationToken, shared);
        return operation switch
        {
            "next" => Traverse(next: true, budget, beforeCommit),
            "previous" => Traverse(next: false, budget, beforeCommit),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private DomNode? Traverse(bool next, TraversalBudget budget, Action<DomNode>? beforeCommit = null)
    {
        var candidate = new Candidate(reference, candidateReference);
        candidateReference = candidate;
        try
        {
            DomNode? result = null;
            while (true)
            {
                var pointer = candidate.Pointer;
                if (next)
                {
                    if (pointer.PointerBefore)
                    {
                        candidate.Pointer = pointer with { PointerBefore = false };
                    }
                    else if (FindFollowing(pointer.Node, budget) is { } following)
                    {
                        candidate.Pointer = new NodePointer(following, PointerBefore: false);
                    }
                    else
                    {
                        break;
                    }
                }
                else if (pointer.PointerBefore)
                {
                    if (FindPreceding(pointer.Node, budget) is { } preceding)
                    {
                        candidate.Pointer = new NodePointer(preceding, PointerBefore: true);
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    candidate.Pointer = pointer with { PointerBefore = true };
                }

                var node = candidate.Pointer.Node;
                var filterResult = FilterNode(node, budget);
                budget.CheckCancellation();
                if (filterResult == DomFilterResult.Accept)
                {
                    beforeCommit?.Invoke(node);
                    budget.CheckCancellation();
                    reference = candidate.Pointer;
                    result = node;
                    break;
                }
            }

            return result;
        }
        finally
        {
            candidateReference = candidate.Previous;
        }
    }

    private DomFilterResult FilterNode(DomNode node, TraversalBudget budget)
    {
        if (isFiltering)
        {
            throw new DomException(DomError.InvalidState, "NodeIterator filter is already active.");
        }

        budget.Consume();
        var bit = 1u << ((int)node.NodeType - 1);
        if ((WhatToShow & bit) == 0)
        {
            return DomFilterResult.Skip;
        }

        if (filter is null)
        {
            return DomFilterResult.Accept;
        }

        isFiltering = true;
        try
        {
            return filter(node);
        }
        finally
        {
            isFiltering = false;
        }
    }

    private DomNode? FindFollowing(DomNode node, TraversalBudget budget)
    {
        if (GetChild(node, first: true, budget) is { } child)
        {
            return child;
        }

        DomNode? current = node;
        while (current is not null && !ReferenceEquals(current, Root))
        {
            if (GetSibling(current, next: true, budget) is { } sibling)
            {
                return sibling;
            }

            current = GetParent(current, budget);
        }

        return null;
    }

    private DomNode? FindPreceding(DomNode node, TraversalBudget budget)
    {
        if (ReferenceEquals(node, Root))
        {
            return null;
        }

        if (GetSibling(node, next: false, budget) is { } sibling)
        {
            node = sibling;
            while (GetChild(node, first: false, budget) is { } child)
            {
                node = child;
            }

            return node;
        }

        var parent = GetParent(node, budget);
        return parent is not null && IsWithinRoot(parent, budget) ? parent : null;
    }

    private bool IsWithinRoot(DomNode node, TraversalBudget budget)
    {
        DomNode? current = node;
        while (current is not null)
        {
            if (ReferenceEquals(current, Root))
            {
                return true;
            }

            current = GetParent(current, budget);
        }

        return false;
    }

    internal static void BeforeNodeRemoval(DomNode node)
        => node.NodeDocument.NodeIterators.BeforeNodeRemoval(node);

    internal static void MoveIteratorsForAdoption(DomNode subtree, DomDocument oldDocument, DomDocument newDocument)
    {
        if (!ReferenceEquals(oldDocument, newDocument))
        {
            oldDocument.NodeIterators.MoveSubtree(subtree, newDocument);
        }
    }

    private void AdjustForPreRemoval(DomNode toBeRemovedNode)
    {
        reference = AdjustPointer(reference, toBeRemovedNode);
        for (var candidate = candidateReference; candidate is not null; candidate = candidate.Previous)
        {
            candidate.Pointer = AdjustPointer(candidate.Pointer, toBeRemovedNode);
        }
    }

    private NodePointer AdjustPointer(NodePointer pointer, DomNode toBeRemovedNode)
    {
        if (!IsInclusiveAncestor(toBeRemovedNode, pointer.Node)
            || IsInclusiveAncestor(toBeRemovedNode, Root))
        {
            return pointer;
        }

        if (pointer.PointerBefore && FindFollowingOutsideSubtree(toBeRemovedNode) is { } following)
        {
            return new NodePointer(following, PointerBefore: true);
        }

        var previousSibling = toBeRemovedNode.PreviousSibling;
        var newNode = previousSibling is null
            ? toBeRemovedNode.ParentNode
            : LastInclusiveDescendant(previousSibling);
        return newNode is null ? pointer : new NodePointer(newNode, PointerBefore: false);
    }

    private DomNode? FindFollowingOutsideSubtree(DomNode node)
    {
        while (!ReferenceEquals(node, Root))
        {
            if (node.NextSibling is { } sibling)
            {
                return sibling;
            }

            if (node.ParentNode is not { } parent)
            {
                return null;
            }

            node = parent;
        }

        return null;
    }

    private static DomNode LastInclusiveDescendant(DomNode node)
    {
        while (node.LastChild is { } child)
        {
            node = child;
        }

        return node;
    }

    private static bool IsInclusiveAncestor(DomNode ancestor, DomNode node)
    {
        for (DomNode? current = node; current is not null; current = current.ParentNode)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Registration(DomNodeIterator iterator)
    {
        internal readonly WeakReference<DomNodeIterator> Target = new(iterator);
        internal Registration? Next;
    }

    // Nested calls can reach the filtering active check or terminate at a boundary.
    // Keep each candidate live for pre-removal repair until its traversal returns.
    private sealed class Candidate(NodePointer pointer, Candidate? previous)
    {
        internal NodePointer Pointer = pointer;
        internal Candidate? Previous { get; } = previous;
    }

    /// <summary>Per-node-document weak collection used by the native pre-remove algorithm.</summary>
    internal sealed class IteratorRegistry
    {
        private Registration? first;

        internal void Register(DomNodeIterator iterator)
        {
            PruneCollected();
            iterator.registration.Next = first;
            first = iterator.registration;
        }

        internal void BeforeNodeRemoval(DomNode node)
        {
            Registration? previous = null;
            var entry = first;
            while (entry is not null)
            {
                var next = entry.Next;
                if (!entry.Target.TryGetTarget(out var iterator))
                {
                    Unlink(entry, previous);
                }
                else
                {
                    iterator.AdjustForPreRemoval(node);
                    previous = entry;
                }

                entry = next;
            }
        }

        internal void MoveSubtree(DomNode subtree, DomDocument newDocument)
        {
            Registration? previous = null;
            var entry = first;
            while (entry is not null)
            {
                var next = entry.Next;
                if (!entry.Target.TryGetTarget(out var iterator))
                {
                    Unlink(entry, previous);
                }
                else if (ReferenceEquals(iterator.Root.NodeDocument, subtree.NodeDocument)
                    && IsInclusiveAncestor(subtree, iterator.Root))
                {
                    Unlink(entry, previous);
                    newDocument.NodeIterators.Link(entry);
                }
                else
                {
                    previous = entry;
                }

                entry = next;
            }
        }

        private void PruneCollected()
        {
            Registration? previous = null;
            var entry = first;
            while (entry is not null)
            {
                var next = entry.Next;
                if (!entry.Target.TryGetTarget(out _))
                {
                    Unlink(entry, previous);
                }
                else
                {
                    previous = entry;
                }

                entry = next;
            }
        }

        private void Link(Registration entry)
        {
            entry.Next = first;
            first = entry;
        }

        private void Unlink(Registration entry, Registration? previous)
        {
            if (previous is null)
            {
                first = entry.Next;
            }
            else
            {
                previous.Next = entry.Next;
            }

            entry.Next = null;
        }
    }

    private static DomNode? GetParent(DomNode node, TraversalBudget budget)
    {
        budget.Consume();
        return node.ParentNode;
    }

    private static DomNode? GetChild(DomNode node, bool first, TraversalBudget budget)
    {
        budget.Consume();
        return first ? node.FirstChild : node.LastChild;
    }

    private static DomNode? GetSibling(DomNode node, bool next, TraversalBudget budget)
    {
        budget.Consume();
        if (node.ParentNode is not { } parent)
        {
            return null;
        }

        var children = parent.ChildNodes;
        for (var index = 0; index < children.Count; index++)
        {
            budget.Consume();
            if (ReferenceEquals(children[index], node))
            {
                var siblingIndex = index + (next ? 1 : -1);
                return siblingIndex >= 0 && siblingIndex < children.Count ? children[siblingIndex] : null;
            }
        }

        return null;
    }

    private readonly record struct NodePointer(DomNode Node, bool PointerBefore);

    // Internal native hooks also keep future script bindings on the same bounded traversal path.
    internal sealed class TraversalWork
    {
        private readonly int maxWork;
        internal int Used { get; private set; }

        internal TraversalWork(int maxWork)
        {
            if (maxWork < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxWork));
            }

            this.maxWork = maxWork;
        }

        internal void Consume()
        {
            if (Used >= maxWork)
            {
                throw new InvalidOperationException("NodeIterator traversal work limit exceeded.");
            }

            Used++;
        }
    }

    private sealed class TraversalBudget
    {
        private readonly int maxWork;
        private readonly CancellationToken cancellationToken;
        private readonly TraversalWork? shared;
        private int work;

        internal TraversalBudget(int maxWork, CancellationToken cancellationToken, TraversalWork? shared = null)
        {
            if (maxWork < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxWork));
            }

            this.maxWork = maxWork;
            this.cancellationToken = cancellationToken;
            this.shared = shared;
            CheckCancellation();
        }

        internal void CheckCancellation() => cancellationToken.ThrowIfCancellationRequested();

        internal void Consume()
        {
            CheckCancellation();
            if (work >= maxWork)
            {
                throw new InvalidOperationException("NodeIterator traversal work limit exceeded.");
            }

            shared?.Consume();
            work++;
        }
    }
}
