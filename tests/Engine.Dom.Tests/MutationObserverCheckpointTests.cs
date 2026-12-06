using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class MutationObserverCheckpointTests
{
    [Fact]
    public void CheckpointReturnsStableSnapshotAndRetainsRegistrations()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver(maxRecords: 1);
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true });
        element.SetAttribute("id", "first");

        var snapshot = observer.NotificationCheckpoint();
        Assert.Single(snapshot);
        Assert.Empty(observer.TakeRecords());
        element.SetAttribute("title", "second");
        Assert.Equal("id", snapshot[0].AttributeRecord!.AttributeName);
        Assert.Equal("title", Assert.Single(observer.NotificationCheckpoint()).AttributeRecord!.AttributeName);
        Assert.Empty(observer.NotificationCheckpoint());
    }

    [Fact]
    public void TakeRecordsAndCheckpointAreIndependentExplicitOperations()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver();
        observer.Observe(element);
        element.SetAttribute("id", "one");
        Assert.Single(observer.TakeRecords());
        Assert.Empty(observer.NotificationCheckpoint());
        element.SetAttribute("id", "two");
        Assert.Single(observer.NotificationCheckpoint());
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void CancelledCheckpointPreservesQueueAndQuota()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver(maxRecords: 1);
        observer.Observe(element);
        element.SetAttribute("id", "one");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.NotificationCheckpointCancellable(cancellation.Token));
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));
        Assert.Equal("one", element.GetAttribute("id"));
        Assert.Single(observer.NotificationCheckpoint());
        element.SetAttribute("id", "two");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void CheckpointReleasesRetainedUnitQuota()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver(maxRetainedUnits: 3);
        observer.Observe(element);
        element.SetAttribute("id", "one");
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));

        Assert.Single(observer.NotificationCheckpoint());
        element.SetAttribute("id", "two");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void DisconnectAndReobserveHaveExplicitCheckpointSemantics()
    {
        var element = new DomDocument().CreateElement("div");
        var observer = new DomMutationObserver();
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true });
        element.SetAttribute("id", "one");
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { ChildList = true });
        Assert.Single(observer.NotificationCheckpoint());
        element.SetAttribute("id", "two");
        Assert.Empty(observer.NotificationCheckpoint());
        observer.Disconnect();
        Assert.Empty(observer.NotificationCheckpoint());
        observer.ObserveWithOptions(element, new DomMutationObserverOptions { Attributes = true });
        element.SetAttribute("id", "three");
        Assert.Single(observer.NotificationCheckpoint());
        observer.Disconnect();
        element.SetAttribute("id", "four");
        Assert.Empty(observer.NotificationCheckpoint());
    }

    [Fact]
    public void CheckpointOnlyDrainsItsOwnObserver()
    {
        var element = new DomDocument().CreateElement("div");
        var first = new DomMutationObserver();
        var second = new DomMutationObserver();
        first.Observe(element);
        second.Observe(element);
        element.SetAttribute("id", "one");
        Assert.Single(first.NotificationCheckpoint());
        Assert.Single(second.TakeRecords());
    }
}
