using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class MutationObserverSubtreeTests
{
    [Fact]
    public void DetachedDescendantsRemainObservedUntilEmptyCheckpoint()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var branch = document.CreateElement("branch");
        var child = document.CreateElement("child");
        root.AppendChild(branch);
        branch.AppendChild(child);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        root.RemoveChild(branch);
        child.SetAttribute("id", "first");
        Assert.Single(observer.TakeRecords());
        child.SetAttribute("id", "second");
        Assert.Single(observer.TakeRecords());
        Assert.Empty(observer.NotificationCheckpoint());
        child.SetAttribute("id", "third");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void OverlapCombinesOldValuesAndFiltersWithoutDuplicatingRecords()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("old");
        root.AppendChild(child);
        child.AppendChild(text);
        child.SetAttribute("id", "old");
        child.SetAttribute("title", "old title");
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, AttributeOldValue = true, AttributeFilter = ["id"], CharacterData = true, CharacterDataOldValue = true, Subtree = true });
        observer.ObserveWithOptions(child, new() { Attributes = true, AttributeFilter = ["id", "title"], CharacterData = true, Subtree = true });
        child.SetAttribute("id", "new");
        child.SetAttribute("title", "new");
        text.Data = "new";
        var records = observer.TakeRecords();
        Assert.Equal(3, records.Count);
        Assert.Equal("old", records[0].AttributeRecord!.OldValue);
        Assert.Null(records[1].AttributeRecord!.OldValue);
        Assert.Equal("old", records[2].CharacterDataRecord!.OldValue);
    }

    [Fact]
    public void ReobserveAndDisconnectRemoveOnlyTheirSourceTransients()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        root.RemoveChild(child);
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        child.SetAttribute("id", "unobserved");
        Assert.Empty(observer.TakeRecords());
        root.AppendChild(child);
        root.RemoveChild(child);
        observer.Disconnect();
        child.SetAttribute("id", "unobserved again");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void TransientQuotaFailureLeavesTreeAndQueuesUnchanged()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var observer = new DomMutationObserver(maxRegistrations: 1);
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        Assert.Throws<DomMutationObserverLimitException>(() => root.RemoveChild(child));
        Assert.Same(root, child.ParentNode);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void ReobservingOneSourcePreservesOtherSourcesTransients()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var middle = document.CreateElement("middle");
        var leaf = document.CreateElement("leaf");
        root.AppendChild(middle);
        middle.AppendChild(leaf);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, AttributeOldValue = true, Subtree = true });
        observer.ObserveWithOptions(middle, new() { Attributes = true, Subtree = true });
        middle.RemoveChild(leaf);
        observer.ObserveWithOptions(root, new() { ChildList = true });
        leaf.SetAttribute("id", "value");
        Assert.Null(Assert.Single(observer.TakeRecords()).AttributeRecord!.OldValue);
        observer.ObserveWithOptions(middle, new() { ChildList = true });
        leaf.SetAttribute("id", "next");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void RepeatedMovesDeduplicateTransientSourceAndKeepOldAncestorObservation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var outside = document.CreateElement("outside");
        var leaf = document.CreateElement("leaf");
        root.AppendChild(leaf);
        var observer = new DomMutationObserver(maxRegistrations: 2);
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        outside.AppendChild(leaf);
        root.AppendChild(leaf);
        outside.AppendChild(leaf);
        leaf.SetAttribute("id", "value");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void SuppressedReplacementAndFragmentDrainCreateTransients()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var old = document.CreateElement("old");
        var fragment = document.CreateDocumentFragment();
        var incoming = document.CreateElement("incoming");
        root.AppendChild(old);
        fragment.AppendChild(incoming);
        var rootObserver = new DomMutationObserver();
        rootObserver.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        var fragmentObserver = new DomMutationObserver();
        fragmentObserver.ObserveWithOptions(fragment, new() { Attributes = true, Subtree = true });
        root.ReplaceChild(fragment, old);
        old.SetAttribute("id", "old");
        incoming.SetAttribute("id", "incoming");
        Assert.Equal(2, rootObserver.TakeRecords().Count);
        Assert.Single(fragmentObserver.TakeRecords());
        rootObserver.NotificationCheckpoint();
        fragmentObserver.NotificationCheckpoint();
        old.SetAttribute("id", "detached");
        incoming.SetAttribute("id", "connected");
        Assert.Single(rootObserver.TakeRecords());
        Assert.Empty(fragmentObserver.TakeRecords());
    }

    [Fact]
    public void ReplaceAllAndNormalizationKeepRemovedNodesObserved()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var old = document.CreateElement("old");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("b");
        root.AppendChild(old);
        old.AppendChild(first);
        old.AppendChild(second);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, CharacterData = true, CharacterDataOldValue = true, Subtree = true });
        old.Normalize(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("a", Assert.Single(observer.TakeRecords()).CharacterDataRecord!.OldValue);
        second.Data = "c";
        Assert.Equal("b", Assert.Single(observer.TakeRecords()).CharacterDataRecord!.OldValue);
        root.ReplaceAll(document.CreateDocumentFragment());
        old.SetAttribute("id", "detached");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void RangeExtractionFollowsProjectedTransientAncestry()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var outer = document.CreateElement("outer");
        var left = document.CreateTextNode("abc");
        var middle = document.CreateElement("middle");
        var right = document.CreateTextNode("xyz");
        outer.AppendChild(left);
        outer.AppendChild(middle);
        outer.AppendChild(right);
        root.AppendChild(outer);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { CharacterData = true, CharacterDataOldValue = true, ChildList = true, Attributes = true, Subtree = true });
        var range = document.CreateRange();
        range.SetStart(left, 1);
        range.SetEnd(right, 2);
        var fragment = range.ExtractContents(TestContext.Current.CancellationToken);
        var records = observer.TakeRecords();
        Assert.Contains(records, record => record.CharacterDataRecord?.OldValue == "abc");
        Assert.Contains(records, record => record.ChildListRecord?.RemovedNodes.Contains(middle) == true);
        Assert.Same(fragment, middle.ParentNode);
        middle.SetAttribute("id", "moved");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void OneTransactionUsesProjectedAncestorsAndTransientsForLaterRecords()
    {
        var document = new DomDocument();
        var oldParent = document.CreateElement("old");
        var newParent = document.CreateElement("new");
        var branch = document.CreateElement("branch");
        var text = document.CreateTextNode("before");
        oldParent.AppendChild(branch);
        branch.AppendChild(text);
        var oldObserver = new DomMutationObserver();
        var newObserver = new DomMutationObserver();
        oldObserver.ObserveWithOptions(oldParent, new() { CharacterData = true, CharacterDataOldValue = true, ChildList = true, Subtree = true });
        newObserver.ObserveWithOptions(newParent, new() { CharacterData = true, ChildList = true, Subtree = true });
        var plan = new DomNode.MutationPlan();
        plan.Insert(newParent, branch, null);
        plan.UpdateData(text, "after");
        plan.RemoveAndJournal(text);
        plan.Commit();
        var oldRecords = oldObserver.TakeRecords();
        var newRecords = newObserver.TakeRecords();
        Assert.Equal([DomMutationRecordType.ChildList, DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList],
            oldRecords.Select(record => record.Type));
        Assert.Equal("before", oldRecords[1].CharacterDataRecord!.OldValue);
        Assert.Equal([DomMutationRecordType.ChildList, DomMutationRecordType.CharacterData, DomMutationRecordType.ChildList],
            newRecords.Select(record => record.Type));
        Assert.Null(newRecords[1].CharacterDataRecord!.OldValue);
        text.Data = "detached";
        Assert.Single(oldObserver.TakeRecords());
        Assert.Single(newObserver.TakeRecords());
    }

    [Fact]
    public void CancelledCheckpointAndFailedReplacementPreserveTransientRegistrations()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        root.RemoveChild(child);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.NotificationCheckpointCancellable(cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => observer.ObserveWithOptionsCancellable(root,
            new() { ChildList = true }, cancellation.Token));
        child.SetAttribute("id", "still observed");
        Assert.Single(observer.TakeRecords());
        observer.NotificationCheckpoint();
        child.SetAttribute("id", "no longer observed");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void ExactSharedRegistrationLimitAndQueueQuotaAreAtomic()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var observer = new DomMutationObserver(maxRegistrations: 3);
        observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        var third = document.CreateElement("third");
        root.AppendChild(first);
        root.AppendChild(second);
        root.AppendChild(third);
        root.RemoveChild(first);
        root.RemoveChild(second);
        Assert.Throws<DomMutationObserverLimitException>(() => root.RemoveChild(third));
        Assert.Same(root, third.ParentNode);
        observer.TakeRecords();
        observer.NotificationCheckpoint();
        root.RemoveChild(third);
        third.SetAttribute("id", "works");
        Assert.Single(observer.TakeRecords());

        var limited = new DomMutationObserver(maxRecords: 0);
        limited.ObserveWithOptions(root, new() { ChildList = true, Subtree = true });
        Assert.Throws<DomMutationObserverLimitException>(() => root.AppendChild(first));
        Assert.Null(first.ParentNode);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void PerNodeRegistrationLimitIncludesTransientRegistrations()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var direct = Enumerable.Range(0, DomMutationObserver.RegistrationLimit)
            .Select(_ => new DomMutationObserver()).ToArray();
        foreach (var observer in direct) { observer.ObserveWithOptions(child, new() { ChildList = true }); }
        var ancestor = new DomMutationObserver();
        ancestor.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
        Assert.Throws<DomMutationObserverLimitException>(() => root.RemoveChild(child));
        Assert.Same(root, child.ParentNode);
        direct[0].Disconnect();
        root.RemoveChild(child);
        child.SetAttribute("id", "observed");
        Assert.Single(ancestor.TakeRecords());
        GC.KeepAlive(direct);
    }

    [Fact]
    public void LateQueueFailureDoesNotPublishProjectedDataOrTransients()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("old");
        root.AppendChild(child);
        child.AppendChild(text);
        var range = document.CreateRange();
        range.SelectNodeContents(text);
        var observer = new DomMutationObserver(maxRecords: 1);
        observer.ObserveWithOptions(root, new() { ChildList = true, CharacterData = true, Attributes = true, Subtree = true });
        var plan = new DomNode.MutationPlan();
        plan.RemoveAndJournal(child);
        plan.UpdateData(text, "new");
        Assert.Throws<DomMutationObserverLimitException>(() => plan.Commit());
        Assert.Same(root, child.ParentNode);
        Assert.Equal("old", text.Data);
        Assert.Same(text, range.StartContainer);
        Assert.Empty(observer.TakeRecords());
        observer.ObserveWithOptions(root, new() { Attributes = true });
        root.RemoveChild(child);
        child.SetAttribute("id", "not observed");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void AttributeAncestorAndFilterWorkHasExactAtomicBoundary()
    {
        var measured = Create();
        var work = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            measured.Child.SetAttribute("title", "value");
        }
        for (var limit = 0; limit < work.Used; limit++)
        {
            var fixture = Create();
            using (DomNodeIterator.BeginMutationPreflight(limit, new(10_000), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Child.SetAttribute("title", "value"));
            }
            Assert.Null(fixture.Child.GetAttribute("title"));
            Assert.Empty(fixture.Observer.TakeRecords());
        }
        var exact = Create();
        using (DomNodeIterator.BeginMutationPreflight(work.Used, new(work.Used), TestContext.Current.CancellationToken))
        {
            exact.Child.SetAttribute("title", "value");
        }
        Assert.Single(exact.Observer.TakeRecords());

        static (DomElement Child, DomMutationObserver Observer) Create()
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var child = document.CreateElement("child");
            root.AppendChild(child);
            var observer = new DomMutationObserver();
            observer.ObserveWithOptions(root, new() { Attributes = true, AttributeFilter = ["other", "title"], Subtree = true });
            return (child, observer);
        }
    }

    [Fact]
    public void EveryWorkBoundaryLeavesTreeCursorsQueuesAndRegistrationsAtomic()
    {
        var measured = Create();
        var work = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, work, TestContext.Current.CancellationToken))
        {
            measured.Root.RemoveChild(measured.Child);
        }
        Assert.True(work.Used > 0);
        for (var limit = 0; limit < work.Used; limit++)
        {
            var fixture = Create();
            using (DomNodeIterator.BeginMutationPreflight(limit, new(10_000), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Root.RemoveChild(fixture.Child));
            }
            Assert.Same(fixture.Root, fixture.Child.ParentNode);
            Assert.Same(fixture.Child, fixture.Range.StartContainer);
            Assert.Empty(fixture.Observer.TakeRecords());
            Assert.Empty(fixture.Child.MutationObservers);
            fixture.Observer.ObserveWithOptions(fixture.Root, new() { Attributes = true });
            fixture.Root.RemoveChild(fixture.Child);
            fixture.Child.SetAttribute("id", "no transient leaked");
            Assert.Empty(fixture.Observer.TakeRecords());
        }
        var exact = Create();
        using (DomNodeIterator.BeginMutationPreflight(work.Used, new(work.Used), TestContext.Current.CancellationToken))
        {
            exact.Root.RemoveChild(exact.Child);
        }
        exact.Child.SetAttribute("id", "observed");
        Assert.Single(exact.Observer.TakeRecords());

        static (DomElement Root, DomElement Child, DomRange Range, DomMutationObserver Observer) Create()
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var child = document.CreateElement("child");
            root.AppendChild(child);
            var range = document.CreateRange();
            range.SelectNodeContents(child);
            var observer = new DomMutationObserver();
            observer.ObserveWithOptions(root, new() { Attributes = true, Subtree = true });
            return (root, child, range, observer);
        }
    }
}
