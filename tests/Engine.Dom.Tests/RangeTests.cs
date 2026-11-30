using Xunit;

namespace VisualWeb.Engine.Dom.Tests;

public sealed class RangeTests
{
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
}
