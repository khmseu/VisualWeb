using System.Runtime.CompilerServices;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class RangeMutationPreflightTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void RemovalRepairsRangesWithinExactSharedBudgetAndEveryFailureIsAtomic()
    {
        var measured = RemovalFixture();
        var used = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, used, Cancellation))
        {
            measured.Root.RemoveChild(measured.Child);
        }

        Assert.True(used.Used > 0);
        for (var limit = 0; limit < used.Used; limit++)
        {
            var fixture = RemovalFixture();
            var before = Snapshot(fixture);
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(100_000, work, Cancellation))
            {
                Assert.Throws<InvalidOperationException>(() => { fixture.Root.RemoveChild(fixture.Child); });
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal(before, Snapshot(fixture));
        }

        var exactFixture = RemovalFixture();
        var exact = new DomNodeIterator.TraversalWork(used.Used);
        using (DomNodeIterator.BeginMutationPreflight(used.Used, exact, Cancellation))
        {
            exactFixture.Root.RemoveChild(exactFixture.Child);
        }
        Assert.Equal(used.Used, exact.Used);
        Assert.Same(exactFixture.Root, exactFixture.Range.StartContainer);
        Assert.Equal(0, exactFixture.Range.StartOffset);
        Assert.Same(exactFixture.Root, exactFixture.Range.EndContainer);
        Assert.Equal(0, exactFixture.Range.EndOffset);
    }

    [Fact]
    public void BoundarySetterPreflightsRegistrationAndDoesNotPartiallyCollapse()
    {
        var baseline = BoundaryFixture();
        var used = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, used, Cancellation))
        {
            baseline.Range.SetStart(baseline.Text, 1);
        }

        Assert.True(used.Used > 0);
        for (var limit = 0; limit < used.Used; limit++)
        {
            var fixture = BoundaryFixture();
            var before = Snapshot(fixture);
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(100_000, work, Cancellation))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.SetStart(fixture.Text, 1));
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal(before, Snapshot(fixture));
        }

        var exactFixture = BoundaryFixture();
        var exact = new DomNodeIterator.TraversalWork(used.Used);
        using (DomNodeIterator.BeginMutationPreflight(used.Used, exact, Cancellation))
        {
            exactFixture.Range.SetStart(exactFixture.Text, 1);
        }
        Assert.Equal(used.Used, exact.Used);
        Assert.Same(exactFixture.Text, exactFixture.Range.StartContainer);
        Assert.Equal(1, exactFixture.Range.StartOffset);
    }

    [Fact]
    public void LiveRangeAndIteratorRepairsConsumeOneSharedMutationBudget()
    {
        var measured = SharedFixture();
        var used = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, used, Cancellation))
        {
            measured.Root.RemoveChild(measured.Child);
        }

        var failed = SharedFixture();
        var sharedLimit = new DomNodeIterator.TraversalWork(used.Used - 1);
        var before = Snapshot(failed);
        using (DomNodeIterator.BeginMutationPreflight(100_000, sharedLimit, Cancellation))
        {
            Assert.Throws<InvalidOperationException>(() => { failed.Root.RemoveChild(failed.Child); });
        }
        Assert.Equal(used.Used - 1, sharedLimit.Used);
        Assert.Equal(before, Snapshot(failed));

        var exactFixture = SharedFixture();
        var exact = new DomNodeIterator.TraversalWork(used.Used);
        using (DomNodeIterator.BeginMutationPreflight(100_000, exact, Cancellation))
        {
            exactFixture.Root.RemoveChild(exactFixture.Child);
        }
        Assert.Equal(used.Used, exact.Used);
        Assert.Same(exactFixture.Root, exactFixture.Range.StartContainer);
        Assert.Same(exactFixture.Root, exactFixture.Iterator.ReferenceNode);
    }

    [Fact]
    public void CancellationDuringNormalizePreflightLeavesTreeDataAndRangeUnchanged()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("p");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("bc");
        parent.AppendChild(first);
        parent.AppendChild(second);
        var range = document.CreateRange();
        range.SetStart(second, 1);
        range.SetEnd(second, 2);
        using var source = new CancellationTokenSource();
        var work = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, work, source.Token))
        {
            Assert.Throws<OperationCanceledException>(() =>
                parent.Normalize(1000, 1000, _ => source.Cancel(), Cancellation));
        }

        Assert.Equal("a", first.Data);
        Assert.Equal("bc", second.Data);
        Assert.Equal(new DomNode[] { first, second }, parent.ChildNodes);
        Assert.Same(second, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(second, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
    }

    [Fact]
    public void RangeRegistryDoesNotRetainAbandonedRangesAndPrunesOnlyOnCommit()
    {
        var document = new DomDocument();
        var retained = document.CreateRange();
        var abandoned = AbandonRange(document);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(abandoned.TryGetTarget(out _));

        var registration = document.Ranges.First;
        Assert.NotNull(registration);
        var failedWork = new DomNodeIterator.TraversalWork(1);
        using (DomNodeIterator.BeginMutationPreflight(1, failedWork, Cancellation))
        {
            Assert.Throws<InvalidOperationException>(() => { document.CreateRange(); });
        }
        Assert.Same(registration, document.Ranges.First);
        Assert.Equal(1, failedWork.Used);
        using (DomNodeIterator.BeginMutationPreflight(100_000, new(100_000), Cancellation))
        {
            var created = document.CreateRange();
            Assert.NotNull(document.Ranges.First);
            Assert.True(document.Ranges.First!.Target.TryGetTarget(out var registered));
            Assert.Same(created, registered);
        }
        Assert.NotSame(registration, document.Ranges.First);
        GC.KeepAlive(retained);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DomRange> AbandonRange(DomDocument document)
        => new(document.CreateRange());

    private static (DomElement Root, DomElement Child, DomRange Range) RemovalFixture()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("xy");
        document.AppendChild(root);
        root.AppendChild(child);
        child.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 2);
        return (root, child, range);
    }

    private static (DomRange Range, DomText Text) BoundaryFixture()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("abc");
        var range = document.CreateRange();
        range.SetStart(document, 0);
        range.SetEnd(document, 0);
        return (range, text);
    }

    private static (DomElement Root, DomElement Child, DomRange Range, DomNodeIterator Iterator) SharedFixture()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("xy");
        document.AppendChild(root);
        root.AppendChild(child);
        child.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 2);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());
        return (root, child, range, iterator);
    }

    private static string Snapshot((DomElement Root, DomElement Child, DomRange Range) fixture)
        => $"{ReferenceEquals(fixture.Child.ParentNode, fixture.Root)}|{fixture.Root.ChildNodes.Count}|"
            + $"{ReferenceEquals(fixture.Range.StartContainer, fixture.Child.ChildNodes[0])}|{fixture.Range.StartOffset}|"
            + $"{ReferenceEquals(fixture.Range.EndContainer, fixture.Child.ChildNodes[0])}|{fixture.Range.EndOffset}";

    private static string Snapshot((DomRange Range, DomText Text) fixture)
        => $"{ReferenceEquals(fixture.Range.StartContainer, fixture.Text)}|{fixture.Range.StartOffset}|"
            + $"{ReferenceEquals(fixture.Range.EndContainer, fixture.Text)}|{fixture.Range.EndOffset}";

    private static string Snapshot((DomElement Root, DomElement Child, DomRange Range, DomNodeIterator Iterator) fixture)
        => $"{ReferenceEquals(fixture.Child.ParentNode, fixture.Root)}|{fixture.Root.ChildNodes.Count}|"
            + $"{ReferenceEquals(fixture.Range.StartContainer, fixture.Child.FirstChild)}|{fixture.Range.StartOffset}|"
            + $"{ReferenceEquals(fixture.Range.EndContainer, fixture.Child.FirstChild)}|{fixture.Range.EndOffset}|"
            + $"{ReferenceEquals(fixture.Iterator.ReferenceNode, fixture.Child)}|{fixture.Iterator.PointerBeforeReferenceNode}";

}
