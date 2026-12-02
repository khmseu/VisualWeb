using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class RangeTests
{
    [Fact]
    public void StaticRangeKeepsItsBoundariesWhileValidityTracksMutations()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        root.AppendChild(text);
        document.AppendChild(root);
        var snapshot = new DomStaticRange(text, 1, text, 3);
        var live = document.CreateRange();
        live.SetStart(text, 1);
        live.SetEnd(text, 3);

        Assert.True(snapshot.IsValid(TestContext.Current.CancellationToken));
        text.ReplaceData(0, 2, "");
        Assert.Same(text, snapshot.StartContainer);
        Assert.Same(text, snapshot.EndContainer);
        Assert.Equal(1u, snapshot.StartOffset);
        Assert.Equal(3u, snapshot.EndOffset);
        Assert.False(snapshot.Collapsed);
        Assert.False(snapshot.IsValid(TestContext.Current.CancellationToken));
        Assert.Equal(0, live.StartOffset);
        Assert.Equal(1, live.EndOffset);
        text.Data = "abcd";
        Assert.True(snapshot.IsValid(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void StaticRangeAcceptsUnorderedDisconnectedAndOutOfBoundsPoints()
    {
        var document = new DomDocument();
        var first = document.CreateTextNode("abc");
        var second = new DomDocument().CreateTextNode("xyz");
        var detached = new DomStaticRange(first, uint.MaxValue, second, 0);
        Assert.False(detached.IsValid(TestContext.Current.CancellationToken));
        Assert.Equal(uint.MaxValue, detached.StartOffset);
        Assert.Same(second, detached.EndContainer);

        var reversed = new DomStaticRange(first, 3, first, 1);
        Assert.False(reversed.IsValid(TestContext.Current.CancellationToken));
        var collapsed = new DomStaticRange(first, uint.MaxValue, first, uint.MaxValue);
        Assert.True(collapsed.Collapsed);
        Assert.False(collapsed.IsValid(TestContext.Current.CancellationToken));

        var root = document.CreateElement("root");
        root.AppendChild(first);
        root.AppendChild(second);
        Assert.False(detached.IsValid(TestContext.Current.CancellationToken));
        var ordered = new DomStaticRange(first, 3, second, 0);
        Assert.True(ordered.IsValid(TestContext.Current.CancellationToken));
        root.RemoveChild(second);
        Assert.False(ordered.IsValid(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void StaticRangeRejectsDoctypeEndpointsAndHonorsValidityCancellation()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        Assert.Equal(DomError.InvalidNodeType, Assert.Throws<DomException>(
            () => new DomStaticRange(doctype, 0, document, 0)).Error);
        Assert.Equal(DomError.InvalidNodeType, Assert.Throws<DomException>(
            () => new DomStaticRange(document, 0, doctype, 0)).Error);
        Assert.Throws<ArgumentNullException>(() => new DomStaticRange(null!, 0, document, 0));
        Assert.Throws<ArgumentNullException>(() => new DomStaticRange(document, 0, null!, 0));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var range = new DomStaticRange(document, 0, document, 0);
        Assert.True(range.Collapsed);
        Assert.Throws<OperationCanceledException>(() => range.IsValid(canceled.Token));
    }

    [Fact]
    public void StaticRangeValidityHonorsExactSharedWorkLimit()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("b");
        root.AppendChild(first);
        root.AppendChild(second);
        var range = new DomStaticRange(first, 1, second, 0);
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            Assert.True(range.IsValid(TestContext.Current.CancellationToken));
        }
        Assert.True(measured.Used > 0);
        using (DomNodeIterator.BeginMutationPreflight(measured.Used - 1, new(measured.Used - 1), TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => range.IsValid(TestContext.Current.CancellationToken));
        }
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            Assert.True(range.IsValid(TestContext.Current.CancellationToken));
        }
        Assert.Same(first, range.StartContainer);
        Assert.Same(second, range.EndContainer);
    }

    [Fact]
    public void SurroundContentsWrapsPartialTextAndRepairsLiveRanges()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcdef");
        var wrapper = document.CreateElement("span");
        root.AppendChild(text);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 3);
        var other = document.CreateRange();
        other.SetStart(text, 5);
        other.SetEnd(text, 6);

        range.SurroundContents(wrapper, TestContext.Current.CancellationToken);

        Assert.Equal("a", text.Data);
        Assert.Equal("bc", wrapper.TextContent);
        Assert.Equal("def", root.LastChild!.TextContent);
        Assert.Equal([text, wrapper, root.LastChild], root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(2, range.EndOffset);
        Assert.Same(root.LastChild, other.StartContainer);
        Assert.Equal(2, other.StartOffset);
        Assert.Equal(3, other.EndOffset);
    }

    [Fact]
    public void SurroundContentsMovesExistingParentAndClearsItsChildren()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateElement("first");
        var selected = document.CreateElement("selected");
        var wrapper = document.CreateElement("wrapper");
        var old = document.CreateTextNode("old");
        wrapper.AppendChild(old);
        root.AppendChild(first);
        root.AppendChild(selected);
        root.AppendChild(wrapper);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SelectNode(selected);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(first, iterator.NextNode());
        Assert.Same(selected, iterator.NextNode());

        range.SurroundContents(wrapper, TestContext.Current.CancellationToken);

        Assert.Equal([first, wrapper], root.ChildNodes);
        Assert.Same(selected, wrapper.FirstChild);
        Assert.Null(old.ParentNode);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.Same(first, iterator.ReferenceNode);
    }

    [Fact]
    public void SurroundContentsRejectsPartialNonTextAndInvalidParentsWithoutMutation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("abc");
        var end = document.CreateTextNode("def");
        child.AppendChild(text);
        root.AppendChild(child);
        root.AppendChild(end);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(end, 1);
        var fragment = document.CreateDocumentFragment();
        Assert.Equal(DomError.InvalidState, Assert.Throws<DomException>(
            () => range.SurroundContents(fragment, TestContext.Current.CancellationToken)).Error);
        range.SelectNodeContents(root);
        Assert.Equal(DomError.InvalidNodeType, Assert.Throws<DomException>(
            () => range.SurroundContents(fragment, TestContext.Current.CancellationToken)).Error);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.SurroundContents(document.CreateTextNode("parent"), TestContext.Current.CancellationToken)).Error);
        Assert.Equal([child, end], root.ChildNodes);
        Assert.Equal("abc", text.Data);
        Assert.Equal("def", end.Data);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(2, range.EndOffset);
    }

    [Fact]
    public void SurroundContentsCanceledBeforeCommitLeavesTreeAndRangeUnchanged()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcdef");
        var wrapper = document.CreateElement("wrapper");
        root.AppendChild(text);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 3);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => range.SurroundContents(wrapper, canceled.Token));
        Assert.Equal("abcdef", text.Data);
        Assert.Equal([text], root.ChildNodes);
        Assert.Empty(wrapper.ChildNodes);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(3, range.EndOffset);
    }

    [Fact]
    public void SurroundContentsSupportsCollapsedRangesAndSelectedWrapper()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        var wrapper = document.CreateElement("wrapper");
        wrapper.AppendChild(document.CreateTextNode("old"));
        root.AppendChild(text);
        root.AppendChild(wrapper);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.Collapse();
        var empty = document.CreateElement("empty");
        range.SurroundContents(empty, TestContext.Current.CancellationToken);
        Assert.Equal("a", text.Data);
        Assert.Equal("bc", root.ChildNodes[2].TextContent);
        Assert.Empty(empty.ChildNodes);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(2, range.EndOffset);

        range.SelectNode(wrapper);
        range.SurroundContents(wrapper, TestContext.Current.CancellationToken);
        Assert.Same(wrapper, root.LastChild);
        Assert.Empty(wrapper.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(3, range.StartOffset);
        Assert.Equal(4, range.EndOffset);
    }

    [Fact]
    public void SurroundContentsAdoptsForeignWrapperAndRejectsSelectedDoctype()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("root");
        var selected = document.CreateElement("selected");
        root.AppendChild(selected);
        document.AppendChild(doctype);
        document.AppendChild(root);
        var foreign = new DomDocument();
        var wrapper = foreign.CreateElement("wrapper");
        var old = foreign.CreateTextNode("old");
        wrapper.AppendChild(old);
        var range = document.CreateRange();
        range.SelectNode(doctype);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.SurroundContents(wrapper, TestContext.Current.CancellationToken)).Error);
        Assert.Same(foreign, wrapper.OwnerDocument);
        Assert.Same(old, wrapper.FirstChild);
        Assert.Equal([doctype, root], document.ChildNodes);

        range.SelectNode(selected);
        range.SurroundContents(wrapper, TestContext.Current.CancellationToken);
        Assert.Same(document, wrapper.OwnerDocument);
        Assert.Same(foreign, old.OwnerDocument);
        Assert.Null(old.ParentNode);
        Assert.Same(selected, wrapper.FirstChild);
        Assert.Same(wrapper, root.FirstChild);
    }

    [Fact]
    public void SurroundContentsPreflightsEveryWorkBoundaryAtomically()
    {
        var fixture = Create();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            fixture.Range.SurroundContents(fixture.Wrapper, TestContext.Current.CancellationToken);
        }
        Assert.True(measured.Used > 0);
        for (var limit = 0; limit < measured.Used; limit++)
        {
            fixture = Create();
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() =>
                    fixture.Range.SurroundContents(fixture.Wrapper, TestContext.Current.CancellationToken));
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal([fixture.Text], fixture.Root.ChildNodes);
            Assert.Equal("abcdef", fixture.Text.Data);
            Assert.Equal("old", fixture.Wrapper.TextContent);
            Assert.Null(fixture.Wrapper.ParentNode);
            Assert.Same(fixture.Text, fixture.Range.StartContainer);
            Assert.Equal(1, fixture.Range.StartOffset);
            Assert.Equal(3, fixture.Range.EndOffset);
            Assert.Same(fixture.Text, fixture.Other.StartContainer);
            Assert.Equal(5, fixture.Other.StartOffset);
        }
        fixture = Create();
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            fixture.Range.SurroundContents(fixture.Wrapper, TestContext.Current.CancellationToken);
        }
        Assert.Equal("bc", fixture.Wrapper.TextContent);

        static (DomElement Root, DomText Text, DomElement Wrapper, DomRange Range, DomRange Other) Create()
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var text = document.CreateTextNode("abcdef");
            var wrapper = document.CreateElement("wrapper");
            wrapper.AppendChild(document.CreateTextNode("old"));
            root.AppendChild(text);
            document.AppendChild(root);
            var range = document.CreateRange();
            range.SetStart(text, 1);
            range.SetEnd(text, 3);
            var other = document.CreateRange();
            other.SetStart(text, 5);
            return (root, text, wrapper, range, other);
        }
    }

    [Fact]
    public void MutationPlanComposesReplacementAndSplitAgainstProjectedText()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcdef");
        root.AppendChild(text);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(text, 3);
        range.SetEnd(text, 6);
        var plan = new DomNode.MutationPlan(TestContext.Current.CancellationToken);
        plan.ReplaceData(text, 1, 2, "");
        var suffix = plan.SplitTextNode(text, 2);

        Assert.Equal("abcdef", text.Data);
        Assert.Single(root.ChildNodes);
        Assert.Equal(3, range.StartOffset);
        plan.Commit();
        Assert.Equal("ad", text.Data);
        Assert.Equal("ef", suffix.Data);
        Assert.Equal([text, suffix], root.ChildNodes);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(suffix, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
    }

    [Fact]
    public void MutationPlanComposesRepeatedCharacterDataEdits()
    {
        var document = new DomDocument();
        var comment = document.CreateComment("abcdef");
        var text = document.CreateTextNode("abcdef");
        var plan = new DomNode.MutationPlan(TestContext.Current.CancellationToken);
        plan.ReplaceData(comment, 1, 2, "X");
        plan.ReplaceData(comment, 2, 2, "Y");
        plan.ReplaceData(text, 1, 2, "");
        var suffix = plan.SplitTextNode(text, 2);
        Assert.Equal("abcdef", comment.Data);
        Assert.Equal("abcdef", text.Data);
        plan.Commit();
        Assert.Equal("aXYf", comment.Data);
        Assert.Equal("ad", text.Data);
        Assert.Equal("ef", suffix.Data);
        Assert.Null(suffix.ParentNode);
    }

    [Fact]
    public void MutationPlanCancellationDoesNotPublishComposedTextEdits()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("abcdef");
        var root = document.CreateElement("root");
        root.AppendChild(text);
        using var canceled = new CancellationTokenSource();
        var plan = new DomNode.MutationPlan(canceled.Token);
        plan.ReplaceData(text, 1, 2, "");
        var suffix = plan.SplitTextNode(text, 2);
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => plan.Commit());
        Assert.Equal("abcdef", text.Data);
        Assert.Equal([text], root.ChildNodes);
        Assert.Null(suffix.ParentNode);
    }

    [Fact]
    public void ExtractContentsCommitGuardFailureDoesNotPublishProjectedChanges()
    {
        var fixture = DeletionFixture();
        DomDocumentFragment? result = null;
        Assert.Throws<InvalidOperationException>(() => fixture.Range.ExtractContents(null,
            (fragment, start, end) =>
            {
                result = fragment;
                Assert.Same(fixture.Root, start);
                Assert.Same(start, end);
                throw new InvalidOperationException("commit guard");
            }, TestContext.Current.CancellationToken));
        Assert.NotNull(result);
        Assert.Empty(result.ChildNodes);
        Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
        Assert.Equal("abc", fixture.Start.Data);
        Assert.Equal("xyz", fixture.End.Data);
        Assert.Same(fixture.Start, fixture.Range.StartContainer);
        Assert.Same(fixture.End, fixture.Range.EndContainer);
        Assert.Same(fixture.Removed, fixture.Other.StartContainer);
        Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
    }

    [Fact]
    public void ExtractContentsMovesContainedNodesAndRepairsLiveRangesAndIterators()
    {
        var fixture = DeletionFixture();
        fixture.Left.SetAttribute("a", "value");
        var fragment = fixture.Range.ExtractContents(TestContext.Current.CancellationToken);

        Assert.Equal(3, fragment.ChildNodes.Count);
        var left = Assert.IsType<DomElement>(fragment.FirstChild);
        var right = Assert.IsType<DomElement>(fragment.LastChild);
        Assert.NotSame(fixture.Left, left);
        Assert.Equal("value", left.GetAttribute("a"));
        Assert.Equal("bc", left.TextContent);
        Assert.Same(fixture.Removed, fragment.ChildNodes[1]);
        Assert.Equal("xy", right.TextContent);
        Assert.Equal([fixture.Left, fixture.Right], fixture.Root.ChildNodes);
        Assert.Equal("a", fixture.Start.Data);
        Assert.Equal("z", fixture.End.Data);
        Assert.Same(fixture.Root, fixture.Range.StartContainer);
        Assert.Equal(1, fixture.Range.StartOffset);
        Assert.True(fixture.Range.Collapsed);
        Assert.Same(fixture.Root, fixture.Other.StartContainer);
        Assert.Equal(1, fixture.Other.StartOffset);
        Assert.Same(fixture.Start, fixture.Iterator.ReferenceNode);
        Assert.Same(fragment, fixture.Removed.ParentNode);
    }

    [Fact]
    public void ExtractContentsHandlesCharacterDataCollapsedRangesAndDoctypes()
    {
        var document = new DomDocument();
        var comment = document.CreateComment("A\U0001F600B");
        var range = document.CreateRange();
        range.SetStart(comment, 1);
        range.SetEnd(comment, 2);
        var copy = Assert.IsType<DomComment>(range.ExtractContents(TestContext.Current.CancellationToken).FirstChild);
        Assert.Equal("\uD83D", copy.Data);
        Assert.Equal("A\uDE00B", comment.Data);
        Assert.Same(comment, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.True(range.Collapsed);
        Assert.Empty(range.ExtractContents(TestContext.Current.CancellationToken).ChildNodes);
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        document.AppendChild(doctype);
        document.AppendChild(root);
        range.SelectNode(doctype);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.ExtractContents(TestContext.Current.CancellationToken)).Error);
        Assert.Equal([doctype, root], document.ChildNodes);
        Assert.Same(document, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(1, range.EndOffset);
    }

    [Fact]
    public void ExtractContentsHandlesAncestorBoundariesAndMovesTemplatesIntact()
    {
        var document = new DomDocument();
        var root = document.CreateDocumentFragment();
        var template = Assert.IsType<DomTemplateElement>(document.CreateElement("template"));
        var content = template.Content.OwnerDocument!.CreateTextNode("inert");
        template.Content.AppendChild(content);
        var container = document.CreateElement("container");
        var text = document.CreateTextNode("abcd");
        container.AppendChild(text);
        root.AppendChild(template);
        root.AppendChild(container);
        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(text, 2);
        var fragment = range.ExtractContents(TestContext.Current.CancellationToken);
        Assert.Same(template, fragment.FirstChild);
        Assert.Same(content, template.Content.FirstChild);
        Assert.Equal("ab", fragment.LastChild!.TextContent);
        Assert.Equal("cd", text.Data);
        Assert.Equal([container], root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.True(range.Collapsed);

        var after = document.CreateElement("after");
        root.AppendChild(after);
        range.SetStart(text, 1);
        range.SetEnd(root, 2);
        var second = range.ExtractContents(TestContext.Current.CancellationToken);
        Assert.Equal("d", second.FirstChild!.TextContent);
        Assert.Same(after, second.LastChild);
        Assert.Equal("c", text.Data);
        Assert.Equal([container], root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.True(range.Collapsed);
    }

    [Fact]
    public void ExtractContentsPreservesSiblingOrderAndCopiesPartialInstruction()
    {
        var document = new DomDocument();
        var root = document.CreateDocumentFragment();
        var first = document.CreateTextNode("abc");
        var one = document.CreateElement("one");
        var two = document.CreateElement("two");
        var last = document.CreateProcessingInstruction("target", "xyz");
        root.AppendChild(first); root.AppendChild(one); root.AppendChild(two); root.AppendChild(last);
        var range = document.CreateRange();
        range.SetStart(first, 1);
        range.SetEnd(last, 2);
        var result = range.ExtractContents(TestContext.Current.CancellationToken);
        Assert.Equal(4, result.ChildNodes.Count);
        Assert.Equal("bc", Assert.IsType<DomText>(result.ChildNodes[0]).Data);
        Assert.Same(one, result.ChildNodes[1]);
        Assert.Same(two, result.ChildNodes[2]);
        var copied = Assert.IsType<DomProcessingInstruction>(result.ChildNodes[3]);
        Assert.Equal("target", copied.Target);
        Assert.Equal("xy", copied.Data);
        Assert.Equal("a", first.Data);
        Assert.Equal("z", last.Data);
        Assert.Equal([first, last], root.ChildNodes);
    }

    [Fact]
    public void ExtractContentsFailsAtomicallyAtEveryWorkBoundaryAndOnCancellation()
    {
        var fixture = DeletionFixture();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            fixture.Range.ExtractContents(TestContext.Current.CancellationToken);
        }
        Assert.True(measured.Used > 0);
        for (var limit = 0; limit < measured.Used; limit++)
        {
            fixture = DeletionFixture();
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.ExtractContents(TestContext.Current.CancellationToken));
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
            Assert.Equal("abc", fixture.Start.Data);
            Assert.Equal("xyz", fixture.End.Data);
            Assert.Same(fixture.Start, fixture.Range.StartContainer);
            Assert.Same(fixture.End, fixture.Range.EndContainer);
            Assert.Same(fixture.Removed, fixture.Other.StartContainer);
            Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
        }
        fixture = DeletionFixture();
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            Assert.Same(fixture.Removed, fixture.Range.ExtractContents(TestContext.Current.CancellationToken).ChildNodes[1]);
        }
        fixture = DeletionFixture();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => fixture.Range.ExtractContents(canceled.Token));
        Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
    }

    [Fact]
    public void CloneContentsCopiesPartialAncestorsAndFullyContainedSubtreesWithoutMutation()
    {
        var fixture = DeletionFixture();
        var result = fixture.Range.CloneContents(TestContext.Current.CancellationToken);

        Assert.Same(fixture.Root.OwnerDocument, result.OwnerDocument);
        Assert.Equal(3, result.ChildNodes.Count);
        var left = Assert.IsType<DomElement>(result.ChildNodes[0]);
        var middle = Assert.IsType<DomElement>(result.ChildNodes[1]);
        var right = Assert.IsType<DomElement>(result.ChildNodes[2]);
        Assert.NotSame(fixture.Left, left);
        Assert.Equal("bc", Assert.IsType<DomText>(left.FirstChild).Data);
        Assert.Equal("inside", Assert.IsType<DomText>(middle.FirstChild).Data);
        Assert.Equal("xy", Assert.IsType<DomText>(right.FirstChild).Data);
        Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
        Assert.Equal("abc", fixture.Start.Data);
        Assert.Equal("xyz", fixture.End.Data);
        Assert.Same(fixture.Start, fixture.Range.StartContainer);
        Assert.Same(fixture.End, fixture.Range.EndContainer);
        Assert.Same(fixture.Removed, fixture.Other.StartContainer);
        Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
    }

    [Fact]
    public void CloneContentsHandlesUtf16CharacterDataEmptyBoundariesAndDoctype()
    {
        var document = new DomDocument();
        var fragment = document.CreateDocumentFragment();
        var comment = document.CreateComment("A\U0001F600B");
        var instruction = document.CreateProcessingInstruction("target", "xyz");
        fragment.AppendChild(comment);
        fragment.AppendChild(instruction);
        var range = document.CreateRange();
        range.SetStart(comment, 1);
        range.SetEnd(comment, 2);
        var partial = Assert.IsType<DomComment>(range.CloneContents(TestContext.Current.CancellationToken).FirstChild);
        Assert.Equal("\uD83D", partial.Data);
        range.SetStart(comment, (uint)comment.Length);
        range.SetEnd(instruction, 0);
        var boundaries = range.CloneContents(TestContext.Current.CancellationToken);
        Assert.Equal("", Assert.IsType<DomComment>(boundaries.FirstChild).Data);
        var copiedInstruction = Assert.IsType<DomProcessingInstruction>(boundaries.LastChild);
        Assert.Equal("target", copiedInstruction.Target);
        Assert.Equal("", copiedInstruction.Data);
        range.Collapse();
        Assert.Empty(range.CloneContents(TestContext.Current.CancellationToken).ChildNodes);

        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        document.AppendChild(doctype);
        document.AppendChild(root);
        range.SelectNode(doctype);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.CloneContents(TestContext.Current.CancellationToken)).Error);
        Assert.Equal([doctype, root], document.ChildNodes);
        Assert.Same(document, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(1, range.EndOffset);
    }

    [Fact]
    public void CloneContentsCopiesTemplateContentAndAncestorBoundarySelection()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var template = Assert.IsType<DomTemplateElement>(document.CreateElement("template"));
        var content = template.Content.OwnerDocument!.CreateElement("span");
        content.SetAttribute("id", "inside");
        content.AppendChild(template.Content.OwnerDocument.CreateTextNode("inert"));
        template.Content.AppendChild(content);
        var container = document.CreateElement("section");
        var text = document.CreateTextNode("abcd");
        container.AppendChild(text);
        root.AppendChild(template);
        root.AppendChild(container);
        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(text, 2);
        var result = range.CloneContents(TestContext.Current.CancellationToken);
        var copiedTemplate = Assert.IsType<DomTemplateElement>(result.FirstChild);
        var copiedContent = Assert.IsType<DomElement>(copiedTemplate.Content.FirstChild);
        Assert.NotSame(template.Content, copiedTemplate.Content);
        Assert.NotSame(content, copiedContent);
        Assert.Equal("inside", copiedContent.GetAttribute("id"));
        Assert.Equal("inert", copiedContent.TextContent);
        Assert.Same(copiedTemplate.Content.OwnerDocument, copiedContent.OwnerDocument);
        Assert.Equal("ab", result.LastChild!.TextContent);
        Assert.Equal("abcd", text.Data);
    }

    [Fact]
    public void CloneContentsSelectsElementChildIntervalsAndPartialAncestorPaths()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateElement("left");
        var nested = document.CreateElement("nested");
        var before = document.CreateTextNode("before");
        var selected = document.CreateElement("selected");
        var after = document.CreateTextNode("after");
        selected.SetAttribute("id", "copy");
        selected.AppendChild(document.CreateTextNode("inside"));
        nested.AppendChild(before);
        nested.AppendChild(selected);
        nested.AppendChild(after);
        left.AppendChild(nested);
        var right = document.CreateElement("right");
        var end = document.CreateTextNode("end");
        right.AppendChild(end);
        root.AppendChild(left);
        root.AppendChild(right);
        var range = document.CreateRange();
        range.SetStart(nested, 1);
        range.SetEnd(nested, 2);
        var selectedClone = Assert.IsType<DomElement>(range.CloneContents(TestContext.Current.CancellationToken).FirstChild);
        Assert.NotSame(selected, selectedClone);
        Assert.Equal("copy", selectedClone.GetAttribute("id"));
        Assert.Equal("inside", selectedClone.TextContent);
        selectedClone.SetAttribute("id", "changed");
        Assert.Equal("copy", selected.GetAttribute("id"));

        range.SetEnd(end, 0);
        var result = range.CloneContents(TestContext.Current.CancellationToken);
        Assert.Equal(2, result.ChildNodes.Count);
        Assert.Equal("insideafter", result.FirstChild!.TextContent);
        Assert.IsType<DomText>(result.LastChild!.FirstChild);
        Assert.Equal("", result.LastChild!.FirstChild!.TextContent);
        Assert.Equal("beforeinsideafter", left.TextContent);
    }

    [Fact]
    public void CloneContentsHonorsEveryWorkBoundaryAndCancellation()
    {
        var fixture = DeletionFixture();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            Assert.Equal(3, fixture.Range.CloneContents(TestContext.Current.CancellationToken).ChildNodes.Count);
        }
        Assert.True(measured.Used > 0);
        for (var limit = 0; limit < measured.Used; limit++)
        {
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.CloneContents(TestContext.Current.CancellationToken));
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
            Assert.Equal("abc", fixture.Start.Data);
            Assert.Same(fixture.Removed, fixture.Other.StartContainer);
            Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
        }
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            Assert.Equal(3, fixture.Range.CloneContents(TestContext.Current.CancellationToken).ChildNodes.Count);
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => fixture.Range.CloneContents(canceled.Token));
    }

    [Fact]
    public void InsertNodeCommitGuardCannotPublishProjectedChanges()
    {
        var fixture = InsertionFixture();
        DomNode? start = null, end = null;
        Assert.Throws<InvalidOperationException>(() => fixture.Range.InsertNode(fixture.Moved,
            null, (a, b) => { start = a; end = b; },
            () => throw new InvalidOperationException("commit guard")));
        Assert.Same(fixture.Text, start);
        Assert.Same(fixture.Root, end);
        Assert.Equal([fixture.Text, fixture.Moved], fixture.Root.ChildNodes);
        Assert.Equal("abcd", fixture.Text.Data);
        Assert.True(fixture.Range.Collapsed);
        Assert.Same(fixture.Moved, fixture.Other.StartContainer);
        Assert.Same(fixture.Moved, fixture.Iterator.ReferenceNode);
    }

    [Fact]
    public void InsertNodeSplitsTextAndRepairsRangesAtBothTextAndParentBoundaries()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("A\U0001F600B");
        root.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 2);
        var other = document.CreateRange();
        other.SetStart(text, 3);
        other.SetEnd(root, 1);
        var inserted = document.CreateElement("inserted");

        range.InsertNode(inserted);

        var suffix = Assert.IsType<DomText>(root.ChildNodes[2]);
        Assert.Equal("A\uD83D", text.Data);
        Assert.Equal("\uDE00B", suffix.Data);
        Assert.Equal([text, inserted, suffix], root.ChildNodes);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(2, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.Same(suffix, other.StartContainer);
        Assert.Equal(1, other.StartOffset);
        Assert.Equal(3, other.EndOffset);
    }

    [Fact]
    public void InsertNodeMovesFragmentsAndUsesCollapsedStateAfterRemoval()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var a = document.CreateElement("a");
        var b = document.CreateElement("b");
        root.AppendChild(a);
        root.AppendChild(b);
        var range = document.CreateRange();
        range.SetStart(root, 1);
        range.SetEnd(b, 0);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(a, iterator.NextNode());
        Assert.Same(b, iterator.NextNode());

        range.InsertNode(b);
        Assert.Equal([a, b], root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.Same(a, iterator.ReferenceNode);

        var foreign = new DomDocument();
        var fragment = foreign.CreateDocumentFragment();
        var first = foreign.CreateElement("first");
        var second = foreign.CreateElement("second");
        fragment.AppendChild(first);
        fragment.AppendChild(second);
        range.Collapse();
        range.InsertNode(fragment);
        Assert.Equal([a, first, second, b], root.ChildNodes);
        Assert.Empty(fragment.ChildNodes);
        Assert.Same(document, first.OwnerDocument);
        Assert.Same(document, fragment.OwnerDocument);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(3, range.EndOffset);

        range.Collapse();
        range.InsertNode(document.CreateDocumentFragment());
        Assert.True(range.Collapsed);
        Assert.Equal(1, range.StartOffset);
    }

    [Fact]
    public void InsertNodeValidatesDocumentSelfReferenceAndPreservesNoncollapsedEndpoints()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        document.AppendChild(doctype);
        document.AppendChild(root);
        var range = document.CreateRange();
        range.SetStart(document, 0);
        range.InsertNode(doctype);
        Assert.Equal([doctype, root], document.ChildNodes);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(1, range.EndOffset);

        var text = document.CreateTextNode("abcd");
        root.AppendChild(text);
        range.SetStart(text, 1);
        range.SetEnd(text, 3);
        range.InsertNode(document.CreateElement("child"));
        Assert.Same(text, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        var suffix = Assert.IsType<DomText>(root.ChildNodes[2]);
        Assert.Same(suffix, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
    }

    [Fact]
    public void InsertNodeRejectsInvalidHierarchyBeforeSplittingOrMoving()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        document.AppendChild(root);
        root.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 1);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(() => range.InsertNode(root)).Error);
        Assert.Equal("abc", text.Data);
        Assert.Equal([text], root.ChildNodes);
        Assert.True(range.Collapsed);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(() => range.InsertNode(text)).Error);

        var detached = document.CreateTextNode("abc");
        range.SetStart(detached, 1);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.InsertNode(document.CreateElement("x"))).Error);
        var comment = document.CreateComment("abc");
        range.SetStart(comment, 1);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.InsertNode(document.CreateElement("x"))).Error);

        range.SetStart(document, 0);
        Assert.Equal(DomError.HierarchyRequest, Assert.Throws<DomException>(
            () => range.InsertNode(document.CreateTextNode("x"))).Error);
        Assert.Same(root, document.DocumentElement);
    }

    [Fact]
    public void InsertNodePreflightsEveryWorkBoundaryAndCancellationAtomically()
    {
        var fixture = InsertionFixture();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            fixture.Range.InsertNode(fixture.Moved);
        }
        Assert.True(measured.Used > 0);
        for (var limit = 0; limit < measured.Used; limit++)
        {
            fixture = InsertionFixture();
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.InsertNode(fixture.Moved));
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal([fixture.Text, fixture.Moved], fixture.Root.ChildNodes);
            Assert.Equal("abcd", fixture.Text.Data);
            Assert.Same(fixture.Text, fixture.Range.StartContainer);
            Assert.Equal(2, fixture.Range.StartOffset);
            Assert.True(fixture.Range.Collapsed);
            Assert.Same(fixture.Moved, fixture.Other.StartContainer);
            Assert.Same(fixture.Moved, fixture.Iterator.ReferenceNode);
        }
        fixture = InsertionFixture();
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            fixture.Range.InsertNode(fixture.Moved);
        }
        Assert.Equal("ab", fixture.Text.Data);
        Assert.Equal(3, fixture.Root.ChildNodes.Count);
        Assert.Same(fixture.Moved, fixture.Root.ChildNodes[1]);
        Assert.Equal("cd", Assert.IsType<DomText>(fixture.Root.ChildNodes[2]).Data);
        fixture = InsertionFixture();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (DomNodeIterator.BeginMutationPreflight(100_000, new(100_000), canceled.Token))
        {
            Assert.Throws<OperationCanceledException>(() => fixture.Range.InsertNode(fixture.Moved));
        }
        Assert.Equal([fixture.Text, fixture.Moved], fixture.Root.ChildNodes);
        Assert.Equal("abcd", fixture.Text.Data);
    }

    [Fact]
    public void SplitTextRepairsParentAndDetachedBoundaries()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcd");
        root.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(root, 1);
        text.SplitText(2);
        Assert.Equal(2, range.StartOffset);
        Assert.Equal(2, range.EndOffset);

        var detached = document.CreateTextNode("abcd");
        range.SetStart(detached, 3);
        var suffix = detached.SplitText(2);
        Assert.Same(detached, range.StartContainer);
        Assert.Equal(2, range.StartOffset);
        Assert.True(range.Collapsed);
        Assert.Equal("cd", suffix.Data);
    }

    private static (DomElement Root, DomText Text, DomElement Moved, DomRange Range,
        DomRange Other, DomNodeIterator Iterator) InsertionFixture()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcd");
        var moved = document.CreateElement("moved");
        root.AppendChild(text);
        root.AppendChild(moved);
        var range = document.CreateRange();
        range.SetStart(text, 2);
        var other = document.CreateRange();
        other.SetStart(moved, 0);
        var iterator = document.CreateNodeIterator(root);
        iterator.NextNode();
        iterator.NextNode();
        iterator.NextNode();
        return (root, text, moved, range, other, iterator);
    }

    [Fact]
    public void DeleteContentsRepairsRangesAndIteratorAcrossPartiallySelectedSubtrees()
    {
        var fixture = DeletionFixture();
        fixture.Range.DeleteContents();

        Assert.Equal("a", fixture.Start.Data);
        Assert.Equal("z", fixture.End.Data);
        Assert.Equal([fixture.Left, fixture.Right], fixture.Root.ChildNodes);
        Assert.Null(fixture.Removed.ParentNode);
        Assert.Same(fixture.Root, fixture.Range.StartContainer);
        Assert.Same(fixture.Root, fixture.Range.EndContainer);
        Assert.Equal(1, fixture.Range.StartOffset);
        Assert.True(fixture.Range.Collapsed);
        Assert.Same(fixture.Root, fixture.Other.StartContainer);
        Assert.Equal(1, fixture.Other.StartOffset);
        Assert.Same(fixture.Start, fixture.Iterator.ReferenceNode);
        Assert.False(fixture.Iterator.PointerBeforeReferenceNode);
    }

    [Fact]
    public void DeleteContentsHandlesCharacterDataDetachedRootsAndDoctypes()
    {
        var document = new DomDocument();
        var fragment = document.CreateDocumentFragment();
        var comment = document.CreateComment("a\U0001F600b");
        var instruction = document.CreateProcessingInstruction("target", "abcd");
        fragment.AppendChild(comment);
        fragment.AppendChild(instruction);
        var range = document.CreateRange();
        range.SetStart(comment, 1);
        range.SetEnd(comment, 3);
        range.DeleteContents();
        Assert.Equal("ab", comment.Data);
        Assert.Same(comment, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.True(range.Collapsed);

        range.SetStart(comment, 1);
        range.SetEnd(instruction, 2);
        range.DeleteContents();
        Assert.Equal("a", comment.Data);
        Assert.Equal("cd", instruction.Data);
        Assert.Same(fragment, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.True(range.Collapsed);
        range.DeleteContents();
        Assert.Equal("a", comment.Data);
        Assert.Equal("cd", instruction.Data);

        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        document.AppendChild(doctype);
        document.AppendChild(root);
        range.SelectNode(doctype);
        range.DeleteContents();
        Assert.Null(doctype.ParentNode);
        Assert.Same(root, document.DocumentElement);
        Assert.Same(document, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
    }

    [Fact]
    public void DeleteContentsHandlesAncestorBoundariesAndFullyContainedSubtrees()
    {
        var document = new DomDocument();
        var root = document.CreateDocumentFragment();
        var before = document.CreateElement("before");
        var container = document.CreateElement("container");
        var text = document.CreateTextNode("abcd");
        var after = document.CreateElement("after");
        root.AppendChild(before);
        root.AppendChild(container);
        container.AppendChild(text);
        root.AppendChild(after);
        var range = document.CreateRange();
        range.SetStart(root, 0);
        range.SetEnd(text, 2);
        range.DeleteContents();
        Assert.Null(before.ParentNode);
        Assert.Equal("cd", text.Data);
        Assert.Equal([container, after], root.ChildNodes);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.True(range.Collapsed);

        range.SetStart(text, 1);
        range.SetEnd(root, 2);
        range.DeleteContents();
        Assert.Equal("c", text.Data);
        Assert.Null(after.ParentNode);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.True(range.Collapsed);
    }

    [Fact]
    public void DeleteContentsPreflightsEveryWorkBoundaryWithoutPartialMutation()
    {
        var fixture = DeletionFixture();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            fixture.Range.DeleteContents();
        }
        Assert.True(measured.Used > 0);
        for (var limit = 0; limit < measured.Used; limit++)
        {
            fixture = DeletionFixture();
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.DeleteContents());
            }
            Assert.Equal(limit, work.Used);
            Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
            Assert.Equal("abc", fixture.Start.Data);
            Assert.Equal("xyz", fixture.End.Data);
            Assert.Same(fixture.Start, fixture.Range.StartContainer);
            Assert.Equal(1, fixture.Range.StartOffset);
            Assert.Same(fixture.End, fixture.Range.EndContainer);
            Assert.Equal(2, fixture.Range.EndOffset);
            Assert.Same(fixture.Removed, fixture.Other.StartContainer);
            Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
        }
        fixture = DeletionFixture();
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            fixture.Range.DeleteContents();
        }
        Assert.Equal("a", fixture.Start.Data);
        Assert.Null(fixture.Removed.ParentNode);
        fixture = DeletionFixture();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (DomNodeIterator.BeginMutationPreflight(100_000, new(100_000), canceled.Token))
        {
            Assert.Throws<OperationCanceledException>(() => fixture.Range.DeleteContents());
        }
        Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
        Assert.Equal("abc", fixture.Start.Data);
        Assert.Equal("xyz", fixture.End.Data);
    }

    [Fact]
    public void DeleteContentsCommitGuardFailureLeavesAllProjectedChangesUnpublished()
    {
        var fixture = DeletionFixture();
        var reserved = false;
        var lengths = new List<int>();
        Assert.Throws<InvalidOperationException>(() => fixture.Range.DeleteContents(
            node => { Assert.Same(fixture.Root, node); reserved = true; },
            lengths.Add,
            () => throw new InvalidOperationException("commit guard")));
        Assert.True(reserved);
        Assert.Equal([1, 1], lengths);
        Assert.Equal([fixture.Left, fixture.Removed, fixture.Right], fixture.Root.ChildNodes);
        Assert.Equal("abc", fixture.Start.Data);
        Assert.Equal("xyz", fixture.End.Data);
        Assert.Same(fixture.Start, fixture.Range.StartContainer);
        Assert.Same(fixture.Removed, fixture.Other.StartContainer);
        Assert.Same(fixture.Removed, fixture.Iterator.ReferenceNode);
    }

    private static (DomElement Root, DomElement Left, DomElement Removed, DomElement Right,
        DomText Start, DomText End, DomRange Range, DomRange Other, DomNodeIterator Iterator) DeletionFixture()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateElement("left");
        var removed = document.CreateElement("removed");
        var right = document.CreateElement("right");
        var start = document.CreateTextNode("abc");
        var end = document.CreateTextNode("xyz");
        root.AppendChild(left);
        root.AppendChild(removed);
        root.AppendChild(right);
        left.AppendChild(start);
        removed.AppendChild(document.CreateTextNode("inside"));
        right.AppendChild(end);
        var range = document.CreateRange();
        range.SetStart(start, 1);
        range.SetEnd(end, 2);
        var other = document.CreateRange();
        other.SetStart(removed, 0);
        var iterator = document.CreateNodeIterator(root);
        Assert.Same(root, iterator.NextNode());
        Assert.Same(left, iterator.NextNode());
        Assert.Same(start, iterator.NextNode());
        Assert.Same(removed, iterator.NextNode());
        return (root, left, removed, right, start, end, range, other, iterator);
    }

    [Fact]
    public void StringificationUsesLiveUtf16BoundariesAndOnlySelectedTextInTreeOrder()
    {
        var document = new DomDocument();
        var root = document.CreateDocumentFragment();
        var first = document.CreateTextNode("A\U0001F600B");
        var nested = document.CreateElement("nested");
        var middle = document.CreateTextNode("middle");
        var last = document.CreateTextNode("XYZ");
        root.AppendChild(first);
        root.AppendChild(document.CreateComment("ignored"));
        root.AppendChild(nested);
        nested.AppendChild(middle);
        nested.AppendChild(document.CreateProcessingInstruction("target", "ignored"));
        root.AppendChild(last);
        var range = document.CreateRange();
        range.SetStart(first, 1);
        range.SetEnd(first, 2);
        Assert.Equal("\uD83D", range.ToString());
        range.SetEnd(last, 2);
        Assert.Equal("\U0001F600BmiddleXY", range.ToString());
        range.SetStart(root, 1);
        range.SetEnd(root, 3);
        Assert.Equal("middle", range.ToString());
        range.SelectNodeContents(root);
        Assert.Equal("A\U0001F600BmiddleXYZ", range.ToString());
        range.Collapse();
        Assert.Equal("", range.ToString());
        range.SelectNode(middle);
        middle.ReplaceData(0, 6, "new");
        Assert.Equal("new", range.ToString());
        range.SelectNodeContents(root.ChildNodes[1]);
        Assert.Equal("", range.ToString());
    }

    [Fact]
    public void StringificationHonorsExactWorkAndCancellation()
    {
        var fixture = SelectionFixture();
        fixture.Target.AppendChild(fixture.Parent.OwnerDocument!.CreateTextNode("test"));
        fixture.Range.SelectNode(fixture.Target);
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            Assert.Equal("test", fixture.Range.ToString());
        }
        Assert.True(measured.Used > 0);
        var work = new DomNodeIterator.TraversalWork(measured.Used - 1);
        using (DomNodeIterator.BeginMutationPreflight(measured.Used - 1, work, TestContext.Current.CancellationToken))
        {
            Assert.Throws<InvalidOperationException>(() => fixture.Range.ToString());
        }
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, new(measured.Used), TestContext.Current.CancellationToken))
        {
            Assert.Equal("test", fixture.Range.ToString());
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (DomNodeIterator.BeginMutationPreflight(100_000, new(100_000), canceled.Token))
        {
            Assert.Throws<OperationCanceledException>(() => fixture.Range.ToString());
        }
    }

    [Fact]
    public void CreationAndBoundaryUpdatesValidateNodeOffsetsAndRootOrdering()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var first = document.CreateTextNode("A\U0001F600");
        var second = document.CreateTextNode("B");
        document.AppendChild(root);
        root.AppendChild(first);
        root.AppendChild(second);
        var range = document.CreateRange();

        Assert.Same(document, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.True(range.Collapsed);
        range.SetStart(first, 2);
        range.SetEnd(second, 1);
        Assert.False(range.Collapsed);
        Assert.Equal(1, range.CompareBoundaryPoints(DomRangeBoundaryComparison.StartToEnd, range));

        range.SetStart(root, 2);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.True(range.Collapsed);
        Assert.Equal(DomError.IndexSize,
            Assert.Throws<DomException>(() => { range.SetEnd(root, 3); }).Error);
        Assert.Throws<DomException>(() => { range.SetStart(first, 4); });
        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => { range.SetStart(document.CreateDocumentType("html"), 0); }).Error);
        Assert.Throws<ArgumentNullException>(() => { range.SetEnd(null!, 0); });
    }

    [Fact]
    public void ComparisonsUseTreeOrderAndRejectDifferentRoots()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var before = document.CreateElement("a");
        var nested = document.CreateTextNode("xy");
        var after = document.CreateElement("b");
        document.AppendChild(root);
        root.AppendChild(before);
        root.AppendChild(document.CreateElement("section")).AppendChild(nested);
        root.AppendChild(after);
        var left = document.CreateRange();
        left.SetStart(root, 1);
        left.SetEnd(root, 2);
        var right = document.CreateRange();
        right.SetStart(nested, 1);
        right.SetEnd(after, 0);

        Assert.Equal(-1, left.CompareBoundaryPoints(DomRangeBoundaryComparison.StartToStart, right));
        Assert.Equal(1, left.CompareBoundaryPoints(DomRangeBoundaryComparison.StartToEnd, right));
        Assert.Equal(-1, left.CompareBoundaryPoints(DomRangeBoundaryComparison.EndToStart, right));
        Assert.Equal(1, right.CompareBoundaryPoints(DomRangeBoundaryComparison.StartToStart, left));

        var detached = document.CreateElement("detached");
        var other = document.CreateRange();
        other.SetStart(detached, 0);
        Assert.Throws<DomException>(() =>
        {
            left.CompareBoundaryPoints(DomRangeBoundaryComparison.StartToStart, other);
        });
    }

    [Fact]
    public void SettingBoundaryAcrossDocumentsCollapsesAndMovesLiveRegistration()
    {
        var source = new DomDocument();
        var destination = new DomDocument();
        var text = destination.CreateTextNode("abc");
        var range = source.CreateRange();

        range.SetStart(text, 1);
        Assert.Same(text, range.StartContainer);
        Assert.Same(text, range.EndContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(1, range.EndOffset);

        text.ReplaceData(0, 1, "xy");
        Assert.Same(text, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Same(text, range.EndContainer);
        Assert.Equal(0, range.EndOffset);
    }

    [Fact]
    public void InsertionRemovalReplacementAndMovesRepairParentOffsetsInOperationOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var a = document.CreateElement("a");
        var b = document.CreateElement("b");
        var c = document.CreateElement("c");
        document.AppendChild(root);
        root.AppendChild(a);
        root.AppendChild(b);
        var range = document.CreateRange();
        range.SetStart(root, 2);
        range.SetEnd(root, 2);

        root.InsertBefore(c, b);
        Assert.Equal(3, range.StartOffset);
        root.RemoveChild(a);
        Assert.Equal(2, range.StartOffset);
        root.ReplaceChild(a, c);
        Assert.Equal(2, range.StartOffset);
        root.AppendChild(a);
        Assert.Equal(1, range.StartOffset);
    }

    [Fact]
    public void CharacterDataEditsAndSplitRepairUseUtf16Offsets()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var text = document.CreateTextNode("a\U0001F600b");
        document.AppendChild(root);
        root.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 3);
        range.SetEnd(text, 4);

        text.ReplaceData(1, 2, "XY");
        Assert.Equal(1, range.StartOffset);
        Assert.Equal(4, range.EndOffset);
        Assert.Equal("aXYb", text.Data);

        var suffix = text.SplitText(2);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(suffix, range.EndContainer);
        Assert.Equal(2, range.EndOffset);
    }

    [Fact]
    public void ReplacementsAdjustOnlyEndpointsAfterTheEditOffsetAndDataSettersUseSameRepair()
    {
        var document = new DomDocument();
        var text = document.CreateTextNode("abcdef");
        var atOffset = document.CreateRange();
        atOffset.SetStart(text, 2);
        atOffset.SetEnd(text, 3);
        text.ReplaceData(2, 2, "X");
        Assert.Equal(2, atOffset.StartOffset);
        Assert.Equal(2, atOffset.EndOffset);

        var inside = document.CreateRange();
        inside.SetStart(text, 3);
        inside.SetEnd(text, 5);
        text.ReplaceData(2, 2, "Z");
        Assert.Equal(2, inside.StartOffset);
        Assert.Equal(4, inside.EndOffset);

        var comment = document.CreateComment("hello");
        var commentRange = document.CreateRange();
        commentRange.SetStart(comment, 2);
        commentRange.SetEnd(comment, 5);
        comment.Data = "xy";
        Assert.Equal(0, commentRange.StartOffset);
        Assert.Equal(0, commentRange.EndOffset);
        Assert.Same(comment, commentRange.StartContainer);
    }

    [Fact]
    public void SplitAtBoundaryKeepsItInPrefixAndSetTextAndReplaceAllRepairChildren()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var text = document.CreateTextNode("abcd");
        var other = document.CreateElement("other");
        document.AppendChild(root);
        root.AppendChild(text);
        root.AppendChild(other);
        var range = document.CreateRange();
        range.SetStart(text, 2);
        range.SetEnd(root, 2);

        var suffix = text.SplitText(2);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(2, range.StartOffset);
        Assert.Equal(3, range.EndOffset);
        Assert.Same(suffix, root.ChildNodes[1]);

        root.ReplaceAll(document.CreateDocumentFragment());
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(0, range.EndOffset);

        root.AppendChild(document.CreateElement("child"));
        range.SetStart(root, 1);
        range.SetEnd(root, 1);
        root.TextContent = "replacement";
        Assert.Same(root, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal("replacement", root.TextContent);
    }

    [Fact]
    public void RemovalAdoptionAndNormalizeRepairRetainBoundaryNodeIdentity()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var left = document.CreateTextNode("ab");
        var empty = document.CreateTextNode("");
        var right = document.CreateTextNode("cd");
        document.AppendChild(root);
        root.AppendChild(left);
        root.AppendChild(empty);
        root.AppendChild(right);
        var range = document.CreateRange();
        range.SetStart(right, 1);
        range.SetEnd(right, 2);
        var betweenTextNodes = document.CreateRange();
        betweenTextNodes.SetStart(root, 2);
        betweenTextNodes.SetEnd(root, 2);

        root.Normalize(TestContext.Current.CancellationToken);
        Assert.Same(left, range.StartContainer);
        Assert.Equal(3, range.StartOffset);
        Assert.Same(left, range.EndContainer);
        Assert.Equal(4, range.EndOffset);
        Assert.Same(left, betweenTextNodes.StartContainer);
        Assert.Equal(2, betweenTextNodes.StartOffset);
        Assert.Same(left, betweenTextNodes.EndContainer);
        Assert.Equal(2, betweenTextNodes.EndOffset);

        var foreign = new DomDocument();
        var detached = document.CreateElement("detached");
        var descendant = document.CreateTextNode("x");
        detached.AppendChild(descendant);
        var adoptedRange = document.CreateRange();
        adoptedRange.SetStart(descendant, 1);
        adoptedRange.SetEnd(descendant, 1);
        foreign.AdoptNode(detached);
        Assert.Same(descendant, adoptedRange.StartContainer);
        Assert.Same(foreign, descendant.OwnerDocument);
        detached.RemoveChild(descendant);
        Assert.Same(detached, adoptedRange.StartContainer);
        Assert.Equal(0, adoptedRange.StartOffset);

        var attached = document.CreateElement("attached");
        var attachedText = document.CreateTextNode("x");
        root.AppendChild(attached);
        attached.AppendChild(attachedText);
        var attachedRange = document.CreateRange();
        attachedRange.SetStart(attachedText, 1);
        attachedRange.SetEnd(attachedText, 1);
        foreign.AdoptNode(attached);
        Assert.Same(root, attachedRange.StartContainer);
        Assert.Equal(1, attachedRange.StartOffset);
    }

    [Fact]
    public void SelectionAndBeforeAfterBoundariesUseParentAndChildOffsets()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var first = document.CreateElement("first");
        var text = document.CreateTextNode("A\U0001F600B");
        var last = document.CreateElement("last");
        document.AppendChild(root);
        root.AppendChild(first);
        root.AppendChild(text);
        root.AppendChild(last);
        var range = document.CreateRange();

        range.SetStartBefore(text);
        range.SetEndAfter(text);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(1, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(2, range.EndOffset);

        range.SelectNode(last);
        Assert.Same(root, range.StartContainer);
        Assert.Equal(2, range.StartOffset);
        Assert.Same(root, range.EndContainer);
        Assert.Equal(3, range.EndOffset);

        range.SelectNodeContents(text);
        Assert.Same(text, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Same(text, range.EndContainer);
        Assert.Equal(4, range.EndOffset);

        var detached = document.CreateDocumentFragment();
        var detachedChild = document.CreateElement("child");
        detached.AppendChild(detachedChild);
        range.SelectNode(detachedChild);
        Assert.Same(detached, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(1, range.EndOffset);

        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => range.SetStartBefore(detached)).Error);
        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => range.SelectNode(detached)).Error);

        var doctype = document.CreateDocumentType("html");
        document.InsertBefore(doctype, root);
        range.SelectNode(doctype);
        Assert.Same(document, range.StartContainer);
        Assert.Equal(0, range.StartOffset);
        Assert.Equal(1, range.EndOffset);
        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => range.SelectNodeContents(doctype)).Error);
    }

    [Fact]
    public void CommonAncestorPointQueriesAndIntersectionsFollowRootAndInclusiveRules()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var section = document.CreateElement("section");
        var text = document.CreateTextNode("a\U0001F600b");
        var sibling = document.CreateElement("sibling");
        document.AppendChild(root);
        root.AppendChild(section);
        section.AppendChild(text);
        root.AppendChild(sibling);

        var range = document.CreateRange();
        range.SetStart(text, 1);
        range.SetEnd(text, 3);
        Assert.Same(text, range.CommonAncestorContainer);
        Assert.True(range.IsPointInRange(text, 1));
        Assert.True(range.IsPointInRange(text, 3));
        Assert.False(range.IsPointInRange(text, 0));
        Assert.Equal(-1, range.ComparePoint(text, 0));
        Assert.Equal(0, range.ComparePoint(text, 2));
        Assert.Equal(1, range.ComparePoint(text, 4));
        Assert.True(range.IntersectsNode(text));
        Assert.False(range.IntersectsNode(sibling));

        range.SetEnd(section, 1);
        Assert.Same(section, range.CommonAncestorContainer);
        Assert.True(range.IntersectsNode(section));

        var detached = document.CreateElement("detached");
        Assert.False(range.IsPointInRange(detached, uint.MaxValue));
        Assert.Throws<DomException>(() => range.ComparePoint(detached, uint.MaxValue));
        Assert.False(range.IntersectsNode(detached));
        var detachedRange = document.CreateRange();
        detachedRange.SetStart(detached, 0);
        Assert.True(detachedRange.IsPointInRange(detached, 0));
        Assert.True(detachedRange.IntersectsNode(detached));

        var doctype = document.CreateDocumentType("html");
        document.InsertBefore(doctype, root);
        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => range.IsPointInRange(doctype, 0)).Error);
        Assert.Equal(DomError.IndexSize,
            Assert.Throws<DomException>(() => range.ComparePoint(text, 5)).Error);
        Assert.Equal(DomError.InvalidNodeType,
            Assert.Throws<DomException>(() => range.ComparePoint(doctype, uint.MaxValue)).Error);
        var foreignDoctype = new DomDocument().CreateDocumentType("html");
        Assert.Equal(DomError.WrongDocument,
            Assert.Throws<DomException>(() => range.ComparePoint(foreignDoctype, uint.MaxValue)).Error);
    }

    [Fact]
    public void ClonesAreIndependentLiveRangesAndDetachDoesNotChangeThem()
    {
        var document = new DomDocument();
        var root = document.CreateElement("main");
        var text = document.CreateTextNode("abcdef");
        document.AppendChild(root);
        root.AppendChild(text);
        var range = document.CreateRange();
        range.SetStart(text, 2);
        range.SetEnd(text, 5);
        var clone = range.CloneRange();

        text.ReplaceData(0, 1, "XY");
        Assert.Equal(3, range.StartOffset);
        Assert.Equal(6, range.EndOffset);
        Assert.Equal(3, clone.StartOffset);
        Assert.Equal(6, clone.EndOffset);

        clone.SetStart(text, 1);
        Assert.Equal(3, range.StartOffset);
        Assert.Equal(1, clone.StartOffset);
        clone.Detach();
        Assert.Same(text, clone.StartContainer);
        Assert.Equal(1, clone.StartOffset);

        var suffix = text.SplitText(4);
        Assert.Same(suffix, range.EndContainer);
        Assert.Same(suffix, clone.EndContainer);
        Assert.Equal(2, range.EndOffset);
        Assert.Equal(2, clone.EndOffset);
    }

    [Fact]
    public void SelectionPreflightHonorsEveryExactWorkFailureAndCancellationAtomically()
    {
        var fixture = SelectionFixture();
        var measured = new DomNodeIterator.TraversalWork(100_000);
        using (DomNodeIterator.BeginMutationPreflight(100_000, measured, TestContext.Current.CancellationToken))
        {
            fixture.Range.SelectNode(fixture.Target);
        }
        Assert.True(measured.Used > 0);

        for (var limit = 0; limit < measured.Used; limit++)
        {
            fixture = SelectionFixture();
            var before = BoundarySnapshot(fixture.Range);
            var work = new DomNodeIterator.TraversalWork(limit);
            using (DomNodeIterator.BeginMutationPreflight(limit, work, TestContext.Current.CancellationToken))
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Range.SelectNode(fixture.Target));
            }
            Assert.Equal(limit, work.Used);
            AssertBoundaries(fixture.Range, before);
        }

        fixture = SelectionFixture();
        var exact = new DomNodeIterator.TraversalWork(measured.Used);
        using (DomNodeIterator.BeginMutationPreflight(measured.Used, exact, TestContext.Current.CancellationToken))
        {
            fixture.Range.SelectNode(fixture.Target);
        }
        Assert.Equal(measured.Used, exact.Used);
        Assert.Same(fixture.Parent, fixture.Range.StartContainer);
        Assert.Equal(1, fixture.Range.StartOffset);
        Assert.Equal(2, fixture.Range.EndOffset);

        fixture = SelectionFixture();
        var unchanged = BoundarySnapshot(fixture.Range);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (DomNodeIterator.BeginMutationPreflight(100_000, new(100_000), canceled.Token))
        {
            Assert.Throws<OperationCanceledException>(() => fixture.Range.SelectNode(fixture.Target));
        }
        AssertBoundaries(fixture.Range, unchanged);
    }

    private static (DomElement Parent, DomElement Target, DomRange Range) SelectionFixture()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("parent");
        var before = document.CreateElement("before");
        var target = document.CreateElement("target");
        var after = document.CreateElement("after");
        document.AppendChild(parent);
        parent.AppendChild(before);
        parent.AppendChild(target);
        parent.AppendChild(after);
        var range = document.CreateRange();
        range.SetStart(document, 0);
        range.SetEnd(document, 0);
        return (parent, target, range);
    }

    private static (DomNode Start, int StartOffset, DomNode End, int EndOffset) BoundarySnapshot(DomRange range)
        => (range.StartContainer, range.StartOffset, range.EndContainer, range.EndOffset);

    private static void AssertBoundaries(DomRange range,
        (DomNode Start, int StartOffset, DomNode End, int EndOffset) expected)
    {
        Assert.Same(expected.Start, range.StartContainer);
        Assert.Equal(expected.StartOffset, range.StartOffset);
        Assert.Same(expected.End, range.EndContainer);
        Assert.Equal(expected.EndOffset, range.EndOffset);
    }
}
