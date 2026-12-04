using System.Runtime.CompilerServices;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class ChildListObserverTests
{
    [Fact]
    public void DirectMutationsQueueOrderedRecordsWithSnapshotsAndSiblingReferences()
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
        var observer = new DomChildListObserver();
        observer.Observe(source); observer.Observe(target);

        target.InsertBefore(moved, right);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], source, [], [moved], before, after);
        AssertChildRecord(records[1], target, [moved], [], left, right);
    }

    [Fact]
    public void FragmentInsertionAndReplacementKeepAlgorithmicRecordGroups()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateComment("left");
        var old = document.CreateElement("old");
        var right = document.CreateComment("right");
        root.AppendChild(left); root.AppendChild(old); root.AppendChild(right);
        var fragment = document.CreateDocumentFragment();
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        fragment.AppendChild(first); fragment.AppendChild(second);
        var observer = new DomChildListObserver();
        observer.Observe(root); observer.Observe(fragment);

        root.ReplaceChild(fragment, old);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], fragment, [], [first, second], null, null);
        AssertChildRecord(records[1], root, [first, second], [old], left, right);
    }

    [Fact]
    public void SelfReplacementQueuesRemovalAndInsertionWithoutChangingTree()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = document.CreateComment("previous");
        var node = document.CreateElement("node");
        var next = document.CreateComment("next");
        root.AppendChild(previous); root.AppendChild(node); root.AppendChild(next);
        var observer = new DomChildListObserver();
        observer.Observe(root);

        root.ReplaceChild(node, node);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], root, [], [node], previous, next);
        AssertChildRecord(records[1], root, [node], [], previous, next);
        Assert.Equal(new DomNode[] { previous, node, next }, root.ChildNodes);
    }

    [Fact]
    public void ReplaceAllAndNormalizationQueueGroupedAndTreeOrderedRecords()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("a");
        var empty = document.CreateTextNode("");
        var last = document.CreateTextNode("b");
        root.AppendChild(first); root.AppendChild(empty); root.AppendChild(last);
        var observer = new DomChildListObserver();
        observer.Observe(root);
        observer.Observe(empty);

        root.Normalize(TestContext.Current.CancellationToken);

        var normalized = observer.TakeRecords();
        Assert.Equal(2, normalized.Count);
        AssertChildRecord(normalized[0], root, [], [empty], first, last);
        AssertChildRecord(normalized[1], root, [], [last], first, null);

        var replacement = document.CreateDocumentFragment();
        var inserted = document.CreateElement("inserted");
        replacement.AppendChild(inserted);
        observer.Observe(replacement);
        root.ReplaceAll(replacement);
        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], replacement, [], [inserted], null, null);
        AssertChildRecord(records[1], root, [inserted], [first], null, null);
    }

    [Fact]
    public void RangeOperationsUseSameTransactionalChildListProjection()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("abc");
        var second = document.CreateElement("second");
        root.AppendChild(first); root.AppendChild(second);
        var observer = new DomChildListObserver();
        observer.Observe(root);
        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(root, 2);

        var extracted = range.ExtractContents(TestContext.Current.CancellationToken);

        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], root, [], [first], null, second);
        AssertChildRecord(records[1], root, [], [second], null, null);
        Assert.Empty(root.ChildNodes);
        Assert.Equal(new DomNode[] { first, second }, extracted.ChildNodes);
    }

    [Fact]
    public void AllObserversPreflightTogetherAndFailurePreservesTreeRangesAndQueues()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        root.AppendChild(first); root.AppendChild(second);
        var range = document.CreateRange();
        range.SetStart(root, 1); range.SetEnd(root, 2);
        var roomy = new DomChildListObserver();
        var limited = new DomChildListObserver(maxRecords: 0);
        roomy.Observe(root); limited.Observe(root);

        Assert.Throws<DomChildListObserverLimitException>(() => root.RemoveChild(first));

        Assert.Equal(new DomNode[] { first, second }, root.ChildNodes);
        Assert.Equal(1, range.StartOffset);
        Assert.Empty(roomy.TakeRecords());
        Assert.Empty(limited.TakeRecords());
    }

    [Fact]
    public void SuccessfulObserversReceiveIndependentSnapshotsAndDisconnectSeparately()
    {
        var root = new DomDocument().CreateElement("root");
        var first = new DomChildListObserver();
        var second = new DomChildListObserver();
        first.Observe(root);
        second.Observe(root);

        var child = new DomDocument().CreateElement("child");
        root.AppendChild(child);

        Assert.Same(child, Assert.Single(first.TakeRecords()).AddedNodes[0]);
        Assert.Same(child, Assert.Single(second.TakeRecords()).AddedNodes[0]);
        first.Disconnect();
        root.RemoveChild(child);
        Assert.Empty(first.TakeRecords());
        Assert.Single(second.TakeRecords());
    }

    [Fact]
    public void RegistrationLimitsAreExactAndCanceledObserveDoesNotRegister()
    {
        var root = new DomDocument().CreateElement("root");
        var other = new DomDocument().CreateElement("other");
        var observer = new DomChildListObserver(maxRegistrations: 1);
        observer.Observe(root);
        Assert.Throws<DomChildListObserverLimitException>(() => observer.Observe(other));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.ObserveCancellable(other, canceled.Token));
        other.AppendChild(new DomDocument().CreateElement("ignored"));
        Assert.Empty(observer.TakeRecords());

        var targetLimited = new DomDocument().CreateElement("target-limited");
        var registrations = Enumerable.Range(0, DomChildListObserver.RegistrationLimit)
            .Select(_ => new DomChildListObserver()).ToArray();
        foreach (var registration in registrations) { registration.Observe(targetLimited); }
        var overflow = new DomChildListObserver();
        Assert.Throws<DomChildListObserverLimitException>(() => overflow.Observe(targetLimited));
        registrations[0].Disconnect();
        overflow.Observe(targetLimited);
    }

    [Fact]
    public void CancellationBeforeCommitPreservesTreeCursorAndAllQueues()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(root, 0);
        var observer = new DomChildListObserver();
        observer.Observe(root);
        using var cancellation = new CancellationTokenSource();
        var plan = new DomNode.MutationPlan(cancellation.Token);
        plan.Insert(root, child, null);
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(plan.Commit);

        Assert.Empty(root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void RangeDeleteInsertAndSurroundReportDirectChildChanges()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var selected = document.CreateElement("selected");
        root.AppendChild(selected);
        var observer = new DomChildListObserver();
        observer.Observe(root);

        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(root, 1);
        range.DeleteContents();
        AssertChildRecord(Assert.Single(observer.TakeRecords()), root, [], [selected], null, null);

        range.SetStart(root, 0);
        range.SetEnd(root, 0);
        var inserted = document.CreateElement("inserted");
        range.InsertNode(inserted);
        AssertChildRecord(Assert.Single(observer.TakeRecords()), root, [inserted], [], null, null);

        var wrapper = document.CreateElement("wrapper");
        range.SetStart(root, 0);
        range.SetEnd(root, 1);
        range.SurroundContents(wrapper, TestContext.Current.CancellationToken);
        var records = observer.TakeRecords();
        Assert.Equal(2, records.Count);
        AssertChildRecord(records[0], root, [], [inserted], null, null);
        AssertChildRecord(records[1], root, [wrapper], [], null, null);
        Assert.Same(inserted, wrapper.FirstChild);
    }

    [Fact]
    public void QueueRecordAndRetainedNodeLimitsAreExactAndDrainReleasesCapacity()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var observer = new DomChildListObserver(maxRecords: 1, maxRetainedNodes: 3);
        observer.Observe(root);
        var one = document.CreateElement("one");
        root.AppendChild(one);
        Assert.Throws<DomChildListObserverLimitException>(() => root.AppendChild(document.CreateElement("two")));
        Assert.Same(one, root.LastChild);
        Assert.Single(observer.TakeRecords());
        root.AppendChild(document.CreateElement("two"));
        Assert.Single(observer.TakeRecords());

        var nodeLimited = new DomChildListObserver(maxRetainedNodes: 4);
        nodeLimited.Observe(root);
        var fragment = document.CreateDocumentFragment();
        fragment.AppendChild(document.CreateComment("a"));
        fragment.AppendChild(document.CreateComment("b"));
        nodeLimited.Observe(fragment);
        Assert.Throws<DomChildListObserverLimitException>(() => root.AppendChild(fragment));
        Assert.Equal(2, fragment.ChildNodes.Count);
        Assert.Empty(nodeLimited.TakeRecords());
    }

    [Fact]
    public void RegistrationsAreWeakOnTargetsAndDrainDisconnectAndAdoptionAreStable()
    {
        var target = new DomDocument().CreateElement("target");
        var weak = RegisterAbandoned(target);
        for (var index = 0; index < 3 && weak.IsAlive; index++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        }
        Assert.False(weak.IsAlive);

        var observer = new DomChildListObserver();
        observer.Observe(target);
        new DomDocument().AdoptNode(target);
        target.AppendChild(new DomDocument().CreateElement("child"));
        Assert.Single(observer.TakeRecords());
        observer.Disconnect();
        target.AppendChild(new DomDocument().CreateElement("ignored"));
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void OperationAndSharedTaskBudgetsFailBeforeAnyMutationOrPublication()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var node = document.CreateElement("node");
        var observer = new DomChildListObserver();
        observer.Observe(root);
        var measured = new DomNodeIterator.TraversalWork(10_000);
        using (DomNodeIterator.BeginMutationPreflight(10_000, measured, TestContext.Current.CancellationToken))
        {
            root.AppendChild(node);
        }
        Assert.Single(observer.TakeRecords());
        root.RemoveChild(node);
        observer.TakeRecords();

        for (var limit = 0; limit < measured.Used; limit++)
        {
            using (DomNodeIterator.BeginMutationPreflight(limit, new(10_000), TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => root.AppendChild(node));
            }
            Assert.Empty(root.ChildNodes);
            Assert.Empty(observer.TakeRecords());
        }

        var taskBudget = new DomNodeIterator.TraversalWork(measured.Used + 1);
        using (DomNodeIterator.BeginMutationPreflight(10_000, taskBudget, TestContext.Current.CancellationToken))
        {
            root.AppendChild(node);
            Assert.Throws<InvalidOperationException>(() => root.RemoveChild(node));
        }
        Assert.Same(node, root.FirstChild);
        Assert.Single(observer.TakeRecords());
        root.RemoveChild(node);
        observer.TakeRecords();
    }

    private static void AssertChildRecord(DomChildListRecord record, DomNode target,
        DomNode[] added, DomNode[] removed, DomNode? previous, DomNode? next)
    {
        Assert.Same(target, record.Target);
        Assert.Equal(added, record.AddedNodes);
        Assert.Equal(removed, record.RemovedNodes);
        Assert.Same(previous, record.PreviousSibling);
        Assert.Same(next, record.NextSibling);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterAbandoned(DomNode target)
    {
        var observer = new DomChildListObserver();
        observer.Observe(target);
        return new WeakReference(observer);
    }
}
