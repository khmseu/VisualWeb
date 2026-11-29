using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class NodeIteratorTests
{
    [Fact]
    public void FactoryStartsBeforeRootAndPreservesNativeConfiguration()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        Func<DomNode, DomFilterResult> filter = _ => DomFilterResult.Accept;

        var iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement, filter);

        Assert.Same(root, iterator.Root);
        Assert.Same(root, iterator.ReferenceNode);
        Assert.True(iterator.PointerBeforeReferenceNode);
        Assert.Equal(DomNodeFilter.ShowElement, iterator.WhatToShow);
        Assert.Same(filter, iterator.Filter);
    }

    [Fact]
    public void ShowMasksCoverSupportedNativeNodeTypesAndDetachIsANoop()
    {
        var document = new DomDocument();
        var comment = document.CreateComment("comment");
        var instruction = document.CreateProcessingInstruction("target", "data");
        var doctype = document.CreateDocumentType("html");
        var element = document.CreateElement("html");
        var text = document.CreateTextNode("text");
        document.AppendChild(comment);
        document.AppendChild(instruction);
        document.AppendChild(doctype);
        document.AppendChild(element);
        element.AppendChild(text);
        var iterator = document.CreateNodeIterator(document, DomNodeFilter.ShowDocument
            | DomNodeFilter.ShowComment | DomNodeFilter.ShowProcessingInstruction
            | DomNodeFilter.ShowDocumentType | DomNodeFilter.ShowElement | DomNodeFilter.ShowText);

        foreach (var expected in new DomNode[] { document, comment, instruction, doctype, element, text })
        {
            Assert.Same(expected, iterator.NextNode());
        }

        iterator.Detach();
        Assert.Null(iterator.NextNode());
        Assert.Throws<ArgumentNullException>(() => document.CreateNodeIterator(null!));

        var fragment = document.CreateDocumentFragment();
        var fragmentChild = document.CreateElement("child");
        fragment.AppendChild(fragmentChild);
        var fragmentIterator = document.CreateNodeIterator(fragment);
        Assert.Same(fragment, fragmentIterator.NextNode());
        Assert.Same(fragmentChild, fragmentIterator.NextNode());
        var fragmentMask = document.CreateNodeIterator(fragment, DomNodeFilter.ShowDocumentFragment);
        Assert.Same(fragment, fragmentMask.NextNode());
        Assert.Null(fragmentMask.NextNode());
    }

    [Fact]
    public void NextAndPreviousUseFilteredTreeOrderWithoutPruningRejectedSubtrees()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var rejected = document.CreateElement("rejected");
        var descendant = document.CreateElement("descendant");
        var skipped = document.CreateElement("skipped");
        var tail = document.CreateElement("tail");
        root.AppendChild(rejected);
        rejected.AppendChild(descendant);
        root.AppendChild(skipped);
        root.AppendChild(tail);
        var calls = new List<DomNode>();
        var iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement, node =>
        {
            calls.Add(node);
            return node == rejected ? DomFilterResult.Reject
                : node == skipped ? DomFilterResult.Skip
                : DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(descendant, iterator.NextNode());
        Assert.Same(tail, iterator.NextNode());
        Assert.Null(iterator.NextNode());
        Assert.Same(tail, iterator.PreviousNode());
        Assert.Same(descendant, iterator.PreviousNode());
        Assert.Same(root, iterator.PreviousNode());
        Assert.Null(iterator.PreviousNode());
        Assert.Equal(new DomNode[]
            { root, rejected, descendant, skipped, tail, tail, skipped, descendant, rejected, root }, calls);
    }

    [Fact]
    public void WhatToShowSkipsCallbackAndStillTraversesChildren()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("ignored");
        var child = document.CreateElement("child");
        root.AppendChild(text);
        root.AppendChild(child);
        var calls = new List<DomNode>();
        var iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement, node =>
        {
            calls.Add(node);
            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());
        Assert.Equal(new DomNode[] { root, child }, calls);
    }

    [Fact]
    public void FilterReentrancyAndExceptionsPreserveReferenceAndClearCandidate()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        DomNodeIterator? iterator = null;
        var fail = true;
        iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement, _ =>
        {
            if (fail)
            {
                Assert.Throws<DomException>(() => iterator!.NextNode());
                throw new TestFilterException();
            }

            return DomFilterResult.Accept;
        });

        Assert.Throws<TestFilterException>(() => iterator.NextNode());
        Assert.Same(root, iterator.ReferenceNode);
        Assert.True(iterator.PointerBeforeReferenceNode);
        fail = false;
        Assert.Same(root, iterator.NextNode());
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaughtNestedFilterReentrancyPreservesOuterCandidate(bool next)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        DomNodeIterator? iterator = null;
        var reenter = false;
        iterator = document.CreateNodeIterator(root, filter: _ =>
        {
            if (reenter)
            {
                var exception = Assert.Throws<DomException>(() =>
                {
                    if (next) { iterator!.NextNode(); }
                    else { iterator!.PreviousNode(); }
                });
                Assert.Equal(DomError.InvalidState, exception.Error);
            }

            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        reenter = true;
        Assert.Same(child, iterator.NextNode());
        Assert.Same(child, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        reenter = false;
        Assert.Same(child, iterator.PreviousNode());
        Assert.True(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void NestedTraversalAtBoundaryReturnsNullWithoutCorruptingOuterCandidate()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        DomNodeIterator? iterator = null;
        iterator = document.CreateNodeIterator(root, filter: _ =>
        {
            Assert.Null(iterator!.PreviousNode());
            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void CaughtNestedReentrancyStillRepairsOuterCandidateOnRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var following = document.CreateElement("following");
        root.AppendChild(child);
        root.AppendChild(following);
        DomNodeIterator? iterator = null;
        iterator = document.CreateNodeIterator(root, filter: node =>
        {
            if (node == child)
            {
                Assert.Equal(DomError.InvalidState,
                    Assert.Throws<DomException>(() => iterator!.NextNode()).Error);
                root.RemoveChild(child);
            }

            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(following, iterator.NextNode());
    }

    [Theory]
    [InlineData(DomFilterResult.Skip)]
    [InlineData(DomFilterResult.Reject)]
    public void CaughtReentrancyCanContinuePastFilteredCandidate(DomFilterResult result)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var grandchild = document.CreateElement("grandchild");
        root.AppendChild(child);
        child.AppendChild(grandchild);
        DomNodeIterator? iterator = null;
        iterator = document.CreateNodeIterator(root, filter: node =>
        {
            if (node == child)
            {
                Assert.Equal(DomError.InvalidState,
                    Assert.Throws<DomException>(() => iterator!.NextNode()).Error);
                return result;
            }

            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(grandchild, iterator.NextNode());
        Assert.Same(grandchild, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void CaughtReentrancyPreservesPreviousTraversalCandidate()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        DomNodeIterator? iterator = null;
        var reenter = false;
        iterator = document.CreateNodeIterator(root, filter: _ =>
        {
            if (reenter)
            {
                Assert.Equal(DomError.InvalidState,
                    Assert.Throws<DomException>(() => iterator!.PreviousNode()).Error);
            }

            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());
        reenter = true;
        Assert.Same(child, iterator.PreviousNode());
        Assert.Same(child, iterator.ReferenceNode);
        Assert.True(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void NestedPrecommitTraversalRepairsBothActiveCandidates()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateElement("first");
        var second = document.CreateElement("second");
        root.AppendChild(first);
        root.AppendChild(second);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        var work = new DomNodeIterator.TraversalWork(100);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Same(first, iterator.Traverse("next", 100, work, cancellation, _ =>
        {
            Assert.Same(first, iterator.Traverse("next", 100, work, cancellation, _ => root.RemoveChild(first)));
        }));

        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(second, iterator.NextNode());
    }

    [Fact]
    public void RemovingReferencedSubtreeMovesAfterPointerToLastNodeBeforeSubtree()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = document.CreateElement("previous");
        var previousChild = document.CreateElement("previous-child");
        var removed = document.CreateElement("removed");
        var target = document.CreateElement("target");
        var following = document.CreateElement("following");
        root.AppendChild(previous);
        previous.AppendChild(previousChild);
        root.AppendChild(removed);
        removed.AppendChild(target);
        root.AppendChild(following);
        var iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement);
        foreach (var expected in new DomNode[] { root, previous, previousChild, removed, target })
        {
            Assert.Same(expected, iterator.NextNode());
        }

        root.RemoveChild(removed);

        Assert.Same(previousChild, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(following, iterator.NextNode());
    }

    [Fact]
    public void RemovingReferencedSubtreeMovesBeforePointerToNextNode()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var removed = document.CreateElement("removed");
        var child = document.CreateElement("child");
        var following = document.CreateElement("following");
        root.AppendChild(removed);
        removed.AppendChild(child);
        root.AppendChild(following);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(removed, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());
        Assert.Same(following, iterator.NextNode());
        Assert.Same(following, iterator.PreviousNode());
        Assert.Same(child, iterator.PreviousNode());

        root.RemoveChild(removed);

        Assert.Same(following, iterator.ReferenceNode);
        Assert.True(iterator.PointerBeforeReferenceNode);
        Assert.Same(following, iterator.NextNode());
    }

    [Fact]
    public void RemovingReferencedSubtreeWithoutFollowingNodeUsesPreviousTreeOrderPosition()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = document.CreateElement("previous");
        var removed = document.CreateElement("removed");
        var target = document.CreateElement("target");
        var following = document.CreateElement("following");
        root.AppendChild(previous);
        root.AppendChild(removed);
        removed.AppendChild(target);
        root.AppendChild(following);
        var iterator = document.CreateNodeIterator(root);
        foreach (var expected in new DomNode[] { root, previous, removed, target, following })
        {
            Assert.Same(expected, iterator.NextNode());
        }

        Assert.Same(following, iterator.PreviousNode());
        Assert.Same(target, iterator.PreviousNode());
        root.RemoveChild(following);
        root.RemoveChild(removed);

        Assert.Same(previous, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Null(iterator.NextNode());
    }

    [Fact]
    public void RemovingIteratorRootOrAnAncestorOfRootDoesNotRepairReferences()
    {
        var document = new DomDocument();
        var outside = document.CreateElement("outside");
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        outside.AppendChild(root);
        root.AppendChild(child);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());

        outside.RemoveChild(root);

        Assert.Same(root, iterator.ReferenceNode);
        Assert.Same(child, iterator.NextNode());
        Assert.Null(root.ParentNode);
    }

    [Fact]
    public void ReplaceAndMoveMutationsRepairReferencesBeforeReinsertion()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var before = document.CreateElement("before");
        var old = document.CreateElement("old");
        var oldChild = document.CreateElement("old-child");
        var after = document.CreateElement("after");
        var replacement = document.CreateElement("replacement");
        root.AppendChild(before);
        root.AppendChild(old);
        old.AppendChild(oldChild);
        root.AppendChild(after);
        var iterator = document.CreateNodeIterator(root);
        foreach (var expected in new DomNode[] { root, before, old, oldChild })
        {
            Assert.Same(expected, iterator.NextNode());
        }

        root.ReplaceChild(replacement, old);

        Assert.Same(before, iterator.ReferenceNode);
        Assert.Same(replacement, iterator.NextNode());

        var moving = document.CreateElement("moving");
        var end = document.CreateElement("end");
        root.AppendChild(moving);
        root.AppendChild(end);
        Assert.Same(after, iterator.NextNode());
        Assert.Same(after, iterator.PreviousNode());
        Assert.Same(after, iterator.NextNode());
        Assert.Same(moving, iterator.NextNode());

        root.AppendChild(moving);

        Assert.Same(after, iterator.ReferenceNode);
        Assert.Same(end, iterator.NextNode());
    }

    [Fact]
    public void ReplaceAllUsesPreRemovalRepairBeforeAddingFragmentChildren()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var old = document.CreateElement("old");
        var inserted = document.CreateElement("inserted");
        root.AppendChild(old);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(old, iterator.NextNode());
        var fragment = document.CreateDocumentFragment();
        fragment.AppendChild(inserted);

        root.ReplaceAll(fragment);

        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(inserted, iterator.NextNode());
        Assert.Empty(fragment.ChildNodes);
    }

    [Fact]
    public void NormalizeRepairsIteratorReferenceForDirectTextRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("one");
        var merged = document.CreateTextNode("two");
        var comment = document.CreateComment("end");
        root.AppendChild(first);
        root.AppendChild(merged);
        root.AppendChild(comment);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(first, iterator.NextNode());
        Assert.Same(merged, iterator.NextNode());

        root.Normalize(TestContext.Current.CancellationToken);

        Assert.Same(first, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Equal("onetwo", first.Data);
        Assert.Null(merged.ParentNode);
        Assert.Same(comment, iterator.NextNode());
    }

    [Fact]
    public void NormalizeRepairsIteratorAcrossMultipleDirectRemovals()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var firstEmpty = document.CreateTextNode("");
        var secondEmpty = document.CreateTextNode("");
        var kept = document.CreateTextNode("kept");
        var finalEmpty = document.CreateTextNode("");
        root.AppendChild(firstEmpty);
        root.AppendChild(secondEmpty);
        root.AppendChild(kept);
        root.AppendChild(finalEmpty);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(firstEmpty, iterator.NextNode());
        Assert.Same(secondEmpty, iterator.NextNode());

        root.Normalize(TestContext.Current.CancellationToken);

        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(kept, iterator.NextNode());
        Assert.Null(firstEmpty.ParentNode);
        Assert.Null(secondEmpty.ParentNode);
        Assert.Null(finalEmpty.ParentNode);
    }

    [Fact]
    public void AdoptedIteratorRootTracksRemovalInItsNewNodeDocument()
    {
        var originalDocument = new DomDocument();
        var destination = new DomDocument();
        var root = originalDocument.CreateElement("root");
        var child = originalDocument.CreateElement("child");
        root.AppendChild(child);
        var iterator = originalDocument.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(child, iterator.NextNode());

        destination.AdoptNode(root);
        root.RemoveChild(child);

        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Null(iterator.NextNode());
    }

    [Fact]
    public void FilterCanRemoveCandidateAndCandidatePointerIsRepaired()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var candidate = document.CreateElement("candidate");
        var following = document.CreateElement("following");
        root.AppendChild(candidate);
        root.AppendChild(following);
        var iterator = document.CreateNodeIterator(root, DomNodeFilter.ShowElement, node =>
        {
            if (node == candidate)
            {
                root.RemoveChild(candidate);
            }

            return DomFilterResult.Accept;
        });

        Assert.Same(root, iterator.NextNode());
        Assert.Same(candidate, iterator.NextNode());
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(following, iterator.NextNode());
    }

    [Fact]
    public void ExactWorkBudgetAndCancellationDoNotPublishCandidate()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        root.AppendChild(document.CreateElement("child"));
        var iterator = document.CreateNodeIterator(root);
        var work = new DomNodeIterator.TraversalWork(4);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Throws<ArgumentOutOfRangeException>(() => new DomNodeIterator.TraversalWork(-1));
        Assert.Same(root, iterator.Traverse("next", 1, work, cancellation));
        Assert.Equal(1, work.Used);
        Assert.Throws<InvalidOperationException>(() => { iterator.Traverse("next", 1, work, cancellation); });
        Assert.Equal(2, work.Used);
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Same(root.ChildNodes[0], iterator.Traverse("next", 2, work, cancellation));
        Assert.Equal(4, work.Used);

        var cancelled = document.CreateNodeIterator(root);
        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            cancelled.Traverse("next", 10, new DomNodeIterator.TraversalWork(10), source.Token, _ => source.Cancel()));
        Assert.Same(root, cancelled.ReferenceNode);
        Assert.True(cancelled.PointerBeforeReferenceNode);
    }

    private sealed class TestFilterException : Exception;
}
