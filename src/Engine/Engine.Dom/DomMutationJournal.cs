namespace VisualWeb.Engine.Dom;

internal abstract record DomMutationJournalEntry;

internal sealed record DomChildListJournalEntry(DomChildListMutationRecord Record) : DomMutationJournalEntry;

internal sealed record DomCharacterDataJournalEntry(DomCharacterData Target) : DomMutationJournalEntry;

internal sealed record DomChildListMutationRecord(
    DomNode Target,
    IReadOnlyList<DomNode> AddedNodes,
    IReadOnlyList<DomNode> RemovedNodes,
    DomNode? PreviousSibling,
    DomNode? NextSibling);

/// <summary>
/// Bounded, transaction-local projection of logical mutation records. Its child
/// lists are independent from MutationPlan's physical projection so compound
/// operations can preserve their algorithmic record grouping and ordering.
/// </summary>
internal sealed class DomMutationJournal(DomNodeIterator.MutationBudget budget)
{
    private static readonly IReadOnlyList<DomNode> EmptyNodes = Array.AsReadOnly(Array.Empty<DomNode>());
    private readonly Dictionary<DomNode, List<DomNode>> children = [];
    private readonly Dictionary<DomNode, List<DomNode>> appended = [];
    private readonly Dictionary<DomNode, DomNode?> parents = [];
    private readonly List<DomMutationJournalEntry> entries = [];

    internal IReadOnlyList<DomMutationJournalEntry> Entries => entries;

    private void Charge(int count)
    {
        for (var index = 0; index < count; index++) { budget.Consume(); }
    }

    internal void CharacterDataChanged(DomCharacterData target)
    {
        budget.Consume();
        entries.Add(new DomCharacterDataJournalEntry(target));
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

        AddRecord(target, inserted, [], previous, reference);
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
                parents[child] = target;
            }
        }
        else
        {
            var targetChildren = Children(target);
            var index = reference is null ? targetChildren.Count : Index(targetChildren, reference);
            if (index < 0) { throw InvalidProjection(); }
            InsertAt(target, targetChildren, index, inserted);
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
        if (node is DomDocumentFragment fragment)
        {
            RemoveFragmentChildren(fragment, inserted);
        }
        else
        {
            RemoveWithRecord(node);
        }

        targetChildren = Children(target);
        // Adoption can already have removed the replaced child when both
        // arguments are the same node.
        var removed = Array.Empty<DomNode>();
        if (Parent(replaced) is not null)
        {
            RemoveSuppressed(replaced, targetChildren);
            removed = [replaced];
        }
        var insertionIndex = reference is null ? targetChildren.Count : Index(targetChildren, reference);
        if (insertionIndex < 0) { throw InvalidProjection(); }
        InsertAt(target, targetChildren, insertionIndex, inserted);
        AddRecord(target, inserted, removed, previous, reference);
    }

    internal void ReplaceAll(DomNode target, DomNode? node)
    {
        var targetChildren = Children(target);
        Charge(targetChildren.Count);
        var removed = targetChildren.ToArray();
        foreach (var child in removed)
        {
            budget.Consume();
            parents[child] = null;
        }
        targetChildren.Clear();

        var inserted = node is null ? [] : GetInsertedNodes(node);
        if (node is DomDocumentFragment fragment)
        {
            RemoveFragmentChildren(fragment, inserted);
        }
        else if (node is not null)
        {
            RemoveWithRecord(node);
        }

        if (inserted.Length != 0) { InsertAt(target, targetChildren, 0, inserted); }
        if (removed.Length != 0 || inserted.Length != 0)
        {
            AddRecord(target, inserted, removed, null, null);
        }
    }

    internal void RemoveForNormalization(DomNode node) => RemoveWithRecord(node);

    internal void CharacterDataChangedForNormalization(DomCharacterData target)
        => CharacterDataChanged(target);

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
        foreach (var node in inserted)
        {
            budget.Consume();
            parents[node] = null;
        }
        source.Clear();
        AddRecord(fragment, [], inserted, null, null);
    }

    private void RemoveWithRecord(DomNode node)
    {
        if (Parent(node) is not { } parent) { return; }
        var siblings = Children(parent);
        var index = Index(siblings, node);
        if (index < 0) { throw InvalidProjection(); }
        var previous = index == 0 ? null : siblings[index - 1];
        var next = index + 1 < siblings.Count ? siblings[index + 1] : null;
        AddRecord(parent, [], [node], previous, next);
        RemoveAt(node, siblings, index);
    }

    private void RemoveSuppressed(DomNode node, List<DomNode> siblings)
    {
        var index = Index(siblings, node);
        if (index < 0) { throw InvalidProjection(); }
        RemoveAt(node, siblings, index);
    }

    private void RemoveAt(DomNode node, List<DomNode> siblings, int index)
    {
        budget.Consume();
        Charge(siblings.Count - index - 1);
        siblings.RemoveAt(index);
        parents[node] = null;
    }

    private void InsertAt(DomNode parent, List<DomNode> siblings, int index, DomNode[] inserted)
    {
        Charge(siblings.Count - index);
        Charge(inserted.Length);
        siblings.InsertRange(index, inserted);
        foreach (var node in inserted)
        {
            budget.Consume();
            parents[node] = parent;
        }
    }

    private void AddRecord(
        DomNode target,
        IReadOnlyList<DomNode> added,
        IReadOnlyList<DomNode> removed,
        DomNode? previousSibling,
        DomNode? nextSibling)
    {
        budget.Consume();
        entries.Add(new DomChildListJournalEntry(new DomChildListMutationRecord(
            target, Snapshot(added), Snapshot(removed), previousSibling, nextSibling)));
    }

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
