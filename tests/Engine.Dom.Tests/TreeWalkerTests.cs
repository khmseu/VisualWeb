using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class TreeWalkerTests
{
    [Fact]
    public void SharedWorkCountsNullSuccessAndFailureAndPrecommitIsAtomic()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var walker = document.CreateTreeWalker(root);
        var work = new DomTreeWalker.TraversalWork(3);
        var cancellation = TestContext.Current.CancellationToken;
        Assert.Null(walker.Traverse("parent", 10, work, cancellation, _ => { }));
        Assert.Equal(0, work.Used);
        Assert.Same(child, walker.Traverse("first-child", 10, work, cancellation, _ => { }));
        Assert.Equal(2, work.Used);
        Assert.Null(walker.Traverse("first-child", 10, work, cancellation, _ => { }));
        Assert.Equal(3, work.Used);
        Assert.Throws<InvalidOperationException>(() => walker.Traverse("parent", 10, work, cancellation, _ => { }));
        Assert.Equal(3, work.Used);
        Assert.Same(child, walker.CurrentNode);
        var second = new DomTreeWalker.TraversalWork(10);
        Assert.Throws<InvalidOperationException>(() => walker.Traverse("parent", 10, second, cancellation,
            _ => throw new InvalidOperationException()));
        Assert.Equal(2, second.Used);
        Assert.Same(child, walker.CurrentNode);
        walker.CurrentNode = root;
        var partial = new DomTreeWalker.TraversalWork(10);
        Assert.Throws<InvalidOperationException>(() => walker.Traverse("first-child", 1, partial, cancellation, _ => { }));
        Assert.Equal(1, partial.Used);
        Assert.Same(root, walker.CurrentNode);
        Assert.Same(child, walker.Traverse("first-child", 2, partial, cancellation, _ => { }));
        Assert.Equal(3, partial.Used);
    }

    [Fact]
    public void SharedTraversalCancellationAfterPrecommitDoesNotPublish()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        root.AppendChild(document.CreateElement("child"));
        var walker = document.CreateTreeWalker(root);
        var work = new DomTreeWalker.TraversalWork(10);
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            walker.Traverse("first-child", 10, work, cancellation.Token, _ => cancellation.Cancel()));
        Assert.Equal(2, work.Used);
        Assert.Same(root, walker.CurrentNode);
    }

    [Fact]
    public void FactoryPreservesRootCurrentAndFilterIdentity()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        Func<DomNode, DomFilterResult> filter = _ => DomFilterResult.Accept;

        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, filter);

        Assert.Same(root, walker.Root);
        Assert.Same(root, walker.CurrentNode);
        Assert.Equal(DomNodeFilter.ShowElement, walker.WhatToShow);
        Assert.Same(filter, walker.Filter);
        var replacement = document.CreateElement("replacement");
        walker.CurrentNode = replacement;
        Assert.Same(replacement, walker.CurrentNode);
    }

    [Fact]
    public void WhatToShowSkipsNodesWithoutCallingFilterAndCanTraverseTheirChildren()
    {
        var (document, root, parent, firstChild, child) = Tree();
        parent.RemoveChild(firstChild);
        parent.InsertBefore(document.CreateTextNode("filtered-out"), parent.FirstChild);
        parent.AppendChild(child);
        var filtered = new List<DomNode>();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            filtered.Add(node);
            return node == parent ? DomFilterResult.Skip : DomFilterResult.Accept;
        });

        Assert.Same(child, walker.FirstChild());
        Assert.Equal(new DomNode[] { parent, child }, filtered);
    }

    [Fact]
    public void AllSevenNavigationMethodsFollowTreeWalkerFilterRules()
    {
        var (document, root, a, a1, b) = Tree();
        var a2 = document.CreateElement("a2");
        var b1 = document.CreateElement("b1");
        a.AppendChild(a1);
        a.AppendChild(a2);
        b.AppendChild(b1);
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement,
            node => node == a ? DomFilterResult.Skip : DomFilterResult.Accept);

        Assert.Same(a1, walker.FirstChild());
        Assert.Same(a2, walker.NextSibling());
        Assert.Same(a1, walker.PreviousSibling());
        walker.CurrentNode = root;
        Assert.Same(a1, walker.NextNode());
        walker.CurrentNode = b;
        Assert.Same(a2, walker.PreviousNode());
        walker.CurrentNode = root;
        Assert.Same(b, walker.LastChild());
        walker.CurrentNode = a1;
        Assert.Same(root, walker.ParentNode());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AcceptedAncestorStopsSiblingTraversalBeforeOuterSibling(bool next)
    {
        var (document, root, ancestor, current, _) = SiblingTree(next);
        var calls = new List<DomNode>();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            calls.Add(node);
            return DomFilterResult.Accept;
        });
        walker.CurrentNode = current;

        var result = next ? walker.NextSibling() : walker.PreviousSibling();

        Assert.Null(result);
        Assert.Same(current, walker.CurrentNode);
        Assert.Equal(new[] { ancestor }, calls);
    }

    [Theory]
    [InlineData(true, DomFilterResult.Skip, "trailing")]
    [InlineData(true, DomFilterResult.Reject, "trailing")]
    [InlineData(false, DomFilterResult.Skip, "leading")]
    [InlineData(false, DomFilterResult.Reject, "leading")]
    public void SkippedOrRejectedAncestorAllowsSiblingTraversalToContinue(
        bool next, DomFilterResult ancestorResult, string expectedName)
    {
        var (document, root, ancestor, current, outsideSibling) = SiblingTree(next);
        var calls = new List<DomNode>();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            calls.Add(node);
            return node == ancestor ? ancestorResult : DomFilterResult.Accept;
        });
        walker.CurrentNode = current;

        var result = next ? walker.NextSibling() : walker.PreviousSibling();

        Assert.Same(outsideSibling, result);
        Assert.Equal(expectedName, Assert.IsType<DomElement>(outsideSibling).LocalName);
        Assert.Equal(new[] { ancestor, outsideSibling }, calls);
    }

    [Fact]
    public void AncestorFilterReentrancyThrowsBeforeCurrentCanAdvance()
    {
        var (document, root, ancestor, current, _) = SiblingTree(next: true);
        var calls = new List<DomNode>();
        DomTreeWalker? walker = null;
        walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            calls.Add(node);
            if (node == ancestor)
            {
                walker!.NextNode();
            }

            return DomFilterResult.Accept;
        });
        walker.CurrentNode = current;

        Assert.Equal(DomError.InvalidState,
            Assert.Throws<DomException>(() => walker.NextSibling()).Error);
        Assert.Same(current, walker.CurrentNode);
        Assert.Equal(new[] { ancestor }, calls);
    }

    [Fact]
    public void RejectPrunesDescendantsWhileSkipAllowsThemAcrossNavigation()
    {
        var (document, root, a, hidden, visible) = Tree();
        var hiddenChild = document.CreateElement("hidden-child");
        var visibleChild = document.CreateElement("visible-child");
        hidden.AppendChild(hiddenChild);
        visible.AppendChild(visibleChild);
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement,
            node => node == a ? DomFilterResult.Skip
                : node == hidden ? DomFilterResult.Reject : DomFilterResult.Accept);

        Assert.Same(visible, walker.FirstChild());
        walker.CurrentNode = a;
        Assert.Same(visible, walker.NextNode());
        walker.CurrentNode = visible;
        Assert.Same(root, walker.PreviousNode());
    }

    [Fact]
    public void FailedTraversalLeavesCurrentUnchangedButCallbackMutationIsExplicit()
    {
        var (document, root, a, _, b) = Tree();
        DomTreeWalker? walker = null;
        walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            if (node == a)
            {
                walker!.CurrentNode = b;
                throw new TestFilterException();
            }
            return DomFilterResult.Accept;
        });
        walker.CurrentNode = root;

        Assert.Throws<TestFilterException>(() => walker.FirstChild());
        Assert.Same(b, walker.CurrentNode);
    }

    [Fact]
    public void FilterReentrancyThrowsInvalidStateWithoutChangingOuterCurrent()
    {
        var (document, root, a, _, _) = Tree();
        DomTreeWalker? walker = null;
        walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, _ =>
        {
            walker!.NextNode();
            return DomFilterResult.Accept;
        });

        Assert.Equal(DomError.InvalidState, Assert.Throws<DomException>(() => walker.FirstChild()).Error);
        Assert.Same(root, walker.CurrentNode);
    }

    [Fact]
    public void LiveTreeChangesMadeByFilterAreUsedByTheOngoingTraversal()
    {
        var (document, root, first, _, second) = Tree();
        var inserted = document.CreateElement("inserted");
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, node =>
        {
            if (node == first)
            {
                root.RemoveChild(second);
                first.InsertBefore(inserted, first.FirstChild);
                return DomFilterResult.Skip;
            }
            return DomFilterResult.Accept;
        });

        Assert.Same(inserted, walker.FirstChild());
        Assert.Null(second.ParentNode);
    }

    [Fact]
    public void DetachedAndOutOfRootCurrentNodesUseTheirLiveAncestorsAndSiblings()
    {
        var (document, root, a, a1, b) = Tree();
        var outside = document.CreateElement("outside");
        var outsideChild = document.CreateElement("outside-child");
        outside.AppendChild(outsideChild);
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement);
        walker.CurrentNode = outsideChild;

        Assert.Same(outside, walker.ParentNode());
        walker.CurrentNode = a1;
        root.RemoveChild(a);
        Assert.Null(walker.NextNode());
        Assert.Same(a, walker.ParentNode());
        walker.CurrentNode = b;
        Assert.Same(root, walker.ParentNode());
    }

    [Fact]
    public void LimitedAndCancelledTraversalDoNotPartiallyUpdateCurrent()
    {
        var (document, root, a, _, _) = Tree();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement);

        Assert.Throws<InvalidOperationException>(() => walker.FirstChild(0, TestContext.Current.CancellationToken));
        Assert.Same(root, walker.CurrentNode);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => walker.FirstChild(10, cancellation.Token));
        Assert.Same(root, walker.CurrentNode);
        Assert.Same(a, walker.FirstChild());
    }

    [Fact]
    public void CancellationAfterFilterCallbackDoesNotCommitCandidate()
    {
        var (document, root, _, _, _) = Tree();
        using var cancellation = new CancellationTokenSource();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement, _ =>
        {
            cancellation.Cancel();
            return DomFilterResult.Accept;
        });

        Assert.Throws<OperationCanceledException>(() =>
            walker.FirstChild(int.MaxValue, cancellation.Token));
        Assert.Same(root, walker.CurrentNode);
    }

    [Fact]
    public void WorkLimitAfterFilterCallbackDoesNotCommitSkippedCandidate()
    {
        var (document, root, _, _, _) = Tree();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement,
            _ => DomFilterResult.Skip);

        Assert.Throws<InvalidOperationException>(() =>
            walker.FirstChild(2, TestContext.Current.CancellationToken));
        Assert.Same(root, walker.CurrentNode);
    }

    [Fact]
    public void SiblingSearchesAndAncestorScansAreIncludedInWorkLimit()
    {
        var (document, root, a, _, b) = Tree();
        var walker = document.CreateTreeWalker(root, DomNodeFilter.ShowElement);
        walker.CurrentNode = b;

        Assert.Throws<InvalidOperationException>(() => walker.PreviousSibling(1, TestContext.Current.CancellationToken));
        Assert.Same(b, walker.CurrentNode);
        Assert.Throws<InvalidOperationException>(() => walker.ParentNode(1, TestContext.Current.CancellationToken));
        Assert.Same(b, walker.CurrentNode);
        Assert.Same(a, walker.PreviousSibling());
    }

    [Fact]
    public void WorkLimitAcceptsExactChildAndSiblingCosts()
    {
        var (document, root, first, _, second) = Tree();
        var walker = document.CreateTreeWalker(root);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Throws<InvalidOperationException>(() => walker.FirstChild(1, cancellation));
        Assert.Same(root, walker.CurrentNode);
        Assert.Same(first, walker.FirstChild(2, cancellation));

        walker.CurrentNode = second;
        Assert.Throws<InvalidOperationException>(() => walker.PreviousSibling(3, cancellation));
        Assert.Same(second, walker.CurrentNode);
        Assert.Same(first, walker.PreviousSibling(4, cancellation));
    }

    private static (DomDocument Document, DomElement Root, DomElement First, DomElement FirstChild, DomElement Second) Tree()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateElement("first");
        var firstChild = document.CreateElement("first-child");
        var second = document.CreateElement("second");
        root.AppendChild(first);
        first.AppendChild(firstChild);
        root.AppendChild(second);
        return (document, root, first, firstChild, second);
    }

    private static (DomDocument Document, DomElement Root, DomElement Ancestor, DomElement Current, DomElement OutsideSibling)
        SiblingTree(bool next)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var leading = document.CreateElement("leading");
        var ancestor = document.CreateElement("ancestor");
        var current = document.CreateElement("current");
        var trailing = document.CreateElement("trailing");
        ancestor.AppendChild(current);
        root.AppendChild(leading);
        root.AppendChild(ancestor);
        root.AppendChild(trailing);
        return (document, root, ancestor, current, next ? trailing : leading);
    }

    private sealed class TestFilterException : Exception;
}
