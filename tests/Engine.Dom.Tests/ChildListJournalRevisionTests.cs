using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class ChildListJournalRevisionTests
{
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
            Assert.Equal(12 * width + 18, work.Used);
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
        Assert.Equal(2 * width + 6, work.Used);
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
