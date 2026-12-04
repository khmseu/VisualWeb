using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class ChildListJournalTests
{
    [Fact]
    public void MoveAndFragmentInsertionCaptureLogicalSnapshotsAndGrouping()
    {
        var document = new DomDocument();
        var source = document.CreateElement("source");
        var target = document.CreateElement("target");
        var before = document.CreateComment("before");
        var moved = document.CreateElement("moved");
        var after = document.CreateComment("after");
        var left = document.CreateComment("left");
        var right = document.CreateComment("right");
        source.AppendChild(before); source.AppendChild(moved); source.AppendChild(after);
        target.AppendChild(left); target.AppendChild(right);

        var fragment = document.CreateDocumentFragment();
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        fragment.AppendChild(first); fragment.AppendChild(second);

        var plan = new DomNode.MutationPlan();
        plan.Insert(target, moved, right);
        plan.Insert(target, fragment, right);

        AssertChildRecord(plan, 0, source, [], [moved], before, after);
        AssertChildRecord(plan, 1, target, [moved], [], left, right);
        AssertChildRecord(plan, 2, fragment, [], [first, second], null, null);
        AssertChildRecord(plan, 3, target, [first, second], [], moved, right);
        Assert.Equal(4, plan.Journal.Entries.Count);

        plan.Commit();
        Assert.Equal(new DomNode[] { left, moved, first, second, right }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void SameParentMoveSnapshotsSiblingsAfterSourceRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateComment("first");
        var moved = document.CreateElement("moved");
        var middle = document.CreateComment("middle");
        var reference = document.CreateComment("reference");
        root.AppendChild(first); root.AppendChild(moved); root.AppendChild(middle); root.AppendChild(reference);

        var plan = new DomNode.MutationPlan();
        plan.Insert(root, moved, reference);

        AssertChildRecord(plan, 0, root, [], [moved], first, middle);
        AssertChildRecord(plan, 1, root, [moved], [], middle, reference);
        plan.Commit();
        Assert.Equal(new DomNode[] { first, middle, moved, reference }, root.ChildNodes);
    }

    [Fact]
    public void ReplacingWithTheNextSiblingKeepsPreRemovalAndAdjustedReferenceSnapshots()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateComment("left");
        var old = document.CreateElement("old");
        var incoming = document.CreateElement("incoming");
        var right = document.CreateComment("right");
        root.AppendChild(left); root.AppendChild(old); root.AppendChild(incoming); root.AppendChild(right);
        var plan = new DomNode.MutationPlan();

        plan.Replace(root, incoming, old);

        AssertChildRecord(plan, 0, root, [], [incoming], old, right);
        AssertChildRecord(plan, 1, root, [incoming], [old], left, right);
        plan.Commit();
        Assert.Equal(new DomNode[] { left, incoming, right }, root.ChildNodes);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ReplacingANodeWithItselfRecordsAdoptionRemovalThenInsertion(bool hasPrevious, bool hasNext)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = hasPrevious ? document.CreateComment("previous") : null;
        var node = document.CreateElement("node");
        var next = hasNext ? document.CreateComment("next") : null;
        if (previous is not null) { root.AppendChild(previous); }
        root.AppendChild(node);
        if (next is not null) { root.AppendChild(next); }
        var original = root.ChildNodes.ToArray();
        var plan = new DomNode.MutationPlan();

        plan.Replace(root, node, node);

        Assert.Equal(2, plan.Journal.Entries.Count);
        AssertChildRecord(plan, 0, root, [], [node], previous, next);
        AssertChildRecord(plan, 1, root, [node], [], previous, next);
        Assert.Equal(original, root.ChildNodes);
        plan.Commit();
        Assert.Equal(original, root.ChildNodes);
        Assert.Same(root, node.ParentNode);

        plan = new DomNode.MutationPlan();
        plan.Replace(root, node, node);
        plan.RemoveAndJournal(node);
        Assert.Equal(3, plan.Journal.Entries.Count);
        AssertChildRecord(plan, 2, root, [], [node], previous, next);
        plan.Commit();
        Assert.Null(node.ParentNode);
    }

    [Fact]
    public void SelfReplacementValidatesDocumentChildrenAndRejectsAnUnrelatedParent()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        document.AppendChild(doctype); document.AppendChild(root);
        var plan = new DomNode.MutationPlan();

        plan.Replace(document, doctype, doctype);
        plan.Replace(document, root, root);

        Assert.Equal(4, plan.Journal.Entries.Count);
        AssertChildRecord(plan, 0, document, [], [doctype], null, root);
        AssertChildRecord(plan, 1, document, [doctype], [], null, root);
        AssertChildRecord(plan, 2, document, [], [root], doctype, null);
        AssertChildRecord(plan, 3, document, [root], [], doctype, null);
        plan.Commit();
        Assert.Equal(new DomNode[] { doctype, root }, document.ChildNodes);

        var other = document.CreateElement("other");
        var invalid = new DomNode.MutationPlan();
        var error = Assert.Throws<DomException>(() => invalid.Replace(other, root, root));
        Assert.Equal(DomError.NotFound, error.Error);
        Assert.Empty(invalid.Journal.Entries);
        Assert.Equal(new DomNode[] { doctype, root }, document.ChildNodes);
    }

    [Fact]
    public void SelfReplacementCancellationAndWorkFailureDoNotChangeTreeOrLiveRange()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var node = document.CreateElement("node");
        var after = document.CreateComment("after");
        root.AppendChild(node); root.AppendChild(after);
        var range = document.CreateRange();
        range.SetStart(node, 0); range.SetEnd(node, 0);
        using var cancellation = new CancellationTokenSource();
        var plan = new DomNode.MutationPlan(cancellation.Token);
        plan.Replace(root, node, node);
        Assert.Equal(2, plan.Journal.Entries.Count);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(plan.Commit);
        Assert.Equal(new DomNode[] { node, after }, root.ChildNodes);
        Assert.Same(node, range.StartContainer);
        Assert.Same(node, range.EndContainer);

        using (DomNodeIterator.BeginMutationPreflight(1, new(1), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => root.ReplaceChild(node, node));
        }
        Assert.Equal(new DomNode[] { node, after }, root.ChildNodes);
        Assert.Same(node, range.StartContainer);
        Assert.Same(node, range.EndContainer);
    }

    [Fact]
    public void SelfReplacementWorkLimitFailsAtomicallyAtEveryPreflightStep()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var before = document.CreateComment("before");
        var node = document.CreateElement("node");
        var after = document.CreateComment("after");
        root.AppendChild(before); root.AppendChild(node); root.AppendChild(after);
        var range = document.CreateRange();
        range.SetStart(node, 0); range.SetEnd(node, 0);
        var measured = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, measured, TestContext.Current.CancellationToken))
        {
            root.ReplaceChild(node, node);
        }

        for (var limit = 0; limit < measured.Used; limit++)
        {
            using (DomNodeIterator.BeginMutationPreflight(limit, new(limit), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => root.ReplaceChild(node, node));
            }
            Assert.Equal(new DomNode[] { before, node, after }, root.ChildNodes);
            Assert.Same(root, node.ParentNode);
            Assert.Same(node, range.StartContainer);
            Assert.Same(node, range.EndContainer);
        }

        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used),
            TestContext.Current.CancellationToken))
        {
            Assert.Same(node, root.ReplaceChild(node, node));
        }
        Assert.Equal(new DomNode[] { before, node, after }, root.ChildNodes);
    }

    [Fact]
    public void ReplaceAndReplaceAllUseCombinedRecordsAndSuppressPhysicalRemovals()
    {
        var document = new DomDocument();
        var source = document.CreateElement("source");
        var target = document.CreateElement("target");
        var sourceBefore = document.CreateComment("source-before");
        var incoming = document.CreateElement("incoming");
        var sourceAfter = document.CreateComment("source-after");
        var left = document.CreateComment("left");
        var old = document.CreateElement("old");
        var right = document.CreateComment("right");
        source.AppendChild(sourceBefore); source.AppendChild(incoming); source.AppendChild(sourceAfter);
        target.AppendChild(left); target.AppendChild(old); target.AppendChild(right);

        var replacement = document.CreateDocumentFragment();
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        replacement.AppendChild(first); replacement.AppendChild(second);

        var plan = new DomNode.MutationPlan();
        plan.Replace(target, incoming, old);
        plan.ReplaceAll(target, replacement);

        AssertChildRecord(plan, 0, source, [], [incoming], sourceBefore, sourceAfter);
        AssertChildRecord(plan, 1, target, [incoming], [old], left, right);
        AssertChildRecord(plan, 2, replacement, [], [first, second], null, null);
        AssertChildRecord(plan, 3, target, [first, second], [left, incoming, right], null, null);
        Assert.Equal(4, plan.Journal.Entries.Count);

        plan.Commit();
        Assert.Equal(new DomNode[] { first, second }, target.ChildNodes);
        Assert.Empty(replacement.ChildNodes);
    }

    [Fact]
    public void ReplacingWithFragmentKeepsItsOwnRecordBeforeTheCombinedReplacementRecord()
    {
        var document = new DomDocument();
        var target = document.CreateElement("target");
        var left = document.CreateComment("left");
        var old = document.CreateElement("old");
        var right = document.CreateComment("right");
        target.AppendChild(left); target.AppendChild(old); target.AppendChild(right);
        var fragment = document.CreateDocumentFragment();
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        fragment.AppendChild(first); fragment.AppendChild(second);
        var plan = new DomNode.MutationPlan();

        plan.Replace(target, fragment, old);

        AssertChildRecord(plan, 0, fragment, [], [first, second], null, null);
        AssertChildRecord(plan, 1, target, [first, second], [old], left, right);
        Assert.Equal(2, plan.Journal.Entries.Count);
        plan.Commit();
        Assert.Equal(new DomNode[] { left, first, second, right }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void InsertingAnEmptyFragmentProducesNoRecords()
    {
        var document = new DomDocument();
        var target = document.CreateElement("target");
        var existing = document.CreateComment("existing");
        target.AppendChild(existing);
        var fragment = document.CreateDocumentFragment();
        var plan = new DomNode.MutationPlan();

        plan.Insert(target, fragment, existing);

        Assert.Empty(plan.Journal.Entries);
        plan.Commit();
        Assert.Equal(new DomNode[] { existing }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void ReplacingWithAnEmptyFragmentOnlyRecordsTheRemovedTargetChild()
    {
        var document = new DomDocument();
        var target = document.CreateElement("target");
        var before = document.CreateComment("before");
        var old = document.CreateElement("old");
        var after = document.CreateComment("after");
        target.AppendChild(before); target.AppendChild(old); target.AppendChild(after);
        var fragment = document.CreateDocumentFragment();
        var plan = new DomNode.MutationPlan();

        plan.Replace(target, fragment, old);

        Assert.Single(plan.Journal.Entries);
        AssertChildRecord(plan, 0, target, [], [old], before, after);
        plan.Commit();
        Assert.Equal(new DomNode[] { before, after }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void ReplacingAllWithAnEmptyFragmentOnlyRecordsNonemptyTargetRemoval()
    {
        var document = new DomDocument();
        var target = document.CreateElement("target");
        var first = document.CreateElement("first");
        var second = document.CreateComment("second");
        target.AppendChild(first); target.AppendChild(second);
        var fragment = document.CreateDocumentFragment();
        var plan = new DomNode.MutationPlan();

        plan.ReplaceAll(target, fragment);

        Assert.Single(plan.Journal.Entries);
        AssertChildRecord(plan, 0, target, [], [first, second], null, null);
        plan.Commit();
        Assert.Empty(target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);

        var emptyPlan = new DomNode.MutationPlan();
        emptyPlan.ReplaceAll(target, fragment);
        Assert.Empty(emptyPlan.Journal.Entries);
        emptyPlan.Commit();
        Assert.Empty(target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void NormalizationJournalUsesTreeOrderAndInterleavesCharacterData()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var emptyBefore = document.CreateTextNode("");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("b");
        var emptyAfter = document.CreateTextNode("");
        root.AppendChild(emptyBefore); root.AppendChild(first);
        root.AppendChild(second); root.AppendChild(emptyAfter);

        var plan = new DomNode.MutationPlan();
        root.StageNormalize(plan, int.MaxValue, int.MaxValue, null, TestContext.Current.CancellationToken);

        AssertChildRecord(plan, 0, root, [], [emptyBefore], null, first);
        Assert.IsType<DomCharacterDataJournalEntry>(plan.Journal.Entries[1]);
        Assert.Same(first, Assert.IsType<DomCharacterDataJournalEntry>(plan.Journal.Entries[1]).Target);
        AssertChildRecord(plan, 2, root, [], [second], first, emptyAfter);
        AssertChildRecord(plan, 3, root, [], [emptyAfter], first, null);

        plan.Commit();
        Assert.Equal("ab", first.Data);
        Assert.Equal(new DomNode[] { first }, root.ChildNodes);
    }

    [Fact]
    public void NormalizationJournalTraversesNestedTextBeforeFollowingRootSiblings()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var nested = document.CreateElement("nested");
        var nestedEmpty = document.CreateTextNode("");
        var nestedFirst = document.CreateTextNode("a");
        var nestedSecond = document.CreateTextNode("b");
        var nestedTrailingEmpty = document.CreateTextNode("");
        var rootEmpty = document.CreateTextNode("");
        nested.AppendChild(nestedEmpty); nested.AppendChild(nestedFirst);
        nested.AppendChild(nestedSecond); nested.AppendChild(nestedTrailingEmpty);
        root.AppendChild(nested); root.AppendChild(rootEmpty);
        var plan = new DomNode.MutationPlan();

        root.StageNormalize(plan, int.MaxValue, int.MaxValue, null, TestContext.Current.CancellationToken);

        AssertChildRecord(plan, 0, nested, [], [nestedEmpty], null, nestedFirst);
        Assert.IsType<DomCharacterDataJournalEntry>(plan.Journal.Entries[1]);
        AssertChildRecord(plan, 2, nested, [], [nestedSecond], nestedFirst, nestedTrailingEmpty);
        AssertChildRecord(plan, 3, nested, [], [nestedTrailingEmpty], nestedFirst, null);
        AssertChildRecord(plan, 4, root, [], [rootEmpty], nested, null);

        plan.Commit();
        Assert.Equal("ab", nestedFirst.Data);
        Assert.Equal(new DomNode[] { nested }, root.ChildNodes);
        Assert.Equal(new DomNode[] { nestedFirst }, nested.ChildNodes);
    }

    [Fact]
    public void RangeExtractionKeepsRemovalAndFragmentInsertionRecordsInLogicalOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var before = document.CreateComment("before");
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        var after = document.CreateComment("after");
        root.AppendChild(before); root.AppendChild(first); root.AppendChild(second); root.AppendChild(after);
        var range = document.CreateRange();
        range.SetStartBefore(first); range.SetEndAfter(second);
        var plan = new DomNode.MutationPlan();

        var result = range.StageExtractContents(plan, null);

        AssertChildRecord(plan, 0, root, [], [first], before, second);
        AssertChildRecord(plan, 1, result, [first], [], null, null);
        AssertChildRecord(plan, 2, root, [], [second], before, after);
        AssertChildRecord(plan, 3, result, [second], [], first, null);

        plan.Commit();
        Assert.Equal(new DomNode[] { before, after }, root.ChildNodes);
        Assert.Equal(new DomNode[] { first, second }, result.ChildNodes);
    }

    [Fact]
    public void RangeExtractionInterleavesTextAndChildListRecordsInAlgorithmicOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var start = document.CreateTextNode("abc");
        var middle = document.CreateElement("middle");
        var end = document.CreateTextNode("def");
        root.AppendChild(start); root.AppendChild(middle); root.AppendChild(end);
        var range = document.CreateRange();
        range.SetStart(start, 1); range.SetEnd(end, 2);
        var plan = new DomNode.MutationPlan();

        var result = range.StageExtractContents(plan, null);

        var startClone = Assert.IsType<DomText>(
            Assert.Single(Assert.IsType<DomChildListJournalEntry>(plan.Journal.Entries[0]).Record.AddedNodes));
        var endClone = Assert.IsType<DomText>(
            Assert.Single(Assert.IsType<DomChildListJournalEntry>(plan.Journal.Entries[4]).Record.AddedNodes));
        AssertChildRecord(plan, 0, result, [startClone], [], null, null);
        Assert.Same(start, Assert.IsType<DomCharacterDataJournalEntry>(plan.Journal.Entries[1]).Target);
        AssertChildRecord(plan, 2, root, [], [middle], start, end);
        AssertChildRecord(plan, 3, result, [middle], [], startClone, null);
        AssertChildRecord(plan, 4, result, [endClone], [], middle, null);
        Assert.Same(end, Assert.IsType<DomCharacterDataJournalEntry>(plan.Journal.Entries[5]).Target);

        plan.Commit();
        Assert.Equal("a", start.Data);
        Assert.Equal("f", end.Data);
        Assert.Equal(new DomNode[] { result.ChildNodes[0], middle, result.ChildNodes[2] }, result.ChildNodes);
        Assert.Equal(new DomNode[] { start, end }, root.ChildNodes);
    }

    [Fact]
    public void TextContentReplacementUsesOneGroupedRecord()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateComment("first");
        var second = document.CreateComment("second");
        root.AppendChild(first); root.AppendChild(second);
        var plan = new DomNode.MutationPlan();

        plan.SetText(root, "text");

        var added = Assert.IsType<DomText>(Assert.Single(
            Assert.IsType<DomChildListJournalEntry>(plan.Journal.Entries[0]).Record.AddedNodes));
        AssertChildRecord(plan, 0, root, [added], [first, second], null, null);
        plan.Commit();
        Assert.Equal("text", root.TextContent);
    }

    [Fact]
    public void RangeSurroundComposesExtractionClearMoveAndFragmentInsertionRecords()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var before = document.CreateComment("before");
        var selected = document.CreateElement("selected");
        var after = document.CreateComment("after");
        root.AppendChild(before); root.AppendChild(selected); root.AppendChild(after);
        var wrapper = document.CreateElement("wrapper");
        var oldChild = document.CreateComment("old");
        wrapper.AppendChild(oldChild);
        var range = document.CreateRange();
        range.SetStartBefore(selected); range.SetEndAfter(selected);

        range.SurroundContents(wrapper, null, null, (plan, _, _) =>
        {
            var extracted = Assert.IsType<DomDocumentFragment>(
                Assert.IsType<DomChildListJournalEntry>(plan.Journal.Entries[1]).Record.Target);
            AssertChildRecord(plan, 0, root, [], [selected], before, after);
            AssertChildRecord(plan, 1, extracted, [selected], [], null, null);
            AssertChildRecord(plan, 2, wrapper, [], [oldChild], null, null);
            AssertChildRecord(plan, 3, root, [wrapper], [], before, after);
            AssertChildRecord(plan, 4, extracted, [], [selected], null, null);
            AssertChildRecord(plan, 5, wrapper, [selected], [], null, null);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(new DomNode[] { before, wrapper, after }, root.ChildNodes);
        Assert.Same(selected, wrapper.FirstChild);
    }

    [Fact]
    public void CancellationAfterJournalProjectionLeavesTreeAndCommittedStateUntouched()
    {
        var document = new DomDocument();
        var source = document.CreateElement("source");
        var target = document.CreateElement("target");
        var before = document.CreateComment("before");
        var moved = document.CreateElement("moved");
        var after = document.CreateComment("after");
        source.AppendChild(before); source.AppendChild(moved); source.AppendChild(after);
        using var cancellation = new CancellationTokenSource();
        var plan = new DomNode.MutationPlan(cancellation.Token);

        plan.Insert(target, moved, null);
        AssertChildRecord(plan, 0, source, [], [moved], before, after);
        AssertChildRecord(plan, 1, target, [moved], [], null, null);
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(plan.Commit);
        Assert.Equal(new DomNode[] { before, moved, after }, source.ChildNodes);
        Assert.Empty(target.ChildNodes);
    }

    private static void AssertChildRecord(
        DomNode.MutationPlan plan,
        int index,
        DomNode target,
        DomNode[] added,
        DomNode[] removed,
        DomNode? previousSibling,
        DomNode? nextSibling)
    {
        var entry = Assert.IsType<DomChildListJournalEntry>(plan.Journal.Entries[index]);
        var record = entry.Record;
        Assert.Same(target, record.Target);
        Assert.Equal(added, record.AddedNodes);
        Assert.Equal(removed, record.RemovedNodes);
        Assert.Same(previousSibling, record.PreviousSibling);
        Assert.Same(nextSibling, record.NextSibling);
        Assert.True(Assert.IsAssignableFrom<IList<DomNode>>(record.AddedNodes).IsReadOnly);
        Assert.True(Assert.IsAssignableFrom<IList<DomNode>>(record.RemovedNodes).IsReadOnly);
    }
}
