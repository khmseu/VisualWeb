using System.Runtime.CompilerServices;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class AttributeObserverTests
{
    [Fact]
    public void DirectChangesCaptureNamesNamespacesAndOldValuesInOrder()
    {
        var document = new DomDocument();
        var target = document.CreateElement("div");
        var child = document.CreateElement("span");
        target.AppendChild(child);
        var observer = new DomAttributeObserver();
        observer.Observe(target, includeOldValue: true);

        target.SetAttribute("DATA-X", "one");
        target.SetAttribute("data-x", "one");
        target.SetAttribute("X:Y", "two");
        target.RemoveAttribute("data-x");
        target.ToggleAttribute("EMPTY");
        target.ToggleAttribute("EMPTY", true);
        target.ToggleAttribute("EMPTY", false);
        target.RemoveAttribute("missing");
        child.SetAttribute("ignored", "value");

        var records = observer.TakeRecords();
        Assert.Equal(6, records.Count);
        Assert.All(records, record => { Assert.Same(target, record.Target); Assert.Null(record.AttributeNamespace); });
        Assert.Equal(new[] { "data-x", "data-x", "x:y", "data-x", "empty", "empty" },
            records.Select(record => record.AttributeName));
        Assert.Equal(new string?[] { null, "one", null, "one", null, "" },
            records.Select(record => record.OldValue));
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void MultipleObserversReconnectDrainAndDisconnectIndependently()
    {
        var target = new DomDocument().CreateElement("x");
        var first = new DomAttributeObserver();
        var second = new DomAttributeObserver();
        first.Observe(target, includeOldValue: true);
        second.Observe(target);
        target.SetAttribute("x", "a");
        target.SetAttribute("x", "b");
        Assert.Equal("a", first.TakeRecords()[1].OldValue);
        Assert.Null(second.TakeRecords()[1].OldValue);
        first.Observe(target, includeOldValue: false);
        target.SetAttribute("x", "c");
        Assert.Null(Assert.Single(first.TakeRecords()).OldValue);
        second.Disconnect();
        Assert.Empty(second.TakeRecords());
        target.SetAttribute("x", "d");
        Assert.Single(first.TakeRecords());
        Assert.Empty(second.TakeRecords());
    }

    [Fact]
    public void QueueLimitIsAtomicAcrossAllObserversAndDrainReleasesCapacity()
    {
        var target = new DomDocument().CreateElement("x");
        var first = new DomAttributeObserver(maxRecords: 2);
        var second = new DomAttributeObserver(maxRecords: 1);
        first.Observe(target, true); second.Observe(target, true);
        target.SetAttribute("a", "initial");
        Assert.Throws<DomAttributeObserverLimitException>(() => target.SetAttribute("a", "not committed"));
        Assert.Equal("initial", target.GetAttribute("a"));
        Assert.Single(first.TakeRecords());
        Assert.Single(second.TakeRecords());
        target.SetAttribute("a", "next");
        Assert.Equal("initial", Assert.Single(first.TakeRecords()).OldValue);
        Assert.Equal("initial", Assert.Single(second.TakeRecords()).OldValue);
    }

    [Fact]
    public void CharacterAndRegistrationLimitsAreExactAndFailuresDoNotMutate()
    {
        var document = new DomDocument();
        var a = document.CreateElement("a");
        var b = document.CreateElement("b");
        a.SetAttribute("a", "12");
        var observer = new DomAttributeObserver(maxRegistrations: 1, maxRetainedCharacters: 3);
        observer.Observe(a, true);
        Assert.Throws<DomAttributeObserverLimitException>(() => observer.Observe(b));
        a.SetAttribute("a", "34");
        Assert.Throws<DomAttributeObserverLimitException>(() => a.RemoveAttribute("a"));
        Assert.Equal("34", a.GetAttribute("a"));
        Assert.Equal("12", Assert.Single(observer.TakeRecords()).OldValue);
        a.RemoveAttribute("a");
        Assert.Equal("34", Assert.Single(observer.TakeRecords()).OldValue);
        observer.Disconnect();
        observer.Observe(b);
    }

    [Fact]
    public void CancellationValidationAndParserMutationAreAtomic()
    {
        var target = new DomDocument().CreateElement("x");
        var observer = new DomAttributeObserver();
        observer.Observe(target, true);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => target.SetAttributeCancellable("a", "b", canceled.Token));
        Assert.Throws<OperationCanceledException>(() => target.RemoveAttributeCancellable("a", canceled.Token));
        Assert.Throws<OperationCanceledException>(() => target.ToggleAttributeCancellable("a", null, canceled.Token));
        Assert.Throws<DomException>(() => target.SetAttribute("bad name", "x"));
        Assert.Empty(target.Attributes);
        Assert.Empty(observer.TakeRecords());
        target.SetAttributeFromParser("recovered:name", "value", TestContext.Current.CancellationToken);
        Assert.Equal("recovered:name", Assert.Single(observer.TakeRecords()).AttributeName);
    }

    [Fact]
    public void TargetLimitAndQueueLimitAreExact()
    {
        var target = new DomDocument().CreateElement("x");
        var observers = Enumerable.Range(0, DomAttributeObserver.RegistrationLimit)
            .Select(_ => new DomAttributeObserver()).ToArray();
        foreach (var observer in observers) { observer.Observe(target); }
        var overflow = new DomAttributeObserver();
        Assert.Throws<DomAttributeObserverLimitException>(() => overflow.Observe(target));
        observers[0].Disconnect();
        overflow.Observe(target);
        foreach (var observer in observers) { observer.Disconnect(); }
        for (var index = 0; index < DomAttributeObserver.RecordLimit; index++) { target.SetAttribute("a", "x"); }
        Assert.Throws<DomAttributeObserverLimitException>(() => target.SetAttribute("a", "y"));
        Assert.Equal("x", target.GetAttribute("a"));
        Assert.Equal(DomAttributeObserver.RecordLimit, overflow.TakeRecords().Count);
        target.SetAttribute("a", "y");
        Assert.Single(overflow.TakeRecords());
    }

    [Fact]
    public void ObserverFollowsElementAcrossAdoptionAndCancellationDoesNotDrainOrRegister()
    {
        var target = new DomDocument().CreateElement("x");
        var other = new DomDocument().CreateElement("y");
        var observer = new DomAttributeObserver();
        observer.Observe(target, true);
        new DomDocument().AdoptNode(target);
        target.SetAttribute("ID", "value");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.TakeRecordsCancellable(canceled.Token));
        Assert.Throws<OperationCanceledException>(() => observer.ObserveCancellable(other, true, canceled.Token));
        other.SetAttribute("id", "ignored");
        Assert.Equal("id", Assert.Single(observer.TakeRecords()).AttributeName);
        target.SetAttribute("id", "second");
        observer.Disconnect();
        Assert.Empty(observer.TakeRecords());
        target.SetAttribute("id", "third");
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void OldValueLimitDoesNotApplyWhenOldValuesAreNotRequested()
    {
        var target = new DomDocument().CreateElement("x");
        target.SetAttribute("a", new string('x', 100));
        var observer = new DomAttributeObserver(maxRetainedCharacters: 1);
        observer.Observe(target);
        target.SetAttribute("a", "new");
        Assert.Null(Assert.Single(observer.TakeRecords()).OldValue);
        observer.Observe(target, true);
        Assert.Throws<DomAttributeObserverLimitException>(() => target.SetAttribute("a", "a"));
        Assert.Equal("new", target.GetAttribute("a"));
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void TargetDoesNotKeepAbandonedObserverAlive()
    {
        var target = new DomDocument().CreateElement("x");
        var reference = RegisterAbandonedObserver(target);
        for (var index = 0; index < 3 && reference.IsAlive; index++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        Assert.False(reference.IsAlive);
        var observer = new DomAttributeObserver();
        observer.Observe(target);
        target.SetAttribute("a", "value");
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void FullQueueRejectsRemovalAndToggleWithoutChangingAttributes()
    {
        var target = new DomDocument().CreateElement("x");
        target.SetAttribute("a", "kept");
        var observer = new DomAttributeObserver(maxRecords: 1);
        observer.Observe(target, true);
        target.SetAttribute("b", "queued");
        Assert.Throws<DomAttributeObserverLimitException>(() => target.RemoveAttribute("a"));
        Assert.Throws<DomAttributeObserverLimitException>(() => target.ToggleAttribute("c"));
        Assert.Throws<DomAttributeObserverLimitException>(() => target.ToggleAttribute("a"));
        Assert.Equal("kept", target.GetAttribute("a"));
        Assert.Null(target.GetAttribute("c"));
        Assert.Equal("b", Assert.Single(observer.TakeRecords()).AttributeName);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterAbandonedObserver(DomElement target)
    {
        var observer = new DomAttributeObserver();
        observer.Observe(target);
        return new WeakReference(observer);
    }
}
