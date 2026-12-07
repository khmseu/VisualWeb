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
        var budget = new MutationBudget();
        var plan = root.NodeDocument.NodeIterators.Preflight(budget);
        plan.Add(this, budget);
        plan.PrepareCommit(budget);
        budget.CheckCancellation();
        plan.Commit();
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

    internal DomNode? Traverse(string operation, int maxWork, TraversalWork shared,
        CancellationToken cancellationToken, Action<DomNode, DomNode, bool> validateProspectiveCursor)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(validateProspectiveCursor);
        var budget = new TraversalBudget(maxWork, cancellationToken, shared);
        return operation switch
        {
            "next" => Traverse(true, budget, validateProspectiveCursor: validateProspectiveCursor),
            "previous" => Traverse(false, budget, validateProspectiveCursor: validateProspectiveCursor),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private DomNode? Traverse(bool next, TraversalBudget budget, Action<DomNode>? beforeCommit = null,
        Action<DomNode, DomNode, bool>? validateProspectiveCursor = null)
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
                    var prospective = candidate.Pointer;
                    validateProspectiveCursor?.Invoke(node, prospective.Node, prospective.PointerBefore);
                    if (validateProspectiveCursor is not null && prospective != candidate.Pointer)
                    {
                        throw new DomException(DomError.InvalidState, "NodeIterator cursor changed during precommit validation.");
                    }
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

    internal sealed class Registration(DomNodeIterator iterator)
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
        internal Registration? first;

        internal RegistryPlan Preflight(MutationBudget budget) => new(this, budget);
    }

    internal sealed class RegistryPlan
    {
        private readonly IteratorRegistry registry;
        private readonly List<IteratorState> states = [];

        internal RegistryPlan(IteratorRegistry registry, MutationBudget budget)
        {
            this.registry = registry;
            budget.Consume(); // Registry head, including an empty registry.
            for (var entry = registry.first; entry is not null; entry = entry.Next)
            {
                budget.Consume(); // Dead registrations are charged before pruning.
                if (entry.Target.TryGetTarget(out var iterator))
                {
                    states.Add(new IteratorState(iterator, budget));
                }
            }
        }

        internal void Add(DomNodeIterator iterator, MutationBudget budget)
        {
            for (var index = 0; index < states.Count; index++) { budget.Consume(); }
            states.Insert(0, new IteratorState(iterator, budget));
        }

        internal void PrepareCommit(MutationBudget budget)
        {
            foreach (var state in states)
            {
                budget.Consume();
                state.PrepareCommit(budget);
            }
        }

        internal void Remove(DomNode node, DomNode.MutationPlan tree)
        {
            foreach (var state in states)
            {
                tree.Budget.Consume();
                state.Repair(node, tree);
            }
        }

        internal ChildRemovalPlan PrepareChildRemovals(DomNode parent, DomNode.MutationPlan tree)
            => new(this, parent, tree);

        internal sealed class ChildRemovalPlan
        {
            private readonly List<IteratorState> states = [];
            private readonly DomNode parent;
            private readonly DomNode.MutationPlan tree;

            internal ChildRemovalPlan(RegistryPlan registry, DomNode parent, DomNode.MutationPlan tree)
            {
                this.parent = parent;
                this.tree = tree;
                tree.Budget.Consume();
                foreach (var state in registry.states)
                {
                    tree.Budget.Consume();
                    if (state.IsWithin(parent, tree))
                    {
                        tree.Budget.Consume();
                        states.Add(state);
                    }
                }
            }

            internal void Remove(DomNode node)
            {
                foreach (var state in states)
                {
                    tree.Budget.Consume();
                    state.Repair(node, tree, parent);
                }
            }
        }

        internal void Move(DomNode subtree, DomDocument oldDocument, RegistryPlan destination, DomNode.MutationPlan tree)
        {
            for (var index = states.Count - 1; index >= 0; index--)
            {
                tree.Budget.Consume();
                var state = states[index];
                if (tree.Document(state.Iterator.Root) == oldDocument && tree.IsAncestor(subtree, state.Iterator.Root))
                {
                    // Charge shifted entries in both projected lists before writing them.
                    tree.Charge(states.Count - index - 1);
                    tree.Charge(destination.states.Count);
                    states.RemoveAt(index);
                    destination.states.Insert(0, state);
                }
            }
        }

        internal void Commit()
        {
            registry.first = null;
            for (var index = states.Count - 1; index >= 0; index--)
            {
                var state = states[index];
                state.Commit();
                var entry = state.Iterator.registration;
                entry.Next = registry.first;
                registry.first = entry;
            }
        }
    }

    private sealed class IteratorState
    {
        internal DomNodeIterator Iterator { get; }
        private NodePointer pointer;
        private readonly List<(Candidate Candidate, NodePointer Pointer)> candidates = [];

        internal IteratorState(DomNodeIterator iterator, MutationBudget? budget = null)
        {
            Iterator = iterator;
            budget?.Consume();
            pointer = iterator.reference;
            for (var candidate = iterator.candidateReference; candidate is not null; candidate = candidate.Previous)
            {
                budget?.Consume();
                candidates.Add((candidate, candidate.Pointer));
            }
        }

        internal bool IsWithin(DomNode parent, DomNode.MutationPlan tree)
        {
            if (tree.IsAncestor(parent, pointer.Node)) { return true; }
            foreach (var (_, value) in candidates)
            {
                tree.Budget.Consume();
                if (tree.IsAncestor(parent, value.Node)) { return true; }
            }
            return false;
        }

        internal void Repair(DomNode removed, DomNode.MutationPlan tree, DomNode? parent = null)
        {
            pointer = Adjust(pointer, removed, tree, parent);
            for (var index = 0; index < candidates.Count; index++)
            {
                tree.Budget.Consume();
                var item = candidates[index];
                candidates[index] = (item.Candidate, Adjust(item.Pointer, removed, tree, parent));
            }
        }

        private NodePointer Adjust(NodePointer value, DomNode removed, DomNode.MutationPlan tree, DomNode? knownParent)
        {
            // A direct child's removal cannot affect a pointer at its parent.
            if (ReferenceEquals(value.Node, knownParent)) { return value; }
            if (!tree.IsAncestor(removed, value.Node) || tree.IsAncestor(removed, Iterator.Root)) { return value; }
            if (value.PointerBefore)
            {
                var node = removed;
                while (node != Iterator.Root)
                {
                    if (tree.Sibling(node, true) is { } following) { return new(following, true); }
                    if (tree.Parent(node) is not { } parent) { break; }
                    node = parent;
                }
            }
            var previous = tree.Sibling(removed, false);
            var replacement = previous ?? tree.Parent(removed);
            if (previous is not null)
            {
                while (tree.Children(replacement!).LastChild is { } child) { replacement = child; }
            }
            return replacement is null ? value : new(replacement, false);
        }

        internal void Commit()
        {
            Iterator.reference = pointer;
            foreach (var (candidate, value) in candidates) { candidate.Pointer = value; }
        }

        internal void PrepareCommit(MutationBudget budget)
        {
            foreach (var candidate in candidates) { budget.Consume(); }
        }
    }

    [ThreadStatic]
    private static MutationScope? mutationScope;
    internal static DomMutationObserverGroup? ActiveMutationObserverGroup => mutationScope?.ObserverGroup;

    /// <summary>Internal thread-local budget for synchronous native operations; never a script facade.</summary>
    /// <remarks>The optional hooks check managed preflight only, never commit writes or JavaScript.</remarks>
    internal static IDisposable BeginMutationPreflight(int maxWork, TraversalWork shared, CancellationToken cancellationToken,
        Action<int>? chargeText = null, Action? checkpoint = null, Action<Exception>? failure = null,
        DomMutationObserverGroup? observerGroup = null)
    {
        ArgumentNullException.ThrowIfNull(shared);
        if (maxWork < 0) { throw new ArgumentOutOfRangeException(nameof(maxWork)); }
        return new MutationScope(maxWork, shared, cancellationToken, chargeText, checkpoint, failure, observerGroup);
    }

    internal static T ReportMutationFailure<T>(T exception) where T : Exception
    {
        mutationScope?.Failure?.Invoke(exception);
        return exception;
    }

    private sealed class MutationScope : IDisposable
    {
        internal int MaxWork { get; }
        internal TraversalWork Shared { get; }
        internal CancellationToken Cancellation { get; }
        internal Action<int>? ChargeText { get; }
        internal Action? Checkpoint { get; }
        internal Action<Exception>? Failure { get; }
        internal DomMutationObserverGroup? ObserverGroup { get; }
        private readonly MutationScope? previous;
        private readonly int thread = Environment.CurrentManagedThreadId;
        private bool disposed;

        internal MutationScope(int maxWork, TraversalWork shared, CancellationToken cancellation, Action<int>? chargeText,
            Action? checkpoint, Action<Exception>? failure, DomMutationObserverGroup? observerGroup)
        {
            MaxWork = maxWork; Shared = shared; Cancellation = cancellation;
            ChargeText = chargeText;
            Checkpoint = checkpoint;
            Failure = failure;
            ObserverGroup = observerGroup;
            previous = mutationScope; mutationScope = this;
        }

        public void Dispose()
        {
            if (disposed) { return; }
            if (thread != Environment.CurrentManagedThreadId || mutationScope != this)
            { throw new InvalidOperationException("Mutation preflight scopes must be disposed on their owning thread in nesting order."); }
            mutationScope = previous; disposed = true;
        }
    }

    internal sealed class MutationBudget
    {
        internal bool HasTextPreflight => mutationScope?.ChargeText is not null;
        internal void ChargeText(int characters) => mutationScope?.ChargeText?.Invoke(characters);
        private readonly TraversalBudget work;
        private readonly CancellationToken cancellation;

        internal MutationBudget(CancellationToken cancellationToken = default)
        {
            cancellation = cancellationToken;
            var scope = mutationScope;
            work = new TraversalBudget(scope?.MaxWork ?? int.MaxValue, scope?.Cancellation ?? default, scope?.Shared);
            CheckCancellation();
        }

        internal void CheckCancellation()
        {
            cancellation.ThrowIfCancellationRequested();
            work.CheckCancellation();
            mutationScope?.Checkpoint?.Invoke();
        }

        internal void Consume()
        {
            CheckCancellation();
            work.Consume();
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
                throw ReportMutationFailure(new InvalidOperationException("NodeIterator traversal work limit exceeded."));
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
                throw ReportMutationFailure(new InvalidOperationException("NodeIterator traversal work limit exceeded."));
            }

            shared?.Consume();
            work++;
        }
    }
}
