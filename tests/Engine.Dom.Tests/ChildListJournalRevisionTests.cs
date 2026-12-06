using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class ChildListJournalRevisionTests
{
    [Fact]
    public void AncestryConstructionAndSharedPathsConsumeBudgetAtExactBoundary()
    {
        const int depth = 32;
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var current = root;
        for (var index = 0; index < depth; index++)
        {
            var child = document.CreateElement("n");
            current.AppendChild(child);
            current = child;
        }
        var first = document.CreateComment("first");
        var second = document.CreateComment("second");
        current.AppendChild(first);
        current.AppendChild(second);
        var work = new DomNodeIterator.TraversalWork(10_000);
        int firstCost;
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            var journal = new DomMutationJournal(new());
            journal.CharacterDataChanged(first, null);
            firstCost = work.Used;
            journal.CharacterDataChanged(second, null);
        }
        Assert.True(firstCost >= 2 * depth, $"Ancestry construction consumed only {firstCost} work units.");
        Assert.True(work.Used - firstCost < firstCost, "A shared ancestor path should not be rebuilt.");
        using (DomNodeIterator.BeginMutationPreflight(firstCost - 1, new(10_000), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => new DomMutationJournal(new()).CharacterDataChanged(first, null));
        }
        using (DomNodeIterator.BeginMutationPreflight(firstCost, new(firstCost), TestContext.Current.CancellationToken))
        {
            new DomMutationJournal(new()).CharacterDataChanged(first, null);
        }
    }

    [Fact]
    public void WideCachedDescendantInvalidationConsumesLinearWork()
    {
        var small = InvalidationWork(32);
        var medium = InvalidationWork(64);
        var large = InvalidationWork(128);
        Assert.True(small >= 32, $"Invalidating cached descendants consumed only {small} work units.");
        Assert.Equal(2 * (medium - small), large - medium);

        static int InvalidationWork(int width)
        {
            var document = new DomDocument();
            var oldParent = document.CreateElement("old");
            var target = document.CreateElement("target");
            var subtree = document.CreateElement("subtree");
            oldParent.AppendChild(subtree);
            var children = new DomComment[width];
            for (var index = 0; index < width; index++)
            {
                children[index] = document.CreateComment("");
                subtree.AppendChild(children[index]);
            }
            var work = new DomNodeIterator.TraversalWork(100_000);
            using (DomNodeIterator.BeginMutationPreflight(100_000, work, TestContext.Current.CancellationToken))
            {
                var journal = new DomMutationJournal(new());
                foreach (var child in children) { journal.CharacterDataChanged(child, null); }
                var before = work.Used;
                journal.Insert(target, subtree, null);
                return work.Used - before;
            }
        }
    }

    [Fact]
    public void CachedInvalidationHonorsEveryExactLimitBeforePublication()
    {
        var document = new DomDocument();
        var oldParent = document.CreateElement("old");
        var target = document.CreateElement("target");
        var subtree = document.CreateElement("subtree");
        oldParent.AppendChild(subtree);
        var children = new DomComment[16];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = document.CreateComment("");
            subtree.AppendChild(children[index]);
        }
        var observer = new DomChildListObserver();
        observer.Observe(oldParent);
        observer.Observe(target);
        var work = new DomNodeIterator.TraversalWork(10_000);
        int before;
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            var journal = new DomMutationJournal(new());
            foreach (var child in children) { journal.CharacterDataChanged(child, null); }
            before = work.Used;
            journal.Insert(target, subtree, null);
        }
        var cost = work.Used;
        for (var limit = before; limit < cost; limit++)
        {
            using (DomNodeIterator.BeginMutationPreflight(limit, new(10_000), TestContext.Current.CancellationToken))
            {
                var journal = new DomMutationJournal(new());
                foreach (var child in children) { journal.CharacterDataChanged(child, null); }
                Assert.Throws<InvalidOperationException>(() => journal.Insert(target, subtree, null));
            }
            Assert.Same(oldParent, subtree.ParentNode);
            Assert.Equal(children, subtree.ChildNodes);
            Assert.Empty(target.ChildNodes);
            Assert.Empty(observer.TakeRecords());
        }
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            var journal = new DomMutationJournal(new());
            foreach (var child in children) { journal.CharacterDataChanged(child, null); }
            journal.Insert(target, subtree, null);
        }
    }

    [Fact]
    public void DeepTreeMutationHonorsExactLimitAtomically()
    {
        var document = new DomDocument();
        var target = document.CreateElement("root");
        for (var index = 0; index < 32; index++)
        {
            var child = document.CreateElement("n");
            target.AppendChild(child);
            target = child;
        }
        var node = document.CreateComment("");
        var observer = new DomChildListObserver();
        observer.Observe(target);
        target.AppendChild(node);
        target.RemoveChild(node);
        observer.TakeRecords();
        var work = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            target.AppendChild(node);
        }
        var cost = work.Used;
        target.RemoveChild(node);
        observer.TakeRecords();
        using (DomNodeIterator.BeginMutationPreflight(cost - 1, new(cost), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => target.AppendChild(node));
        }
        Assert.Null(node.ParentNode);
        Assert.Empty(target.ChildNodes);
        Assert.Empty(observer.TakeRecords());
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            target.AppendChild(node);
        }
        Assert.Same(target, node.ParentNode);
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void ReplacementProjectsSuppressedRemovalBeforeFragmentDrainAndInsertion()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var target = document.CreateElement("target");
        var old = document.CreateElement("old");
        var fragment = document.CreateDocumentFragment();
        var first = document.CreateComment("first");
        var second = document.CreateComment("second");
        root.AppendChild(target);
        target.AppendChild(old);
        fragment.AppendChild(first);
        fragment.AppendChild(second);
        var targetObserver = new DomChildListObserver();
        var fragmentObserver = new DomChildListObserver();
        targetObserver.Observe(target);
        fragmentObserver.Observe(fragment);
        var plan = new DomNode.MutationPlan();

        plan.Replace(target, fragment, old);

        var events = plan.Journal.Events;
        Assert.Equal(6, events.Count);
        var suppressedRemoval = Assert.IsType<DomMutationJournalRemovalEvent>(events[0]);
        Assert.Same(old, suppressedRemoval.Node);
        Assert.Same(target, suppressedRemoval.Parent);
        Assert.Equal(new DomNode[] { target, root }, suppressedRemoval.Ancestors);

        var firstDrain = Assert.IsType<DomMutationJournalRemovalEvent>(events[1]);
        var secondDrain = Assert.IsType<DomMutationJournalRemovalEvent>(events[2]);
        Assert.Same(first, firstDrain.Node);
        Assert.Same(second, secondDrain.Node);
        Assert.Same(fragment, firstDrain.Parent);
        Assert.Equal(new DomNode[] { fragment }, firstDrain.Ancestors);

        var fragmentRecord = Assert.IsType<DomMutationJournalRecordEvent>(events[3]);
        Assert.Same(fragment, Assert.IsType<DomChildListJournalEntry>(fragmentRecord.Entry).Record.Target);
        Assert.Equal(new DomNode[] { fragment }, fragmentRecord.Ancestors);
        var insertion = Assert.IsType<DomMutationJournalInsertionEvent>(events[4]);
        Assert.Same(target, insertion.Parent);
        Assert.Equal(new DomNode[] { first, second }, insertion.Nodes);
        Assert.Equal(new DomNode[] { target, root }, insertion.Ancestors);
        var targetRecord = Assert.IsType<DomMutationJournalRecordEvent>(events[5]);
        Assert.Same(target, Assert.IsType<DomChildListJournalEntry>(targetRecord.Entry).Record.Target);
        Assert.Equal(new DomNode[] { target, root }, targetRecord.Ancestors);

        Assert.Equal(2, plan.Journal.Entries.Count);
        AssertChildRecord(plan, 0, fragment, [], [first, second], null, null);
        AssertChildRecord(plan, 1, target, [first, second], [old], null, null);
        Assert.Empty(targetObserver.TakeRecords());
        Assert.Empty(fragmentObserver.TakeRecords());
        plan.Commit();
        Assert.Equal(new DomNode[] { first, second }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
        var targetRecords = targetObserver.TakeRecords();
        Assert.Single(targetRecords);
        Assert.Equal(new DomNode[] { first, second }, targetRecords[0].AddedNodes);
        Assert.Equal(new DomNode[] { old }, targetRecords[0].RemovedNodes);
        var fragmentRecords = fragmentObserver.TakeRecords();
        Assert.Single(fragmentRecords);
        Assert.Equal(new DomNode[] { first, second }, fragmentRecords[0].RemovedNodes);
    }

    [Fact]
    public void ReplacementAdoptsIncomingNodeBeforeSuppressingOldChild()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var source = document.CreateElement("source");
        var target = document.CreateElement("target");
        var sourceBefore = document.CreateComment("source-before");
        var incoming = document.CreateComment("incoming");
        var sourceAfter = document.CreateComment("source-after");
        var targetBefore = document.CreateComment("target-before");
        var old = document.CreateComment("old");
        var targetAfter = document.CreateComment("target-after");
        root.AppendChild(source);
        root.AppendChild(target);
        source.AppendChild(sourceBefore);
        source.AppendChild(incoming);
        source.AppendChild(sourceAfter);
        target.AppendChild(targetBefore);
        target.AppendChild(old);
        target.AppendChild(targetAfter);
        var sourceObserver = new DomChildListObserver();
        var targetObserver = new DomChildListObserver();
        sourceObserver.Observe(source);
        targetObserver.Observe(target);
        var plan = new DomNode.MutationPlan();

        plan.Replace(target, incoming, old);

        var events = plan.Journal.Events;
        var adoption = Assert.IsType<DomMutationJournalRemovalEvent>(events[0]);
        Assert.Same(incoming, adoption.Node);
        Assert.Same(source, adoption.Parent);
        Assert.Equal(new DomNode[] { source, root }, adoption.Ancestors);
        Assert.IsType<DomMutationJournalRecordEvent>(events[1]);
        var suppressed = Assert.IsType<DomMutationJournalRemovalEvent>(events[2]);
        Assert.Same(old, suppressed.Node);
        Assert.Same(target, suppressed.Parent);
        Assert.Equal(new DomNode[] { target, root }, suppressed.Ancestors);
        var insertion = Assert.IsType<DomMutationJournalInsertionEvent>(events[3]);
        Assert.Same(target, insertion.Parent);
        Assert.Equal(new DomNode[] { incoming }, insertion.Nodes);
        var grouped = Assert.IsType<DomMutationJournalRecordEvent>(events[4]);
        Assert.Same(target, Assert.IsType<DomChildListJournalEntry>(grouped.Entry).Record.Target);
        AssertChildRecord(plan, 0, source, [], [incoming], sourceBefore, sourceAfter);
        AssertChildRecord(plan, 1, target, [incoming], [old], targetBefore, targetAfter);
        Assert.Empty(sourceObserver.TakeRecords());
        Assert.Empty(targetObserver.TakeRecords());

        plan.Commit();
        Assert.Equal(new DomNode[] { sourceBefore, sourceAfter }, source.ChildNodes);
        Assert.Equal(new DomNode[] { targetBefore, incoming, targetAfter }, target.ChildNodes);
        Assert.Single(sourceObserver.TakeRecords());
        Assert.Single(targetObserver.TakeRecords());
    }

    [Fact]
    public void RecordTraversalUsesProjectedAncestryAtEachLogicalEvent()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var oldParent = document.CreateElement("old-parent");
        var newParent = document.CreateElement("new-parent");
        var subtree = document.CreateElement("subtree");
        var child = document.CreateElement("child");
        root.AppendChild(oldParent);
        root.AppendChild(newParent);
        oldParent.AppendChild(subtree);
        subtree.AppendChild(child);
        var plan = new DomNode.MutationPlan();

        plan.Insert(newParent, subtree, null);
        plan.RemoveAndJournal(child);

        var events = plan.Journal.Events;
        var oldRemoval = Assert.IsType<DomMutationJournalRemovalEvent>(events[0]);
        Assert.Same(oldParent, oldRemoval.Parent);
        Assert.Equal(new DomNode[] { oldParent, root }, oldRemoval.Ancestors);
        var oldRemovalRecord = Assert.IsType<DomMutationJournalRecordEvent>(events[1]);
        Assert.Equal(oldRemoval.Ancestors, oldRemovalRecord.Ancestors);
        var insertion = Assert.IsType<DomMutationJournalInsertionEvent>(events[2]);
        Assert.Same(newParent, insertion.Parent);
        Assert.Equal(new DomNode[] { newParent, root }, insertion.Ancestors);
        var insertionRecord = Assert.IsType<DomMutationJournalRecordEvent>(events[3]);
        Assert.Equal(insertion.Ancestors, insertionRecord.Ancestors);
        var childRemoval = Assert.IsType<DomMutationJournalRemovalEvent>(events[4]);
        Assert.Same(subtree, childRemoval.Parent);
        Assert.Equal(new DomNode[] { subtree, newParent, root }, childRemoval.Ancestors);
        var record = Assert.IsType<DomMutationJournalRecordEvent>(events[5]);
        Assert.Equal(childRemoval.Ancestors, record.Ancestors);
        Assert.Same(subtree, Assert.IsType<DomChildListJournalEntry>(record.Entry).Record.Target);
        var movedRoot = document.CreateElement("moved-root");
        plan.Insert(movedRoot, newParent, null);
        Assert.Equal(new DomNode[] { newParent, root }, insertion.Ancestors);
        Assert.Equal(new DomNode[] { subtree, newParent, root }, childRemoval.Ancestors);
        plan.Commit();
        Assert.Same(newParent, subtree.ParentNode);
        Assert.Same(movedRoot, newParent.ParentNode);
        Assert.Null(child.ParentNode);
    }

    [Fact]
    public void ReplaceAllSuppressesAllOldChildrenBeforeReinsertingIncomingChild()
    {
        var document = new DomDocument();
        var target = document.CreateElement("target");
        var incoming = document.CreateComment("incoming");
        var remaining = document.CreateComment("remaining");
        target.AppendChild(incoming);
        target.AppendChild(remaining);
        var plan = new DomNode.MutationPlan();

        plan.Journal.ReplaceAll(target, incoming);

        var events = plan.Journal.Events;
        Assert.Equal(4, events.Count);
        var firstRemoval = Assert.IsType<DomMutationJournalRemovalEvent>(events[0]);
        var secondRemoval = Assert.IsType<DomMutationJournalRemovalEvent>(events[1]);
        Assert.Same(incoming, firstRemoval.Node);
        Assert.Same(remaining, secondRemoval.Node);
        Assert.Same(target, firstRemoval.Parent);
        Assert.IsType<DomMutationJournalInsertionEvent>(events[2]);
        Assert.IsType<DomMutationJournalRecordEvent>(events[3]);
        Assert.Single(plan.Journal.Entries);
        AssertChildRecord(plan, 0, target, [incoming], [incoming, remaining], null, null);
    }

    [Fact]
    public void ReplacementProjectionKeepsExactWorkAndCancellationAtomic()
    {
        var (document, target, old, fragment, first, second, targetObserver, fragmentObserver) = Create();
        var work = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            var plan = new DomNode.MutationPlan();
            plan.Replace(target, fragment, old);
            plan.Commit();
        }
        var cost = work.Used;
        Assert.Equal(new DomNode[] { first, second }, target.ChildNodes);

        (document, target, old, fragment, first, second, targetObserver, fragmentObserver) = Create();
        using (DomNodeIterator.BeginMutationPreflight(cost - 1, new(cost), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => target.ReplaceChild(fragment, old));
        }
        Assert.Equal(new DomNode[] { old }, target.ChildNodes);
        Assert.Equal(new DomNode[] { first, second }, fragment.ChildNodes);
        Assert.Empty(targetObserver.TakeRecords());
        Assert.Empty(fragmentObserver.TakeRecords());

        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), cancellation.Token))
        {
            var plan = new DomNode.MutationPlan(cancellation.Token);
            plan.Replace(target, fragment, old);
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(plan.Commit);
        }
        Assert.Equal(new DomNode[] { old }, target.ChildNodes);
        Assert.Equal(new DomNode[] { first, second }, fragment.ChildNodes);
        Assert.Empty(targetObserver.TakeRecords());
        Assert.Empty(fragmentObserver.TakeRecords());

        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            target.ReplaceChild(fragment, old);
        }
        Assert.Equal(new DomNode[] { first, second }, target.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
        Assert.Single(targetObserver.TakeRecords());
        Assert.Single(fragmentObserver.TakeRecords());
        GC.KeepAlive(document);

        static (DomDocument, DomElement, DomElement, DomDocumentFragment, DomComment, DomComment,
            DomChildListObserver, DomChildListObserver) Create()
        {
            var document = new DomDocument();
            var target = document.CreateElement("target");
            var old = document.CreateElement("old");
            var fragment = document.CreateDocumentFragment();
            var first = document.CreateComment("first");
            var second = document.CreateComment("second");
            target.AppendChild(old);
            fragment.AppendChild(first);
            fragment.AppendChild(second);
            var targetObserver = new DomChildListObserver();
            var fragmentObserver = new DomChildListObserver();
            targetObserver.Observe(target);
            fragmentObserver.Observe(fragment);
            return (document, target, old, fragment, first, second, targetObserver, fragmentObserver);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RangeAdjacentMoveJournalsExplicitRemovalBeforeInsertionSnapshot(bool tail)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = document.CreateComment("previous");
        var moved = document.CreateComment("moved");
        var next = tail ? null : document.CreateComment("next");
        root.AppendChild(previous); root.AppendChild(moved);
        if (next is not null) { root.AppendChild(next); }
        var range = document.CreateRange();
        range.SetStart(root, 2); range.Collapse(true);
        var observer = new DomChildListObserver();
        observer.Observe(root);

        range.InsertNode(moved);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        Assert.Equal(new DomNode[] { moved }, records[0].RemovedNodes);
        Assert.Empty(records[0].AddedNodes);
        Assert.Same(previous, records[0].PreviousSibling);
        Assert.Same(next, records[0].NextSibling);
        Assert.Equal(new DomNode[] { moved }, records[1].AddedNodes);
        Assert.Empty(records[1].RemovedNodes);
        Assert.Same(previous, records[1].PreviousSibling);
        Assert.Same(next, records[1].NextSibling);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.Equal(next is null ? [previous, moved] : new DomNode[] { previous, moved, next }, root.ChildNodes);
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
        Assert.Same(target, entry.Record.Target);
        Assert.Equal(added, entry.Record.AddedNodes);
        Assert.Equal(removed, entry.Record.RemovedNodes);
        Assert.Same(previousSibling, entry.Record.PreviousSibling);
        Assert.Same(nextSibling, entry.Record.NextSibling);
    }

    [Fact]
    public void FragmentJournalDrainIsLinearAndKeepsOneGroupedRemovalRecord()
    {
        var small = JournalWork(32);
        var medium = JournalWork(64);
        var large = JournalWork(128);
        Assert.Equal(2 * (medium - small), large - medium);

        static int JournalWork(int width)
        {
            var document = new DomDocument();
            var fragment = document.CreateDocumentFragment();
            var root = document.CreateElement("root");
            for (var index = 0; index < width; index++) { fragment.AppendChild(document.CreateComment("")); }
            var original = fragment.ChildNodes.ToArray();
            var work = new DomNodeIterator.TraversalWork(100_000);
            using (DomNodeIterator.BeginMutationPreflight(100_000, work, TestContext.Current.CancellationToken))
            {
                var journal = new DomMutationJournal(new());
                journal.Insert(root, fragment, null);
                Assert.Equal(2, journal.Entries.Count);
                var removal = Assert.IsType<DomChildListJournalEntry>(journal.Entries[0]).Record;
                Assert.Same(fragment, removal.Target);
                Assert.Equal(original, removal.RemovedNodes);
                Assert.Empty(removal.AddedNodes);
                Assert.Null(removal.PreviousSibling);
                Assert.Null(removal.NextSibling);
                // A later move must remove from the new projected parent, not the fragment.
                journal.Insert(root, original[0], null);
                Assert.Equal(4, journal.Entries.Count);
                Assert.Same(root, Assert.IsType<DomChildListJournalEntry>(journal.Entries[2]).Record.Target);
            }
            Assert.Equal(20 * width + 54, work.Used);
            return work.Used;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModerateFragmentFitsMutationBudgetAndHonorsExactBoundary(bool observe)
    {
        var (document, root, fragment, observer) = Create();
        var original = fragment.ChildNodes.ToArray();
        var work = new DomNodeIterator.TraversalWork(8192);
        using (DomNodeIterator.BeginMutationPreflight(8192, work, TestContext.Current.CancellationToken))
        {
            root.AppendChild(fragment);
        }
        var cost = work.Used;
        Assert.Equal(original, root.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
        if (observer is not null)
        {
            var records = observer.TakeRecords();
            Assert.Equal(2, records.Count);
            Assert.Same(fragment, records[0].Target);
            Assert.Equal(original, records[0].RemovedNodes);
            Assert.Empty(records[0].AddedNodes);
            Assert.Same(root, records[1].Target);
            Assert.Equal(original, records[1].AddedNodes);
            Assert.Empty(records[1].RemovedNodes);
        }

        (document, root, fragment, observer) = Create();
        original = fragment.ChildNodes.ToArray();
        using (DomNodeIterator.BeginMutationPreflight(cost - 1, new(cost), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => root.AppendChild(fragment));
        }
        Assert.Empty(root.ChildNodes);
        Assert.Equal(original, fragment.ChildNodes);
        Assert.All(original, child => Assert.Same(fragment, child.ParentNode));
        if (observer is not null) { Assert.Empty(observer.TakeRecords()); }
        using (DomNodeIterator.BeginMutationPreflight(8192, new(cost - 1), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => root.AppendChild(fragment));
        }
        Assert.Empty(root.ChildNodes);
        Assert.Equal(original, fragment.ChildNodes);
        if (observer is not null) { Assert.Empty(observer.TakeRecords()); }
        using (var canceled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        using (DomNodeIterator.BeginMutationPreflight(8192, new(8192), canceled.Token))
        {
            var plan = new DomNode.MutationPlan();
            plan.Insert(root, fragment, null);
            canceled.Cancel();
            Assert.Throws<OperationCanceledException>(() => plan.Commit());
        }
        Assert.Empty(root.ChildNodes);
        Assert.Equal(original, fragment.ChildNodes);
        Assert.All(original, child => Assert.Same(fragment, child.ParentNode));
        if (observer is not null) { Assert.Empty(observer.TakeRecords()); }
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            root.AppendChild(fragment);
        }
        Assert.Equal(original, root.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
        if (observer is not null) { Assert.Equal(2, observer.TakeRecords().Count); }
        GC.KeepAlive(document);

        (DomDocument, DomElement, DomDocumentFragment, DomChildListObserver?) Create()
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var fragment = document.CreateDocumentFragment();
            for (var index = 0; index < 128; index++) { fragment.AppendChild(document.CreateComment("")); }
            var observer = observe ? new DomChildListObserver() : null;
            observer?.Observe(root); observer?.Observe(fragment);
            return (document, root, fragment, observer);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdjacentMoveCapturesPreviousBeforeAdoptionAndQueuesRemovalFirst(bool tail)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var a = document.CreateElement("a");
        var b = document.CreateElement("b");
        var c = tail ? null : document.CreateElement("c");
        root.AppendChild(a); root.AppendChild(b);
        if (c is not null) { root.AppendChild(c); }
        var observer = new DomChildListObserver();
        observer.Observe(root);

        root.InsertBefore(b, c);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        Assert.Equal(new DomNode[] { b }, records[0].RemovedNodes);
        Assert.Same(a, records[0].PreviousSibling);
        Assert.Same(c, records[0].NextSibling);
        Assert.Equal(new DomNode[] { b }, records[1].AddedNodes);
        Assert.Same(b, records[1].PreviousSibling);
        Assert.Same(c, records[1].NextSibling);
    }

    [Fact]
    public void JournalRemovalChargesEveryShiftBeforeProjectedWrites()
    {
        const int width = 8;
        var document = new DomDocument();
        var root = document.CreateElement("root");
        for (var index = 0; index < width; index++) { root.AppendChild(document.CreateElement("n")); }
        var original = root.ChildNodes.ToArray();
        var work = new DomNodeIterator.TraversalWork(1000);
        using (DomNodeIterator.BeginMutationPreflight(1000, work, TestContext.Current.CancellationToken))
        {
            var journal = new DomMutationJournal(new());
            journal.Remove(original[0]);
        }
        Assert.Equal(2 * width + 19, work.Used);
        var observer = new DomChildListObserver();
        observer.Observe(root);
        for (var limit = 0; limit < work.Used; limit++)
        {
            using (DomNodeIterator.BeginMutationPreflight(limit, new(1000), TestContext.Current.CancellationToken))
            {
                var plan = new DomNode.MutationPlan();
                Assert.Throws<InvalidOperationException>(() =>
                {
                    plan.RemoveAndJournal(original[0]);
                    plan.Commit();
                });
            }
            Assert.Equal(original, root.ChildNodes);
            Assert.Empty(observer.TakeRecords());
        }
    }

    [Fact]
    public void TailAppendJournalWorkIsIndependentOfExistingWidthAndMaterializesLazily()
    {
        var small = AppendWork(16);
        var wide = AppendWork(2048);
        Assert.Equal(small, wide);

        static int AppendWork(int width)
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            for (var index = 0; index < width; index++) { root.AppendChild(document.CreateElement("n")); }
            var previous = root.LastChild;
            var first = document.CreateElement("first");
            var second = document.CreateElement("second");
            var work = new DomNodeIterator.TraversalWork(100_000);
            DomMutationJournal journal;
            using (DomNodeIterator.BeginMutationPreflight(100_000, work, TestContext.Current.CancellationToken))
            {
                journal = new(new());
                journal.Insert(root, first, null);
                journal.Insert(root, second, null);
            }
            var used = work.Used;
            Assert.Same(previous, Assert.IsType<DomChildListJournalEntry>(journal.Entries[0]).Record.PreviousSibling);
            Assert.Same(first, Assert.IsType<DomChildListJournalEntry>(journal.Entries[1]).Record.PreviousSibling);
            journal.Remove(first);
            var removal = Assert.IsType<DomChildListJournalEntry>(journal.Entries[2]).Record;
            Assert.Same(previous, removal.PreviousSibling);
            Assert.Same(second, removal.NextSibling);
            return used;
        }
    }

    [Fact]
    public void FragmentDrainAndCommitAreBoundedAtEveryExactWorkBoundary()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var fragment = document.CreateDocumentFragment();
        for (var index = 0; index < 8; index++) { fragment.AppendChild(document.CreateComment("n")); }
        var original = fragment.ChildNodes.ToArray();
        var observer = new DomChildListObserver();
        observer.Observe(root); observer.Observe(fragment);
        var range = document.CreateRange();
        range.SetStart(fragment, 1); range.SetEnd(fragment, 7);
        var work = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            root.AppendChild(fragment);
        }
        var cost = work.Used;
        observer.TakeRecords();
        foreach (var child in original) { fragment.AppendChild(child); }
        observer.TakeRecords();
        range.SetStart(fragment, 1); range.SetEnd(fragment, 7);

        for (var limit = 0; limit < cost; limit++)
        {
            using (DomNodeIterator.BeginMutationPreflight(limit, new(10_000), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => root.AppendChild(fragment));
            }
            Assert.Empty(root.ChildNodes);
            Assert.Equal(original, fragment.ChildNodes);
            Assert.Same(fragment, range.StartContainer);
            Assert.Equal(1, range.StartOffset);
            Assert.Equal(7, range.EndOffset);
            Assert.Empty(observer.TakeRecords());
        }
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            root.AppendChild(fragment);
        }
        Assert.Equal(original, root.ChildNodes);
        Assert.Equal(2, observer.TakeRecords().Count);
    }

    [Fact]
    public void WideNativeAppendUsesBoundedTailProjectionRatherThanScanningExistingSiblings()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        // List capacity has spare room, isolating journal projection from the
        // separately charged physical backing-array growth cost.
        for (var index = 0; index < 4000; index++) { root.AppendChild(document.CreateComment("")); }
        var observer = new DomChildListObserver();
        observer.Observe(root);
        var previous = root.LastChild;
        var added = document.CreateComment("new");
        using (DomNodeIterator.BeginMutationPreflight(100, new(100), TestContext.Current.CancellationToken))
        {
            root.AppendChild(added);
        }
        var record = Assert.Single(observer.TakeRecords());
        Assert.Same(previous, record.PreviousSibling);
        Assert.Same(added, root.LastChild);
        Assert.Equal(4001, root.ChildNodes.Count);
    }
}
