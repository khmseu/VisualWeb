namespace VisualWeb.Engine.Dom;

internal abstract record DomMutationJournalEntry;

internal sealed record DomChildListJournalEntry(DomChildListMutationRecord Record) : DomMutationJournalEntry;

internal sealed record DomCharacterDataJournalEntry(DomCharacterData Target, string? OldValue) : DomMutationJournalEntry;

internal sealed record DomChildListMutationRecord(
    DomNode Target,
    IReadOnlyList<DomNode> AddedNodes,
    IReadOnlyList<DomNode> RemovedNodes,
    DomNode? PreviousSibling,
    DomNode? NextSibling);

internal abstract record DomMutationJournalEvent;

internal sealed record DomMutationJournalRemovalEvent(
    DomNode Node,
    DomNode Parent,
    IReadOnlyList<DomNode> Ancestors) : DomMutationJournalEvent;

internal sealed record DomMutationJournalInsertionEvent(
    DomNode Parent,
    IReadOnlyList<DomNode> Nodes,
    IReadOnlyList<DomNode> Ancestors) : DomMutationJournalEvent;

internal sealed record DomMutationJournalRecordEvent(
    DomMutationJournalEntry Entry,
    IReadOnlyList<DomNode> Ancestors) : DomMutationJournalEvent;

internal sealed class DomMutationJournalAncestrySnapshot : IReadOnlyList<DomNode>
{
    internal DomMutationJournalAncestrySnapshot(
        DomNode node,
        DomMutationJournalAncestrySnapshot? parent)
    {
        Node = node;
        Parent = parent;
        Count = 1 + (Parent?.Count ?? 0);
        // Registrations cannot change during a synchronous mutation plan.
        // This lets observer-free plans avoid a second scan of every event.
        HasMutationObservers = node.MutationObservers.Count != 0 || (Parent?.HasMutationObservers ?? false);
    }

    internal DomNode Node { get; }
    internal DomMutationJournalAncestrySnapshot? Parent { get; }
    internal bool HasMutationObservers { get; }
    public int Count { get; }

    public DomNode this[int index]
    {
        get
        {
            if (index < 0 || index >= Count) { throw new ArgumentOutOfRangeException(nameof(index)); }
            var current = this;
            while (index != 0)
            {
                current = current.Parent!;
                index--;
            }
            return current.Node;
        }
    }

    public IEnumerator<DomNode> GetEnumerator()
    {
        for (DomMutationJournalAncestrySnapshot? current = this; current is not null; current = current.Parent)
        {
            yield return current.Node;
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Bounded, transaction-local projection of logical mutation records. Its child
/// lists are independent from MutationPlan's physical projection so compound
/// operations can preserve their algorithmic record grouping and ordering.
/// Event-time ancestry uses shared immutable paths; changing a projected parent
/// invalidates cached descendants but leaves paths retained by earlier events intact.
/// </summary>
internal sealed class DomMutationJournal(DomNodeIterator.MutationBudget budget)
{
    private static readonly IReadOnlyList<DomNode> EmptyNodes = Array.AsReadOnly(Array.Empty<DomNode>());
    private readonly Dictionary<DomNode, List<DomNode>> children = [];
    private readonly Dictionary<DomNode, List<DomNode>> appended = [];
    private readonly Dictionary<DomNode, DomNode?> parents = [];
    private readonly Dictionary<DomNode, DomMutationJournalAncestrySnapshot> ancestorSnapshots = [];
    private readonly Dictionary<DomNode, HashSet<DomNode>> ancestorChildrenByNode = [];
    private readonly List<DomMutationJournalEntry> entries = [];
    private readonly List<DomMutationJournalEvent> events = [];
    private readonly List<DomMutationJournalRecordEvent> recordPoints = [];

    internal IReadOnlyList<DomMutationJournalEntry> Entries => entries;
    internal IReadOnlyList<DomMutationJournalEvent> Events => events;
    internal IReadOnlyList<DomMutationJournalRecordEvent> RecordPoints => recordPoints;
    internal bool HasPotentialMutationObservers { get; private set; }

    private void Charge(int count)
    {
        for (var index = 0; index < count; index++) { budget.Consume(); }
    }

    internal void CharacterDataChanged(DomCharacterData target, string? oldValue)
    {
        budget.Consume();
        var entry = new DomCharacterDataJournalEntry(target, oldValue);
        entries.Add(entry);
        AddRecordPoint(entry, Ancestors(target));
    }

    internal void Insert(DomNode target, DomNode node, DomNode? reference)
    {
        var inserted = GetInsertedNodes(node);
        if (inserted.Length == 0) { return; }

        if (node is DomDocumentFragment fragment)
        {
            RemoveFragmentChildren(fragment, inserted);
        }
        // Insert captures this snapshot before adopting (and thus removing)
        // an attached node. It can intentionally reference the inserted node.
        var previous = Previous(target, reference);
        if (node is not DomDocumentFragment)
        {
            RemoveWithRecord(node);
        }

        var insertionSnapshot = Snapshot(inserted);
        if (reference is null && !children.ContainsKey(target))
        {
            if (!appended.TryGetValue(target, out var additions))
            {
                additions = [];
                appended.Add(target, additions);
            }
            Charge(inserted.Length);
            foreach (var child in inserted)
            {
                budget.Consume();
                additions.Add(child);
                SetParent(child, target);
            }
            var ancestors = AddInsertionEvent(target, insertionSnapshot);
            AddRecord(target, inserted, [], previous, reference,
                addedSnapshot: insertionSnapshot, targetAncestors: ancestors);
        }
        else
        {
            var targetChildren = Children(target);
            var index = reference is null ? targetChildren.Count : Index(targetChildren, reference);
            if (index < 0) { throw InvalidProjection(); }
            InsertAt(target, targetChildren, index, inserted);
            var ancestors = AddInsertionEvent(target, insertionSnapshot);
            AddRecord(target, inserted, [], previous, reference,
                addedSnapshot: insertionSnapshot, targetAncestors: ancestors);
        }
    }

    private DomNode? Previous(DomNode target, DomNode? reference)
    {
        budget.Consume();
        if (reference is not null)
        {
            var list = Children(target);
            var index = Index(list, reference);
            if (index < 0) { throw InvalidProjection(); }
            return index == 0 ? null : list[index - 1];
        }
        if (children.TryGetValue(target, out var projected)) { return projected.LastOrDefault(); }
        if (appended.TryGetValue(target, out var additions)) { return additions[^1]; }
        return target.LastChild;
    }

    internal void Remove(DomNode node) => RemoveWithRecord(node);

    internal void Replace(DomNode target, DomNode node, DomNode replaced)
    {
        var targetChildren = Children(target);
        var replacedIndex = Index(targetChildren, replaced);
        if (replacedIndex < 0) { throw InvalidProjection(); }
        var previous = replacedIndex == 0 ? null : targetChildren[replacedIndex - 1];
        var reference = replacedIndex + 1 < targetChildren.Count
            ? targetChildren[replacedIndex + 1] : null;
        if (ReferenceEquals(reference, node))
        {
            var nodeIndex = Index(targetChildren, node);
            reference = nodeIndex + 1 < targetChildren.Count ? targetChildren[nodeIndex + 1] : null;
        }

        var inserted = GetInsertedNodes(node);
        if (node is not DomDocumentFragment)
        {
            RemoveWithRecord(node);
        }

        targetChildren = Children(target);
        // Adoption can already have removed the replaced child when both
        // arguments are the same node.
        var removed = Array.Empty<DomNode>();
        IReadOnlyList<DomNode>? targetAncestors = null;
        if (Parent(replaced) is not null)
        {
            targetAncestors = RemoveSuppressed(replaced, targetChildren);
            removed = [replaced];
        }
        if (node is DomDocumentFragment fragment)
        {
            RemoveFragmentChildren(fragment, inserted);
        }
        var insertionIndex = reference is null ? targetChildren.Count : Index(targetChildren, reference);
        if (insertionIndex < 0) { throw InvalidProjection(); }
        IReadOnlyList<DomNode>? insertionSnapshot = null;
        if (inserted.Length != 0)
        {
            insertionSnapshot = Snapshot(inserted);
            InsertAt(target, targetChildren, insertionIndex, inserted);
            targetAncestors = AddInsertionEvent(target, insertionSnapshot, targetAncestors);
        }
        AddRecord(target, inserted, removed, previous, reference,
            addedSnapshot: insertionSnapshot, targetAncestors: targetAncestors);
    }

    internal void ReplaceAll(DomNode target, DomNode? node)
    {
        var targetChildren = Children(target);
        Charge(targetChildren.Count);
        var removed = targetChildren.ToArray();
        var inserted = node is null ? [] : GetInsertedNodes(node);
        IReadOnlyList<DomNode>? targetAncestors = null;
        for (var index = 0; index < removed.Length; index++)
        {
            var child = removed[index];
            targetAncestors ??= Ancestors(target);
            AddRemovalEvent(child, target, targetAncestors);
            budget.Consume();
            SetParent(child, null);
        }
        targetChildren.Clear();

        if (node is DomDocumentFragment fragment)
        {
            RemoveFragmentChildren(fragment, inserted);
        }
        else if (node is not null)
        {
            RemoveWithRecord(node);
        }

        if (inserted.Length != 0)
        {
            var insertionSnapshot = Snapshot(inserted);
            InsertAt(target, targetChildren, 0, inserted);
            targetAncestors = AddInsertionEvent(target, insertionSnapshot, targetAncestors);
            AddRecord(target, inserted, removed, null, null,
                addedSnapshot: insertionSnapshot, targetAncestors: targetAncestors);
        }
        else if (removed.Length != 0)
        {
            AddRecord(target, inserted, removed, null, null, targetAncestors: targetAncestors);
        }
    }

    internal void RemoveForNormalization(DomNode node) => RemoveWithRecord(node);

    private DomNode[] GetInsertedNodes(DomNode node)
    {
        if (node is not DomDocumentFragment) { return [node]; }
        var source = Children(node);
        Charge(source.Count);
        return source.ToArray();
    }

    private void RemoveFragmentChildren(DomDocumentFragment fragment, DomNode[] inserted)
    {
        if (inserted.Length == 0) { return; }
        var source = Children(fragment);
        // This is the entire fragment projection, not a series of independent
        // removals. Charge clearing references and parent updates, without
        // repeatedly shifting the remaining siblings.
        Charge(source.Count);
        var ancestors = Ancestors(fragment);
        for (var index = 0; index < inserted.Length; index++)
        {
            var node = inserted[index];
            AddRemovalEvent(node, fragment, ancestors);
            budget.Consume();
            SetParent(node, null);
        }
        source.Clear();
        AddRecord(fragment, [], inserted, null, null, targetAncestors: ancestors);
    }

    private void RemoveWithRecord(DomNode node)
    {
        if (Parent(node) is not { } parent) { return; }
        var siblings = Children(parent);
        var index = Index(siblings, node);
        if (index < 0) { throw InvalidProjection(); }
        var previous = index == 0 ? null : siblings[index - 1];
        var next = index + 1 < siblings.Count ? siblings[index + 1] : null;
        var ancestors = AddRemovalEvent(node, parent);
        RemoveAt(node, siblings, index);
        AddRecord(parent, [], [node], previous, next, targetAncestors: ancestors);
    }

    private IReadOnlyList<DomNode> RemoveSuppressed(DomNode node, List<DomNode> siblings)
    {
        var index = Index(siblings, node);
        if (index < 0) { throw InvalidProjection(); }
        var ancestors = AddRemovalEvent(node, Parent(node) ?? throw InvalidProjection());
        RemoveAt(node, siblings, index);
        return ancestors;
    }

    private void RemoveAt(DomNode node, List<DomNode> siblings, int index)
    {
        budget.Consume();
        Charge(siblings.Count - index - 1);
        siblings.RemoveAt(index);
        SetParent(node, null);
    }

    private void InsertAt(DomNode parent, List<DomNode> siblings, int index, DomNode[] inserted)
    {
        Charge(siblings.Count - index);
        Charge(inserted.Length);
        siblings.InsertRange(index, inserted);
        foreach (var node in inserted)
        {
            budget.Consume();
            SetParent(node, parent);
        }
    }

    private void AddRecord(
        DomNode target,
        IReadOnlyList<DomNode> added,
        IReadOnlyList<DomNode> removed,
        DomNode? previousSibling,
        DomNode? nextSibling,
        IReadOnlyList<DomNode>? addedSnapshot = null,
        IReadOnlyList<DomNode>? removedSnapshot = null,
        IReadOnlyList<DomNode>? targetAncestors = null)
    {
        budget.Consume();
        var entry = new DomChildListJournalEntry(new DomChildListMutationRecord(
            target, addedSnapshot ?? Snapshot(added), removedSnapshot ?? Snapshot(removed),
            previousSibling, nextSibling));
        entries.Add(entry);
        AddRecordPoint(entry, targetAncestors ?? Ancestors(target));
    }

    private IReadOnlyList<DomNode> AddInsertionEvent(
        DomNode parent,
        IReadOnlyList<DomNode> nodes,
        IReadOnlyList<DomNode>? targetAncestors = null)
    {
        var ancestors = targetAncestors ?? Ancestors(parent);
        HasPotentialMutationObservers |= ((DomMutationJournalAncestrySnapshot)ancestors).HasMutationObservers;
        Charge(2); // Allocate the event and publish it.
        events.Add(new DomMutationJournalInsertionEvent(parent, nodes, ancestors));
        return ancestors;
    }

    private IReadOnlyList<DomNode> AddRemovalEvent(
        DomNode node,
        DomNode parent,
        IReadOnlyList<DomNode>? targetAncestors = null)
    {
        var ancestors = targetAncestors ?? Ancestors(parent);
        HasPotentialMutationObservers |= ((DomMutationJournalAncestrySnapshot)ancestors).HasMutationObservers;
        Charge(2); // Allocate the event and publish it.
        events.Add(new DomMutationJournalRemovalEvent(node, parent, ancestors));
        return ancestors;
    }

    private void AddRecordPoint(DomMutationJournalEntry entry, IReadOnlyList<DomNode> ancestors)
    {
        HasPotentialMutationObservers |= ((DomMutationJournalAncestrySnapshot)ancestors).HasMutationObservers;
        Charge(3); // Allocate the event and publish it to both lists.
        var point = new DomMutationJournalRecordEvent(entry, ancestors);
        events.Add(point);
        recordPoints.Add(point);
    }

    private IReadOnlyList<DomNode> Ancestors(DomNode target)
    {
        budget.Consume();
        if (ancestorSnapshots.TryGetValue(target, out var cached)) { return cached; }

        var pending = new Stack<DomNode>();
        DomNode? current = target;
        DomMutationJournalAncestrySnapshot? parentPath = null;
        while (current is not null)
        {
            budget.Consume();
            if (ancestorSnapshots.TryGetValue(current, out parentPath)) { break; }
            pending.Push(current);
            current = ProjectedParent(current);
        }

        while (pending.TryPop(out var node))
        {
            Charge(2); // Construct and register the immutable path.
            var snapshot = new DomMutationJournalAncestrySnapshot(node, parentPath);
            ancestorSnapshots.Add(node, snapshot);
            if (parentPath is not null)
            {
                budget.Consume();
                if (!ancestorChildrenByNode.TryGetValue(parentPath.Node, out var descendants))
                {
                    budget.Consume();
                    descendants = [];
                    ancestorChildrenByNode.Add(parentPath.Node, descendants);
                }
                budget.Consume();
                descendants.Add(node);
            }
            parentPath = snapshot;
        }
        budget.Consume();
        return ancestorSnapshots[target];
    }

    private void SetParent(DomNode node, DomNode? parent)
    {
        budget.Consume();
        var previous = parents.TryGetValue(node, out var projected) ? projected : node.ParentNode;
        if (ReferenceEquals(previous, parent)) { return; }
        var pending = new Stack<DomNode>();
        pending.Push(node);
        while (pending.TryPop(out var current))
        {
            budget.Consume();
            if (!ancestorSnapshots.Remove(current, out var snapshot)) { continue; }
            if (snapshot.Parent is not null)
            {
                budget.Consume();
                if (ancestorChildrenByNode.TryGetValue(snapshot.Parent.Node, out var siblings))
                {
                    budget.Consume();
                    siblings.Remove(current);
                    if (siblings.Count == 0)
                    {
                        budget.Consume();
                        ancestorChildrenByNode.Remove(snapshot.Parent.Node);
                    }
                }
            }
            budget.Consume();
            if (ancestorChildrenByNode.TryGetValue(current, out var descendants))
            {
                foreach (var descendant in descendants)
                {
                    budget.Consume();
                    pending.Push(descendant);
                }
                budget.Consume();
                ancestorChildrenByNode.Remove(current);
            }
        }
        budget.Consume();
        parents[node] = parent;
    }

    private DomNode? ProjectedParent(DomNode node)
        => parents.TryGetValue(node, out var parent) ? parent : node.ParentNode;

    private IReadOnlyList<DomNode> Snapshot(IReadOnlyList<DomNode> nodes)
    {
        if (nodes.Count == 0) { return EmptyNodes; }
        Charge(nodes.Count);
        var snapshot = new DomNode[nodes.Count];
        for (var index = 0; index < nodes.Count; index++)
        {
            budget.Consume();
            snapshot[index] = nodes[index];
        }
        return Array.AsReadOnly(snapshot);
    }

    private List<DomNode> Children(DomNode node)
    {
        budget.Consume();
        if (!children.TryGetValue(node, out var list))
        {
            list = [];
            foreach (var child in node.ChildNodes)
            {
                budget.Consume();
                list.Add(child);
            }
            if (appended.Remove(node, out var additions))
            {
                foreach (var child in additions)
                {
                    budget.Consume();
                    list.Add(child);
                }
            }
            children.Add(node, list);
        }
        return list;
    }

    private DomNode? Parent(DomNode node)
    {
        budget.Consume();
        return parents.TryGetValue(node, out var parent) ? parent : node.ParentNode;
    }

    private int Index(List<DomNode> list, DomNode node)
    {
        for (var index = 0; index < list.Count; index++)
        {
            budget.Consume();
            if (ReferenceEquals(list[index], node)) { return index; }
        }
        return -1;
    }

    private static DomException InvalidProjection()
        => new(DomError.InvalidState, "Mutation journal projection does not match the logical child list.");
}
