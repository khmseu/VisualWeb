using System.Runtime.CompilerServices;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class CharacterDataObserverTests
{
    [Fact]
    public void EditsAndProjectedEditsCaptureEveryOldValue()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("abc");
        var other = document.CreateComment("outside");
        var observer = new DomCharacterDataObserver();
        observer.Observe(text, true);
        text.ReplaceData(1, 1, "X");
        text.Data = "z";
        text.TextContent = "z";
        other.Data = "ignored";
        var plan = new DomNode.MutationPlan();
        plan.ReplaceData(text, 0, 1, "a");
        plan.ReplaceData(text, 0, 1, "b");
        plan.Commit();
        Assert.Equal(new[] { "abc", "aXc", "z", "z", "a" },
            observer.TakeRecords().Select(record => record.OldValue));
    }

    [Fact]
    public void NormalizationQueuesSingletonAndNestedSurvivorsInTreeOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var nested = document.CreateElement("nested");
        var first = document.CreateTextNode("first");
        var last = document.CreateTextNode("last");
        var observer = new DomCharacterDataObserver();
        root.AppendChild(nested);
        nested.AppendChild(first);
        root.AppendChild(last);
        observer.Observe(first, true);
        observer.Observe(last, true);
        root.Normalize(TestContext.Current.CancellationToken);
        Assert.Equal(new[] { first, last }, observer.TakeRecords().Select(record => record.Target));
    }

    [Fact]
    public void ObserverLimitRejectsEntirePlanAndRangeRepairs()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("abc");
        var second = document.CreateTextNode("def");
        root.AppendChild(first);
        root.AppendChild(second);
        var range = document.CreateRange();
        range.SetStart(first, 1);
        range.SetEnd(second, 2);
        var roomy = new DomCharacterDataObserver();
        var limited = new DomCharacterDataObserver(maxRecords: 1);
        foreach (var target in new[] { first, second }) { roomy.Observe(target, true); limited.Observe(target, true); }
        Assert.Throws<DomCharacterDataObserverLimitException>(() => range.DeleteContents());
        Assert.Equal("abc", first.Data);
        Assert.Equal("def", second.Data);
        Assert.Same(first, range.StartContainer);
        Assert.Same(second, range.EndContainer);
        Assert.Empty(roomy.TakeRecords());
        Assert.Empty(limited.TakeRecords());
    }

    [Fact]
    public void SplitRangeSurroundAndNormalizationProduceSnapshots()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcdef");
        root.AppendChild(text);
        var observer = new DomCharacterDataObserver();
        observer.Observe(text, true);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 3);
        range.SurroundContents(document.CreateElement("b"), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "abcdef", "adef" }, observer.TakeRecords().Select(r => r.OldValue));
        Assert.Equal("a", text.Data);
        text.SplitText(1);
        Assert.Equal("a", Assert.Single(observer.TakeRecords()).OldValue);
    }

    [Fact]
    public void ExactLimitsCancellationAndDisconnectAreAtomic()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("ab");
        var other = document.CreateComment("outside");
        var observer = new DomCharacterDataObserver(maxRegistrations: 1, maxRecords: 2, maxRetainedCharacters: 4);
        observer.Observe(text, true);
        Assert.Throws<DomCharacterDataObserverLimitException>(() => observer.Observe(other));
        text.Data = "cd";
        text.Data = "ef";
        Assert.Throws<DomCharacterDataObserverLimitException>(() => text.Data = "gh");
        Assert.Equal("ef", text.Data);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => observer.TakeRecordsCancellable(canceled.Token));
        Assert.Throws<OperationCanceledException>(() => observer.ObserveCancellable(other, true, canceled.Token));
        Assert.Equal(new[] { "ab", "cd" }, observer.TakeRecords().Select(r => r.OldValue));
        text.Data = "gh";
        observer.Disconnect();
        Assert.Empty(observer.TakeRecords());
        observer.Observe(other);
        other.Data = "new";
        Assert.Null(Assert.Single(observer.TakeRecords()).OldValue);
    }

    [Fact]
    public void WeakRegistrationDoesNotRetainAbandonedObserver()
    {
        var text = new DomDocument().CreateTextNode("a");
        var weak = RegisterAbandoned(text);
        for (var index = 0; index < 3 && weak.IsAlive; index++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        }
        Assert.False(weak.IsAlive);
        var observer = new DomCharacterDataObserver();
        observer.Observe(text);
        text.Data = "b";
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void NormalizationFailureAndCancellationPreserveTreeAndAllQueues()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("b");
        root.AppendChild(first); root.AppendChild(second);
        var full = new DomCharacterDataObserver(maxRecords: 0);
        var other = new DomCharacterDataObserver();
        full.Observe(first, true); other.Observe(first, true);
        Assert.Throws<DomCharacterDataObserverLimitException>(() => root.Normalize(TestContext.Current.CancellationToken));
        Assert.Equal("a", first.Data);
        Assert.Same(second, root.LastChild);
        Assert.Empty(other.TakeRecords());
        full.Disconnect();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => root.Normalize(canceled.Token));
        Assert.Equal("a", first.Data);
        Assert.Same(second, root.LastChild);
        Assert.Empty(other.TakeRecords());
        root.Normalize(TestContext.Current.CancellationToken);
        Assert.Equal("ab", first.Data);
        Assert.Equal("a", Assert.Single(other.TakeRecords()).OldValue);
    }

    [Fact]
    public void TargetAndRetainedCharacterLimitsAreExact()
    {
        var target = new DomDocument().CreateTextNode("ab");
        var observers = Enumerable.Range(0, DomCharacterDataObserver.RegistrationLimit)
            .Select(_ => new DomCharacterDataObserver()).ToArray();
        foreach (var observer in observers) { observer.Observe(target); }
        var overflow = new DomCharacterDataObserver(maxRetainedCharacters: 2);
        Assert.Throws<DomCharacterDataObserverLimitException>(() => overflow.Observe(target, true));
        observers[0].Disconnect();
        overflow.Observe(target, true);
        target.Data = "xyz";
        Assert.Throws<DomCharacterDataObserverLimitException>(() => target.Data = "failed");
        Assert.Equal("xyz", target.Data);
        Assert.Equal("ab", Assert.Single(overflow.TakeRecords()).OldValue);
        overflow.Observe(target, false);
        target.Data = "ok";
        Assert.Null(Assert.Single(overflow.TakeRecords()).OldValue);
    }

    [Fact]
    public void DefaultQueueCapacityIsExact()
    {
        var target = new DomDocument().CreateComment("initial");
        var observer = new DomCharacterDataObserver();
        observer.Observe(target);
        for (var index = 0; index < DomCharacterDataObserver.RecordLimit; index++) { target.Data = "same"; }
        Assert.Throws<DomCharacterDataObserverLimitException>(() => target.Data = "overflow");
        Assert.Equal("same", target.Data);
        Assert.Equal(DomCharacterDataObserver.RecordLimit, observer.TakeRecords().Count);
        target.Data = "after";
        Assert.Single(observer.TakeRecords());
    }

    [Fact]
    public void WorkFailureDoesNotPublishRecords()
    {
        var target = new DomDocument().CreateTextNode("a");
        var observer = new DomCharacterDataObserver();
        observer.Observe(target, true);
        var work = new DomNodeIterator.TraversalWork(10000);
        using (DomNodeIterator.BeginMutationPreflight(10000, work, TestContext.Current.CancellationToken))
        { target.Data = "b"; }
        observer.TakeRecords();
        using (DomNodeIterator.BeginMutationPreflight(work.Used - 1, new(work.Used - 1), TestContext.Current.CancellationToken))
        { Assert.Throws<InvalidOperationException>(() => target.Data = "c"); }
        Assert.Equal("b", target.Data);
        Assert.Empty(observer.TakeRecords());
        using (DomNodeIterator.BeginMutationPreflight(work.Used, new(work.Used), TestContext.Current.CancellationToken))
        { target.Data = "c"; }
        Assert.Equal("b", Assert.Single(observer.TakeRecords()).OldValue);
    }

    [Fact]
    public void CancellationAfterRecordsAreProjectedDoesNotPublishAnyState()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("abc");
        var range = document.CreateRange();
        range.SetStart(text, 1); range.SetEnd(text, 2);
        var observer = new DomCharacterDataObserver();
        observer.Observe(text, true);
        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => range.ExtractContents(
            null, (_, _, _) => source.Cancel(), source.Token));
        Assert.Equal("abc", text.Data);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(2, range.EndOffset);
        Assert.Empty(observer.TakeRecords());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterAbandoned(DomCharacterData target)
    {
        var observer = new DomCharacterDataObserver();
        observer.Observe(target);
        return new WeakReference(observer);
    }
}
