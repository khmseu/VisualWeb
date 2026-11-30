namespace VisualWeb.Engine.Dom;

/// <summary>Node types included by a native <see cref="DomTreeWalker"/> or <see cref="DomNodeIterator"/> filter.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-nodefilter">NodeFilter</see>.</remarks>
public static class DomNodeFilter
{
    public const uint ShowAll = 0xFFFFFFFF;
    public const uint ShowElement = 0x00000001;
    public const uint ShowAttribute = 0x00000002;
    public const uint ShowText = 0x00000004;
    public const uint ShowCDataSection = 0x00000008;
    public const uint ShowEntityReference = 0x00000010;
    public const uint ShowEntity = 0x00000020;
    public const uint ShowProcessingInstruction = 0x00000040;
    public const uint ShowComment = 0x00000080;
    public const uint ShowDocument = 0x00000100;
    public const uint ShowDocumentType = 0x00000200;
    public const uint ShowDocumentFragment = 0x00000400;
    public const uint ShowNotation = 0x00000800;
}

/// <summary>Result of applying a native TreeWalker or NodeIterator filter to a node.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-nodefilter">filter constants</see>.</remarks>
public enum DomFilterResult : ushort
{
    Accept = 1,
    Reject = 2,
    Skip = 3
}

/// <summary>A live, renderer-local DOM tree traversal cursor.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-treewalker">TreeWalker</see>
/// and <see href="https://dom.spec.whatwg.org/#concept-node-filter">filtering</see>.
/// The script binding supports null, callable and acceptNode-object filters through a private primitive bridge.</remarks>
public sealed class DomTreeWalker
{
    private readonly Func<DomNode, DomFilterResult>? filter;
    private bool isFiltering;
    private DomNode currentNode;

    internal DomTreeWalker(DomNode root, uint whatToShow, Func<DomNode, DomFilterResult>? filter)
    {
        Root = root;
        currentNode = root;
        WhatToShow = whatToShow;
        this.filter = filter;
    }

    /// <summary>The traversal root; identity is preserved even if the root is detached.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-root">root</see>.</remarks>
    public DomNode Root { get; }

    /// <summary>The node-type bitmask used before invoking <see cref="Filter"/>.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-whattoshow">whatToShow</see>.</remarks>
    public uint WhatToShow { get; }

    /// <summary>The optional native node filter; the original delegate identity is retained.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-filter">filter</see>.</remarks>
    public Func<DomNode, DomFilterResult>? Filter => filter;

    /// <summary>The current node. Assignment is unrestricted and does not apply the filter.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-currentnode">currentNode</see>.</remarks>
    public DomNode CurrentNode
    {
        get => currentNode;
        set => currentNode = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Returns the nearest accepted ancestor before the root.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-parentnode">parentNode</see>.</remarks>
    public DomNode? ParentNode() => ParentNode(int.MaxValue, default);

    /// <summary>Returns the first accepted descendant child, traversing skipped nodes.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-firstchild">firstChild</see>.</remarks>
    public DomNode? FirstChild() => FirstChild(int.MaxValue, default);

    /// <summary>Returns the last accepted descendant child, traversing skipped nodes.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-lastchild">lastChild</see>.</remarks>
    public DomNode? LastChild() => LastChild(int.MaxValue, default);

    /// <summary>Returns the nearest accepted preceding sibling or sibling descendant.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-previoussibling">previousSibling</see>.</remarks>
    public DomNode? PreviousSibling() => PreviousSibling(int.MaxValue, default);

    /// <summary>Returns the nearest accepted following sibling or sibling descendant.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-nextsibling">nextSibling</see>.</remarks>
    public DomNode? NextSibling() => NextSibling(int.MaxValue, default);

    /// <summary>Returns the preceding node in filtered tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-previousnode">previousNode</see>.</remarks>
    public DomNode? PreviousNode() => PreviousNode(int.MaxValue, default);

    /// <summary>Returns the following node in filtered tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-treewalker-nextnode">nextNode</see>.</remarks>
    public DomNode? NextNode() => NextNode(int.MaxValue, default);

    internal DomNode? ParentNode(int maxWork, CancellationToken cancellationToken)
        => ParentNode(new TraversalBudget(maxWork, cancellationToken));

    private DomNode? ParentNode(TraversalBudget budget)
    {
        var node = CurrentNode;
        while (node is not null && !ReferenceEquals(node, Root))
        {
            node = GetParent(node, budget);
            if (node is not null && FilterNode(node, budget) == DomFilterResult.Accept)
            {
                Commit(node, budget);
                return node;
            }
        }

        return null;
    }

    internal DomNode? FirstChild(int maxWork, CancellationToken cancellationToken)
        => TraverseChildren(first: true, new TraversalBudget(maxWork, cancellationToken));

    internal DomNode? LastChild(int maxWork, CancellationToken cancellationToken)
        => TraverseChildren(first: false, new TraversalBudget(maxWork, cancellationToken));

    internal DomNode? PreviousSibling(int maxWork, CancellationToken cancellationToken)
        => TraverseSiblings(next: false, new TraversalBudget(maxWork, cancellationToken));

    internal DomNode? NextSibling(int maxWork, CancellationToken cancellationToken)
        => TraverseSiblings(next: true, new TraversalBudget(maxWork, cancellationToken));

    internal DomNode? PreviousNode(int maxWork, CancellationToken cancellationToken)
        => PreviousNode(new TraversalBudget(maxWork, cancellationToken));

    private DomNode? PreviousNode(TraversalBudget budget)
    {
        var node = CurrentNode;
        while (!ReferenceEquals(node, Root))
        {
            var sibling = GetSibling(node, next: false, budget);
            while (sibling is not null)
            {
                node = sibling;
                var result = FilterNode(node, budget);
                while (result != DomFilterResult.Reject)
                {
                    var child = GetChild(node, first: false, budget);
                    if (child is null)
                    {
                        break;
                    }

                    node = child;
                    result = FilterNode(node, budget);
                }

                if (result == DomFilterResult.Accept)
                {
                    Commit(node, budget);
                    return node;
                }

                sibling = GetSibling(node, next: false, budget);
            }

            if (ReferenceEquals(node, Root) || GetParent(node, budget) is not { } parent)
            {
                return null;
            }

            node = parent;
            if (FilterNode(node, budget) == DomFilterResult.Accept)
            {
                Commit(node, budget);
                return node;
            }
        }

        return null;
    }

    internal DomNode? NextNode(int maxWork, CancellationToken cancellationToken)
        => NextNode(new TraversalBudget(maxWork, cancellationToken));

    private DomNode? NextNode(TraversalBudget budget)
    {
        var node = CurrentNode;
        var result = DomFilterResult.Accept;
        while (true)
        {
            while (result != DomFilterResult.Reject)
            {
                var child = GetChild(node, first: true, budget);
                if (child is null)
                {
                    break;
                }

                node = child;
                result = FilterNode(node, budget);
                if (result == DomFilterResult.Accept)
                {
                    Commit(node, budget);
                    return node;
                }
            }

            DomNode? sibling = null;
            var temporary = node;
            while (temporary is not null)
            {
                if (ReferenceEquals(temporary, Root))
                {
                    return null;
                }

                sibling = GetSibling(temporary, next: true, budget);
                if (sibling is not null)
                {
                    break;
                }

                temporary = GetParent(temporary, budget);
            }

            if (sibling is null)
            {
                return null;
            }

            node = sibling;
            result = FilterNode(node, budget);
            if (result == DomFilterResult.Accept)
            {
                Commit(node, budget);
                return node;
            }
        }
    }

    private DomNode? TraverseChildren(bool first, TraversalBudget budget)
    {
        var node = GetChild(CurrentNode, first, budget);
        while (node is not null)
        {
            var result = FilterNode(node, budget);
            if (result == DomFilterResult.Accept)
            {
                Commit(node, budget);
                return node;
            }

            if (result == DomFilterResult.Skip && GetChild(node, first, budget) is { } child)
            {
                node = child;
                continue;
            }

            while (node is not null)
            {
                var sibling = GetSibling(node, first, budget);
                if (sibling is not null)
                {
                    node = sibling;
                    break;
                }

                var parent = GetParent(node, budget);
                if (parent is null || ReferenceEquals(parent, Root) || ReferenceEquals(parent, CurrentNode))
                {
                    return null;
                }

                node = parent;
            }
        }

        return null;
    }

    private DomNode? TraverseSiblings(bool next, TraversalBudget budget)
    {
        var node = CurrentNode;
        if (ReferenceEquals(node, Root))
        {
            return null;
        }

        while (true)
        {
            var sibling = GetSibling(node, next, budget);
            while (sibling is not null)
            {
                node = sibling;
                var result = FilterNode(node, budget);
                if (result == DomFilterResult.Accept)
                {
                    Commit(node, budget);
                    return node;
                }

                sibling = GetChild(node, first: next, budget);
                if (result == DomFilterResult.Reject || sibling is null)
                {
                    sibling = GetSibling(node, next, budget);
                }
            }

            var parent = GetParent(node, budget);
            if (parent is null || ReferenceEquals(parent, Root))
            {
                return null;
            }

            node = parent;
            if (FilterNode(node, budget) == DomFilterResult.Accept)
            {
                return null;
            }
        }
    }

    private DomFilterResult FilterNode(DomNode node, TraversalBudget budget)
    {
        if (isFiltering)
        {
            throw new DomException(DomError.InvalidState, "TreeWalker filter is already active.");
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

    private void Commit(DomNode node, TraversalBudget budget)
    {
        budget.CheckCancellation();
        budget.BeforeCommit?.Invoke(node);
        budget.CheckCancellation();
        CurrentNode = node;
    }

    // Internal script integration: shared work persists even when traversal fails or returns null.
    internal sealed class TraversalWork(int maxWork, DomNodeIterator.TraversalWork? shared = null)
    {
        internal int Used { get; private set; }
        internal void Consume()
        {
            if (Used >= maxWork) { throw new InvalidOperationException("TreeWalker traversal work limit exceeded."); }
            shared?.Consume();
            Used++;
        }
    }

    internal DomNode? Traverse(string operation, int maxWork, TraversalWork shared, CancellationToken cancellationToken,
        Action<DomNode> beforeCommit)
    {
        var budget = new TraversalBudget(maxWork, cancellationToken, shared, beforeCommit);
        return operation switch
        {
            "parent" => ParentNode(budget),
            "first-child" => TraverseChildren(true, budget),
            "last-child" => TraverseChildren(false, budget),
            "previous-sibling" => TraverseSiblings(false, budget),
            "next-sibling" => TraverseSiblings(true, budget),
            "previous-node" => PreviousNode(budget),
            "next-node" => NextNode(budget),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private sealed class TraversalBudget
    {
        private readonly int maxWork;
        private readonly CancellationToken cancellationToken;
        private readonly TraversalWork? shared;
        private int work;

        public TraversalBudget(int maxWork, CancellationToken cancellationToken, TraversalWork? shared = null,
            Action<DomNode>? beforeCommit = null)
        {
            if (maxWork < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxWork));
            }

            this.maxWork = maxWork;
            this.cancellationToken = cancellationToken;
            this.shared = shared;
            BeforeCommit = beforeCommit;
            CheckCancellation();
        }

        public Action<DomNode>? BeforeCommit { get; }
        public void CheckCancellation() => cancellationToken.ThrowIfCancellationRequested();

        public void Consume()
        {
            CheckCancellation();
            if (work >= maxWork)
            {
                throw new InvalidOperationException("TreeWalker traversal work limit exceeded.");
            }

            shared?.Consume();
            work++;
        }
    }
}
