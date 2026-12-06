using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class BatchedMutationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AttachedReplaceAllWithLiveCursorsHasBoundedLinearWork(bool affected)
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html); html.AppendChild(body);
        var fragment = document.CreateDocumentFragment();
        for (var index = 0; index < 128; index++)
        {
            body.AppendChild(document.CreateElement("old"));
            fragment.AppendChild(document.CreateElement("new"));
        }
        var unrelated = document.CreateDocumentFragment();
        unrelated.AppendChild(document.CreateComment("unrelated"));
        DomNode root = affected ? body : unrelated;
        var range = document.CreateRange();
        range.SelectNodeContents(root);
        var iterator = document.CreateNodeIterator(root);
        iterator.NextNode(); iterator.NextNode();
        var work = new DomNodeIterator.TraversalWork(8192);
        using (DomNodeIterator.BeginMutationPreflight(8192, work, TestContext.Current.CancellationToken))
        {
            body.ReplaceAll(fragment);
        }
        Assert.InRange(work.Used, 1, 8192);
        Assert.Equal(128, body.ChildNodes.Count);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(affected ? 0 : 1, range.EndOffset);
        Assert.Same(affected ? root : root.FirstChild, iterator.ReferenceNode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryBatchWorkFailureLeavesTreeOwnershipCursorsAndQueuesUnchanged(bool replaceAll)
    {
        var fixture = Create(4, replaceAll, true);
        var work = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, work, TestContext.Current.CancellationToken))
        {
            fixture.Mutate();
        }
        fixture.AssertSuccess();
        for (var limit = 0; limit < work.Used; limit++)
        {
            var retry = Create(4, replaceAll, true);
            using (DomNodeIterator.BeginMutationPreflight(limit, new(100_000), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(retry.Mutate);
            }
            retry.AssertUnchanged();
        }
    }

    [Fact]
    public void BlockInsertionAfterPrefixRemovalPreservesForeignOwnershipAndCursorTransfers()
    {
        var document = new DomDocument();
        var foreign = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateComment("left");
        var reference = document.CreateComment("reference");
        var right = document.CreateComment("right");
        root.AppendChild(left); root.AppendChild(reference); root.AppendChild(right);
        var fragment = foreign.CreateDocumentFragment();
        for (var index = 0; index < 4; index++)
        {
            var child = foreign.CreateElement("child");
            child.AppendChild(foreign.CreateTextNode("data"));
            fragment.AppendChild(child);
        }
        var original = fragment.ChildNodes.ToArray();
        var range = foreign.CreateRange();
        range.SetStart(original[0].FirstChild!, 1); range.SetEnd(fragment, 4);
        var iterator = foreign.CreateNodeIterator(fragment);
        iterator.NextNode(); iterator.NextNode(); iterator.NextNode();
        var targetRange = document.CreateRange();
        targetRange.SetStart(root, 2); targetRange.Collapse(true);
        var observer = new DomChildListObserver();
        observer.Observe(root); observer.Observe(fragment);
        using (DomNodeIterator.BeginMutationPreflight(8192, new(8192), TestContext.Current.CancellationToken))
        {
            var plan = new DomNode.MutationPlan();
            plan.RemoveAndJournal(left);
            plan.Insert(root, fragment, reference);
            plan.Commit();
        }
        Assert.Equal(original.Concat([reference, right]), root.ChildNodes);
        Assert.Null(left.ParentNode);
        Assert.Empty(fragment.ChildNodes);
        Assert.Same(document, fragment.OwnerDocument);
        Assert.All(original, node =>
        {
            Assert.Same(document, node.OwnerDocument);
            Assert.Same(document, node.FirstChild!.OwnerDocument);
            Assert.Same(root, node.ParentNode);
        });
        Assert.Same(fragment, range.StartContainer);
        Assert.Same(fragment, range.EndContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(0, range.EndOffset);
        Assert.Same(document, range.RegisteredDocument);
        Assert.Same(fragment, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Equal(5, targetRange.StartOffset);
        Assert.Equal(5, targetRange.EndOffset);
        var records = observer.TakeRecords();
        Assert.Equal(3, records.Count);
        Assert.Equal(new DomNode[] { left }, records[0].RemovedNodes);
        Assert.Same(fragment, records[1].Target);
        Assert.Equal(original, records[1].RemovedNodes);
        Assert.Equal(original, records[2].AddedNodes);
        Assert.Null(records[2].PreviousSibling);
        Assert.Same(reference, records[2].NextSibling);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrefixDrainRepairsActiveIteratorFilterCandidateInOriginalRemovalOrder(bool fail)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        for (var index = 0; index < 4; index++) { root.AppendChild(document.CreateComment("old")); }
        var original = root.ChildNodes.ToArray();
        var first = root.FirstChild;
        var fragment = document.CreateDocumentFragment();
        var replacement = document.CreateComment("new");
        fragment.AppendChild(replacement);
        var observer = fail ? new DomChildListObserver(maxRecords: 0) : null;
        observer?.Observe(root);
        var iterator = document.CreateNodeIterator(root, filter: node =>
        {
            if (ReferenceEquals(node, first))
            {
                if (fail) { Assert.Throws<DomChildListObserverLimitException>(() => root.ReplaceAll(fragment)); }
                else { root.ReplaceAll(fragment); }
            }
            return DomFilterResult.Accept;
        });
        Assert.Same(root, iterator.NextNode());
        using (DomNodeIterator.BeginMutationPreflight(8192, new(8192), TestContext.Current.CancellationToken))
        {
            Assert.Same(first, iterator.NextNode());
        }
        Assert.Same(fail ? first : root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(fail ? original[1] : replacement, iterator.NextNode());
        Assert.Equal(fail ? original : [replacement], root.ChildNodes);
        if (observer is not null)
        {
            Assert.Empty(observer.TakeRecords());
            Assert.Same(replacement, Assert.Single(fragment.ChildNodes));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ModerateMutationsPreserveSequentialCursorRepairsWithinWorkLimit(bool replaceAll, bool affected)
    {
        // The largest case uses 8,844 units with journal ancestry and event accounting.
        const int limit = 9000;
        var fixture = Create(128, replaceAll, affected);
        var work = new DomNodeIterator.TraversalWork(limit);
        using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
        {
            fixture.Mutate();
        }
        fixture.AssertSuccess();

        var cost = work.Used;
        var retry = Create(128, replaceAll, affected);
        using (DomNodeIterator.BeginMutationPreflight(cost - 1, new(cost), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(retry.Mutate);
        }
        retry.AssertUnchanged();
        using (DomNodeIterator.BeginMutationPreflight(limit, new(cost - 1), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(retry.Mutate);
        }
        retry.AssertUnchanged();
        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        using (DomNodeIterator.BeginMutationPreflight(limit, new(limit), cancellation.Token))
        {
            var plan = new DomNode.MutationPlan();
            retry.Stage(plan);
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(plan.Commit);
        }
        retry.AssertUnchanged();
        using (DomNodeIterator.BeginMutationPreflight(cost, new(cost), TestContext.Current.CancellationToken))
        {
            retry.Mutate();
        }
        retry.AssertSuccess();
    }

    [Fact]
    public void ModerateFragmentInsertionBeforeReferenceNeedsNoObserversOrCursors()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var reference = document.CreateComment("reference");
        root.AppendChild(reference);
        var fragment = document.CreateDocumentFragment();
        for (var index = 0; index < 128; index++) { fragment.AppendChild(document.CreateComment("")); }
        var original = fragment.ChildNodes.ToArray();
        using (DomNodeIterator.BeginMutationPreflight(8192, new(8192), TestContext.Current.CancellationToken))
        {
            root.InsertBefore(fragment, reference);
        }
        Assert.Equal(original.Append(reference), root.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
    }

    private static Fixture Create(int count, bool replaceAll, bool affected) => new(count, replaceAll, affected);

    private sealed class Fixture
    {
        private readonly bool replaceAll;
        private readonly bool affected;
        private readonly DomDocument document = new();
        private readonly DomElement target;
        private readonly DomDocumentFragment fragment;
        private readonly DomElement unrelated;
        private readonly DomComment reference;
        private readonly DomNode[] oldChildren;
        private readonly DomNode[] inserted;
        private readonly DomRange range;
        private readonly DomRange destinationRange;
        private readonly DomNodeIterator iterator;
        private readonly DomNodeIterator beforeIterator;
        private readonly DomChildListObserver observer = new();
        private readonly DomNode cursorRoot;
        private readonly DomNode cursorChild;

        internal Fixture(int count, bool replaceAll, bool affected)
        {
            this.replaceAll = replaceAll;
            this.affected = affected;
            target = document.CreateElement("target");
            fragment = document.CreateDocumentFragment();
            unrelated = document.CreateElement("unrelated");
            unrelated.AppendChild(document.CreateComment("unrelated"));
            reference = document.CreateComment("reference");
            target.AppendChild(reference);
            if (replaceAll)
            {
                for (var index = 1; index < count; index++) { target.AppendChild(document.CreateComment("old")); }
            }
            oldChildren = target.ChildNodes.ToArray();
            for (var index = 0; index < count; index++)
            {
                fragment.AppendChild(document.CreateComment("new"));
            }
            inserted = fragment.ChildNodes.ToArray();
            cursorRoot = !affected ? unrelated : replaceAll ? target : fragment;
            cursorChild = cursorRoot.ChildNodes[0];
            range = document.CreateRange();
            range.SetStart(cursorChild, 0); range.SetEnd(cursorRoot, (uint)cursorRoot.ChildNodes.Count);
            destinationRange = document.CreateRange();
            destinationRange.SetStart(target, 1); destinationRange.Collapse(true);
            iterator = document.CreateNodeIterator(cursorRoot);
            iterator.NextNode(); iterator.NextNode();
            beforeIterator = document.CreateNodeIterator(cursorRoot);
            beforeIterator.NextNode(); beforeIterator.NextNode(); beforeIterator.PreviousNode();
            observer.Observe(target); observer.Observe(fragment);
        }

        internal void Stage(DomNode.MutationPlan plan)
        {
            if (replaceAll) { plan.ReplaceAll(target, fragment); }
            else { plan.Insert(target, fragment, reference); }
        }

        internal void Mutate()
        {
            if (replaceAll) { target.ReplaceAll(fragment); }
            else { target.InsertBefore(fragment, reference); }
        }

        internal void AssertUnchanged()
        {
            Assert.Equal(oldChildren, target.ChildNodes);
            Assert.Equal(inserted, fragment.ChildNodes);
            Assert.All(inserted, node => Assert.Same(fragment, node.ParentNode));
            Assert.All(inserted, node => Assert.Same(document, node.OwnerDocument));
            Assert.Same(cursorChild, range.StartContainer);
            Assert.Equal(0, range.StartOffset);
            Assert.Same(cursorRoot, range.EndContainer);
            Assert.Equal(cursorRoot.ChildNodes.Count, range.EndOffset);
            Assert.Same(cursorChild, iterator.ReferenceNode);
            Assert.False(iterator.PointerBeforeReferenceNode);
            Assert.Same(cursorChild, beforeIterator.ReferenceNode);
            Assert.True(beforeIterator.PointerBeforeReferenceNode);
            Assert.Equal(1, destinationRange.StartOffset);
            Assert.Equal(1, destinationRange.EndOffset);
            Assert.Empty(observer.TakeRecords());
        }

        internal void AssertSuccess()
        {
            Assert.Equal(replaceAll ? inserted : inserted.Concat(oldChildren), target.ChildNodes);
            Assert.Empty(fragment.ChildNodes);
            Assert.All(inserted, node => Assert.Same(target, node.ParentNode));
            Assert.All(inserted, node => Assert.Same(document, node.OwnerDocument));
            Assert.Same(affected ? cursorRoot : cursorChild, range.StartContainer);
            Assert.Equal(0, range.StartOffset);
            Assert.Same(cursorRoot, range.EndContainer);
            Assert.Equal(affected ? 0 : 1, range.EndOffset);
            Assert.Same(affected ? cursorRoot : cursorChild, iterator.ReferenceNode);
            Assert.False(iterator.PointerBeforeReferenceNode);
            Assert.Same(affected ? cursorRoot : cursorChild, beforeIterator.ReferenceNode);
            Assert.Equal(!affected, beforeIterator.PointerBeforeReferenceNode);
            Assert.Equal(replaceAll ? 0 : 1 + inserted.Length, destinationRange.StartOffset);
            Assert.Equal(replaceAll ? 0 : 1 + inserted.Length, destinationRange.EndOffset);
            var records = observer.TakeRecords();
            Assert.Equal(2, records.Count);
            Assert.Same(fragment, records[0].Target);
            Assert.Equal(inserted, records[0].RemovedNodes);
            Assert.Same(target, records[1].Target);
            Assert.Equal(inserted, records[1].AddedNodes);
            Assert.Equal(replaceAll ? oldChildren : [], records[1].RemovedNodes);
            Assert.Null(records[1].PreviousSibling);
            Assert.Same(replaceAll ? null : reference, records[1].NextSibling);
        }
    }
}
