using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class MutationObserverGroupTests
{
    [Fact]
    public void AttributePublicationPreflightsCombinedObserversAndReleasesOnDrain()
    {
        var element = new DomDocument().CreateElement("div");
        var group = new DomMutationObserverGroup(maxRetainedUnits: 6);
        var first = group.CreateObserver();
        var second = group.CreateObserver();
        first.Observe(element);
        second.Observe(element);

        element.SetAttribute("id", "first");
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));
        Assert.Equal("first", element.GetAttribute("id"));
        Assert.Single(first.TakeRecords());
        Assert.Single(second.NotificationCheckpoint());
        element.SetAttribute("id", "second");
        first.Disconnect();
        second.Disconnect();
        element.SetAttribute("id", "unobserved");
    }

    [Fact]
    public void CompoundTreeMutationPreflightsAggregateBeforePublishingAnyRecord()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        var fragment = document.CreateDocumentFragment();
        var child = document.CreateElement("span");
        fragment.AppendChild(child);
        var group = new DomMutationObserverGroup(maxRetainedUnits: 3);
        var first = group.CreateObserver();
        var second = group.CreateObserver();
        first.ObserveWithOptions(parent, new() { ChildList = true });
        second.ObserveWithOptions(parent, new() { ChildList = true });
        Assert.Throws<DomMutationObserverLimitException>(() => parent.AppendChild(fragment));
        Assert.Same(fragment, child.ParentNode);
        Assert.Empty(first.TakeRecords());
        Assert.Empty(second.TakeRecords());
    }

    [Fact]
    public void CompoundMutationSumsEveryRecordForOneObserverBeforeTreeWrites()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("div");
        var fragment = document.CreateDocumentFragment();
        var child = document.CreateElement("span");
        fragment.AppendChild(child);
        using var group = new DomMutationObserverGroup(maxRetainedUnits: 3);
        var observer = group.CreateObserver();
        observer.ObserveWithOptions(parent, new() { ChildList = true });
        observer.ObserveWithOptions(fragment, new() { ChildList = true });
        Assert.Throws<DomMutationObserverLimitException>(() => parent.AppendChild(fragment));
        Assert.Same(fragment, child.ParentNode);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void GroupsAreIndependentAndDisposedGroupDisconnectsEveryObserver()
    {
        var element = new DomDocument().CreateElement("div");
        using var firstGroup = new DomMutationObserverGroup(maxRetainedUnits: 3);
        using var secondGroup = new DomMutationObserverGroup(maxRetainedUnits: 3);
        var first = firstGroup.CreateObserver();
        var second = secondGroup.CreateObserver();
        first.Observe(element);
        second.Observe(element);
        element.SetAttribute("id", "first");
        firstGroup.Dispose();
        Assert.Empty(first.TakeRecords());
        Assert.Single(second.TakeRecords());
        element.SetAttribute("id", "second");
        Assert.Empty(first.TakeRecords());
        Assert.Single(second.TakeRecords());
        Assert.Throws<ObjectDisposedException>(() => first.Observe(element));
        Assert.Throws<ObjectDisposedException>(() => firstGroup.CreateObserver());
    }

    [Fact]
    public void ObserverLimitIsLifetimeBoundEvenAfterDisconnect()
    {
        using var group = new DomMutationObserverGroup();
        for (var index = 0; index < DomMutationObserverGroup.ObserverLimit; index++)
        {
            group.CreateObserver().Disconnect();
        }
        Assert.Throws<DomMutationObserverLimitException>(() => group.CreateObserver());
    }

    [Fact]
    public void CancelledDrainDoesNotReleaseSharedRetention()
    {
        var element = new DomDocument().CreateElement("div");
        using var group = new DomMutationObserverGroup(maxRetainedUnits: 3);
        var observer = group.CreateObserver();
        observer.Observe(element);
        element.SetAttribute("id", "first");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.TakeRecordsCancellable(cancellation.Token));
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));
        Assert.Equal("first", element.GetAttribute("id"));
        Assert.Single(observer.TakeRecords());
        element.SetAttribute("id", "second");
    }

    [Fact]
    public void SnapshotDoesNotDrainOrReleaseRetentionAndIsStable()
    {
        var element = new DomDocument().CreateElement("div");
        using var group = new DomMutationObserverGroup(maxRetainedUnits: 3);
        var observer = group.CreateObserver();
        observer.Observe(element);
        element.SetAttribute("id", "first");
        var snapshot = observer.SnapshotRecords();
        Assert.Single(snapshot);
        Assert.Throws<DomMutationObserverLimitException>(() => element.SetAttribute("id", "blocked"));
        Assert.Single(observer.TakeRecords());
        element.SetAttribute("id", "second");
        Assert.Equal("id", Assert.Single(snapshot).AttributeRecord!.AttributeName);
        Assert.Single(observer.TakeRecords());
    }
}
