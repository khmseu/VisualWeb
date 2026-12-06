using System.Text;

namespace VisualWeb.Engine.Dom;

/// <summary>Which pair of boundary points to compare in <see cref="DomRange.CompareBoundaryPoints"/>.</summary>
/// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-compareboundarypoints"/>.</remarks>
public enum DomRangeBoundaryComparison
{
    StartToStart,
    StartToEnd,
    EndToEnd,
    EndToStart
}

/// <summary>A live boundary range over the node types represented by Engine.Dom.</summary>
/// <remarks>
/// Spec: dom; <see href="https://dom.spec.whatwg.org/#interface-range"/>.
/// The subset includes boundary selection, point inspection, stringification,
/// deletion, insertion, content cloning, extraction and surrounding. Native contextual-fragment operations remain unsupported.
/// </remarks>
public sealed class DomRange
{
    internal DomRangeRegistration Registration { get; }
    internal DomDocument RegisteredDocument { get; private set; }
    internal DomNode StartContainerValue { get; private set; }
    internal int StartOffsetValue { get; private set; }
    internal DomNode EndContainerValue { get; private set; }
    internal int EndOffsetValue { get; private set; }

    internal DomRange(DomDocument document) : this(document, document, 0, document, 0) { }

    internal DomRange(DomDocument document, DomNode startContainer, int startOffset,
        DomNode endContainer, int endOffset)
    {
        RegisteredDocument = document;
        StartContainerValue = startContainer;
        StartOffsetValue = startOffset;
        EndContainerValue = endContainer;
        EndOffsetValue = endOffset;
        Registration = new DomRangeRegistration(this);
        var plan = new DomNode.MutationPlan();
        plan.Register(this, document);
        plan.Commit();
    }

    /// <summary>The live start boundary container.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-startcontainer"/>.</remarks>
    public DomNode StartContainer => StartContainerValue;

    /// <summary>The live UTF-16 or child-list offset of the start boundary.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-startoffset"/>.</remarks>
    public int StartOffset => StartOffsetValue;

    /// <summary>The live end boundary container.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-endcontainer"/>.</remarks>
    public DomNode EndContainer => EndContainerValue;

    /// <summary>The live UTF-16 or child-list offset of the end boundary.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-endoffset"/>.</remarks>
    public int EndOffset => EndOffsetValue;

    /// <summary>The deepest node that contains both boundary containers.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-commonancestorcontainer"/>.</remarks>
    public DomNode CommonAncestorContainer
        => CommonAncestor(StartContainerValue, EndContainerValue, new DomNodeIterator.MutationBudget());

    /// <summary>Whether both boundary points are identical.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-collapsed"/>.</remarks>
    public bool Collapsed => ReferenceEquals(StartContainerValue, EndContainerValue)
        && StartOffsetValue == EndOffsetValue;

    /// <summary>Set the start boundary, collapsing the other boundary when roots differ or order is inverted.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setstart"/>.</remarks>
    public void SetStart(DomNode node, uint offset) => SetBoundary(node, offset, start: true);

    /// <summary>Set the end boundary, collapsing the other boundary when roots differ or order is inverted.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setend"/>.</remarks>
    public void SetEnd(DomNode node, uint offset) => SetBoundary(node, offset, start: false);

    /// <summary>Set the start boundary immediately before a node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setstartbefore"/>.</remarks>
    public void SetStartBefore(DomNode node) => SetBoundaryBeforeAfter(node, start: true, after: false);

    /// <summary>Set the start boundary immediately after a node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setstartafter"/>.</remarks>
    public void SetStartAfter(DomNode node) => SetBoundaryBeforeAfter(node, start: true, after: true);

    /// <summary>Set the end boundary immediately before a node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setendbefore"/>.</remarks>
    public void SetEndBefore(DomNode node) => SetBoundaryBeforeAfter(node, start: false, after: false);

    /// <summary>Set the end boundary immediately after a node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-setendafter"/>.</remarks>
    public void SetEndAfter(DomNode node) => SetBoundaryBeforeAfter(node, start: false, after: true);

    /// <summary>Select a node and its parent-relative boundary interval.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-selectnode"/>.</remarks>
    public void SelectNode(DomNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var plan = new DomNode.MutationPlan();
        plan.SelectNode(this, node);
        plan.Commit();
    }

    /// <summary>Select all child content or UTF-16 data of a node.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-selectnodecontents"/>.</remarks>
    public void SelectNodeContents(DomNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node is DomDocumentType)
        {
            throw new DomException(DomError.InvalidNodeType, "A doctype cannot contain Range content.");
        }
        var length = node is DomCharacterData data ? data.Length : node.ChildNodes.Count;
        var plan = new DomNode.MutationPlan();
        plan.SelectNodeContents(this, node, length);
        plan.Commit();
    }

    /// <summary>Collapse to the selected endpoint.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-collapse"/>.</remarks>
    public void Collapse(bool toStart = true)
    {
        var plan = new DomNode.MutationPlan();
        plan.Collapse(this, toStart);
        plan.Commit();
    }

    /// <summary>Return an independent live Range initialized with the same boundary points.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-clonerange"/>.</remarks>
    public DomRange CloneRange()
        => new(RegisteredDocument, StartContainerValue, StartOffsetValue, EndContainerValue, EndOffsetValue);

    /// <summary>No-op compatibility operation; ranges remain live and registered.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-detach"/>.</remarks>
    public void Detach() { }

    /// <summary>Test whether a valid point in the same root lies inclusively within the range.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-ispointinrange"/>.</remarks>
    public bool IsPointInRange(DomNode node, uint offset)
    {
        ArgumentNullException.ThrowIfNull(node);
        var budget = new DomNodeIterator.MutationBudget();
        if (!SameRoot(StartContainerValue, node, budget)) { return false; }
        var pointOffset = ValidatePoint(node, offset);
        return Compare(node, pointOffset, StartContainerValue, StartOffsetValue, budget) >= 0
            && Compare(node, pointOffset, EndContainerValue, EndOffsetValue, budget) <= 0;
    }

    /// <summary>Compare a valid point with this range, returning -1, 0, or 1.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-comparepoint"/>.</remarks>
    public int ComparePoint(DomNode node, uint offset)
    {
        ArgumentNullException.ThrowIfNull(node);
        var budget = new DomNodeIterator.MutationBudget();
        if (!SameRoot(StartContainerValue, node, budget))
        {
            throw new DomException(DomError.WrongDocument, "The point and Range have different roots.");
        }
        var pointOffset = ValidatePoint(node, offset);
        if (Compare(node, pointOffset, StartContainerValue, StartOffsetValue, budget) < 0) { return -1; }
        return Compare(node, pointOffset, EndContainerValue, EndOffsetValue, budget) > 0 ? 1 : 0;
    }

    /// <summary>Test whether a node's interval intersects this range.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-intersectsnode"/>.</remarks>
    public bool IntersectsNode(DomNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var budget = new DomNodeIterator.MutationBudget();
        if (!SameRoot(StartContainerValue, node, budget)) { return false; }
        if (Parent(node, budget) is not { } parent) { return true; }
        var offset = Index(node, parent, budget);
        return Compare(parent, offset, EndContainerValue, EndOffsetValue, budget) < 0
            && Compare(parent, offset + 1, StartContainerValue, StartOffsetValue, budget) > 0;
    }

    /// <summary>Compare the selected boundary point of this range with one in another range.</summary>
    /// <remarks>
    /// Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-compareboundarypoints"/>.
    /// Returns -1, 0, or 1. Distinct tree roots are rejected.
    /// </remarks>
    public int CompareBoundaryPoints(DomRangeBoundaryComparison comparison, DomRange sourceRange)
    {
        ArgumentNullException.ThrowIfNull(sourceRange);
        var (thisNode, thisOffset, sourceNode, sourceOffset) = comparison switch
        {
            DomRangeBoundaryComparison.StartToStart =>
                (StartContainerValue, StartOffsetValue, sourceRange.StartContainerValue, sourceRange.StartOffsetValue),
            DomRangeBoundaryComparison.StartToEnd =>
                (EndContainerValue, EndOffsetValue, sourceRange.StartContainerValue, sourceRange.StartOffsetValue),
            DomRangeBoundaryComparison.EndToEnd =>
                (EndContainerValue, EndOffsetValue, sourceRange.EndContainerValue, sourceRange.EndOffsetValue),
            DomRangeBoundaryComparison.EndToStart =>
                (StartContainerValue, StartOffsetValue, sourceRange.EndContainerValue, sourceRange.EndOffsetValue),
            _ => throw new DomException(DomError.NotSupported, "Unknown Range boundary comparison mode.")
        };
        var budget = new DomNodeIterator.MutationBudget();
        return Compare(thisNode, thisOffset, sourceNode, sourceOffset, budget);
    }

    /// <summary>Return the Text data selected by the range in tree order.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-stringifier"/>.</remarks>
    public override string ToString() => Stringify(null);

    /// <summary>Clone the selected content into a detached document fragment without changing the range.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-clonecontents"/>.
    /// Copies partial boundary ancestors and UTF-16 CharacterData slices; contained doctypes are rejected.</remarks>
    public DomDocumentFragment CloneContents(CancellationToken cancellationToken = default)
        => CloneContents(null, cancellationToken);

    internal DomDocumentFragment CloneContents(Action<DomNode>? checkCopy, CancellationToken cancellationToken)
    {
        var budget = new DomNodeIterator.MutationBudget(cancellationToken);
        var start = StartContainerValue;
        var startOffset = StartOffsetValue;
        var end = EndContainerValue;
        var endOffset = EndOffsetValue;
        var fragment = start.NodeDocument.CreateDocumentFragment();
        if (Collapsed) { return fragment; }

        if (ReferenceEquals(start, end) && start is DomCharacterData same)
        {
            var clone = (DomCharacterData)Copy(same, fragment);
            clone.SetDataDirect(same.Data.Substring(startOffset, endOffset - startOffset));
            budget.CheckCancellation();
            return fragment;
        }

        var ancestor = CommonAncestor(start, end, budget);
        var pending = new Stack<(DomNode Source, DomNode Target, bool Full, int Index)>();
        pending.Push((ancestor, fragment, false, 0));
        while (pending.TryPop(out var frame))
        {
            budget.Consume();
            if (frame.Index == frame.Source.ChildNodes.Count)
            {
                if (frame.Full && frame.Source is DomTemplateElement template
                    && frame.Target is DomTemplateElement copied)
                {
                    pending.Push((template.Content, copied.Content, true, 0));
                }
                continue;
            }
            var child = frame.Source.ChildNodes[frame.Index];
            pending.Push((frame.Source, frame.Target, frame.Full, frame.Index + 1));
            var starts = !frame.Full && (ReferenceEquals(child, start) || IsAncestor(child, start, budget));
            var ends = !frame.Full && (ReferenceEquals(child, end) || IsAncestor(child, end, budget));
            var partial = starts != ends;
            var length = child is DomCharacterData data ? data.Length : child.ChildNodes.Count;
            var full = frame.Full || (!partial
                && Compare(start, startOffset, child, 0, budget) < 0
                && Compare(child, length, end, endOffset, budget) < 0);
            if (!partial && !full) { continue; }
            if (child is DomDocumentType)
            { throw new DomException(DomError.HierarchyRequest, "A Range containing a doctype cannot be cloned."); }
            var clone = Copy(child, frame.Target);
            if (partial && child is DomCharacterData original)
            {
                var copied = (DomCharacterData)clone;
                copied.SetDataDirect(starts ? original.Data[startOffset..] : original.Data[..endOffset]);
            }
            else if (child is not DomCharacterData)
            {
                pending.Push((child, clone, full, 0));
            }
        }
        budget.CheckCancellation();
        return fragment;

        DomNode Copy(DomNode source, DomNode target)
        {
            budget.Consume();
            checkCopy?.Invoke(source);
            if (source is DomElement element)
            {
                foreach (var attribute in element.Attributes) { budget.Consume(); }
            }
            if (source is DomTemplateElement template) { checkCopy?.Invoke(template.Content); }
            var clone = DomNode.CloneShallow(source, target.NodeDocument);
            target.AppendClonedChild(clone);
            return clone;
        }
    }

    /// <summary>Delete the selected contents and collapse this live range.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-deletecontents"/>.</remarks>
    public void DeleteContents() => DeleteContents(null, null, null);

    /// <summary>Extract selected content into a detached fragment and collapse this live range.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-extractcontents"/>.
    /// Fully contained nodes move with their identities; partial ancestors and CharacterData are copied.</remarks>
    public DomDocumentFragment ExtractContents(CancellationToken cancellationToken = default)
        => ExtractContents(null, null, cancellationToken);

    internal DomDocumentFragment ExtractContents(Action<DomNode>? checkClone,
        Action<DomDocumentFragment, DomNode, DomNode>? beforeCommit, CancellationToken cancellationToken)
    {
        var plan = new DomNode.MutationPlan(cancellationToken);
        var fragment = StageExtractContents(plan, checkClone);
        if (Collapsed)
        {
            beforeCommit?.Invoke(fragment, StartContainerValue, EndContainerValue);
            plan.Budget.CheckCancellation();
            return fragment;
        }
        if (beforeCommit is not null)
        {
            var (start, end) = plan.RangeEndpoints(this);
            beforeCommit(fragment, start, end);
        }
        plan.Commit();
        return fragment;
    }

    internal DomDocumentFragment StageExtractContents(DomNode.MutationPlan plan, Action<DomNode>? checkClone)
    {
        var budget = plan.Budget;
        var start = StartContainerValue;
        var startOffset = StartOffsetValue;
        var end = EndContainerValue;
        var endOffset = EndOffsetValue;
        var fragment = start.NodeDocument.CreateDocumentFragment();
        if (Collapsed)
        {
            budget.CheckCancellation();
            return fragment;
        }

        if (ReferenceEquals(start, end) && start is DomCharacterData same)
        {
            checkClone?.Invoke(same);
            var clone = (DomCharacterData)DomNode.CloneShallow(same, fragment.NodeDocument);
            clone.SetDataDirect(same.Data.Substring(startOffset, endOffset - startOffset));
            plan.Insert(fragment, clone, null);
            plan.ReplaceData(same, startOffset, endOffset - startOffset, "");
            return fragment;
        }

        var ancestor = CommonAncestor(start, end, budget);
        var newOffset = ReferenceEquals(start, ancestor) ? startOffset
            : Index(ChildBelow(ancestor, start, budget), ancestor, budget) + 1;
        plan.SetRangePoint(this, ancestor, newOffset);
        var pending = new Stack<(DomNode Source, DomNode Target, DomDocumentFragment Logical, int Index)>();
        pending.Push((ancestor, fragment, fragment, 0));
        while (pending.TryPop(out var frame))
        {
            budget.Consume();
            if (frame.Index == frame.Source.ChildNodes.Count)
            {
                if (!ReferenceEquals(frame.Target, frame.Logical))
                {
                    plan.Journal.Insert(frame.Target, frame.Logical, null);
                }
                continue;
            }
            var child = frame.Source.ChildNodes[frame.Index];
            pending.Push((frame.Source, frame.Target, frame.Logical, frame.Index + 1));
            var starts = ReferenceEquals(child, start) || IsAncestor(child, start, budget);
            var ends = ReferenceEquals(child, end) || IsAncestor(child, end, budget);
            var partial = starts != ends;
            var length = child is DomCharacterData data ? data.Length : child.ChildNodes.Count;
            var full = !partial
                && Compare(start, startOffset, child, 0, budget) < 0
                && Compare(child, length, end, endOffset, budget) < 0;
            if (!partial && !full) { continue; }
            if (child is DomDocumentType)
            { throw new DomException(DomError.HierarchyRequest, "A Range containing a doctype cannot be extracted."); }
            if (full)
            {
                plan.InsertProjected(frame.Target, frame.Logical, child, null);
                continue;
            }
            checkClone?.Invoke(child);
            if (child is DomElement element)
            {
                foreach (var attribute in element.Attributes) { budget.Consume(); }
            }
            var clone = DomNode.CloneShallow(child, frame.Target.NodeDocument);
            if (child is DomCharacterData original)
            {
                var copied = (DomCharacterData)clone;
                var offset = starts ? startOffset : 0;
                var count = starts ? original.Length - startOffset : endOffset;
                copied.SetDataDirect(original.Data.Substring(offset, count));
                plan.InsertProjected(frame.Target, frame.Logical, clone, null);
                plan.ReplaceData(original, offset, count, "");
            }
            else
            {
                plan.InsertProjected(frame.Target, frame.Logical, clone, null);
                var subfragment = child.NodeDocument.CreateDocumentFragment();
                pending.Push((child, clone, subfragment, 0));
            }
        }
        return fragment;
    }

    /// <summary>Wrap the selected content in a node, repairing live ranges atomically.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-surroundcontents"/>.
    /// Failed preflight leaves the tree and live cursors unchanged.</remarks>
    public void SurroundContents(DomNode newParent, CancellationToken cancellationToken = default)
        => SurroundContents(newParent, null, null, null, cancellationToken);

    internal void SurroundContents(DomNode newParent, Action<DomNode>? checkClone,
        Action<DomNode, DomNode, DomText?>? preflight,
        Action<DomNode.MutationPlan, DomNode, DomNode>? beforeCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(newParent);
        var plan = new DomNode.MutationPlan(cancellationToken);
        var budget = plan.Budget;
        budget.CheckCancellation();
        var ancestor = CommonAncestor(StartContainerValue, EndContainerValue, budget);
        CheckPartial(StartContainerValue);
        CheckPartial(EndContainerValue);
        if (newParent is DomDocument or DomDocumentType or DomDocumentFragment)
        { throw new DomException(DomError.InvalidNodeType, "This node type cannot surround a Range."); }

        var fragment = StageExtractContents(plan, checkClone);
        plan.Journal.ReplaceAll(newParent, null);
        plan.RemoveChildren(newParent);
        var (start, offset) = plan.RangeStart(this);
        StageInsertNode(plan, newParent, start, offset, preflight);
        plan.Insert(newParent, fragment, null);
        var parent = plan.Parent(newParent)
            ?? throw new DomException(DomError.InvalidState, "Surrounding node has no projected parent.");
        var index = plan.Index(plan.Children(parent), newParent);
        if (index < 0) { throw new DomException(DomError.InvalidState, "Surrounding node is absent from its parent."); }
        plan.SetRangePoint(this, parent, index);
        plan.SetRangeEndIfCollapsed(this, parent, index + 1);
        beforeCommit?.Invoke(plan, parent, newParent);
        plan.Commit();

        void CheckPartial(DomNode node)
        {
            for (DomNode? current = node; current is not null && !ReferenceEquals(current, ancestor);
                current = Parent(current, budget))
            {
                budget.Consume();
                if (current is not DomText)
                { throw new DomException(DomError.InvalidState, "A non-Text node is partially contained in the Range."); }
            }
        }
    }

    /// <summary>Insert a node at the start, splitting Text and repairing live ranges atomically.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-range-insertnode"/>.
    /// Fragment children and moved nodes are inserted using the same bounded mutation plan.</remarks>
    public void InsertNode(DomNode node) => InsertNode(node, null, null, null);

    internal void InsertNode(DomNode node, Action<DomNode, DomNode, DomText?>? preflight,
        Action<DomNode, DomNode>? reserveEndpoints, Action? beforeCommit)
    {
        ArgumentNullException.ThrowIfNull(node);
        var plan = new DomNode.MutationPlan();
        StageInsertNode(plan, node, StartContainerValue, StartOffsetValue, preflight);
        if (reserveEndpoints is not null)
        {
            var (startNode, endNode) = plan.RangeEndpoints(this);
            reserveEndpoints(startNode, endNode);
        }
        beforeCommit?.Invoke();
        plan.Commit();
    }

    private void StageInsertNode(DomNode.MutationPlan plan, DomNode node, DomNode start, int startOffset,
        Action<DomNode, DomNode, DomText?>? preflight)
    {
        if (start is DomComment or DomProcessingInstruction || ReferenceEquals(start, node)
            || (start is DomText && plan.Parent(start) is null))
        {
            throw new DomException(DomError.HierarchyRequest, "The Range start cannot accept this insertion.");
        }

        DomNode? reference = start is DomText ? start
            : startOffset < plan.Children(start).Count ? plan.Children(start)[startOffset] : null;
        var parent = reference is null ? start : plan.Parent(reference)
            ?? throw new DomException(DomError.InvalidState, "Range reference has no parent.");
        var validationReference = ReferenceEquals(node, reference) ? plan.Sibling(node, true) : reference;
        plan.ValidateInsertion(parent, node, validationReference, null);
        preflight?.Invoke(parent, node, start as DomText);
        if (start is DomText text) { reference = plan.SplitTextNode(text, startOffset); }
        if (ReferenceEquals(node, reference)) { reference = plan.Sibling(node, true); }
        // Range insertion explicitly removes the incoming node before invoking
        // pre-insert, so its insertion snapshot must see that removal as well.
        plan.RemoveAndJournal(node);
        var siblings = plan.Children(parent);
        var index = reference is null ? siblings.Count : plan.Index(siblings, reference);
        if (index < 0) { throw new DomException(DomError.InvalidState, "Range reference is absent from its parent."); }
        var newOffset = checked(index + (node is DomDocumentFragment ? plan.Children(node).Count : 1));
        plan.Insert(parent, node, reference);
        plan.SetRangeEndIfCollapsed(this, parent, newOffset);
    }

    internal void DeleteContents(Action<DomNode>? reserveBoundary, Action<int>? checkStorage, Action? beforeCommit)
    {
        var plan = new DomNode.MutationPlan();
        var budget = plan.Budget;
        if (Collapsed) { return; }
        var start = StartContainerValue;
        var startOffset = StartOffsetValue;
        var end = EndContainerValue;
        var endOffset = EndOffsetValue;
        if (ReferenceEquals(start, end) && start is DomCharacterData same)
        {
            reserveBoundary?.Invoke(same);
            checkStorage?.Invoke(same.Length - (endOffset - startOffset));
            plan.ReplaceData(same, startOffset, endOffset - startOffset, "");
            beforeCommit?.Invoke();
            plan.Commit();
            return;
        }

        var ancestor = CommonAncestor(start, end, budget);
        var removals = new List<DomNode>();
        var pending = new Stack<(DomNode Node, int NextChild)>();
        pending.Push((ancestor, 0));
        while (pending.TryPop(out var frame))
        {
            budget.Consume();
            if (frame.NextChild >= frame.Node.ChildNodes.Count) { continue; }
            var child = frame.Node.ChildNodes[frame.NextChild];
            pending.Push((frame.Node, frame.NextChild + 1));
            var length = child is DomCharacterData data ? data.Length : child.ChildNodes.Count;
            if (Compare(start, startOffset, child, 0, budget) < 0
                && Compare(child, length, end, endOffset, budget) < 0)
            {
                removals.Add(child);
            }
            else if (child.ChildNodes.Count != 0) { pending.Push((child, 0)); }
        }

        DomNode newNode;
        int newOffset;
        if (ReferenceEquals(start, ancestor))
        {
            newNode = start;
            newOffset = startOffset;
        }
        else
        {
            var reference = ChildBelow(ancestor, start, budget);
            newNode = ancestor;
            newOffset = Index(reference, ancestor, budget) + 1;
        }
        reserveBoundary?.Invoke(newNode);
        if (start is DomCharacterData) { checkStorage?.Invoke(startOffset); }
        if (end is DomCharacterData endCharacterData) { checkStorage?.Invoke(endCharacterData.Length - endOffset); }
        plan.SetRangePoint(this, newNode, newOffset);
        if (start is DomCharacterData startData)
        {
            plan.ReplaceData(startData, startOffset, startData.Length - startOffset, "");
        }
        foreach (var node in removals) { plan.RemoveAndJournal(node); }
        if (end is DomCharacterData endData) { plan.ReplaceData(endData, 0, endOffset, ""); }
        beforeCommit?.Invoke();
        plan.Commit();
    }

    internal string Stringify(Action<int>? checkLength)
    {
        var budget = new DomNodeIterator.MutationBudget();
        var result = new StringBuilder();

        void Append(DomText text, int start, int count)
        {
            budget.CheckCancellation();
            checkLength?.Invoke(checked(result.Length + count));
            result.Append(text.Data, start, count);
        }

        if (ReferenceEquals(StartContainerValue, EndContainerValue) && StartContainerValue is DomText same)
        {
            Append(same, StartOffsetValue, EndOffsetValue - StartOffsetValue);
            return result.ToString();
        }

        if (StartContainerValue is DomText startText)
        {
            Append(startText, StartOffsetValue, startText.Length - StartOffsetValue);
        }

        var ancestor = CommonAncestor(StartContainerValue, EndContainerValue, budget);
        var pending = new Stack<(DomNode Node, int NextChild)>();
        pending.Push((ancestor, 0));
        while (pending.TryPop(out var frame))
        {
            budget.Consume();
            if (frame.NextChild >= frame.Node.ChildNodes.Count) { continue; }
            var child = frame.Node.ChildNodes[frame.NextChild];
            pending.Push((frame.Node, frame.NextChild + 1));
            if (child is DomText text
                && Compare(StartContainerValue, StartOffsetValue, text, 0, budget) < 0
                && Compare(text, text.Length, EndContainerValue, EndOffsetValue, budget) < 0)
            {
                Append(text, 0, text.Length);
            }
            if (child.ChildNodes.Count != 0) { pending.Push((child, 0)); }
        }

        if (EndContainerValue is DomText endText) { Append(endText, 0, EndOffsetValue); }
        return result.ToString();
    }

    internal static int CompareForMutation(DomNode a, int aOffset, DomNode b, int bOffset,
        DomNodeIterator.MutationBudget? budget = null)
        => Compare(a, aOffset, b, bOffset, budget ?? new DomNodeIterator.MutationBudget());

    internal static bool SameRoot(DomNode a, DomNode b, DomNodeIterator.MutationBudget budget)
        => ReferenceEquals(Root(a, budget), Root(b, budget));

    internal void Assign(DomNode startContainer, int startOffset, DomNode endContainer, int endOffset)
    {
        StartContainerValue = startContainer;
        StartOffsetValue = startOffset;
        EndContainerValue = endContainer;
        EndOffsetValue = endOffset;
    }

    internal void SetRegisteredDocument(DomDocument document) => RegisteredDocument = document;

    private void SetBoundary(DomNode node, uint offset, bool start)
    {
        ArgumentNullException.ThrowIfNull(node);
        ValidatePoint(node, offset);

        var plan = new DomNode.MutationPlan();
        plan.SetBoundary(this, node, (int)offset, start);
        plan.Commit();
    }

    private void SetBoundaryBeforeAfter(DomNode node, bool start, bool after)
    {
        ArgumentNullException.ThrowIfNull(node);
        var plan = new DomNode.MutationPlan();
        plan.SetBoundaryBeforeAfter(this, node, start, after);
        plan.Commit();
    }

    private static int ValidatePoint(DomNode node, uint offset)
    {
        if (node is DomDocumentType)
        {
            throw new DomException(DomError.InvalidNodeType, "A doctype cannot be a Range boundary container.");
        }
        var max = node is DomCharacterData data ? data.Length : node.ChildNodes.Count;
        if (offset > max)
        {
            throw new DomException(DomError.IndexSize, "Range boundary offset exceeds the node's length.");
        }
        return (int)offset;
    }

    private static DomNode CommonAncestor(DomNode a, DomNode b, DomNodeIterator.MutationBudget budget)
    {
        var ancestors = new HashSet<DomNode>();
        for (DomNode? current = a; current is not null; current = Parent(current, budget))
        {
            budget.Consume();
            ancestors.Add(current);
        }
        for (DomNode? current = b; current is not null; current = Parent(current, budget))
        {
            budget.Consume();
            if (ancestors.Contains(current)) { return current; }
        }
        throw new DomException(DomError.WrongDocument, "Range boundary points have different roots.");
    }

    private static int Compare(DomNode a, int aOffset, DomNode b, int bOffset,
        DomNodeIterator.MutationBudget budget)
    {
        if (ReferenceEquals(a, b)) { return aOffset.CompareTo(bOffset); }
        if (!ReferenceEquals(Root(a, budget), Root(b, budget)))
        {
            throw new DomException(DomError.WrongDocument, "Range boundary points have different roots.");
        }

        if (IsAncestor(a, b, budget))
        {
            var child = ChildBelow(a, b, budget);
            return aOffset <= Index(child, a, budget) ? -1 : 1;
        }

        if (IsAncestor(b, a, budget))
        {
            var child = ChildBelow(b, a, budget);
            return bOffset <= Index(child, b, budget) ? 1 : -1;
        }

        var ancestors = new HashSet<DomNode>();
        for (DomNode? current = a; current is not null; current = Parent(current, budget))
        {
            budget.Consume();
            ancestors.Add(current);
        }
        DomNode? common = b;
        while (common is not null && !ancestors.Contains(common))
        {
            budget.Consume();
            common = Parent(common, budget);
        }
        if (common is null) { throw new DomException(DomError.WrongDocument, "Range boundary points have different roots."); }
        var aChild = ChildBelow(common, a, budget);
        var bChild = ChildBelow(common, b, budget);
        return Index(aChild, common, budget).CompareTo(Index(bChild, common, budget));
    }

    private static DomNode Root(DomNode node, DomNodeIterator.MutationBudget budget)
    {
        while (Parent(node, budget) is { } parent) { node = parent; }
        return node;
    }

    private static bool IsAncestor(DomNode ancestor, DomNode node, DomNodeIterator.MutationBudget budget)
    {
        for (DomNode? current = Parent(node, budget); current is not null; current = Parent(current, budget))
        {
            budget.Consume();
            if (ReferenceEquals(current, ancestor)) { return true; }
        }
        return false;
    }

    private static DomNode ChildBelow(DomNode ancestor, DomNode node, DomNodeIterator.MutationBudget budget)
    {
        var child = node;
        while (Parent(child, budget) is { } parent && !ReferenceEquals(parent, ancestor))
        {
            budget.Consume();
            child = parent;
        }
        return child;
    }

    private static int Index(DomNode node, DomNode parent, DomNodeIterator.MutationBudget budget)
    {
        for (var index = 0; index < parent.ChildNodes.Count; index++)
        {
            budget.Consume();
            if (ReferenceEquals(parent.ChildNodes[index], node)) { return index; }
        }
        throw new DomException(DomError.InvalidState, "Range boundary ancestry is inconsistent.");
    }

    private static DomNode? Parent(DomNode node, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        return node.ParentNode;
    }
}

internal sealed class DomRangeRegistration(DomRange range)
{
    internal readonly WeakReference<DomRange> Target = new(range);
    internal DomRangeRegistration? Next;
}

internal sealed class DomRangeRegistry
{
    internal DomRangeRegistration? First;

    internal DomRangeRegistryPlan Preflight(DomDocument document, DomNodeIterator.MutationBudget budget)
        => new(this, document, budget);
}

internal sealed class DomRangeRegistryPlan
{
    private readonly DomRangeRegistry registry;
    private readonly DomDocument document;
    private readonly List<DomRangeState> states = [];

    internal DomRangeRegistryPlan(DomRangeRegistry registry, DomDocument document, DomNodeIterator.MutationBudget budget)
    {
        this.registry = registry;
        this.document = document;
        budget.Consume();
        for (var entry = registry.First; entry is not null; entry = entry.Next)
        {
            budget.Consume();
            if (entry.Target.TryGetTarget(out var range)) { states.Add(new DomRangeState(range, budget)); }
        }
    }

    internal void Add(DomRange range, DomNodeIterator.MutationBudget budget)
    {
        for (var index = 0; index < states.Count; index++) { budget.Consume(); }
        states.Insert(0, new DomRangeState(range, budget));
    }

    internal DomRangeState Get(DomRange range, DomNodeIterator.MutationBudget budget)
    {
        foreach (var state in states)
        {
            budget.Consume();
            if (ReferenceEquals(state.Range, range)) { return state; }
        }
        throw new DomException(DomError.InvalidState, "Range registration is missing from its node document.");
    }

    internal void Remove(DomNode node, DomNode parent, int index, DomNode.MutationPlan tree)
    {
        foreach (var state in states)
        {
            tree.Budget.Consume();
            state.Remove(node, parent, index, tree);
        }
    }

    internal ChildRemovalPlan PrepareChildRemovals(DomNode parent, DomNode.MutationPlan tree)
        => new(this, parent, tree);

    internal sealed class ChildRemovalPlan
    {
        private readonly List<DomRangeState> states = [];
        private readonly DomNode parent;
        private readonly DomNode.MutationPlan tree;

        internal ChildRemovalPlan(DomRangeRegistryPlan registry, DomNode parent, DomNode.MutationPlan tree)
        {
            this.parent = parent;
            this.tree = tree;
            tree.Budget.Consume();
            foreach (var state in registry.states)
            {
                tree.Budget.Consume();
                if (tree.IsAncestor(parent, state.StartContainer) || tree.IsAncestor(parent, state.EndContainer))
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
                state.Remove(node, parent, 0, tree);
            }
        }
    }

    internal void Insert(DomNode parent, int index, int count, DomNodeIterator.MutationBudget budget)
    {
        foreach (var state in states) { budget.Consume(); state.Insert(parent, index, count, budget); }
    }

    internal void ReplaceData(DomCharacterData node, int offset, int count, int insertedLength,
        DomNodeIterator.MutationBudget budget)
    {
        foreach (var state in states) { budget.Consume(); state.ReplaceData(node, offset, count, insertedLength, budget); }
    }

    internal void SplitText(DomText node, DomText suffix, int offset, DomNode parent, int parentOffset,
        DomNodeIterator.MutationBudget budget)
    {
        foreach (var state in states) { budget.Consume(); state.SplitText(node, suffix, offset, parent, parentOffset, budget); }
    }

    internal void MergeText(DomText removed, DomText survivor, int survivorLength, DomNode parent, int index,
        DomNodeIterator.MutationBudget budget)
    {
        foreach (var state in states)
        { budget.Consume(); state.MergeText(removed, survivor, survivorLength, parent, index, budget); }
    }

    internal void Move(DomNode subtree, DomDocument source, DomRangeRegistryPlan destination,
        DomNode.MutationPlan tree)
    {
        for (var index = states.Count - 1; index >= 0; index--)
        {
            tree.Budget.Consume();
            var state = states[index];
            if (tree.Document(state.StartContainer) == source
                && tree.IsAncestor(subtree, state.StartContainer)
                && tree.IsAncestor(subtree, state.EndContainer))
            {
                tree.Charge(states.Count - index - 1);
                tree.Charge(destination.states.Count);
                states.RemoveAt(index);
                destination.states.Insert(0, state);
            }
        }
    }

    internal void Move(DomRangeState state, DomRangeRegistryPlan destination,
        DomNodeIterator.MutationBudget budget)
    {
        var index = 0;
        while (index < states.Count)
        {
            budget.Consume();
            if (ReferenceEquals(states[index], state)) { break; }
            index++;
        }
        if (index == states.Count) { throw new DomException(DomError.InvalidState, "Range registration is missing from its node document."); }
        for (var item = index + 1; item < states.Count; item++) { budget.Consume(); }
        for (var item = 0; item < destination.states.Count; item++) { budget.Consume(); }
        states.RemoveAt(index);
        destination.states.Insert(0, state);
    }

    internal void PrepareCommit(DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        foreach (var state in states) { budget.Consume(); state.PrepareCommit(budget); }
    }

    internal void Commit()
    {
        registry.First = null;
        for (var index = states.Count - 1; index >= 0; index--)
        {
            var state = states[index];
            state.Commit();
            state.Range.SetRegisteredDocument(document);
            var entry = state.Range.Registration;
            entry.Next = registry.First;
            registry.First = entry;
        }
    }
}

internal sealed class DomRangeState
{
    internal DomRange Range { get; }
    internal DomNode StartContainer { get; private set; }
    internal int StartOffset { get; private set; }
    internal DomNode EndContainer { get; private set; }
    internal int EndOffset { get; private set; }

    internal DomRangeState(DomRange range, DomNodeIterator.MutationBudget budget)
    {
        Range = range;
        budget.Consume();
        StartContainer = range.StartContainerValue;
        budget.Consume();
        StartOffset = range.StartOffsetValue;
        budget.Consume();
        EndContainer = range.EndContainerValue;
        budget.Consume();
        EndOffset = range.EndOffsetValue;
    }

    internal void SetBoundary(DomNode node, int offset, bool start, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        budget.Consume();
        if (start)
        {
            StartContainer = node;
            StartOffset = offset;
            if (!DomRange.SameRoot(StartContainer, EndContainer, budget)
                || DomRange.CompareForMutation(StartContainer, StartOffset, EndContainer, EndOffset, budget) > 0)
            { EndContainer = node; EndOffset = offset; }
        }
        else
        {
            EndContainer = node;
            EndOffset = offset;
            if (!DomRange.SameRoot(StartContainer, EndContainer, budget)
                || DomRange.CompareForMutation(StartContainer, StartOffset, EndContainer, EndOffset, budget) > 0)
            { StartContainer = node; StartOffset = offset; }
        }
    }

    internal void Collapse(bool toStart, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        budget.Consume();
        if (toStart) { EndContainer = StartContainer; EndOffset = StartOffset; }
        else { StartContainer = EndContainer; StartOffset = EndOffset; }
    }

    internal void SetPoint(DomNode node, int offset, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        StartContainer = EndContainer = node;
        StartOffset = EndOffset = offset;
    }

    internal void SetEndIfCollapsed(DomNode node, int offset, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        if (ReferenceEquals(StartContainer, EndContainer) && StartOffset == EndOffset)
        {
            EndContainer = node;
            EndOffset = offset;
        }
    }

    internal void Remove(DomNode removed, DomNode parent, int index, DomNode.MutationPlan tree)
    {
        tree.Budget.Consume();
        if (ReferenceEquals(StartContainer, parent) && StartOffset > index) { StartOffset--; }
        tree.Budget.Consume();
        if (ReferenceEquals(EndContainer, parent) && EndOffset > index) { EndOffset--; }
        if (!ReferenceEquals(StartContainer, parent) && tree.IsAncestor(removed, StartContainer))
        { StartContainer = parent; StartOffset = index; }
        if (!ReferenceEquals(EndContainer, parent) && tree.IsAncestor(removed, EndContainer))
        { EndContainer = parent; EndOffset = index; }
    }

    internal void Insert(DomNode parent, int index, int count, DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        if (ReferenceEquals(StartContainer, parent) && StartOffset > index) { StartOffset += count; }
        budget.Consume();
        if (ReferenceEquals(EndContainer, parent) && EndOffset > index) { EndOffset += count; }
    }

    internal void ReplaceData(DomCharacterData node, int offset, int count, int insertedLength,
        DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        if (ReferenceEquals(StartContainer, node) && StartOffset > offset)
        {
            StartOffset = StartOffset <= offset + count
                ? offset
                : StartOffset + insertedLength - count;
        }
        budget.Consume();
        if (ReferenceEquals(EndContainer, node) && EndOffset > offset)
        {
            EndOffset = EndOffset <= offset + count
                ? offset
                : EndOffset + insertedLength - count;
        }
    }

    internal void SplitText(DomText node, DomText suffix, int offset, DomNode parent, int parentOffset,
        DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        if (ReferenceEquals(StartContainer, node) && StartOffset > offset)
        { StartContainer = suffix; StartOffset -= offset; }
        else if (ReferenceEquals(StartContainer, parent) && StartOffset == parentOffset) { StartOffset++; }
        budget.Consume();
        if (ReferenceEquals(EndContainer, node) && EndOffset > offset)
        { EndContainer = suffix; EndOffset -= offset; }
        else if (ReferenceEquals(EndContainer, parent) && EndOffset == parentOffset) { EndOffset++; }
    }

    internal void MergeText(DomText removed, DomText survivor, int survivorLength, DomNode parent, int index,
        DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        if (ReferenceEquals(StartContainer, removed))
        { StartContainer = survivor; StartOffset += survivorLength; }
        else if (ReferenceEquals(StartContainer, parent) && StartOffset == index)
        { StartContainer = survivor; StartOffset = survivorLength; }
        budget.Consume();
        if (ReferenceEquals(EndContainer, removed))
        { EndContainer = survivor; EndOffset += survivorLength; }
        else if (ReferenceEquals(EndContainer, parent) && EndOffset == index)
        { EndContainer = survivor; EndOffset = survivorLength; }
    }

    internal void PrepareCommit(DomNodeIterator.MutationBudget budget)
    {
        budget.Consume();
        budget.Consume();
        budget.Consume();
    }

    internal void Commit() => Range.Assign(StartContainer, StartOffset, EndContainer, EndOffset);
}
