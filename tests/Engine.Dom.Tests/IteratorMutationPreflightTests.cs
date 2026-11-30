using System.Runtime.CompilerServices;
using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class IteratorMutationPreflightTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void RegistrationHasExactSharedWorkAndDoesNotPruneOnFailure()
    {
        var document = new DomDocument();
        var first = document.CreateNodeIterator(document);
        var work = new DomNodeIterator.TraversalWork(2);
        using (DomNodeIterator.BeginMutationPreflight(2, work, Cancellation))
        {
            Assert.Throws<InvalidOperationException>(() => document.CreateNodeIterator(document));
        }
        Assert.Equal(2, work.Used);
        Assert.Same(document, first.NextNode());
        var exact = new DomNodeIterator.TraversalWork(7);
        using (DomNodeIterator.BeginMutationPreflight(7, exact, Cancellation))
        {
            Assert.NotNull(document.CreateNodeIterator(document));
        }
        Assert.Equal(7, exact.Used);
    }

    [Fact]
    public void CollectedRegistrationsAreChargedAndPrunedOnlyOnSuccessfulCommit()
    {
        var document = new DomDocument();
        var abandoned = AbandonIterator(document);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.False(abandoned.TryGetTarget(out _));
        var registration = document.NodeIterators.first;
        Assert.NotNull(registration);
        // Head + dead entry + new reference + publication = four units.
        using (DomNodeIterator.BeginMutationPreflight(3, new(3), Cancellation))
        {
            Assert.Throws<InvalidOperationException>(() => document.CreateNodeIterator(document));
        }
        Assert.Same(registration, document.NodeIterators.first);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (DomNodeIterator.BeginMutationPreflight(4, new(4), canceled.Token))
        {
            Assert.Throws<OperationCanceledException>(() => document.CreateNodeIterator(document));
        }
        Assert.Same(registration, document.NodeIterators.first);
        var exact = new DomNodeIterator.TraversalWork(4);
        using (DomNodeIterator.BeginMutationPreflight(4, exact, Cancellation))
        {
            var iterator = document.CreateNodeIterator(document);
            Assert.True(document.NodeIterators.first!.Target.TryGetTarget(out var retained));
            Assert.Same(iterator, retained);
        }
        Assert.Equal(4, exact.Used);
        Assert.Null(document.NodeIterators.first!.Next);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<DomNodeIterator> AbandonIterator(DomDocument document)
        => new(document.CreateNodeIterator(document));

    [Theory]
    [InlineData("remove")]
    [InlineData("remove-self")]
    [InlineData("replace")]
    [InlineData("move")]
    [InlineData("adopt")]
    [InlineData("fragment")]
    [InlineData("replace-all")]
    [InlineData("text")]
    [InlineData("normalize")]
    [InlineData("split")]
    [InlineData("title")]
    [InlineData("template-adopt")]
    public void EveryWorkFailurePrecedesAllTreeDataOwnershipAndCursorWrites(string operation)
    {
        var baseline = Fixture(operation);
        var used = new DomNodeIterator.TraversalWork(100000);
        using (DomNodeIterator.BeginMutationPreflight(100000, used, Cancellation))
        {
            baseline.Mutate();
        }
        Assert.True(used.Used > 0);

        // Exercise every possible work failure, including failures after several
        // simulated removals, text updates, and registry transfers.
        for (var limit = 0; limit < used.Used; limit++)
        {
            var fixture = Fixture(operation);
            var before = fixture.Snapshot();
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(100000, work, Cancellation))
            {
                Assert.Throws<InvalidOperationException>(fixture.Mutate);
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal(before, fixture.Snapshot());
        }

        var exactFixture = Fixture(operation);
        var exact = new DomNodeIterator.TraversalWork(used.Used);
        using (DomNodeIterator.BeginMutationPreflight(used.Used, exact, Cancellation))
        {
            exactFixture.Mutate();
        }
        Assert.Equal(used.Used, exact.Used);
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("adopt")]
    [InlineData("replace-all")]
    [InlineData("normalize")]
    [InlineData("title")]
    [InlineData("template-adopt")]
    public void PreCanceledOperationsLeaveAllObservableStateUnchanged(string operation)
    {
        var fixture = Fixture(operation);
        var before = fixture.Snapshot();
        using var source = new CancellationTokenSource();
        source.Cancel();
        var work = new DomNodeIterator.TraversalWork(100000);
        using (DomNodeIterator.BeginMutationPreflight(100000, work, source.Token))
        {
            Assert.Throws<OperationCanceledException>(fixture.Mutate);
        }
        Assert.Equal(0, work.Used);
        Assert.Equal(before, fixture.Snapshot());
    }

    [Fact]
    public void CancellationDuringNormalizationPreflightDoesNotWriteDataOrRepairPointers()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var a = document.CreateTextNode("a");
        var b = document.CreateTextNode("b");
        root.AppendChild(a); root.AppendChild(b);
        var iterator = document.CreateNodeIterator(root);
        iterator.NextNode(); iterator.NextNode(); iterator.NextNode();
        using var source = new CancellationTokenSource();
        using (DomNodeIterator.BeginMutationPreflight(1000, new(1000), source.Token))
        {
            Assert.Throws<OperationCanceledException>(() =>
                root.Normalize(1000, 1000, _ => source.Cancel(), Cancellation));
        }
        Assert.Equal("a", a.Data);
        Assert.Equal("b", b.Data);
        Assert.Equal(new DomNode[] { a, b }, root.ChildNodes);
        Assert.Same(b, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void PerOperationAndSharedBudgetsAreIndependentAndScopeDisposalRestoresNativeBehavior()
    {
        var document = new DomDocument();
        var work = new DomNodeIterator.TraversalWork(6);
        using (DomNodeIterator.BeginMutationPreflight(3, work, Cancellation))
        {
            document.CreateNodeIterator(document);
            Assert.Throws<InvalidOperationException>(() => document.CreateNodeIterator(document));
        }
        Assert.Equal(6, work.Used);
        Assert.NotNull(document.CreateNodeIterator(document));
    }

    [Fact]
    public void ValidatorSeesProspectiveReferenceAndPointerAfterFilterRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var previous = document.CreateElement("previous");
        var leaf = document.CreateElement("leaf");
        var removed = document.CreateElement("removed");
        root.AppendChild(previous); previous.AppendChild(leaf); root.AppendChild(removed);
        var iterator = document.CreateNodeIterator(root, filter: node =>
        {
            if (node == removed) { root.RemoveChild(removed); }
            return node == root || node == removed ? DomFilterResult.Accept : DomFilterResult.Skip;
        });
        iterator.NextNode();
        DomNode? validatedResult = null, validatedReference = null;
        bool? validatedPointer = null;
        var result = iterator.Traverse("next", 1000, new(1000), Cancellation, (node, reference, pointer) =>
        {
            validatedResult = node; validatedReference = reference; validatedPointer = pointer;
        });
        Assert.Same(removed, result);
        Assert.Same(removed, validatedResult);
        Assert.Same(leaf, validatedReference);
        Assert.False(validatedPointer);
        Assert.Same(leaf, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void ProspectiveValidationFailureDoesNotPublishCandidate()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var iterator = document.CreateNodeIterator(root);
        iterator.NextNode();
        Assert.Throws<InvalidOperationException>(() =>
            iterator.Traverse("next", 100, new(100), Cancellation, (_, reference, pointer) =>
            {
                Assert.Same(child, reference);
                Assert.False(pointer);
                throw new InvalidOperationException("Rejected prospective cursor.");
            }));
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void PreviousValidationSeesFollowingBeforePointerAfterCandidateRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var removed = document.CreateElement("removed");
        var following = document.CreateElement("following");
        root.AppendChild(removed); root.AppendChild(following);
        var remove = false;
        var iterator = document.CreateNodeIterator(root, filter: node =>
        {
            if (remove && node == removed) { root.RemoveChild(removed); }
            return DomFilterResult.Accept;
        });
        iterator.NextNode(); iterator.NextNode(); iterator.NextNode(); iterator.PreviousNode();
        remove = true;
        Assert.Same(removed, iterator.Traverse("previous", 1000, new(1000), Cancellation, (result, reference, pointer) =>
        {
            Assert.Same(removed, result);
            Assert.Same(following, reference);
            Assert.True(pointer);
        }));
        Assert.Same(following, iterator.ReferenceNode);
        Assert.True(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void MutatingProspectiveCursorInsideValidatorCannotPublishUnvalidatedPosition()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        var iterator = document.CreateNodeIterator(root);
        iterator.NextNode();
        Assert.Equal(DomError.InvalidState, Assert.Throws<DomException>(() =>
            iterator.Traverse("next", 100, new(100), Cancellation, (_, _, _) => root.RemoveChild(child))).Error);
        Assert.Same(root, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void RepairFailuresInsideFilterLeaveBothLiveAndActiveCandidatePointersIntact()
    {
        var baseline = Create();
        var used = new DomNodeIterator.TraversalWork(1000);
        using (DomNodeIterator.BeginMutationPreflight(1000, used, Cancellation))
        {
            Assert.Same(baseline.Child, baseline.Iterator.NextNode());
        }
        for (var limit = 0; limit < used.Used; limit++)
        {
            var fixture = Create();
            using (DomNodeIterator.BeginMutationPreflight(1000, new(limit), Cancellation))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Iterator.NextNode());
            }
            Assert.Same(fixture.Root, fixture.Child.ParentNode);
            Assert.Same(fixture.Root, fixture.Iterator.ReferenceNode);
            Assert.False(fixture.Iterator.PointerBeforeReferenceNode);
            // A retry repairs the active candidate and returns the removed
            // node, but publishes the repaired root/after-pointer.
            Assert.Same(fixture.Child, fixture.Iterator.NextNode());
            Assert.Same(fixture.Root, fixture.Iterator.ReferenceNode);
            Assert.False(fixture.Iterator.PointerBeforeReferenceNode);
        }

        static (DomElement Root, DomElement Child, DomNodeIterator Iterator) Create()
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var child = document.CreateElement("child");
            root.AppendChild(child);
            var iterator = document.CreateNodeIterator(root, filter: node =>
            {
                if (node == child) { root.RemoveChild(child); }
                return DomFilterResult.Accept;
            });
            iterator.NextNode();
            return (root, child, iterator);
        }
    }

    [Fact]
    public void NestedScopesRestoreOuterBudgetAndRequireOwningThreadLifoDisposal()
    {
        var document = new DomDocument();
        var outer = DomNodeIterator.BeginMutationPreflight(0, new(0), Cancellation);
        var inner = DomNodeIterator.BeginMutationPreflight(3, new(3), Cancellation);
        try
        {
            Assert.Throws<InvalidOperationException>(outer.Dispose);
            document.CreateNodeIterator(document);
        }
        finally { inner.Dispose(); }
        try { Assert.Throws<InvalidOperationException>(() => document.CreateNodeIterator(document)); }
        finally { outer.Dispose(); }
        document.CreateNodeIterator(document);
    }

    private sealed record MutationFixture(Action Mutate, Func<string> Snapshot);

    private static MutationFixture Fixture(string operation)
    {
        var document = new DomDocument();
        var foreign = new DomDocument();
        var root = document.CreateElement("html");
        var head = document.CreateElement("head");
        var parent = document.CreateElement("body");
        document.AppendChild(root); root.AppendChild(head); root.AppendChild(parent);
        var a = document.CreateTextNode("a");
        var b = document.CreateTextNode("b");
        var c = document.CreateTextNode("");
        parent.AppendChild(a); parent.AppendChild(b); parent.AppendChild(c);
        var destination = foreign.CreateElement("destination");
        foreign.AppendChild(destination);
        var fragment = foreign.CreateDocumentFragment();
        var inserted = foreign.CreateElement("inserted");
        fragment.AppendChild(inserted);
        var template = Assert.IsType<DomTemplateElement>(document.CreateElement("template"));
        template.Content.AppendChild(template.Content.OwnerDocument!.CreateTextNode("content"));
        var iterator = document.CreateNodeIterator(parent);
        iterator.NextNode(); iterator.NextNode(); iterator.NextNode();
        var beforeIterator = document.CreateNodeIterator(parent);
        beforeIterator.NextNode(); beforeIterator.NextNode(); beforeIterator.PreviousNode();
        var movedIterator = foreign.CreateNodeIterator(fragment);
        var templateIterator = document.CreateNodeIterator(template.Content);
        var nodes = new DomNode[] { document, foreign, root, head, parent, a, b, c, destination,
            fragment, inserted, template, template.Content, template.Content.FirstChild!,
            template.Content.OwnerDocument!, foreign.TemplateContentsOwnerDocument };
        var iterators = new[] { iterator, beforeIterator, movedIterator, templateIterator };
        Action mutate = operation switch
        {
            "remove" => () => parent.RemoveChild(b),
            "remove-self" => b.Remove,
            "replace" => () => parent.ReplaceChild(inserted, b),
            "move" => () => destination.AppendChild(b),
            "adopt" => () => foreign.AdoptNode(parent),
            "fragment" => () => parent.InsertBefore(fragment, b),
            "replace-all" => () => parent.ReplaceAll(fragment),
            "text" => () => parent.TextContent = "new",
            "normalize" => () => parent.Normalize(Cancellation),
            "split" => () => b.SplitText(0),
            "title" => () => document.Title = "new",
            "template-adopt" => () => foreign.AdoptNode(template),
            _ => throw new ArgumentException(operation)
        };
        string Snapshot() => string.Join("|", nodes.Select(node =>
            $"{Array.IndexOf(nodes, node.ParentNode)}:{Array.IndexOf(nodes, node.OwnerDocument)}:" +
            $"{string.Join(",", node.ChildNodes.Select(child => Array.IndexOf(nodes, child)))}:{(node as DomCharacterData)?.Data}"))
            + "|" + string.Join("|", iterators.Select(i => $"{Array.IndexOf(nodes, i.ReferenceNode)}:{i.PointerBeforeReferenceNode}"))
            + "|" + string.Join("|", nodes.OfType<DomDocument>().Select(RegistrySnapshot));
        string RegistrySnapshot(DomDocument owner)
        {
            var entries = new List<int>();
            for (var entry = owner.NodeIterators.first; entry is not null; entry = entry.Next)
            {
                entry.Target.TryGetTarget(out var target);
                entries.Add(Array.IndexOf(iterators, target));
            }
            return string.Join(",", entries);
        }
        return new(mutate, Snapshot);
    }
}
