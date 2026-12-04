using System.Text;

namespace VisualWeb.Engine.Dom;

public abstract partial class DomNode
{
    /// <summary>Remove empty descendant Text nodes and merge adjacent Text siblings.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-node-normalize">normalize</see>.
    /// The first nonempty Text identity survives; removed nodes retain their data and ownership.
    /// Registered native live ranges and direct CharacterData observations are updated transactionally.
    /// Cancellation precedes all writes.</remarks>
    public void Normalize(CancellationToken cancellationToken = default)
        => Normalize(int.MaxValue, int.MaxValue, null, cancellationToken);

    internal void Normalize(int maxNodes, int maxTextCharacters, Action<string>? checkText, CancellationToken cancellationToken)
    {
        var plan = new MutationPlan(cancellationToken);
        StageNormalize(plan, maxNodes, maxTextCharacters, checkText, cancellationToken);
        plan.Commit();
    }

    internal void StageNormalize(MutationPlan plan, int maxNodes, int maxTextCharacters,
        Action<string>? checkText, CancellationToken cancellationToken)
    {
        var pending = new Stack<DomNode>();
        var updates = new Dictionary<DomText, string>();
        var mergedRanges = new List<(DomText Removed, DomText Survivor, int SurvivorLength, DomNode Parent, int Index)>();
        var removals = new HashSet<DomNode>();
        var parents = new List<DomNode>();
        var count = 0;
        pending.Push(this);
        while (pending.TryPop(out var parent))
        {
            plan.Budget.Consume();
            cancellationToken.ThrowIfCancellationRequested();
            if (parent.children.Count > maxNodes - count)
            { throw new DomException(DomError.NotSupported, "DOM normalization subtree limit exceeded."); }
            count += parent.children.Count;
            DomText? survivor = null;
            StringBuilder? merged = null;
            var removed = false;
            for (var childIndex = 0; childIndex < parent.children.Count; childIndex++)
            {
                var child = parent.children[childIndex];
                plan.Budget.Consume();
                cancellationToken.ThrowIfCancellationRequested();
                if (child is DomText text)
                {
                    if (survivor is null && text.Length != 0)
                    {
                        if (text.Length > maxTextCharacters)
                        { throw new DomException(DomError.NotSupported, "DOM normalization text storage limit exceeded."); }
                        survivor = text;
                    }
                    else
                    {
                        if (survivor is not null)
                        {
                            var length = merged?.Length ?? survivor.Length;
                            if (text.Length > maxTextCharacters - length)
                            { throw new DomException(DomError.NotSupported, "DOM normalization text storage limit exceeded."); }
                            merged ??= new StringBuilder(survivor.Data);
                            merged.Append(text.Data);
                            mergedRanges.Add((text, survivor, length, parent, childIndex));
                        }
                        removals.Add(text); removed = true;
                    }
                }
                else
                {
                    FinishRun();
                    if (child.children.Count != 0) { pending.Push(child); }
                }
            }
            FinishRun();
            if (removed) { parents.Add(parent); }

            void FinishRun()
            {
                if (survivor is not null)
                {
                    var data = merged?.ToString() ?? survivor.Data;
                    checkText?.Invoke(data);
                    updates.Add(survivor, data);
                }
                survivor = null; merged = null;
            }
        }

        // No callbacks or cancellation points in the bounded commit: preflight covers every run.
        foreach (var (removed, survivor, length, parent, index) in mergedRanges)
        {
            plan.MergeText(removed, survivor, length, parent, index);
        }
        // Mutation records follow descendant tree order, including unchanged
        // nonempty singletons: normalize invokes replace data even for those.
        pending.Push(this);
        while (pending.TryPop(out var node))
        {
            plan.Budget.Consume();
            if (node is DomText text && updates.TryGetValue(text, out var data))
            { plan.UpdateText(text, data, journalRecord: false); }
            for (var index = node.children.Count - 1; index >= 0; index--)
            {
                plan.Budget.Consume();
                pending.Push(node.children[index]);
            }
        }

        // The record projection follows normalize's logical tree-order walk,
        // rather than the later reverse-index physical removals below.
        var journalTraversal = new Stack<(DomNode Parent, int Index)>();
        journalTraversal.Push((this, 0));
        while (journalTraversal.TryPop(out var frame))
        {
            plan.Budget.Consume();
            if (frame.Index == frame.Parent.children.Count) { continue; }
            var child = frame.Parent.children[frame.Index];
            journalTraversal.Push((frame.Parent, frame.Index + 1));
            if (child is DomText text)
            {
                if (updates.ContainsKey(text)) { plan.Journal.CharacterDataChangedForNormalization(text); }
                if (removals.Contains(child)) { plan.Journal.RemoveForNormalization(child); }
            }
            else if (child.children.Count != 0)
            {
                plan.Budget.Consume();
                journalTraversal.Push((child, 0));
            }
        }

        foreach (var parent in parents)
        {
            plan.Budget.Consume();
            for (var index = parent.children.Count - 1; index >= 0; index--)
            {
                plan.Budget.Consume();
                var child = parent.children[index];
                if (!removals.Contains(child)) { continue; }
                plan.Remove(child, index);
            }
        }
    }
}
