using VisualWeb.Engine.Css;
using VisualWeb.Engine.Dom;
using VisualWeb.Engine.Html;
using VisualWeb.Engine.Text;
using Xunit;

namespace VisualWeb.Engine.Layout.Tests;

public sealed class LayoutTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static (DomDocument Document, CssStyleResult Styles) Page(string html, string css = "")
    {
        var document = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document,
            [new("html,body,div,p {display:block} head{display:none} *{margin:0; font-size:10px;line-height:10px} " + css)],
            includeUserAgent: false, cancellationToken: Cancellation);
        return (document, styles);
    }
    private static LayoutResult Layout(string html, string css = "", double width = 100, LayoutOptions? options = null)
    {
        var (doc, styles) = Page(html, css);
        return StaticLayout.Layout(doc, styles, new MetricsShaper(), width, 200, options, Cancellation);
    }
    private static LayoutBox Find(LayoutBox root, string id)
    {
        if (root.Element.GetAttribute("id") == id) { return root; }
        foreach (var child in root.Children)
        {
            var found = TryFind(child, id);
            if (found is not null) { return found; }
        }
        throw new InvalidOperationException("Missing box " + id);
    }
    private static LayoutBox? TryFind(LayoutBox root, string id) => root.Element.GetAttribute("id") == id ? root
        : root.Children.Select(child => TryFind(child, id)).FirstOrDefault(found => found is not null);
    private static double FirstBaseline(LayoutBox box)
    {
        var pending = new Stack<LayoutFlowItem>(box.Flow.Reverse());
        while (pending.TryPop(out var item))
        {
            if (item is LayoutLineItem line) { return line.Line.Baseline; }
            if (item is LayoutBlockItem block)
            {
                foreach (var child in block.Box.Flow.Reverse()) { pending.Push(child); }
            }

        }
        throw new InvalidOperationException("Missing line baseline.");
    }

    [Fact]
    public void ForeignNamespaceRootAndDescendantsFailExplicitly()
    {
        var foreignDocument = HtmlParser.Parse("<svg><g/></svg>", cancellationToken: Cancellation).Document;
        var svg = Assert.IsType<DomElement>(foreignDocument.Body!.FirstChild);
        foreignDocument.Body.RemoveChild(svg);
        var htmlRoot = foreignDocument.DocumentElement!;
        foreignDocument.RemoveChild(htmlRoot);
        foreignDocument.AppendChild(svg);
        var rootStyles = CssStyleEngine.Compute(foreignDocument, [new("*{display:block}")],
            cancellationToken: Cancellation);
        var rootFailure = Assert.Throws<UnsupportedLayoutException>(() =>
            StaticLayout.Layout(foreignDocument, rootStyles, new MetricsShaper(), 100, 100,
                cancellationToken: Cancellation));
        Assert.Contains("namespace", rootFailure.Message, StringComparison.OrdinalIgnoreCase);

        var descendantPage = Page("<div><math><mi>x</mi></math></div>", "math{display:none}");
        var descendantFailure = Assert.Throws<UnsupportedLayoutException>(() =>
            StaticLayout.Layout(descendantPage.Document, descendantPage.Styles, new MetricsShaper(), 100, 100,
                cancellationToken: Cancellation));
        Assert.Contains("namespace", descendantFailure.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static LayoutResult UnorderedList(string html, string css = "", double width = 100, LayoutOptions? options = null)
    {
        var doc = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, [new("*{margin:0;font-size:10px;line-height:10px}" + css)],
            cancellationToken: Cancellation);
        return StaticLayout.Layout(doc, styles, new MetricsShaper(), width, 200, options, Cancellation);
    }

    [Fact]
    public void DefaultUnorderedListsHaveOutsideDiscsWithoutChangingContentGeometry()
    {
        var root = UnorderedList("<ul><li id=a>a</li><li id=b>b</li></ul>").Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");
        Assert.Equal(new LayoutRect(40, 0, 60, 10), first.Content);
        Assert.Equal(new LayoutRect(32, 3, 3, 3), first.DiscMarker);
        Assert.Equal(new LayoutRect(32, 13, 3, 3), second.DiscMarker);
        Assert.Equal(20, root.Content.Height);
        Assert.Single(first.Lines);
        Assert.Equal("a", Assert.Single(first.Lines[0].Fragments).Source.Data);
    }

    [Fact]
    public void MenuItemsUseTheSameDefaultOutsideGeometryAsUnorderedLists()
    {
        const string items = "<li id=a>a b</li><li id=b></li>";
        var menu = UnorderedList("<menu id=list>" + items + "</menu>", width: 50).Root!;
        var unordered = UnorderedList("<ul id=list>" + items + "</ul>", width: 50).Root!;
        Assert.Equal(Find(unordered, "list").Content, Find(menu, "list").Content);
        foreach (var id in new[] { "a", "b" })
        {
            var actual = Find(menu, id);
            var expected = Find(unordered, id);
            Assert.Equal(expected.Content, actual.Content);
            Assert.Equal(expected.DiscMarker, actual.DiscMarker);
            Assert.Equal(expected.Lines.Count, actual.Lines.Count);
        }
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(menu, "a").DiscMarker);
        Assert.Equal(2, Find(menu, "a").Lines.Count);
        Assert.Equal(10, Find(menu, "b").Content.Height);
    }

    [Fact]
    public void DirItemsUseTheSameDefaultOutsideGeometryAsUnorderedLists()
    {
        const string items = "<li id=a>a b</li><li id=b></li>";
        var dir = UnorderedList("<dir id=list>" + items + "</dir>", width: 50).Root!;
        var unordered = UnorderedList("<ul id=list>" + items + "</ul>", width: 50).Root!;
        Assert.Equal(Find(unordered, "list").Content, Find(dir, "list").Content);
        foreach (var id in new[] { "a", "b" })
        {
            var actual = Find(dir, id);
            var expected = Find(unordered, id);
            Assert.Equal(expected.Content, actual.Content);
            Assert.Equal(expected.DiscMarker, actual.DiscMarker);
            Assert.Equal(expected.Lines.Count, actual.Lines.Count);
        }
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(dir, "a").DiscMarker);
        Assert.Equal(2, Find(dir, "a").Lines.Count);
        Assert.Equal(10, Find(dir, "b").Content.Height);
    }

    [Fact]
    public void DefinitionDescriptionsUseHtmlStartIndent()
    {
        var document = HtmlParser.Parse("<!doctype html><dl><dt id=term>term</dt><dd id=definition>meaning</dd></dl>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document,
            [new("body{margin:0} *{font-size:10px;line-height:10px}")],
            cancellationToken: Cancellation);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 200,
            cancellationToken: Cancellation).Root!;

        Assert.Equal(0, Find(root, "term").Content.X);
        Assert.Equal(40, Find(root, "definition").Content.X);
    }

    [Fact]
    public void NestedMenuAndUnorderedListsUseExistingDepthAndMarginRules()
    {
        var root = UnorderedList(
            "<menu><li id=a><ul><li id=b><menu><li id=c></li></menu></li></ul></li></menu>",
            width: 180).Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(root, "a").DiscMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(root, "b").CircleMarker);
        Assert.Equal(new LayoutRect(112, 3, 3, 3), Find(root, "c").SquareMarker);
        Assert.Equal(10, Find(root, "c").Content.Height);
        var ordered = UnorderedList("<ol start=9><li id=a><menu><li id=b></li></menu></li><li id=c></li></ol>",
            width: 180).Root!;
        Assert.Equal("9.", Find(ordered, "a").TextMarker!.Run.Text);
        Assert.NotNull(Find(ordered, "b").CircleMarker);
        Assert.Equal("10.", Find(ordered, "c").TextMarker!.Run.Text);
    }

    [Fact]
    public void NestedDirUsesExistingDepthDependentMarkerRules()
    {
        var root = UnorderedList(
            "<dir><li id=a><ul><li id=b><dir><li id=c></li></dir></li></ul></li></dir>",
            width: 180).Root!;
        Assert.NotNull(Find(root, "a").DiscMarker);
        Assert.NotNull(Find(root, "b").CircleMarker);
        Assert.NotNull(Find(root, "c").SquareMarker);
        Assert.Equal(10, Find(root, "c").Content.Height);
    }

    [Fact]
    public void MenuNumericMarkersRetainIndependentCountersAndItemOverrides()
    {
        var root = UnorderedList("""
            <menu start=9 reversed type=square>
            <li id=first><menu><li id=nested></li><li id=nested-next></li></menu></li>
            <li id=reset value=4></li><li id=roman type=I></li><li id=hidden></li>
            <li id=suppressed></li><li id=last></li></menu>
            """, "menu{list-style-type:decimal-leading-zero}#hidden{display:none}#suppressed{list-style:none}").Root!;
        Assert.Equal("01.", Find(root, "first").TextMarker!.Run.Text);
        Assert.Equal("01.", Find(root, "nested").TextMarker!.Run.Text);
        Assert.Equal("02.", Find(root, "nested-next").TextMarker!.Run.Text);
        Assert.Equal("04.", Find(root, "reset").TextMarker!.Run.Text);
        Assert.Equal("V.", Find(root, "roman").TextMarker!.Run.Text);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Null(Find(root, "suppressed").TextMarker);
        Assert.Equal("07.", Find(root, "last").TextMarker!.Run.Text);
        var typeIsNotAHint = UnorderedList("<menu type=square><li id=x></li></menu>").Root!;
        Assert.NotNull(Find(typeIsNotAHint, "x").DiscMarker);
    }

    [Theory]
    [InlineData("<menu style='display:inline'></menu>")]
    [InlineData("<menu style='display:inline'><li>x</li></menu>")]
    [InlineData("<menu><li type=triangle>x</li></menu>")]
    [InlineData("<dir style='display:inline'><li>x</li></dir>")]
    [InlineData("<div><li>x</li></div>")]
    public void ListSupportKeepsUnsupportedContextsExplicit(string html) =>
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html));

    [Fact]
    public void MenuListScansUseExistingExactLimitsAndCancellation()
    {
        const string html = "<menu><li></li></menu>";
        Assert.NotNull(UnorderedList(html, options: new() { MaxBoxes = 4, MaxNodes = 5, MaxShapingCalls = 1 }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxBoxes = 3 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxNodes = 4 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<menu><li></li><li></li></menu>", options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var document = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Fact]
    public void SquareMarkersKeepOutsideGeometryForWrappedNestedAndEmptyItems()
    {
        var root = UnorderedList("<ul id=parent><li id=a>a b</li><li id=b></li></ul>",
            "#parent{list-style:square}", width: 50).Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");
        Assert.Equal(new LayoutRect(40, 0, 10, 20), first.Content);
        Assert.Equal(new LayoutRect(32, 3, 3, 3), first.SquareMarker);
        Assert.Equal(new LayoutRect(32, 23, 3, 3), second.SquareMarker);
        Assert.Null(first.DiscMarker);
        Assert.Null(first.TextMarker);
        Assert.Equal(2, first.Lines.Count);
        Assert.Equal("a b", first.Lines[0].Fragments[0].Source.Data);

        var nested = UnorderedList("<ul><li id=outer><ul><li id=inner></li></ul></li></ul>",
            "ul{list-style-type:square}").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(nested, "outer").SquareMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(nested, "inner").SquareMarker);
        Assert.Equal(10, Find(nested, "inner").Content.Height);
    }

    [Fact]
    public void SquareAndSuppressedMarkersDoNotAlterOrderedListNumbering()
    {
        var root = UnorderedList("<ol start=5><li id=a></li><li id=b></li><li id=c></li></ol>",
            "#a{list-style:square}#b{list-style:none}").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(root, "a").SquareMarker);
        Assert.Null(Find(root, "a").TextMarker);
        Assert.Null(Find(root, "b").SquareMarker);
        Assert.Null(Find(root, "b").TextMarker);
        Assert.Null(Find(root, "c").SquareMarker);
        Assert.Equal("7.", Find(root, "c").TextMarker!.Run.Text);
    }

    [Fact]
    public void SquareMarkersShareShapingBudgetsAndCancellation()
    {
        const string html = "<ul><li></li><li></li></ul>";
        const string css = "ul{list-style:square}";
        Assert.NotNull(UnorderedList(html, css, options: new() { MaxShapingCalls = 2 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(html, css, options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var doc = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, [new(css)], cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Fact]
    public void CircleMarkersKeepOutsideGeometryForWrappedNestedAndEmptyItems()
    {
        var root = UnorderedList("<ul id=parent><li id=a>a b</li><li id=b></li></ul>",
            "#parent{list-style:circle}", width: 50).Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");
        Assert.Equal(new LayoutRect(40, 0, 10, 20), first.Content);
        Assert.Equal(new LayoutRect(32, 3, 3, 3), first.CircleMarker);
        Assert.Equal(new LayoutRect(32, 23, 3, 3), second.CircleMarker);
        Assert.Null(first.DiscMarker);
        Assert.Null(first.SquareMarker);
        Assert.Null(first.TextMarker);
        Assert.Equal(2, first.Lines.Count);
        Assert.Equal("a b", first.Lines[0].Fragments[0].Source.Data);
        Assert.Equal(10, second.Content.Height);

        const string nestedHtml = "<ul id=outer-list><li id=outer><ul id=inner-list><li id=inner></li></ul></li></ul>";
        var nestedDefault = UnorderedList(nestedHtml, "#outer-list{list-style:square}").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(nestedDefault, "outer").SquareMarker);
        Assert.Null(Find(nestedDefault, "inner").DiscMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(nestedDefault, "inner").CircleMarker);
        var nestedCircle = UnorderedList(nestedHtml, "#outer-list,#inner-list{list-style-type:circle}").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(nestedCircle, "outer").CircleMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(nestedCircle, "inner").CircleMarker);
        Assert.Equal(10, Find(nestedCircle, "inner").Content.Height);
    }

    [Fact]
    public void CircleSuppressionAndHiddenItemsPreserveOrderedListNumbering()
    {
        var root = UnorderedList(
            "<ol start=5><li id=a></li><li id=b></li><li id=hidden></li><li id=block></li><li id=c></li></ol>",
            "#a{list-style:circle}#b{list-style:none}#hidden{display:none}#block{display:block;list-style:circle}").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(root, "a").CircleMarker);
        Assert.Null(Find(root, "a").TextMarker);
        Assert.Null(Find(root, "b").CircleMarker);
        Assert.Null(Find(root, "b").TextMarker);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Null(Find(root, "block").CircleMarker);
        Assert.Null(Find(root, "block").TextMarker);
        Assert.Null(Find(root, "c").CircleMarker);
        Assert.Equal("7.", Find(root, "c").TextMarker!.Run.Text);
    }

    [Fact]
    public void CircleMarkersShareShapingBudgetsAndCancellation()
    {
        const string html = "<ul><li></li><li></li></ul>";
        const string css = "ul{list-style:circle}";
        Assert.NotNull(UnorderedList(html, css, options: new() { MaxShapingCalls = 2 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(html, css, options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var doc = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, [new(css)], cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Fact]
    public void NestedEmptyAndWrappedUnorderedItemsRetainOneMarkerEach()
    {
        var nested = UnorderedList("<ul><li id=outer><ul><li id=inner></li></ul></li></ul>").Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(nested, "outer").DiscMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(nested, "inner").CircleMarker);
        Assert.Equal(10, Find(nested, "inner").Content.Height);
        var wrapped = Find(UnorderedList("<ul><li id=x>a b</li></ul>", width: 50).Root!, "x");
        Assert.Equal(2, wrapped.Lines.Count);
        Assert.Equal(new LayoutRect(32, 3, 3, 3), wrapped.DiscMarker);
    }

    [Fact]
    public void NestedDefaultMarkersUseDiscCircleThenSquareWithoutChangingGeometry()
    {
        var root = UnorderedList(
            "<ul><li id=a><ul><li id=b><ul><li id=c><ul><li id=d></li></ul></li></ul></li></ul></li></ul>",
            width: 200).Root!;
        Assert.Equal(new LayoutRect(32, 3, 3, 3), Find(root, "a").DiscMarker);
        Assert.Equal(new LayoutRect(72, 3, 3, 3), Find(root, "b").CircleMarker);
        Assert.Equal(new LayoutRect(112, 3, 3, 3), Find(root, "c").SquareMarker);
        Assert.Equal(new LayoutRect(152, 3, 3, 3), Find(root, "d").SquareMarker);
        Assert.Equal(10, root.Content.Height);
    }

    [Fact]
    public void NestedUaListMarginsDoNotInsertExtraVerticalGaps()
    {
        var document = HtmlParser.Parse(
            "<!doctype html><ul id=outer><li id=first>a<ul id=nested><li id=inner>b</li></ul></li><li id=next>c</li></ul>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document,
            [new("html,body{margin:0}*{font-size:10px;line-height:10px}")], cancellationToken: Cancellation);
        Assert.Empty(styles.Diagnostics);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 200, 200,
            cancellationToken: Cancellation).Root!;
        var first = Find(root, "first");
        var nested = Find(root, "nested");
        var inner = Find(root, "inner");
        var next = Find(root, "next");
        Assert.Equal(0, nested.Margin.Top);
        Assert.Equal(0, nested.Margin.Bottom);
        Assert.Equal(first.Lines[0].Bounds.Y + 10, inner.Content.Y);
        Assert.Equal(inner.Content.Y + 10, next.Content.Y);
        Assert.Equal(30, Find(root, "outer").Content.Height);
    }

    [Fact]
    public void HiddenAndSuppressedMarkersDoNotAppear()
    {
        var root = UnorderedList("<ul><li id=a>a</li><li id=b>b</li><li id=c>c</li></ul>",
            "#a{list-style-type:none} #b{display:none} #c{display:block}").Root!;
        Assert.Null(Find(root, "a").DiscMarker);
        Assert.Null(Find(root, "c").DiscMarker);
        Assert.Null(TryFind(root, "b"));
    }

    [Theory]
    [InlineData("<ol type=x><li>x</li></ol>")]
    [InlineData("<ol type=circle><li>x</li></ol>")]
    [InlineData("<ul type=1><li>x</li></ul>")]
    [InlineData("<ul type=a><li>x</li></ul>")]
    [InlineData("<ul type=i><li>x</li></ul>")]
    [InlineData("<ul type='circle '><li>x</li></ul>")]
    [InlineData("<ul type='di\u017fc'><li>x</li></ul>")]
    [InlineData("<ul><li type=x>x</li></ul>")]
    [InlineData("<li>x</li>")]
    public void UnimplementedListKindsRemainExplicitFailures(string html) =>
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html));

    [Theory]
    [InlineData("<ol type=circle><li>x</li></ol>")]
    [InlineData("<ul type=triangle><li>x</li></ul>")]
    [InlineData("<ul type=A><li>x</li></ul>")]
    [InlineData("<ul type=I><li>x</li></ul>")]
    [InlineData("<ul><li type=x>x</li></ul>")]
    public void CircleCssDoesNotEnableUnsupportedLegacyHtmlTypeAttributes(string html) =>
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html, "ul,ol,li{list-style:circle}"));

    [Theory]
    [InlineData("<ul type=DISC><li id=x></li></ul>", "disc")]
    [InlineData("<ul type=CiRcLe><li id=x></li></ul>", "circle")]
    [InlineData("<ul type=square><li id=x></li></ul>", "square")]
    [InlineData("<ul type=none><li id=x></li></ul>", "none")]
    [InlineData("<ol><li id=x type=circle></li></ol>", "circle")]
    [InlineData("<ol><li id=x type=square></li></ol>", "square")]
    [InlineData("<ul><li id=x type=1></li></ul>", "decimal")]
    public void ListTypeHintsProduceTheCorrespondingMarkers(string html, string marker)
    {
        var item = Find(UnorderedList(html).Root!, "x");
        Assert.Equal(marker == "disc", item.DiscMarker is not null);
        Assert.Equal(marker == "circle", item.CircleMarker is not null);
        Assert.Equal(marker == "square", item.SquareMarker is not null);
        Assert.Equal(marker == "decimal", item.TextMarker is not null);
        if (marker == "decimal") { Assert.Equal("1.", item.TextMarker!.Run.Text); }
    }

    [Fact]
    public void ListTypeHintsPreserveNumberingAndAuthorOverrides()
    {
        var root = UnorderedList("""
            <ol start=5><li id=a type=circle></li><li id=b type=none></li>
            <li id=c type=1></li><li id=d></li></ol>
            """).Root!;
        Assert.NotNull(Find(root, "a").CircleMarker);
        Assert.Null(Find(root, "b").TextMarker);
        Assert.Null(Find(root, "b").DiscMarker);
        Assert.Null(Find(root, "b").CircleMarker);
        Assert.Null(Find(root, "b").SquareMarker);
        Assert.Equal("7.", Find(root, "c").TextMarker!.Run.Text);
        Assert.Equal("8.", Find(root, "d").TextMarker!.Run.Text);
        var overridden = UnorderedList("<ul type=square><li id=x></li></ul>",
            "ul{list-style-type:circle}").Root!;
        Assert.NotNull(Find(overridden, "x").CircleMarker);
        Assert.Null(Find(overridden, "x").SquareMarker);
    }

    [Fact]
    public void CircleCssDoesNotEnableArbitraryListItemElements() =>
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<ul><div>x</div></ul>", "div{display:list-item;list-style:circle}"));

    [Fact]
    public void EmptyUnorderedListMarkersChargeShapingBudgetsAndHonorCancellation()
    {
        Assert.NotNull(UnorderedList("<ul><li></li></ul>", options: new() { MaxShapingCalls = 1 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<ul><li></li><li></li></ul>", options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var doc = HtmlParser.Parse("<ul><li>x</li></ul>", cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Fact]
    public void OrderedListMarkersUseShapedDecimalsOutsideTheFirstBaseline()
    {
        var root = UnorderedList("<ol type=1 start=9><li id=a>a b</li><li id=b></li></ol>", width: 50).Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");
        var marker = Assert.IsType<LayoutTextMarker>(first.TextMarker);
        Assert.Equal("9.", marker.Run.Text);
        Assert.Equal(25, marker.X);
        Assert.Equal(8, marker.Baseline);
        Assert.Equal(2, first.Lines.Count);
        Assert.Equal("10.", second.TextMarker!.Run.Text);
        Assert.Equal(20, second.TextMarker.X);
        Assert.Equal(28, second.TextMarker.Baseline);
        Assert.Equal(10, second.Content.Height);
        Assert.Null(first.DiscMarker);
        Assert.Equal("a", first.Lines[0].Fragments[0].Source.Data[..1]);
    }

    [Theory]
    [InlineData("", "1.", "2.", "3.")]
    [InlineData("start=' \t+004tail'", "4.", "5.", "6.")]
    [InlineData("start='-2'", "-2.", "-1.", "0.")]
    [InlineData("start='x'", "1.", "2.", "3.")]
    [InlineData("reversed", "3.", "2.", "1.")]
    [InlineData("reversed=false start=7", "7.", "6.", "5.")]
    [InlineData("reversed start='-'", "3.", "2.", "1.")]
    public void OrderedListStartingValuesFollowHtmlIntegerParsing(string attributes, string a, string b, string c)
    {
        var root = UnorderedList($"<ol {attributes}><li id=a></li><li id=b></li><li id=c></li></ol>").Root!;
        Assert.Equal(new[] { a, b, c }, new[] { "a", "b", "c" }.Select(id => Find(root, id).TextMarker!.Run.Text));
    }

    [Fact]
    public void ReversedNumberingCountsOnlyRenderedListItemsAndValueResetsTheSequence()
    {
        var root = UnorderedList("""
            <ol reversed><li id=a></li><li id=hidden value=100></li><li id=block value=200></li>
            <li id=b value='-3suffix'></li><li id=c></li><li id=d></li></ol>
            """, "#hidden{display:none} #block{display:block} #a{list-style-type:none}").Root!;
        Assert.Null(Find(root, "a").TextMarker);
        Assert.Null(Find(root, "block").TextMarker);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Equal("-3.", Find(root, "b").TextMarker!.Run.Text);
        Assert.Equal("-4.", Find(root, "c").TextMarker!.Run.Text);
        Assert.Equal("-5.", Find(root, "d").TextMarker!.Run.Text);
        var counted = UnorderedList("<ol reversed><li id=a></li><li id=b></li><li id=c></li></ol>",
            "#b{display:none}").Root!;
        Assert.Equal("2.", Find(counted, "a").TextMarker!.Run.Text);
        Assert.Equal("1.", Find(counted, "c").TextMarker!.Run.Text);
    }

    [Fact]
    public void NestedListCountersAreIndependentAndDecimalOverridesWorkOnUnorderedLists()
    {
        var root = UnorderedList("""
            <ol start=5><li id=a><ul><li id=circle></li></ul>
            <ol reversed><li id=nested></li><li></li></ol></li><li id=b></li></ol>
            <ul id=decimal><li value=8 id=c></li><li id=d></li></ul>
            """, "#decimal{list-style-type:decimal}").Root!;
        Assert.Equal("5.", Find(root, "a").TextMarker!.Run.Text);
        Assert.Equal("6.", Find(root, "b").TextMarker!.Run.Text);
        Assert.Equal("2.", Find(root, "nested").TextMarker!.Run.Text);
        Assert.NotNull(Find(root, "circle").CircleMarker);
        Assert.Equal("8.", Find(root, "c").TextMarker!.Run.Text);
        Assert.Equal("9.", Find(root, "d").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData("start=2147483648", "")]
    [InlineData("start=-2147483649", "")]
    [InlineData("", "value=999999999999999999999")]
    public void OutOfRangeNumberingFailsVisibly(string listAttributes, string itemAttributes) =>
        Assert.Throws<LayoutLimitException>(() => UnorderedList($"<ol {listAttributes}><li {itemAttributes}></li></ol>"));

    [Fact]
    public void DecimalMarkersChargeExactTextGlyphAndShapingLimits()
    {
        const string html = "<ol><li></li></ol>";
        Assert.NotNull(UnorderedList(html, options: new() { MaxTextCharacters = 2, MaxShapedGlyphs = 2, MaxShapingCalls = 1 }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxTextCharacters = 1 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxShapedGlyphs = 1 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList("<ol><li></li><li></li></ol>",
            options: new() { MaxShapingCalls = 1 }));
        Assert.Equal("2147483648.", Find(UnorderedList("<ol start=2147483647><li></li><li id=x></li></ol>").Root!, "x").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData(1, "a.", "A.")]
    [InlineData(26, "z.", "Z.")]
    [InlineData(27, "aa.", "AA.")]
    [InlineData(52, "az.", "AZ.")]
    [InlineData(53, "ba.", "BA.")]
    [InlineData(702, "zz.", "ZZ.")]
    [InlineData(703, "aaa.", "AAA.")]
    [InlineData(3999, "ewu.", "EWU.")]
    [InlineData(4000, "ewv.", "EWV.")]
    [InlineData(2147483647, "fxshrxw.", "FXSHRXW.")]
    public void AlphabeticMarkersUseBijectiveBase26ForBothCases(int value, string lower, string upper)
    {
        var html = $"<ol start={value}><li id=x></li></ol>";
        var lowerRoot = UnorderedList(html, "ol{list-style-type:lower-alpha}").Root!;
        var upperRoot = UnorderedList(html, "ol{list-style-type:upper-alpha}").Root!;
        Assert.Equal(lower, Find(lowerRoot, "x").TextMarker!.Run.Text);
        Assert.Equal(upper, Find(upperRoot, "x").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData("lower-alpha", "aa.")]
    [InlineData("lower-latin", "aa.")]
    [InlineData("upper-alpha", "AA.")]
    [InlineData("upper-latin", "AA.")]
    public void AlphabeticAliasesShareOutsideGeometryAndSupportUnorderedItems(string style, string expected)
    {
        var root = UnorderedList("<ul><li id=x value=27></li></ul>", "ul{list-style:" + style + "}").Root!;
        var item = Find(root, "x");
        Assert.Equal(expected, item.TextMarker!.Run.Text);
        Assert.Equal(20, item.TextMarker.X);
        Assert.Equal(8, item.TextMarker.Baseline);
        Assert.Null(item.DiscMarker);
        Assert.Empty(item.Lines);
        Assert.Equal(10, item.Content.Height);
    }

    [Theory]
    [InlineData("-2147483648", "-2147483648.")]
    [InlineData("-2", "-2.")]
    [InlineData("0", "0.")]
    public void AlphabeticMarkersFallBackToDecimalForNonpositiveOrdinals(string start, string expected)
    {
        var lower = UnorderedList($"<ol type=a start={start}><li id=x></li></ol>").Root!;
        var upper = UnorderedList($"<ol type=A start={start}><li id=x></li></ol>").Root!;
        Assert.Equal(expected, Find(lower, "x").TextMarker!.Run.Text);
        Assert.Equal(expected, Find(upper, "x").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData("lower-alpha")]
    [InlineData("lower-latin")]
    [InlineData("upper-alpha")]
    [InlineData("upper-latin")]
    public void AlphabeticCssAliasesAlsoUseDecimalFallbackOnUnorderedItems(string style)
    {
        var root = UnorderedList("<ul><li value=0 id=zero></li><li value=-1 id=negative></li></ul>",
            "ul{list-style:" + style + "}").Root!;
        Assert.Equal("0.", Find(root, "zero").TextMarker!.Run.Text);
        Assert.Equal("-1.", Find(root, "negative").TextMarker!.Run.Text);
    }

    [Fact]
    public void AlphabeticHintsPreserveReversedNumberingOverridesAndNestedCounters()
    {
        var root = UnorderedList("""
            <ol type=A reversed start=29>
            <li id=first><ol type=a start=26><li id=nested></li><li id=nested-next></li></ol></li>
            <li id=lower type=a value=27></li><li id=hidden></li><li id=none></li>
            <li id=next></li><li id=decimal type=1 value=0></li><li id=negative></li></ol>
            """, "#hidden{display:none}#none{list-style:none}").Root!;
        Assert.Equal("AC.", Find(root, "first").TextMarker!.Run.Text);
        Assert.Equal("z.", Find(root, "nested").TextMarker!.Run.Text);
        Assert.Equal("aa.", Find(root, "nested-next").TextMarker!.Run.Text);
        Assert.Equal("aa.", Find(root, "lower").TextMarker!.Run.Text);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Null(Find(root, "none").TextMarker);
        Assert.Equal("Y.", Find(root, "next").TextMarker!.Run.Text);
        Assert.Equal("0.", Find(root, "decimal").TextMarker!.Run.Text);
        Assert.Equal("-1.", Find(root, "negative").TextMarker!.Run.Text);
        var beyondInt = UnorderedList("<ol type=A start=2147483647><li></li><li id=x></li></ol>").Root!;
        Assert.Equal("FXSHRXX.", Find(beyondInt, "x").TextMarker!.Run.Text);
        var overridden = UnorderedList("<ol type=a><li id=x></li></ol>", "ol{list-style:upper-latin}").Root!;
        Assert.Equal("A.", Find(overridden, "x").TextMarker!.Run.Text);
    }

    [Fact]
    public void AlphabeticMarkersChargeExactTextGlyphAndShapingBudgets()
    {
        const string html = "<ol type=a start=27><li></li></ol>";
        Assert.NotNull(UnorderedList(html, options: new()
        {
            MaxTextCharacters = 5,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 1
        }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxTextCharacters = 4 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<ol type=a><li></li><li></li></ol>", options: new() { MaxShapingCalls = 1 }));
        const string large = "<ol type=a start=2147483647><li></li></ol>";
        Assert.NotNull(UnorderedList(large, options: new() { MaxTextCharacters = 18 }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(large, options: new() { MaxTextCharacters = 17 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var document = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Theory]
    [InlineData("-2147483648", "-2147483648.")]
    [InlineData("-11", "-11.")]
    [InlineData("-10", "-10.")]
    [InlineData("-9", "-9.")]
    [InlineData("-1", "-1.")]
    [InlineData("0", "00.")]
    [InlineData("1", "01.")]
    [InlineData("9", "09.")]
    [InlineData("10", "10.")]
    [InlineData("99", "99.")]
    [InlineData("100", "100.")]
    [InlineData("2147483647", "2147483647.")]
    public void LeadingZeroMarkersPadTheEntireRepresentationToTwoCharacters(string start, string expected)
    {
        var root = UnorderedList($"<ol start={start}><li id=x></li></ol>",
            "ol{list-style-type:decimal-leading-zero}").Root!;
        Assert.Equal(expected, Find(root, "x").TextMarker!.Run.Text);
    }

    [Fact]
    public void LeadingZeroMarkersCoverEveryValueAroundThePaddingBoundary()
    {
        var html = "<ol id=list start=-10>" + string.Concat(Enumerable.Repeat("<li></li>", 21)) + "</ol>";
        var list = Find(UnorderedList(html, "ol{list-style:decimal-leading-zero}").Root!, "list");
        string[] expected =
        [
            "-10.", "-9.", "-8.", "-7.", "-6.", "-5.", "-4.", "-3.", "-2.", "-1.",
            "00.", "01.", "02.", "03.", "04.", "05.", "06.", "07.", "08.", "09.", "10."
        ];
        Assert.Equal(expected, list.Children.Select(item => item.TextMarker!.Run.Text));
    }

    [Fact]
    public void LeadingZeroMarkersPreserveReversedAndNestedNumbering()
    {
        var root = UnorderedList("""
            <ol reversed start=2>
            <li id=first><ol><li id=nested></li><li id=nested-next></li></ol></li>
            <li id=zero value=0></li><li id=hidden></li><li id=none></li>
            <li id=negative></li><li id=reset value=9></li><li id=last></li></ol>
            """, "ol{list-style:decimal-leading-zero}#hidden{display:none}#none{list-style:none}").Root!;
        Assert.Equal("02.", Find(root, "first").TextMarker!.Run.Text);
        Assert.Equal("01.", Find(root, "nested").TextMarker!.Run.Text);
        Assert.Equal("02.", Find(root, "nested-next").TextMarker!.Run.Text);
        Assert.Equal("00.", Find(root, "zero").TextMarker!.Run.Text);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Null(Find(root, "none").TextMarker);
        Assert.Equal("-2.", Find(root, "negative").TextMarker!.Run.Text);
        Assert.Equal("09.", Find(root, "reset").TextMarker!.Run.Text);
        Assert.Equal("08.", Find(root, "last").TextMarker!.Run.Text);
        var beyondInt = UnorderedList("<ol start=2147483647><li></li><li id=x></li></ol>",
            "ol{list-style-type:decimal-leading-zero}").Root!;
        Assert.Equal("2147483648.", Find(beyondInt, "x").TextMarker!.Run.Text);
    }

    [Fact]
    public void LeadingZeroStyleWorksOnUnorderedItemsWithOutsideTextGeometry()
    {
        var root = UnorderedList("<ul><li id=x value=9></li></ul>",
            "ul{list-style:decimal-leading-zero}").Root!;
        var item = Find(root, "x");
        Assert.Equal("09.", item.TextMarker!.Run.Text);
        Assert.Equal(20, item.TextMarker.X);
        Assert.Equal(8, item.TextMarker.Baseline);
        Assert.Null(item.DiscMarker);
        Assert.Empty(item.Lines);
        Assert.Equal(10, item.Content.Height);
    }

    [Theory]
    [InlineData("<ol type=decimal-leading-zero><li>x</li></ol>")]
    [InlineData("<ol><li type=decimal-leading-zero>x</li></ol>")]
    public void LeadingZeroCssDoesNotEnableUnsupportedHtmlTypeAttributes(string html) =>
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html, "ol,li{list-style:decimal-leading-zero}"));

    [Fact]
    public void LeadingZeroMarkersChargeExactTextGlyphAndShapingBudgets()
    {
        const string html = "<ol><li></li></ol>";
        const string css = "ol{list-style:decimal-leading-zero}";
        Assert.NotNull(UnorderedList(html, css, options: new()
        {
            MaxTextCharacters = 3,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 1
        }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, css, options: new() { MaxTextCharacters = 2 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, css, options: new() { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<ol><li></li><li></li></ol>", css, options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var document = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, [new(css)], cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Theory]
    [InlineData(1, "i.", "I.")]
    [InlineData(3, "iii.", "III.")]
    [InlineData(4, "iv.", "IV.")]
    [InlineData(5, "v.", "V.")]
    [InlineData(8, "viii.", "VIII.")]
    [InlineData(9, "ix.", "IX.")]
    [InlineData(10, "x.", "X.")]
    [InlineData(14, "xiv.", "XIV.")]
    [InlineData(19, "xix.", "XIX.")]
    [InlineData(40, "xl.", "XL.")]
    [InlineData(49, "xlix.", "XLIX.")]
    [InlineData(90, "xc.", "XC.")]
    [InlineData(99, "xcix.", "XCIX.")]
    [InlineData(400, "cd.", "CD.")]
    [InlineData(944, "cmxliv.", "CMXLIV.")]
    [InlineData(1949, "mcmxlix.", "MCMXLIX.")]
    [InlineData(1999, "mcmxcix.", "MCMXCIX.")]
    [InlineData(3888, "mmmdccclxxxviii.", "MMMDCCCLXXXVIII.")]
    [InlineData(3999, "mmmcmxcix.", "MMMCMXCIX.")]
    public void RomanMarkersUseThePredefinedAdditiveStyles(int value, string lower, string upper)
    {
        var html = $"<ol start={value}><li id=x></li></ol>";
        var lowerRoot = UnorderedList(html, "ol{list-style-type:lower-roman}").Root!;
        var upperRoot = UnorderedList(html, "ol{list-style-type:upper-roman}").Root!;
        Assert.Equal(lower, Find(lowerRoot, "x").TextMarker!.Run.Text);
        Assert.Equal(upper, Find(upperRoot, "x").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData("lower-roman", false)]
    [InlineData("upper-roman", true)]
    public void RomanMarkersMatchAnIndependentPlaceValueTableAcrossTheirEntireRange(string style, bool upper)
    {
        string[] thousands = ["", "M", "MM", "MMM"];
        string[] hundreds = ["", "C", "CC", "CCC", "CD", "D", "DC", "DCC", "DCCC", "CM"];
        string[] tens = ["", "X", "XX", "XXX", "XL", "L", "LX", "LXX", "LXXX", "XC"];
        string[] ones = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"];
        var html = "<ol id=list>" + string.Concat(Enumerable.Repeat("<li></li>", 3999)) + "</ol>";
        var list = Find(UnorderedList(html, "ol{list-style-type:" + style + "}").Root!, "list");
        Assert.Equal(3999, list.Children.Count);
        for (var value = 1; value <= 3999; value++)
        {
            var expected = thousands[value / 1000] + hundreds[value / 100 % 10]
                + tens[value / 10 % 10] + ones[value % 10] + ".";
            Assert.Equal(upper ? expected : expected.ToLowerInvariant(), list.Children[value - 1].TextMarker!.Run.Text);
        }
    }

    [Theory]
    [InlineData("-2147483648", "-2147483648.")]
    [InlineData("-1", "-1.")]
    [InlineData("0", "0.")]
    [InlineData("4000", "4000.")]
    [InlineData("2147483647", "2147483647.")]
    public void RomanMarkersUseDecimalFallbackOutsideThePredefinedRange(string start, string expected)
    {
        var lower = UnorderedList($"<ol type=i start={start}><li id=x></li></ol>").Root!;
        var upper = UnorderedList($"<ol type=I start={start}><li id=x></li></ol>").Root!;
        Assert.Equal(expected, Find(lower, "x").TextMarker!.Run.Text);
        Assert.Equal(expected, Find(upper, "x").TextMarker!.Run.Text);
    }

    [Theory]
    [InlineData("lower-roman")]
    [InlineData("upper-roman")]
    public void RomanCssStylesUseDecimalFallbackOnUnorderedItems(string style)
    {
        var root = UnorderedList("<ul><li value=0 id=zero></li><li value=4000 id=large></li></ul>",
            "ul{list-style:" + style + "}").Root!;
        Assert.Equal("0.", Find(root, "zero").TextMarker!.Run.Text);
        Assert.Equal("4000.", Find(root, "large").TextMarker!.Run.Text);
    }

    [Fact]
    public void RomanHintsPreserveReversedNumberingOverridesAndNestedCounters()
    {
        var root = UnorderedList("""
            <ol type=I reversed start=11>
            <li id=first><ol type=i start=3><li id=nested></li><li id=nested-next></li></ol></li>
            <li id=lower type=i value=4></li><li id=hidden></li><li id=none></li>
            <li id=next></li><li id=alpha type=a value=27></li><li id=last></li></ol>
            """, "#hidden{display:none}#none{list-style:none}").Root!;
        Assert.Equal("XI.", Find(root, "first").TextMarker!.Run.Text);
        Assert.Equal("iii.", Find(root, "nested").TextMarker!.Run.Text);
        Assert.Equal("iv.", Find(root, "nested-next").TextMarker!.Run.Text);
        Assert.Equal("iv.", Find(root, "lower").TextMarker!.Run.Text);
        Assert.Null(TryFind(root, "hidden"));
        Assert.Null(Find(root, "none").TextMarker);
        Assert.Equal("II.", Find(root, "next").TextMarker!.Run.Text);
        Assert.Equal("aa.", Find(root, "alpha").TextMarker!.Run.Text);
        Assert.Equal("XXVI.", Find(root, "last").TextMarker!.Run.Text);
        var boundary = UnorderedList("<ol type=I start=3999><li id=a></li><li id=b></li></ol>").Root!;
        Assert.Equal("MMMCMXCIX.", Find(boundary, "a").TextMarker!.Run.Text);
        Assert.Equal("4000.", Find(boundary, "b").TextMarker!.Run.Text);
        var beyondInt = UnorderedList("<ol type=i start=2147483647><li></li><li id=x></li></ol>").Root!;
        Assert.Equal("2147483648.", Find(beyondInt, "x").TextMarker!.Run.Text);
        var overridden = UnorderedList("<ol type=i><li id=x></li></ol>", "ol{list-style:upper-roman}").Root!;
        Assert.Equal("I.", Find(overridden, "x").TextMarker!.Run.Text);
    }

    [Fact]
    public void RomanStyleWorksOnUnorderedItemsWithOutsideTextGeometry()
    {
        var root = UnorderedList("<ul><li id=x value=49></li></ul>", "ul{list-style:upper-roman}").Root!;
        var item = Find(root, "x");
        Assert.Equal("XLIX.", item.TextMarker!.Run.Text);
        Assert.Equal(10, item.TextMarker.X);
        Assert.Equal(8, item.TextMarker.Baseline);
        Assert.Null(item.DiscMarker);
        Assert.Empty(item.Lines);
        Assert.Equal(10, item.Content.Height);
    }

    [Fact]
    public void RomanMarkersChargeExactTextGlyphAndShapingBudgets()
    {
        const string html = "<ol type=I start=3888><li></li></ol>";
        Assert.NotNull(UnorderedList(html, options: new()
        {
            MaxTextCharacters = 20,
            MaxShapedGlyphs = 16,
            MaxShapingCalls = 1
        }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxTextCharacters = 19 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxShapedGlyphs = 15 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<ol type=i><li></li><li></li></ol>", options: new() { MaxShapingCalls = 1 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var document = HtmlParser.Parse(html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, cancellationToken: Cancellation);
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 100, cancellationToken: canceled.Token));
    }

    [Fact]
    public void AutomaticTablesShrinkToIntrinsicColumnsAndKeepExactSeparatedGeometry()
    {
        var root = UnorderedList("<table id=t><tr><td id=a>aa bb</td><td id=b>x</td></tr>"
            + "<tr><td id=c>cccc</td><td>yy</td></tr></table>").Root!;
        Assert.Equal(new LayoutRect(0, 0, 45, 30), Find(root, "t").Content);
        Assert.Equal(new LayoutRect(2, 2, 27, 12), Find(root, "a").BorderBox);
        Assert.Equal(new LayoutRect(3, 3, 25, 10), Find(root, "a").Content);
        Assert.Equal(new LayoutRect(31, 2, 12, 12), Find(root, "b").BorderBox);
        Assert.Equal(16, Find(root, "c").BorderBox.Y);
        Assert.Single(Find(root, "a").Lines);
    }

    [Theory]
    [InlineData(30, 40, 22, 40)]
    [InlineData(40, 40, 22, 40)]
    [InlineData(42.5, 42.5, 24.5, 40)]
    [InlineData(45, 45, 27, 30)]
    public void AutomaticTablesInterpolateColumnsWrapAndOverflowAtTheirIntrinsicMinimum(
        double viewport, double tableWidth, double columnWidth, double height)
    {
        var root = UnorderedList("<table id=t><tr><td id=a>aa bb</td><td>x</td></tr>"
            + "<tr><td>cccc</td><td>yy</td></tr></table>", width: viewport).Root!;
        Assert.Equal(tableWidth, Find(root, "t").Content.Width);
        Assert.Equal(columnWidth, Find(root, "a").BorderBox.Width);
        Assert.Equal(height, Find(root, "t").Content.Height);
    }

    [Fact]
    public void HtmlTableWidthHintSetsAnAbsoluteTableWidthMinimum()
    {
        var root = UnorderedList("<table id=t width=60><tr><td>x</td></tr></table>").Root!;

        Assert.Equal(60, Find(root, "t").Content.Width);
    }

    [Fact]
    public void HtmlTablePercentageWidthHintUsesTheContainingBlockWidth()
    {
        var root = UnorderedList("<table id=t width='50%'><tr><td>x</td></tr></table>", width: 100).Root!;

        Assert.Equal(50, Find(root, "t").Content.Width);
    }

    [Fact]
    public void AuthorCssOverridesHtmlTableWidthHint()
    {
        var root = UnorderedList("<table id=t width=80><tr><td>x</td></tr></table>", "table{width:40px}").Root!;

        Assert.Equal(40, Find(root, "t").Content.Width);
    }

    [Fact]
    public void ColumnWidthsRaiseTrackMinimumAndMaximumWidths()
    {
        const string html = """
            <table id=t><colgroup><col style="width:30px"><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(43, Find(root, "t").Content.Width);
        Assert.Equal(30, Find(root, "a").BorderBox.Width);
        Assert.Equal(7, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void RelativeColumnWidthsUseTheirComputedPixelValues()
    {
        const string html = """
            <table id=t><colgroup><col style="width:2em"></colgroup>
            <tr><td id=a>x</td></tr></table>
            """;
        var root = UnorderedList(html, "table{font-size:10px}").Root!;

        Assert.Equal(24, Find(root, "t").Content.Width);
        Assert.Equal(20, Find(root, "a").BorderBox.Width);
    }

    [Fact]
    public void ColumnSpanAppliesItsWidthToEveryGeneratedTrack()
    {
        const string html = """
            <table id=t><colgroup><col span=2 style="width:15px"></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(36, Find(root, "t").Content.Width);
        Assert.Equal(15, Find(root, "a").BorderBox.Width);
        Assert.Equal(15, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void ColumnGroupWidthIsDistributedAcrossItsColumns()
    {
        const string html = """
            <table id=t><colgroup style="width:45pt"><col><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(66, Find(root, "t").Content.Width);
        Assert.Equal(30, Find(root, "a").BorderBox.Width);
        Assert.Equal(30, Find(root, "b").BorderBox.Width);
    }

    [Theory]
    [InlineData(100, 81, 13)]
    [InlineData(120, 98.5, 15.5)]
    public void PercentageColumnWidthsConstrainTracksAgainstDefiniteTableWidth(
        double tableWidth, double expectedFirstWidth, double expectedSecondWidth)
    {
        const string html = """
            <table id=t><colgroup><col style="width:75%"><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html, $"table{{width:{tableWidth}px}}").Root!;

        Assert.Equal(tableWidth, Find(root, "t").Content.Width);
        Assert.Equal(expectedFirstWidth, Find(root, "a").BorderBox.Width);
        Assert.Equal(expectedSecondWidth, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void PercentageColumnGroupWidthIsDistributedAcrossItsTracks()
    {
        const string html = """
            <table id=t><colgroup style="width:80%"><col><col></colgroup>
            <colgroup><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td><td id=c>z</td></tr></table>
            """;
        var root = UnorderedList(html, "table{width:100px}").Root!;

        Assert.Equal(100, Find(root, "t").Content.Width);
        Assert.Equal(41 + 2.0 / 3, Find(root, "a").BorderBox.Width);
        Assert.Equal(41 + 2.0 / 3, Find(root, "b").BorderBox.Width);
        Assert.Equal(8 + 2.0 / 3, Find(root, "c").BorderBox.Width);
    }

    [Fact]
    public void AutomaticTablePercentageColumnWidthResolvesAgainstFinalTableWidth()
    {
        const string html = """
            <table id=t><colgroup><col style="width:75%"><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(52, Find(root, "t").Content.Width, 10);
        Assert.Equal(39, Find(root, "a").BorderBox.Width, 10);
        Assert.Equal(7, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void AutomaticTablePercentageColumnGroupWidthIncludesColumnConstraints()
    {
        const string html = """
            <table id=t><colgroup style="width:80%"><col style="width:60%"><col></colgroup>
            <colgroup><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td><td id=c>z</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(75, Find(root, "t").Content.Width, 10);
        Assert.True(Find(root, "a").BorderBox.Width >= 45);
        Assert.True(Find(root, "a").BorderBox.Width + Find(root, "b").BorderBox.Width >= 60);
        Assert.Equal(7, Find(root, "c").BorderBox.Width);
    }

    [Fact]
    public void AutomaticTablePercentageColumnGroupWidthResolvesAgainstFinalTableWidth()
    {
        const string html = """
            <table id=t><colgroup style="width:80%"><col><col></colgroup>
            <colgroup><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td><td id=c>z</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;

        Assert.Equal(75, Find(root, "t").Content.Width, 10);
        Assert.True(Find(root, "a").BorderBox.Width + Find(root, "b").BorderBox.Width >= 60);
    }

    [Theory]
    [InlineData("<col style='width:100%'><col>")]
    [InlineData("<col style='width:120%'><col>")]
    [InlineData("<col style='width:75%'><col style='width:75%'>")]
    [InlineData("<colgroup style='width:120%'><col><col></colgroup>")]
    public void AutomaticTablePercentageConstraintsWithoutFiniteSolutionFailExplicitly(string columns)
    {
        var html = $"<table><colgroup>{columns}</colgroup><tr><td>x</td><td>y</td></tr></table>";

        var exception = Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html));

        Assert.Equal("Automatic table percentage width constraints cannot be satisfied.", exception.Message);
    }

    [Fact]
    public void AutomaticTablePercentageWidthSolveUsesTheSharedColumnOperationLimit()
    {
        const string html = """
            <table><colgroup><col style="width:75%"><col></colgroup>
            <tr><td>x</td><td>y</td></tr></table>
            """;

        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(html, options: new() { MaxTableColumnOperations = 100 }));
    }

    [Fact]
    public void PercentageColumnWidthUsesResolvedPercentageTableWidth()
    {
        const string html = """
            <table id=t><colgroup><col style="width:50%"><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html, "table{width:100%}", width: 100).Root!;

        Assert.Equal(100, Find(root, "t").Content.Width);
        Assert.Equal(68.5, Find(root, "a").BorderBox.Width);
        Assert.Equal(25.5, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void AutomaticTablesDistributeSpanningCellIntrinsicConstraintsAcrossCoveredColumns()
    {
        const string html = """
            <table id=t><tr><td id=span colspan=2>aaaa aa</td></tr>
            <tr><td id=a>a</td><td id=b>b</td></tr></table>
            """;
        const string css = "table{border-spacing:2px}";
        var root = UnorderedList(html, css).Root!;
        var span = Find(root, "span");
        var first = Find(root, "a");
        var second = Find(root, "b");

        Assert.Equal(span.BorderBox.X, first.BorderBox.X);
        Assert.Equal(first.BorderBox.Width, second.BorderBox.Width);
        Assert.Equal(first.BorderBox.X + first.BorderBox.Width + 2, second.BorderBox.X);
        Assert.Equal(first.BorderBox.Width + second.BorderBox.Width + 2, span.BorderBox.Width);

        var narrow = UnorderedList(html, css, width: 20).Root!;
        Assert.Equal(26, Find(narrow, "t").Content.Width);
        Assert.Equal(22, Find(narrow, "span").BorderBox.Width);
        Assert.Equal(10, Find(narrow, "a").BorderBox.Width);
        Assert.Equal(10, Find(narrow, "b").BorderBox.Width);
    }

    [Fact]
    public void TablesUseIndependentHorizontalAndVerticalBorderSpacing()
    {
        const string html = """
            <table id=t><tr><td id=a>x</td><td id=b>y</td></tr>
            <tr><td id=c>z</td><td id=d>w</td></tr></table>
            """;
        var root = UnorderedList(html, "table{border-spacing:3px 7px}").Root!;
        var first = Find(root, "a").BorderBox;

        Assert.Equal(23, Find(root, "t").Content.Width);
        Assert.Equal(first.X + first.Width + 3, Find(root, "b").BorderBox.X);
        Assert.Equal(first.Y + first.Height + 7, Find(root, "c").BorderBox.Y);
    }

    [Fact]
    public void TableCellspacingAttributeAddsEqualHorizontalAndVerticalGaps()
    {
        const string html = """
            <table id=t cellspacing="5"><tr><td id=a>x</td><td id=b>y</td></tr>
            <tr><td id=c>z</td><td id=d>w</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;
        var first = Find(root, "a").BorderBox;

        Assert.Equal(first.X + first.Width + 5, Find(root, "b").BorderBox.X);
        Assert.Equal(first.Y + first.Height + 5, Find(root, "c").BorderBox.Y);
    }

    [Fact]
    public void InvalidTableCellspacingAttributeIsIgnoredByLayout()
    {
        const string html = """
            <table id=t cellspacing="-5"><tr><td id=a>x</td><td id=b>y</td></tr>
            <tr><td id=c>z</td><td id=d>w</td></tr></table>
            """;
        var root = UnorderedList(html).Root!;
        var first = Find(root, "a").BorderBox;

        Assert.Equal(first.X + first.Width + 2, Find(root, "b").BorderBox.X);
        Assert.Equal(first.Y + first.Height + 2, Find(root, "c").BorderBox.Y);
    }

    [Fact]
    public void TableCellpaddingAttributeAddsUniformPaddingToAssociatedCells()
    {
        var root = UnorderedList("""
            <table cellpadding="4"><tbody><tr>
            <td id=cell>x</td><th id=header>y</th>
            </tr></tbody></table>
            """).Root!;

        foreach (var id in new[] { "cell", "header" })
        {
            var cell = Find(root, id);
            Assert.Equal(4, cell.Content.X - cell.BorderBox.X);
            Assert.Equal(4, cell.Content.Y - cell.BorderBox.Y);
            Assert.Equal(4, cell.BorderBox.X + cell.BorderBox.Width - cell.Content.X - cell.Content.Width);
            Assert.Equal(4, cell.BorderBox.Y + cell.BorderBox.Height - cell.Content.Y - cell.Content.Height);
        }
    }

    [Fact]
    public void TableBorderAttributeMatchesEquivalentCssAndZeroRemainsUnbordered()
    {
        const string html = "<table id=t><tr><td id=cell>x</td></tr></table>";
        var attributeBorder = UnorderedList(
            "<table id=t border=2><tr><td id=cell>x</td></tr></table>").Root!;
        var cssBorder = UnorderedList(html, "table{border:2px outset}td{border:1px inset}").Root!;
        foreach (var id in new[] { "t", "cell" })
        {
            Assert.Equal(Find(cssBorder, id).BorderBox, Find(attributeBorder, id).BorderBox);
            Assert.Equal(Find(cssBorder, id).Content, Find(attributeBorder, id).Content);
        }

        var zeroBorder = UnorderedList(
            "<table id=t border=0><tr><td id=cell>x</td></tr></table>").Root!;
        var plain = UnorderedList(html).Root!;
        Assert.Equal(Find(plain, "t").BorderBox, Find(zeroBorder, "t").BorderBox);
        Assert.Equal(Find(plain, "cell").BorderBox, Find(zeroBorder, "cell").BorderBox);
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tbody border=1><tr><td>x</td></tr></tbody></table>"));
    }

    [Fact]
    public void InvalidTableCellpaddingLeavesDefaultCellPaddingAndCellAttributesRemainUnsupported()
    {
        var root = UnorderedList("""
            <table cellpadding="-5"><tr><td id=cell>x</td></tr></table>
            """).Root!;
        var cell = Find(root, "cell");
        Assert.Equal(1, cell.Content.X - cell.BorderBox.X);
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr><td cellpadding=3>x</td></tr></table>"));
    }

    [Fact]
    public void TableCellNowrapPreventsSoftWrappingButOtherTablePartsRemainUnsupported()
    {
        var root = UnorderedList(
            "<table style='width:10px'><tr><td id=cell nowrap=false>aa bb cc dd</td></tr></table>",
            width: 15).Root!;
        var cell = Find(root, "cell");

        Assert.Single(cell.Lines);
        Assert.True(cell.Content.Width > 10);
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table nowrap><tr><td>x</td></tr></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr nowrap><td>x</td></tr></table>"));
    }

    [Fact]
    public void TableCellAndRowHeightAttributesSetMinimumHeightsAndRespectCss()
    {
        var root = UnorderedList(
            "<table style='border-spacing:0'><tr><td id=cell height=30>x</td></tr></table>",
            "td{padding:0}").Root!;
        Assert.Equal(30, Find(root, "cell").Content.Height);

        var overridden = UnorderedList(
            "<table style='border-spacing:0'><tr><td id=cell height=30>x</td></tr></table>",
            "td{padding:0}#cell{height:40px}").Root!;
        Assert.Equal(40, Find(overridden, "cell").Content.Height);

        var row = UnorderedList(
            "<table style='border-spacing:0'><tr id=row height=30><td id=cell>x</td></tr></table>",
            "td{padding:0}").Root!;
        Assert.Equal(30, Find(row, "row").BorderBox.Height);
        Assert.Equal(30, Find(row, "cell").BorderBox.Height);

        var spanningRows = UnorderedList(
            "<table style='border-spacing:0'><tr id=first height=30><td id=span rowspan=2>x</td></tr>"
            + "<tr id=second height=40><td>y</td></tr></table>",
            "td{padding:0}").Root!;
        Assert.Equal(30, Find(spanningRows, "first").BorderBox.Height);
        Assert.Equal(40, Find(spanningRows, "second").BorderBox.Height);
        Assert.Equal(70, Find(spanningRows, "span").BorderBox.Height);

        var rowOverridden = UnorderedList(
            "<table style='border-spacing:0'><tr id=row height=30><td>x</td></tr></table>",
            "#row{height:40px}").Root!;
        Assert.Equal(40, Find(rowOverridden, "row").BorderBox.Height);

        var zeroRow = UnorderedList(
            "<table style='border-spacing:0'><tr id=row height=0><td id=cell>x</td></tr></table>",
            "td{padding:0}").Root!;
        Assert.Equal(Find(zeroRow, "cell").BorderBox.Height, Find(zeroRow, "row").BorderBox.Height);

        var invalidRow = UnorderedList(
            "<table style='border-spacing:0'><tr id=row height=invalid><td>x</td></tr></table>").Root!;
        Assert.True(Find(invalidRow, "row").BorderBox.Height > 0);

        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table height=30><tr><td>x</td></tr></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tbody height=30><tr><td>x</td></tr></tbody></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr height='50%'><td>x</td></tr></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr><td height='50%'>x</td></tr></table>"));
    }

    [Fact]
    public void TableCellWidthAttributeConstrainsAutomaticColumnsAndHonorsAuthorCascade()
    {
        const string html =
            "<table style='border-spacing:0'><tr><td id=cell width=30>x</td></tr></table>";
        var root = UnorderedList(html, "td{padding:0}").Root!;
        Assert.Equal(30, Find(root, "cell").BorderBox.Width);

        var overridden = UnorderedList(html, "td{padding:0}#cell{width:40px}").Root!;
        Assert.Equal(40, Find(overridden, "cell").BorderBox.Width);

        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr width=30><td>x</td></tr></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tbody width=30><tr><td>x</td></tr></tbody></table>"));
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tr><td width='50%'>x</td></tr></table>"));
    }

    [Fact]
    public void TableColumnWidthAttributeConstrainsTracksAndHonorsAuthorCascade()
    {
        const string html = """
            <table style="border-spacing:0"><colgroup><col id=column width=30></colgroup>
            <tr><td id=cell>x</td></tr></table>
            """;
        var root = UnorderedList(html, "td{padding:0}").Root!;
        Assert.Equal(30, Find(root, "cell").BorderBox.Width);

        var overridden = UnorderedList(html, "td{padding:0}#column{width:40px}").Root!;
        Assert.Equal(40, Find(overridden, "cell").BorderBox.Width);
    }

    [Fact]
    public void HorizontalRuleWidthAttributeSetsBlockWidthAndCanBeOverridden()
    {
        const string html = "<hr id=pixels width=30><hr id=percent width='50%'><hr id=zero width=0>";
        var root = UnorderedList(html).Root!;

        Assert.Equal(30, Find(root, "pixels").Content.Width);
        Assert.Equal(50, Find(root, "percent").Content.Width);
        Assert.Equal(0, Find(root, "zero").Content.Width);

        var overridden = UnorderedList("<hr id=rule width=30>", "#rule{width:45px}").Root!;
        Assert.Equal(45, Find(overridden, "rule").Content.Width);
    }

    [Fact]
    public void HorizontalRuleSizeAttributeSetsBlockHeightAndBorderWidths()
    {
        const string html =
            "<hr id=height size=6><hr id=one size=1><hr id=noshade noshade size=6>"
            + "<hr id=zero noshade size=0><hr id=overridden size=6>";
        var root = UnorderedList(html,
            "hr{font-size:0;line-height:0}#overridden{height:10px;border-bottom-width:4px}").Root!;

        Assert.Equal(4, Find(root, "height").Content.Height);
        Assert.Equal(6, Find(root, "height").BorderBox.Height);
        Assert.Equal(0, Find(root, "one").Content.Height);
        Assert.Equal(1, Find(root, "one").BorderBox.Height);
        Assert.Equal(0, Find(root, "noshade").Content.Height);
        Assert.Equal(6, Find(root, "noshade").BorderBox.Height);
        Assert.Equal(0, Find(root, "zero").BorderBox.Height);
        Assert.Equal(10, Find(root, "overridden").Content.Height);
        Assert.Equal(15, Find(root, "overridden").BorderBox.Height);
    }

    [Fact]
    public void HorizontalRuleAlignmentAttributePositionsExplicitWidth()
    {
        const string html =
            "<hr id=left align=left width=20><hr id=right align=right width=20>"
            + "<hr id=center align=center width=20><hr id=overridden align=left width=20>";
        var document = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document,
            [new("body{margin:0}hr{font-size:10px;line-height:10px}#overridden{margin-left:10px;margin-right:auto}")],
            cancellationToken: Cancellation);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 200,
            cancellationToken: Cancellation).Root!;

        Assert.Equal(0, Find(root, "left").BorderBox.X);
        Assert.Equal(78, Find(root, "right").BorderBox.X);
        Assert.Equal(39, Find(root, "center").BorderBox.X);
        Assert.Equal(10, Find(root, "overridden").BorderBox.X);
    }

    [Fact]
    public void TableColumnWidthAttributeAppliesToEveryTrackInItsSpan()
    {
        const string html = """
            <table style="border-spacing:0"><colgroup><col span=2 width=15></colgroup>
            <tr><td id=a>a</td><td id=b>b</td></tr></table>
            """;
        var root = UnorderedList(html, "td{padding:0}").Root!;

        Assert.Equal(15, Find(root, "a").BorderBox.Width);
        Assert.Equal(15, Find(root, "b").BorderBox.Width);
    }

    [Theory]
    [InlineData(100, 81, 13)]
    [InlineData(120, 98.5, 15.5)]
    public void PercentageTableColumnWidthAttributeConstrainsTracksAgainstTableWidth(
        double tableWidth, double expectedFirstWidth, double expectedSecondWidth)
    {
        const string html = """
            <table id=t><colgroup><col width="75%"><col></colgroup>
            <tr><td id=a>x</td><td id=b>y</td></tr></table>
            """;
        var root = UnorderedList(html, $"table{{width:{tableWidth}px}}").Root!;

        Assert.Equal(tableWidth, Find(root, "t").Content.Width);
        Assert.Equal(expectedFirstWidth, Find(root, "a").BorderBox.Width);
        Assert.Equal(expectedSecondWidth, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void TableCellWidthConstraintForSpanningCellsDistributesAcrossCoveredColumns()
    {
        const string html = """
            <table id=t style="border-spacing:0"><tr><td id=span colspan=2 width=80>x</td></tr>
            <tr><td id=a>a</td><td id=b>b</td></tr></table>
            """;
        var root = UnorderedList(html, "td{padding:0}").Root!;

        Assert.Equal(80, Find(root, "t").Content.Width);
        Assert.Equal(80, Find(root, "span").BorderBox.Width);
        Assert.Equal(40, Find(root, "a").BorderBox.Width);
        Assert.Equal(40, Find(root, "b").BorderBox.Width);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("invalid", 1)]
    [InlineData(" 2suffix", 2)]
    [InlineData("2", 2)]
    [InlineData("1001", 1000)]
    public void TableColumnSpansUseBoundedHtmlParsing(string? value, int columns)
    {
        var attribute = value is null ? string.Empty : $" colspan='{value}'";
        var html = $"<table><tr><td{attribute}>x</td></tr></table>";
        Assert.NotNull(UnorderedList(html, options: new() { MaxTableColumns = columns }).Root);
    }

    [Theory]
    [InlineData("<colgroup span='{0}'></colgroup>")]
    [InlineData("<colgroup><col span='{0}'></col></colgroup>")]
    public void ColumnElementSpansUseBoundedHtmlParsing(string template)
    {
        foreach (var (value, columns) in new (string? Value, int Columns)[]
        {
            (null, 1), ("0", 1), ("invalid", 1), (" 2suffix", 2), ("2", 2), ("1001", 1000)
        })
        {
            var attribute = value is null ? string.Empty : value;
            var html = "<table>" + string.Format(System.Globalization.CultureInfo.InvariantCulture,
                template, attribute) + "<tbody><tr><td>x</td></tr></tbody></table>";
            Assert.NotNull(UnorderedList(html, options: new() { MaxTableColumns = columns }).Root);
        }
    }

    [Fact]
    public void TableColumnSpanLimitAndAttributeTextBudgetFailBeforeGridAllocation()
    {
        const string span = "<table><tr><td colspan=2>x</td></tr></table>";
        Assert.NotNull(UnorderedList(span, options: new()
        {
            MaxTableColumns = 2,
            MaxTableColumnOperations = 10
        }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(span, options: new() { MaxTableColumns = 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><tr><td>a</td><td>b</td></tr></table>",
                options: new() { MaxTableColumns = 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(span, options: new() { MaxTableColumnOperations = 9 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><tr><td colspan=0001>x</td></tr></table>",
                options: new() { MaxTextCharacters = 3 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><colgroup><col span=2 style='width:5px'></colgroup><tr><td>x</td></tr></table>",
                options: new() { MaxTableColumnOperations = 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><colgroup span=2></colgroup><tr><td>x</td></tr></table>",
                options: new() { MaxTableColumns = 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><colgroup style='width:60px'><col><col></colgroup><tr><td>x</td><td>y</td></tr></table>",
                options: new() { MaxTableColumnOperations = 3 }));
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList("<table><colgroup><col span=0001></colgroup><tr><td>x</td></tr></table>",
                options: new() { MaxTextCharacters = 3 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UnorderedList("<table></table>", options: new() { MaxTableColumns = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UnorderedList("<table></table>", options: new() { MaxTableColumnOperations = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            UnorderedList("<table></table>", options: new() { MaxTableRowSpanOperations = 0 }));
    }

    [Fact]
    public void RowSpansPlaceCellsInFreeSlotsAndDistributeHeightAcrossCoveredRows()
    {
        const string html = """
            <table id=t><tbody><tr id=r0><td id=span rowspan=2>span</td><td id=a>a</td></tr>
            <tr id=r1><td id=b>b</td></tr></tbody></table>
            """;
        const string css = "table{border-spacing:3px}#span{height:40px}";
        var root = UnorderedList(html, css).Root!;
        var span = Find(root, "span");
        var first = Find(root, "a");
        var second = Find(root, "b");
        var row0 = Find(root, "r0");
        var row1 = Find(root, "r1");

        Assert.Equal(span.BorderBox.X + span.BorderBox.Width + 3, first.BorderBox.X);
        Assert.Equal(first.BorderBox.X, second.BorderBox.X);
        Assert.Equal(first.BorderBox.Width, second.BorderBox.Width);
        Assert.Equal(row0.BorderBox.Y + row0.BorderBox.Height + 3, row1.BorderBox.Y);
        Assert.Equal(row0.BorderBox.Height, row1.BorderBox.Height);
        Assert.Equal(row1.BorderBox.Y + row1.BorderBox.Height,
            span.BorderBox.Y + span.BorderBox.Height);
        Assert.Equal(row0.BorderBox.Height + row1.BorderBox.Height + 3, span.BorderBox.Height);
    }

    [Fact]
    public void ZeroRowSpanStopsAtItsRowGroupBoundary()
    {
        const string html = """
            <table id=t><tbody id=g><tr id=r0><td id=span rowspan=0>s</td><td>a</td></tr>
            <tr id=r1><td>b</td></tr><tr id=r2><td>c</td></tr></tbody>
            <tbody><tr id=outside><td id=next>n</td></tr></tbody></table>
            """;
        const string css = "table{border-spacing:3px}";
        var root = UnorderedList(html, css).Root!;
        var span = Find(root, "span");
        var lastRow = Find(root, "r2");
        var next = Find(root, "next");
        var outsideRow = Find(root, "outside");

        Assert.Equal(lastRow.BorderBox.Y + lastRow.BorderBox.Height,
            span.BorderBox.Y + span.BorderBox.Height);
        Assert.Equal(span.BorderBox.X, next.BorderBox.X);
        Assert.True(outsideRow.BorderBox.Y > span.BorderBox.Y + span.BorderBox.Height);
    }

    [Theory]
    [InlineData("2", true)]
    [InlineData(" 2suffix", true)]
    [InlineData("65535", true)]
    [InlineData("0", true)]
    [InlineData("+2", false)]
    [InlineData("-2", false)]
    [InlineData("invalid", false)]
    public void RowSpanUsesBoundedHtmlParsing(string value, bool spansFollowingRow)
    {
        var html = $"<table><tbody><tr><td id=span rowspan='{value}'>s</td></tr>"
            + "<tr><td id=next>n</td></tr></tbody></table>";
        var root = UnorderedList(html).Root!;
        var span = Find(root, "span");
        var next = Find(root, "next");
        Assert.Equal(spansFollowingRow ? span.BorderBox.X + span.BorderBox.Width + 2 : span.BorderBox.X,
            next.BorderBox.X);
    }

    [Fact]
    public void RowSpanGridAndHeightWorkShareAnIndependentBudget()
    {
        const string regular = "<table><tr><td>a</td></tr></table>";
        const string spanning = "<table><tbody><tr><td rowspan=2>a</td></tr><tr></tr></tbody></table>";
        Assert.NotNull(UnorderedList(regular, options: new() { MaxTableRowSpanOperations = 1 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            UnorderedList(spanning, options: new() { MaxTableRowSpanOperations = 1 }));
    }

    [Fact]
    public void TopCaptionUsesTableWrapperWidthWithoutChangingIntrinsicColumns()
    {
        const string html = """
            <table id=t><caption id=caption>one two three four</caption>
            <tbody><tr><td>x</td></tr></tbody></table>
            """;
        const string tableCss = "table{border:2px solid red;padding:3px}";
        const string css = tableCss + "caption{border:1px solid blue;padding:2px}";
        var root = UnorderedList(html, css).Root!;
        var table = Find(root, "t");
        var caption = Find(root, "caption");
        var tableBox = Assert.IsType<LayoutTableBoxGeometry>(table.TableBoxGeometry);
        var withoutCaption = UnorderedList("<table id=t><tbody><tr><td>x</td></tr></tbody></table>",
            tableCss).Root!;
        var plainTable = Find(withoutCaption, "t");

        Assert.Equal(table.BorderBox.Y, caption.BorderBox.Y);
        Assert.Equal(table.BorderBox.Width, caption.BorderBox.Width);
        Assert.Equal(table.BorderBox.Width, tableBox.BorderBox.Width);
        Assert.True(caption.BorderBox.Height > 10);
        Assert.Equal(caption.BorderBox.Y + caption.BorderBox.Height + caption.Margin.Bottom,
            tableBox.BorderBox.Y);
        Assert.Equal(plainTable.BorderBox.Width, tableBox.BorderBox.Width);
        Assert.True(table.BorderBox.Height > tableBox.BorderBox.Height);
    }

    [Fact]
    public void BottomCaptionFollowsTableWithoutChangingItsGeometryOrIntrinsicColumns()
    {
        const string html = """
            <table id=t><caption id=caption>one two three four</caption>
            <tbody><tr><td>x</td></tr></tbody></table>
            """;
        const string tableCss = "table{border:2px solid red;padding:3px;caption-side:bottom}";
        const string css = tableCss + "caption{margin-top:3px;margin-bottom:4px;border:1px solid blue;padding:2px}";
        var root = UnorderedList(html, css).Root!;
        var table = Find(root, "t");
        var caption = Find(root, "caption");
        var tableBox = Assert.IsType<LayoutTableBoxGeometry>(table.TableBoxGeometry);
        var withoutCaption = UnorderedList("<table id=t><tbody><tr><td>x</td></tr></tbody></table>",
            tableCss).Root!;
        var plainTable = Find(withoutCaption, "t");

        Assert.Equal(plainTable.BorderBox.Y, tableBox.BorderBox.Y);
        Assert.Equal(table.BorderBox.Width, caption.BorderBox.Width);
        Assert.Equal(tableBox.BorderBox.Y + tableBox.BorderBox.Height + caption.Margin.Top, caption.BorderBox.Y);
        Assert.Equal(caption.BorderBox.Y + caption.BorderBox.Height + caption.Margin.Bottom,
            table.BorderBox.Y + table.BorderBox.Height);
        Assert.Equal(plainTable.BorderBox.Width, tableBox.BorderBox.Width);
        Assert.Same(caption.Element, table.Children[^1].Element);
    }

    [Fact]
    public void HiddenTopCaptionDoesNotCreateCaptionWrapperGeometry()
    {
        var root = UnorderedList(
            "<table id=t><caption id=caption>Title</caption><tbody><tr><td>x</td></tr></tbody></table>",
            "caption{display:none}").Root!;

        Assert.Null(Find(root, "t").TableBoxGeometry);
        Assert.Null(TryFind(root, "caption"));
    }

    [Fact]
    public void ExplicitTableWidthDistributesSurplusAndHonorsWrapperAutoMargins()
    {
        var root = UnorderedList("<table id=t><tr><td id=a>aa bb</td><td id=b>x</td></tr>"
            + "<tr><td>cccc</td><td>yy</td></tr></table>", "table{width:65px;margin-left:auto;margin-right:auto}").Root!;
        Assert.Equal(17.5, Find(root, "t").Content.X);
        Assert.Equal(37, Find(root, "a").BorderBox.Width);
        Assert.Equal(22, Find(root, "b").BorderBox.Width);
    }

    [Fact]
    public void CenterTableAlignHintCentersExplicitWidthTable()
    {
        var document = HtmlParser.Parse("<!doctype html><table id=t align=CeNtEr><tr><td>x</td></tr></table>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, [new("table{width:65px}")], cancellationToken: Cancellation);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 200,
            cancellationToken: Cancellation).Root!;
        Assert.Equal(17.5, Find(root, "t").Content.X);
        Assert.Equal(65, Find(root, "t").Content.Width);
    }

    [Theory]
    [InlineData("td", "left")]
    [InlineData("td", "right")]
    [InlineData("td", "center")]
    [InlineData("td", "middle")]
    [InlineData("td", "absmiddle")]
    [InlineData("td", "justify")]
    [InlineData("th", "left")]
    [InlineData("th", "right")]
    [InlineData("th", "center")]
    [InlineData("th", "middle")]
    [InlineData("th", "absmiddle")]
    [InlineData("th", "justify")]
    public void SupportedTableCellAlignHintsAreAcceptedByLayout(string tag, string align)
    {
        var html = $"<table><tr><{tag} align='{align}'>x</{tag}></tr></table>";
        Assert.NotNull(UnorderedList(html).Root);
    }

    [Theory]
    [InlineData("thead", "left")]
    [InlineData("thead", "right")]
    [InlineData("thead", "center")]
    [InlineData("thead", "middle")]
    [InlineData("thead", "absmiddle")]
    [InlineData("thead", "justify")]
    [InlineData("tbody", "left")]
    [InlineData("tbody", "right")]
    [InlineData("tbody", "center")]
    [InlineData("tbody", "middle")]
    [InlineData("tbody", "absmiddle")]
    [InlineData("tbody", "justify")]
    [InlineData("tfoot", "left")]
    [InlineData("tfoot", "right")]
    [InlineData("tfoot", "center")]
    [InlineData("tfoot", "middle")]
    [InlineData("tfoot", "absmiddle")]
    [InlineData("tfoot", "justify")]
    [InlineData("tr", "left")]
    [InlineData("tr", "right")]
    [InlineData("tr", "center")]
    [InlineData("tr", "middle")]
    [InlineData("tr", "absmiddle")]
    [InlineData("tr", "justify")]
    public void SupportedTableRowAndGroupAlignHintsAreAcceptedByLayout(string tag, string align)
    {
        var content = tag == "tr"
            ? $"<tr align='{align}'><td>x</td></tr>"
            : $"<{tag} align='{align}'><tr><td>x</td></tr></{tag}>";
        Assert.NotNull(UnorderedList("<table>" + content + "</table>").Root);
    }

    [Theory]
    [InlineData("tbody")]
    [InlineData("tr")]
    public void UnsupportedTableRowAndGroupAlignValuesStillFailAtLayout(string tag)
    {
        var content = tag == "tr"
            ? "<tr align=top><td>x</td></tr>"
            : "<tbody align=top><tr><td>x</td></tr></tbody>";
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList("<table>" + content + "</table>"));
    }

    [Fact]
    public void TableRowAndGroupAlignHintsPositionCellText()
    {
        const string html = """
            <table>
              <tbody align=right><tr><td id=group>x</td></tr></tbody>
              <tbody><tr align=right><td id=row>x</td></tr></tbody>
            </table>
            """;
        var root = UnorderedList(html, "table{width:100px}").Root!;

        foreach (var id in new[] { "group", "row" })
        {
            var cell = Find(root, id);
            var fragment = Assert.Single(Assert.Single(cell.Lines).Fragments);
            Assert.Equal(cell.Content.X + cell.Content.Width - fragment.Run.Width, fragment.X);
        }
    }

    [Fact]
    public void TableAbsmiddleAlignHintCentersCellText()
    {
        var root = UnorderedList("<table><tbody align=absmiddle><tr><td id=cell>x</td></tr></tbody></table>",
            "table{width:100px}").Root!;
        var cell = Find(root, "cell");
        var fragment = Assert.Single(Assert.Single(cell.Lines).Fragments);

        Assert.Equal(cell.Content.X + (cell.Content.Width - fragment.Run.Width) / 2, fragment.X);
    }

    [Theory]
    [InlineData("td", "top")]
    [InlineData("td", "middle")]
    [InlineData("td", "bottom")]
    [InlineData("td", "baseline")]
    [InlineData("th", "top")]
    [InlineData("th", "middle")]
    [InlineData("th", "bottom")]
    [InlineData("th", "baseline")]
    public void SupportedTableCellValignHintsAreAcceptedByLayout(string tag, string valign)
    {
        var html = $"<table><tr><{tag} valign='{valign}'>x</{tag}></tr></table>";
        Assert.NotNull(UnorderedList(html).Root);
    }

    [Theory]
    [InlineData("thead", "top")]
    [InlineData("tbody", "middle")]
    [InlineData("tfoot", "bottom")]
    [InlineData("tr", "baseline")]
    public void SupportedTableRowAndGroupValignHintsAreAcceptedByLayout(string tag, string valign)
    {
        var content = tag == "tr"
            ? $"<tr valign='{valign}'><td>x</td></tr>"
            : $"<{tag} valign='{valign}'><tr><td>x</td></tr></{tag}>";
        Assert.NotNull(UnorderedList("<table>" + content + "</table>").Root);
    }

    [Fact]
    public void FigureUserAgentMarginsInsetItsContentInHorizontalLayout()
    {
        var document = HtmlParser.Parse("<!doctype html><figure id=f>caption</figure>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, [new("*{font-size:10px;line-height:10px}")],
            cancellationToken: Cancellation);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 200, 200,
            cancellationToken: Cancellation).Root!;

        Assert.Equal(48, Find(root, "f").Content.X);
        Assert.Equal(104, Find(root, "f").Content.Width);
    }

    [Fact]
    public void EmptyTablesAndMissingCellsPreserveGridSpacingWithoutInventingBoxes()
    {
        var empty = Find(UnorderedList("<table id=t></table>").Root!, "t");
        Assert.Equal(0, empty.Content.Width);
        Assert.Equal(0, empty.Content.Height);
        Assert.Empty(empty.Children);
        var root = UnorderedList("<table id=t><tr><td id=a>a</td><td>b</td></tr>"
            + "<tr id=row><td id=c>c</td></tr></table>").Root!;
        Assert.Equal(20, Find(root, "t").Content.Width);
        Assert.Equal(30, Find(root, "t").Content.Height);
        Assert.Single(Find(root, "row").Children);
        Assert.Equal(Find(root, "a").BorderBox.Width, Find(root, "c").BorderBox.Width);
        Assert.Equal(16, Find(root, "c").BorderBox.Y);
    }

    [Fact]
    public void TablesSupportOrdinaryBlockCellsHiddenRowsAndHeaderFooterOrdering()
    {
        var root = UnorderedList("""
            <table id=t><tfoot><tr><td id=foot>end</td></tr></tfoot>
            <tbody><tr id=hidden><td>verylonghiddenword</td></tr><tr><td id=body><div>aa bb</div><p>ccc</p></td></tr></tbody>
            <thead><tr><th id=head>top</th></tr></thead></table>
            """, "#hidden{display:none}").Root!;
        Assert.Equal(31, Find(root, "t").Content.Width);
        Assert.True(Find(root, "head").BorderBox.Y < Find(root, "body").BorderBox.Y);
        Assert.True(Find(root, "body").BorderBox.Y < Find(root, "foot").BorderBox.Y);
        Assert.Equal(2, Find(root, "body").Children.Count);
        Assert.Null(TryFind(root, "hidden"));
    }

    [Fact]
    public void TableCellsDoNotCollapseMarginsThroughTheirEdgesAndStretchToRowHeight()
    {
        var root = UnorderedList("<table><tr><td id=a><p>a</p></td><td id=b>b<br>b</td></tr></table>",
            "td{padding:0;height:1px}p{margin-top:5px;margin-bottom:5px}").Root!;
        Assert.Equal(20, Find(root, "a").BorderBox.Height);
        Assert.Equal(20, Find(root, "b").BorderBox.Height);
        Assert.Equal(7, Find(root, "a").Children[0].Content.Y);
        Assert.Equal(2, Find(root, "b").Content.Y);
    }

    [Fact]
    public void TableCellValignMiddleCentersContentsWithinTheSingleRow()
    {
        const string html = """
            <table><tr>
            <td id=aligned valign=middle><div id=content>short</div></td>
            <td>one<br>two<br>three</td>
            </tr></table>
            """;
        var root = UnorderedList(html, "td{padding:0}").Root!;
        var cell = Find(root, "aligned");
        var content = Find(root, "content");

        Assert.Equal(10, content.Content.Y - cell.Content.Y);
        Assert.Equal(30, cell.BorderBox.Height);
    }

    [Theory]
    [InlineData("", "", "", 20)]
    [InlineData("valign=middle", "", "", 10)]
    [InlineData("valign=middle", "valign=bottom", "", 20)]
    [InlineData("valign=middle", "", "vertical-align:top", 0)]
    public void RowAndGroupValignHintsPositionCellContentsAsDefaults(
        string rowValign, string cellValign, string cellStyle, double expectedOffset)
    {
        var html = $"""
            <table><tbody valign=bottom><tr {rowValign}>
            <td id=aligned {cellValign}><div id=content>short</div></td>
            <td>one<br>two<br>three</td>
            </tr></tbody></table>
            """;
        var css = "td{padding:0}" + (cellStyle.Length == 0 ? "" : $"#aligned{{{cellStyle}}}");
        var root = UnorderedList(html, css).Root!;
        var cell = Find(root, "aligned");
        var content = Find(root, "content");

        Assert.Equal(expectedOffset, content.Content.Y - cell.Content.Y);
        Assert.Equal(30, cell.BorderBox.Height);
    }

    [Fact]
    public void TableCellValignBottomUsesTheCompleteRowSpanHeight()
    {
        const string html = """
            <table><tbody><tr>
            <td id=aligned rowspan=2 valign=bottom><div id=content>short</div></td>
            <td>one<br>two<br>three</td>
            </tr><tr><td>one<br>two</td></tr></tbody></table>
            """;
        var root = UnorderedList(html, "td{padding:0}").Root!;
        var cell = Find(root, "aligned");
        var content = Find(root, "content");

        Assert.Equal(42, content.Content.Y - cell.Content.Y);
        Assert.Equal(52, cell.BorderBox.Height);
    }

    [Theory]
    [InlineData("middle", 10)]
    [InlineData("bottom", 20)]
    public void TableCellVerticalAlignmentPositionsContentWithinSingleRow(string alignment, double expectedOffset)
    {
        const string html = """
            <table><tr>
            <td id=aligned><div id=content>short</div></td>
            <td>one<br>two<br>three</td>
            </tr></table>
            """;
        var root = UnorderedList(html, "td{padding:0}#aligned{vertical-align:" + alignment + "}").Root!;
        var cell = Find(root, "aligned");
        var content = Find(root, "content");

        Assert.Equal(expectedOffset, content.Content.Y - cell.Content.Y);
        Assert.Equal(30, cell.BorderBox.Height);
    }

    [Theory]
    [InlineData("middle", 21)]
    [InlineData("bottom", 42)]
    public void TableCellVerticalAlignmentIncludesRowsSpannedByTheCell(string alignment, double expectedOffset)
    {
        const string html = """
            <table><tbody><tr>
            <td id=aligned rowspan=2><div id=content>short</div></td>
            <td>one<br>two<br>three</td>
            </tr><tr><td>one<br>two</td></tr></tbody></table>
            """;
        var root = UnorderedList(html, "td{padding:0}#aligned{vertical-align:" + alignment + "}").Root!;
        var cell = Find(root, "aligned");
        var content = Find(root, "content");

        Assert.Equal(expectedOffset, content.Content.Y - cell.Content.Y);
        Assert.Equal(52, cell.BorderBox.Height);
    }

    [Theory]
    [InlineData("valign=baseline", "")]
    [InlineData("", "td{vertical-align:baseline}")]
    public void TableCellBaselineAlignmentMatchesTheRowBaseline(string attribute, string css)
    {
        var root = UnorderedList($"""
            <table><tr>
            <td id=short {attribute}><div id=shortContent>short</div></td>
            <td id=tall {attribute}><div id=tallContent>tall</div></td>
            </tr></table>
            """, "td{padding:0}#tall div{font-size:20px;line-height:20px}" + css).Root!;
        var shortCell = Find(root, "short");
        var tallCell = Find(root, "tall");

        Assert.Equal(20, shortCell.BorderBox.Height);
        Assert.Equal(FirstBaseline(tallCell), FirstBaseline(shortCell));
        Assert.Equal(16, FirstBaseline(shortCell) - shortCell.BorderBox.Y);
    }

    [Fact]
    public void RowSpanningCellBaselineUsesFirstRowAndDistributesExtraHeightEvenly()
    {
        const string html = """
            <table><tbody><tr id=r0>
            <td id=span rowspan=2 valign=baseline><div id=spanContent>one<br>two<br>three<br>four</div></td>
            <td id=tall valign=baseline><div>tall</div></td>
            </tr><tr id=r1><td id=second>short</td></tr></tbody></table>
            """;
        var root = UnorderedList(html, "td{padding:0}#tall div{font-size:20px;line-height:20px}").Root!;
        var firstRow = Find(root, "r0");
        var span = Find(root, "span");
        var tall = Find(root, "tall");
        var secondRow = Find(root, "r1");

        Assert.Equal(FirstBaseline(tall), FirstBaseline(span));
        Assert.Equal(28, firstRow.BorderBox.Height);
        Assert.Equal(18, secondRow.BorderBox.Height);
    }

    [Fact]
    public void TableMeasurementAndFinalLayoutShareExactWorkBudgets()
    {
        const string html = "<table><tr><td>a</td></tr></table>";
        Assert.NotNull(UnorderedList(html, options: new()
        {
            MaxBoxes = 6,
            MaxNodes = 12,
            MaxDepth = 7,
            MaxLines = 3,
            MaxTextCharacters = 2,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 6
        }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxBoxes = 5 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxNodes = 11 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxDepth = 6 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxLines = 2 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxTextCharacters = 1 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxShapingCalls = 5 }));
    }

    [Fact]
    public void TableIntrinsicMeasurementObservesCancellationBeforePublishingGeometry()
    {
        var doc = HtmlParser.Parse("<table><tr><td>one two</td></tr></table>", cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, cancellationToken: Cancellation);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(doc, styles,
            new CancelingShaper(cancellation), 100, 100, cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("<table><caption>Title</caption><tr><td>x</td></tr></table>", "caption{display:block}")]
    [InlineData("<table><colgroup width=20><col></colgroup><tr><td>x</td></tr></table>", "")]
    [InlineData("<table><colgroup span=2><col></colgroup><tr><td>x</td></tr></table>", "")]
    [InlineData("<table><tr><td><table></table></td></tr></table>", "")]
    [InlineData("<table><tr><td><input></td></tr></table>", "")]
    [InlineData("<table align=left><tr><td>x</td></tr></table>", "")]
    [InlineData("<table align='center '><tr><td>x</td></tr></table>", "")]
    [InlineData("<table valign=top><tr><td>x</td></tr></table>", "")]
    [InlineData("<table><tbody valign='top '><tr><td>x</td></tr></tbody></table>", "")]
    [InlineData("<table><tr valign='top '><td>x</td></tr></table>", "")]
    [InlineData("<table><tr><td valign='middle '>x</td></tr></table>", "")]
    [InlineData("<table><tr><td align='middle '>x</td></tr></table>", "")]
    [InlineData("<table><tr><td>x</td></tr></table>", "td{width:50%}")]
    [InlineData("<table><tr><td>x</td></tr></table>", "td{vertical-align:sub}")]
    [InlineData("<div>x</div>", "div{vertical-align:middle}")]
    [InlineData("<table><tr><td>x</td></tr></table>", "table{height:100px}")]
    public void UnsupportedTableFeaturesFailInsteadOfReturningApproximateGeometry(string html, string css) =>
        Assert.Throws<UnsupportedLayoutException>(() => UnorderedList(html, css));

    [Fact]
    public void TableRowAndGroupBackgroundsRemainInTheSupportedGrid()
    {
        var root = UnorderedList(
            "<table><tbody id=group><tr id=row><td>x</td></tr></tbody></table>",
            "#group{background-color:green}#row{background-color:red}").Root!;

        Assert.Single(Find(root, "group").Children);
        Assert.Single(Find(root, "row").Children);
    }

    [Fact]
    public void ColumnAndGroupBackgroundsCoverCellsByTheirOriginatingTracks()
    {
        const string html = "<table id=t><colgroup style='background-color:red'>"
            + "<col span=2 style='background-color:blue'></colgroup>"
            + "<colgroup style='background-color:green'><col></colgroup><tbody>"
            + "<tr><td id=span colspan=3>x</td></tr>"
            + "<tr><td id=a>a</td><td id=b>b</td><td id=c>c</td></tr></tbody></table>";
        var root = UnorderedList(html).Root!;
        var table = Find(root, "t");
        var firstGroupCells = new[] { Find(root, "span"), Find(root, "a"), Find(root, "b") };
        var lastGroupCell = Find(root, "c");
        var red = new CssColor(255, 0, 0);
        var blue = new CssColor(0, 0, 255);
        var green = new CssColor(0, 128, 0);

        Assert.Equal(4, table.TableColumnGroupBackgrounds.Count);
        Assert.Equal(firstGroupCells.Select(cell => cell.BorderBox),
            table.TableColumnGroupBackgrounds.Where(background => background.Color == red)
                .Select(background => background.Bounds));
        Assert.Contains(table.TableColumnGroupBackgrounds,
            background => background.Color == green && background.Bounds == lastGroupCell.BorderBox);
        Assert.DoesNotContain(table.TableColumnGroupBackgrounds,
            background => background.Color == green && background.Bounds == Find(root, "span").BorderBox);

        Assert.Equal(firstGroupCells.Select(cell => cell.BorderBox),
            table.TableColumnBackgrounds.Select(background => background.Bounds));
        Assert.All(table.TableColumnBackgrounds, background => Assert.Equal(blue, background.Color));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html,
            options: new() { MaxTableColumnOperations = 1 }));
    }

    [Fact]
    public void WidthPaddingBorderAndAutoMarginsFollowContainingBlockEquation()
    {
        var root = Layout("<div id=x>hi</div>", "#x{width:40px; padding:5px;border:2px solid; margin-left:auto;margin-right:auto}").Root!;
        var box = Find(root, "x");
        Assert.Equal(new LayoutRect(30, 7, 40, 10), box.Content);
        Assert.Equal(new LayoutRect(23, 0, 54, 24), box.BorderBox);
        Assert.Equal(23, box.Margin.Left);
        Assert.Equal(23, box.Margin.Right);
        Assert.Equal(100, box.Margin.Left + box.BorderBox.Width + box.Margin.Right);
    }

    [Fact]
    public void BorderBoxSizingMinMaxAndPercentPaddingUseCssPixels()
    {
        var root = Layout("<div id=x></div>", "#x{width:80px;max-width:60px;box-sizing:border-box;padding:10%;border:5px solid;height:40px}").Root!;
        var box = Find(root, "x");
        Assert.Equal(60, box.BorderBox.Width);
        Assert.Equal(30, box.Content.Width);
        Assert.Equal(40, box.BorderBox.Height);
        Assert.Equal(10, box.Content.Height);
        var constrained = Find(Layout("<div id=x></div>", "#x{width:20px;max-width:10px;min-width:30px}").Root!, "x");
        Assert.Equal(30, constrained.Content.Width);
    }

    [Fact]
    public void AutoWidthCanBeConstrainedAndCenteredAndOverconstraintAdjustsRightMargin()
    {
        var box = Find(Layout("<div id=x></div>", "#x{max-width:40px;margin-left:auto;margin-right:auto}").Root!, "x");
        Assert.Equal(30, box.Margin.Left);
        Assert.Equal(30, box.Margin.Right);
        var overflow = Find(Layout("<div id=x></div>", "#x{width:120px;margin-left:5px;margin-right:5px}").Root!, "x");
        Assert.Equal(-25, overflow.Margin.Right);
    }

    [Fact]
    public void ChildrenUseDefiniteClampedHeightForPercentages()
    {
        var root = Layout("<div id=x><div id=y></div></div>", "#x{height:100px;max-height:60px} #y{height:50%}").Root!;
        Assert.Equal(60, Find(root, "x").Content.Height);
        Assert.Equal(30, Find(root, "y").Content.Height);
        var auto = Layout("<div id=x><div id=y>hi</div></div>", "#y{height:50%}").Root!;
        Assert.Equal(10, Find(auto, "y").Content.Height);
    }

    [Fact]
    public void BlockChildrenStackAndHiddenSubtreesDoNotGenerateGeometry()
    {
        var root = Layout("<div id=a>A</div><div id=hidden>long</div><div id=b>B</div>", "#hidden{display:none}").Root!;
        Assert.Equal(0, Find(root, "a").BorderBox.Y);
        Assert.Equal(10, Find(root, "b").BorderBox.Y);
        Assert.Equal(20, root.Content.Height);
        Assert.Throws<InvalidOperationException>(() => Find(root, "hidden"));
    }

    [Fact]
    public void AdjacentBlockVerticalMarginsCollapseToLargestPositiveMargin()
    {
        var root = Layout("<div><p id=a>A</p><p id=b>B</p></div>",
            "#a{margin-top:3px;margin-bottom:8px} #b{margin-top:12px;margin-bottom:4px}").Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");

        Assert.Equal(3, first.BorderBox.Y);
        Assert.Equal(first.BorderBox.Y + first.BorderBox.Height + 12, second.BorderBox.Y);
    }

    [Fact]
    public void ParentAndFirstBlockChildTopMarginsCollapseAtUnborderedUnpaddedEdge()
    {
        var root = Layout("<div id=parent><p id=child>A</p></div>",
            "body{border-top:1px solid} #parent{margin-top:6px} #child{margin-top:10px}").Root!;
        var parent = Find(root, "parent");
        var child = Find(root, "child");

        Assert.Equal(10, parent.Margin.Top);
        Assert.Equal(parent.BorderBox.Y, child.BorderBox.Y);
        Assert.Equal(10, parent.Content.Height);
    }

    [Fact]
    public void PercentageMarginsInParentEdgeChainsUseEachContainingWidth()
    {
        var root = Layout("<div id=parent><p id=child>A</p></div>",
            "body{border-top:1px solid} #parent{width:50%} #child{margin-top:10%}").Root!;
        var parent = Find(root, "parent");
        var child = Find(root, "child");

        Assert.Equal(50, parent.Content.Width);
        Assert.Equal(5, parent.Margin.Top);
        Assert.Equal(parent.BorderBox.Y, child.BorderBox.Y);
    }

    [Fact]
    public void ParentAndLastBlockChildBottomMarginsCollapseIntoNextSiblingGap()
    {
        var root = Layout("<div id=parent><p id=child>A</p></div><div id=next>B</div>",
            "#parent{margin-bottom:3px} #child{margin-bottom:8px} #next{margin-top:12px}").Root!;
        var parent = Find(root, "parent");
        var child = Find(root, "child");
        var next = Find(root, "next");

        Assert.Equal(8, parent.Margin.Bottom);
        Assert.Equal(parent.BorderBox.Y + parent.BorderBox.Height, child.BorderBox.Y + child.BorderBox.Height);
        Assert.Equal(parent.BorderBox.Y + parent.BorderBox.Height + 12, next.BorderBox.Y);
    }

    [Fact]
    public void ParentBottomMarginDoesNotCollapseThroughBorderOrDefiniteHeight()
    {
        var bordered = Find(Layout("<div id=parent><p id=child>A</p></div>",
            "#parent{border-bottom:1px solid} #child{margin-bottom:8px}").Root!, "parent");
        var definite = Find(Layout("<div id=parent><p id=child>A</p></div>",
            "#parent{height:30px} #child{margin-bottom:8px}").Root!, "parent");

        Assert.Equal(0, bordered.Margin.Bottom);
        Assert.Equal(0, definite.Margin.Bottom);
        Assert.Equal(30, definite.Content.Height);
    }

    [Fact]
    public void InlineContentPreventsBottomParentEdgeCollapse()
    {
        var root = Layout("<div id=parent><p id=child>A</p>tail</div>",
            "#child{margin-bottom:8px}").Root!;
        var parent = Find(root, "parent");
        var child = Find(root, "child");

        Assert.Equal(0, parent.Margin.Bottom);
        Assert.True(parent.Content.Height > child.BorderBox.Height);
    }

    [Fact]
    public void AdjacentNegativeBlockMarginsCollapseToMostNegativeMargin()
    {
        var root = Layout("<div><p id=a>A</p><p id=b>B</p></div>",
            "#a{margin-bottom:-4px} #b{margin-top:-7px}").Root!;
        var first = Find(root, "a");
        var second = Find(root, "b");

        Assert.Equal(first.BorderBox.Y + first.BorderBox.Height - 7, second.BorderBox.Y);
    }

    [Fact]
    public void CollapsedWhitespaceWrapsAtSpacesAndDropsLineEdges()
    {
        var box = Find(Layout("<p id=x>  aa \n bb\tcc  </p>", width: 24).Root!, "x");
        Assert.Equal(3, box.Lines.Count);
        Assert.Equal(new[] { "aa", "bb", "cc" }, box.Lines.Select(line => string.Concat(line.Fragments.Select(f => f.Run.Text))));
        Assert.Equal(new[] { 0.0, 10, 20 }, box.Lines.Select(line => line.Bounds.Y));
        Assert.Equal(30, box.Content.Height);
    }

    [Theory]
    [InlineData("nowrap", "aa bb", 1)]
    [InlineData("pre", "aa bb", 1)]
    [InlineData("pre", "aa\nbb", 2)]
    [InlineData("pre-line", "aa\n  bb", 2)]
    public void WhitespaceModesPreserveBreaksOrPreventWrapping(string mode, string text, int count)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width: 15).Root!, "x");
        Assert.Equal(count, box.Lines.Count);
    }

    [Theory]
    [InlineData("nowrap")]
    [InlineData("pre")]
    public void NonWrappingTextPreservesUrlsAndInternalPunctuationWithoutSoftBreaks(string mode)
    {
        const string text = "well-known https://example.test/a?x=1";
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width: 10).Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal(text, string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(text.Length * 5, line.Fragments.Sum(fragment => fragment.Run.Width));
        Assert.Equal(10, box.Content.Height);
    }

    [Theory]
    [InlineData("listing")]
    [InlineData("xmp")]
    [InlineData("plaintext")]
    public void LegacyPreDefaultsPreserveSpacesBreaksAndOverflowLikePre(string tag)
    {
        const string text = " a  b\nc  d ";
        var expected = Find(UnorderedList("<pre id=x>" + text, width: 10).Root!, "x");
        var actual = Find(UnorderedList("<" + tag + " id=x>" + text, width: 10).Root!, "x");
        Assert.Equal(expected.Content, actual.Content);
        Assert.Equal(2, actual.Lines.Count);
        Assert.Equal(expected.Lines.Select(line => string.Concat(line.Fragments.Select(f => f.Run.Text))),
            actual.Lines.Select(line => string.Concat(line.Fragments.Select(f => f.Run.Text))));
        Assert.Equal(new[] { " a  b", "c  d " },
            actual.Lines.Select(line => string.Concat(line.Fragments.Select(f => f.Run.Text))));
        Assert.True(actual.Lines[0].Fragments.Sum(f => f.Run.Width) > actual.Content.Width);
    }

    [Theory]
    [InlineData("listing")]
    [InlineData("xmp")]
    [InlineData("plaintext")]
    public void LegacyPreUserAgentMarginsUseInheritedFontSizeAndMatchPre(string tag)
    {
        var (expectedContainer, expected) = Build("pre");
        var (actualContainer, actual) = Build(tag);

        Assert.Equal(8, actualContainer.BorderBox.Y); // The body keeps its UA margin.
        Assert.Equal(9, actualContainer.Content.Y); // The border prevents margin collapse.
        Assert.Equal(23, actual.Margin.Top);
        Assert.Equal(23, actual.Margin.Bottom);
        Assert.Equal(32, actual.BorderBox.Y);
        Assert.Equal(46, actual.BorderBox.Height);
        Assert.Equal(92, actualContainer.Content.Height); // 23 + two 23px lines + 23.
        Assert.Equal(expected.Margin, actual.Margin);
        Assert.Equal(expected.BorderBox, actual.BorderBox);
        Assert.Equal(expected.Content, actual.Content);
        Assert.Equal(expectedContainer.Content, actualContainer.Content);
        Assert.Equal(new[] { "a  b", "c d" },
            actual.Lines.Select(line => string.Concat(line.Fragments.Select(f => f.Run.Text))));

        static (LayoutBox Container, LayoutBox Preformatted) Build(string element)
        {
            // End at EOF so plaintext receives the same content without apparent closing tags.
            var document = HtmlParser.Parse("<!doctype html><div id=container><" + element + " id=x>a  b\nc d",
                cancellationToken: Cancellation).Document;
            var styles = CssStyleEngine.Compute(document,
                [new("body{font-size:23px;line-height:23px}#container{border:1px solid}")],
                cancellationToken: Cancellation);
            Assert.Empty(styles.Diagnostics);
            var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 100, 200,
                cancellationToken: Cancellation).Root!;
            return (Find(root, "container"), Find(root, "x"));
        }
    }

    [Theory]
    [InlineData("listing")]
    [InlineData("xmp")]
    [InlineData("plaintext")]
    public void LegacyPreLayoutUsesExistingLimitsAndCancellation(string tag)
    {
        string html = "<" + tag + " id=x>x";
        Assert.NotNull(UnorderedList(html, options: new()
        {
            MaxBoxes = 3,
            MaxLines = 1,
            MaxTextCharacters = 1,
            MaxShapedGlyphs = 1,
            MaxShapingCalls = 2
        }).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, options: new() { MaxBoxes = 2 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html + "y", options: new() { MaxTextCharacters = 1 }));
        var doc = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(doc, [new("*{margin:0}")], cancellationToken: Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 200, cancellationToken: canceled.Token));
    }

    [Theory]
    [InlineData("nowrap", 1, "a-b c/d")]
    [InlineData("pre", 2, "  a-b  c/d  ")]
    public void NonWrappingPunctuationKeepsExistingWhitespaceAndForcedBreakSemantics(
        string mode, int lines, string expected)
    {
        var box = Find(Layout("<p id=x>  a-b \n c/d  </p>", "#x{white-space:" + mode + "}", width: 10).Root!, "x");
        Assert.Equal(lines, box.Lines.Count);
        var actual = string.Concat(box.Lines.SelectMany(line => line.Fragments).Select(fragment => fragment.Run.Text));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("a@b")]
    [InlineData("a@1")]
    [InlineData("1@b")]
    [InlineData("1@2")]
    [InlineData("A@Z")]
    [InlineData("a_b")]
    [InlineData("a_1")]
    [InlineData("1_b")]
    [InlineData("1_2")]
    [InlineData("A_9")]
    [InlineData("a+b")]
    [InlineData("a+1")]
    [InlineData("1+b")]
    [InlineData("1+2")]
    [InlineData("9+Z")]
    public void AsciiEmailJoinersBetweenLettersAndDigitsRemainUnbroken(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var (document, styles) = Page("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}");
            var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
            foreach (var width in new[] { 10.0, 15.0 })
            {
                var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), width, 200,
                    cancellationToken: Cancellation).Root!, "x");
                var fragment = Assert.Single(Assert.Single(box.Lines).Fragments);
                Assert.Same(source, fragment.Source);
                Assert.Equal(text, fragment.Run.Text);
                Assert.Equal(15, fragment.Run.Width);
                Assert.Equal(width, box.Content.Width);
            }
        }
    }

    [Theory]
    [InlineData("normal", "first.last+tag@example.com", 130, "first.last+tag@example.com")]
    [InlineData("normal", "first.last+tag@example.com", 20, "first.last+tag@example.com")]
    [InlineData("pre-line", "first.last+tag@example.com", 130, "first.last+tag@example.com")]
    [InlineData("pre-line", "first.last+tag@example.com", 20, "first.last+tag@example.com")]
    [InlineData("normal", "go user_name@example.com", 105, "go|user_name@example.com")]
    [InlineData("normal", "a@b  c_d", 35, "a@b c_d")]
    [InlineData("normal", "a@b\nc_d", 35, "a@b c_d")]
    [InlineData("pre-line", "a@b\nc_d\ne+f", 100, "a@b|c_d|e+f")]
    [InlineData("normal", "a@b-c_d", 20, "a@b-|c_d")]
    [InlineData("pre-line", "a-b+c", 10, "a-|b+c")]
    [InlineData("normal", "a/b-c+d", 20, "a/b-|c+d")]
    public void AsciiEmailRunsKeepExistingWhitespaceAndHyphenBreaks(
        string mode, string text, double width, string expected)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width).Root!, "x");
        var lines = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(expected.Split('|'), lines);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("pre-line")]
    public void AsciiEmailHyphenBreaksPreserveSourceIdentity(string mode)
    {
        var (document, styles) = Page("<p id=x>aa-bb+cc</p>", "#x{white-space:" + mode + "}");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 25, 200,
            cancellationToken: Cancellation).Root!, "x");
        var fragments = box.Lines.SelectMany(line => line.Fragments).ToArray();
        Assert.Equal(["aa-", "bb+cc"], fragments.Select(fragment => fragment.Run.Text));
        Assert.All(fragments, fragment => Assert.Same(source, fragment.Source));
    }

    [Theory]
    [InlineData("@")]
    [InlineData("_")]
    [InlineData("+")]
    public void AsciiEmailJoinersRetainExactTableIntrinsicWidths(string joiner)
    {
        var word = "a" + joiner + "b";
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var css = "td{white-space:" + mode + "}";
            var unbroken = UnorderedList("<table id=t><tr><td id=c>" + word + "</td></tr></table>",
                css, width: 10).Root!;
            var cell = Find(unbroken, "c");
            Assert.Equal(21, Find(unbroken, "t").Content.Width);
            Assert.Equal(15, cell.Content.Width);
            var fragment = Assert.Single(Assert.Single(cell.Lines).Fragments);
            Assert.Equal(word, fragment.Run.Text);
            Assert.Same(Assert.IsType<DomText>(cell.Element.ChildNodes[0]), fragment.Source);

            var mixed = UnorderedList("<table id=t><tr><td id=c>" + word + "-c</td></tr></table>",
                css, width: 10).Root!;
            cell = Find(mixed, "c");
            Assert.Equal(26, Find(mixed, "t").Content.Width);
            Assert.Equal(20, cell.Content.Width);
            var fragments = cell.Lines.SelectMany(line => line.Fragments).ToArray();
            Assert.Equal([word + "-", "c"], fragments.Select(item => item.Run.Text));
            Assert.All(fragments, item => Assert.Same(Assert.IsType<DomText>(cell.Element.ChildNodes[0]), item.Source));
        }
    }

    [Fact]
    public void EmailAddressContributesItsFullExactTableIntrinsicWidth()
    {
        const string address = "first.last+tag@example.com";
        foreach (var width in new[] { 10.0, 200.0 })
        {
            var root = UnorderedList("<table id=t><tr><td id=c>" + address + "</td></tr></table>", width: width).Root!;
            Assert.Equal(136, Find(root, "t").Content.Width);
            Assert.Equal(130, Find(root, "c").Content.Width);
            Assert.Equal(address, Assert.Single(Assert.Single(Find(root, "c").Lines).Fragments).Run.Text);
        }
    }

    [Theory]
    [InlineData("a@@b")]
    [InlineData("a__b")]
    [InlineData("a++b")]
    [InlineData("a@_b")]
    [InlineData("a+@b")]
    [InlineData("a@.b")]
    [InlineData("a._b")]
    [InlineData("a+;b")]
    [InlineData("a-@b")]
    [InlineData("a+-b")]
    [InlineData("a@/b")]
    [InlineData("a/@b")]
    [InlineData("a@\u00e9")]
    [InlineData("\u00e9@a")]
    [InlineData("a_\u00e9")]
    [InlineData("\u00e9_a")]
    [InlineData("a+\u00e9")]
    [InlineData("\u00e9+a")]
    [InlineData("a\u0301@b")]
    [InlineData("a@\u0301b")]
    [InlineData("a_\u00a0b")]
    [InlineData("a+b?x=1")]
    [InlineData("a@<span>b</span>")]
    [InlineData("a<span>_b</span>")]
    [InlineData("a<span>+</span>b")]
    public void AsciiEmailJoinersDoNotAdmitOtherNeighborsOrCrossNodeWords(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            Assert.Throws<UnsupportedLayoutException>(() =>
                Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));
        }
    }

    [Theory]
    [InlineData("@")]
    [InlineData("_")]
    [InlineData("+")]
    public void AsciiEmailJoinersKeepPreviouslyAcceptedWordEdgeBehavior(string joiner)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            foreach (var text in new[] { joiner, joiner + "a", "a" + joiner })
            {
                var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}").Root!, "x");
                Assert.Equal(text, Assert.Single(Assert.Single(box.Lines).Fragments).Run.Text);
            }
        }
    }

    [Theory]
    [InlineData("@")]
    [InlineData("_")]
    [InlineData("+")]
    public void AsciiEmailJoinersShareExactTextShapingAndHyphenWorkLimits(string joiner)
    {
        var html = "<p>a" + joiner + "b</p>";
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 3,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 2,
            MaxLines = 1,
            MaxLineBreakOperations = 1
        };
        Assert.NotNull(Layout(html, width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout(html, width: 10, options: exact with { MaxTextCharacters = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, width: 10, options: exact with { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, width: 10, options: exact with { MaxShapingCalls = 1 }));

        var mixedHtml = "<p>aa-bb" + joiner + "cc</p>";
        var mixed = new LayoutOptions
        {
            MaxTextCharacters = 8,
            MaxShapedGlyphs = 16,
            MaxShapingCalls = 5,
            MaxLines = 2,
            MaxLineBreakOperations = 29
        };
        Assert.NotNull(Layout(mixedHtml, width: 25, options: mixed).Root);
        Assert.Throws<LayoutLimitException>(() => Layout(mixedHtml, width: 25, options: mixed with { MaxTextCharacters = 7 }));
        Assert.Throws<LayoutLimitException>(() => Layout(mixedHtml, width: 25, options: mixed with { MaxShapedGlyphs = 15 }));
        Assert.Throws<LayoutLimitException>(() => Layout(mixedHtml, width: 25, options: mixed with { MaxShapingCalls = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout(mixedHtml, width: 25, options: mixed with { MaxLines = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout(mixedHtml, width: 25, options: mixed with { MaxLineBreakOperations = 28 }));
        Assert.NotNull(Layout(mixedHtml + mixedHtml, width: 25, options: new() { MaxLineBreakOperations = 58 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            Layout(mixedHtml + mixedHtml, width: 25, options: new() { MaxLineBreakOperations = 57 }));
    }

    [Fact]
    public void AsciiEmailTableMeasurementAndFinalLayoutShareExactBudgets()
    {
        const string html = "<table><tr><td>a@b</td></tr></table>";
        var exact = new LayoutOptions
        {
            MaxBoxes = 6,
            MaxNodes = 12,
            MaxDepth = 7,
            MaxLines = 3,
            MaxTextCharacters = 6,
            MaxShapedGlyphs = 9,
            MaxShapingCalls = 6,
            MaxLineBreakOperations = 1
        };
        Assert.NotNull(UnorderedList(html, width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxBoxes = 5 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxNodes = 11 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxDepth = 6 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxLines = 2 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxTextCharacters = 5 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxShapedGlyphs = 8 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxShapingCalls = 5 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AsciiEmailRunsObserveCancellationDuringShapingAndTableMeasurement(bool table)
    {
        const string word = "aa-bb+cc";
        var html = table ? "<table><tr><td>" + word + "</td></tr></table>" : "<p>" + word + "</p>";
        var document = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, cancellationToken: Cancellation);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var shaper = new CancelOnTextShaper(cancellation, word);
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            shaper, 25, 200, cancellationToken: cancellation.Token));
        Assert.True(shaper.CanceledOnText);
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("a.1")]
    [InlineData("1.b")]
    [InlineData("1.2")]
    [InlineData("a,b")]
    [InlineData("a,1")]
    [InlineData("1,b")]
    [InlineData("1,2")]
    [InlineData("a:b")]
    [InlineData("a:1")]
    [InlineData("1:b")]
    [InlineData("1:2")]
    [InlineData("a;b")]
    [InlineData("a;1")]
    [InlineData("1;b")]
    [InlineData("1;2")]
    [InlineData("A.B")]
    [InlineData("A:9")]
    [InlineData("9;Z")]
    public void AsciiInfixSeparatorsBetweenLettersAndDigitsRemainUnbroken(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var (document, styles) = Page("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}");
            var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
            var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 10, 200,
                cancellationToken: Cancellation).Root!, "x");
            var fragment = Assert.Single(Assert.Single(box.Lines).Fragments);
            Assert.Same(source, fragment.Source);
            Assert.Equal(text, fragment.Run.Text);
            Assert.Equal(15, fragment.Run.Width);
            Assert.Equal(10, box.Content.Width);
        }
    }

    [Theory]
    [InlineData("normal", "example.com", 55, "example.com")]
    [InlineData("normal", "example.com", 20, "example.com")]
    [InlineData("normal", "v1.2.3", 15, "v1.2.3")]
    [InlineData("normal", "1,000.25", 20, "1,000.25")]
    [InlineData("normal", "12:30:45", 20, "12:30:45")]
    [InlineData("normal", "e.g.", 10, "e.g.")]
    [InlineData("normal", "go example.com", 55, "go|example.com")]
    [InlineData("normal", "a.b-c", 20, "a.b-|c")]
    [InlineData("normal", "a-b.c", 10, "a-|b.c")]
    [InlineData("normal", "a/b.c-d", 30, "a/b.c-|d")]
    [InlineData("pre-line", "a:b\nc;d", 10, "a:b|c;d")]
    public void AsciiInfixRunsKeepExistingSpaceAndHyphenBreaks(
        string mode, string text, double width, string expected)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width).Root!, "x");
        var lines = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(expected.Split('|'), lines);
    }

    [Fact]
    public void AsciiInfixRunsRetainTableIntrinsicWidthsAndHyphenSegmentation()
    {
        var unbroken = UnorderedList("<table id=t><tr><td id=c>a.b</td></tr></table>", width: 10).Root!;
        Assert.Equal(21, Find(unbroken, "t").Content.Width);
        Assert.Equal(15, Find(unbroken, "c").Content.Width);
        Assert.Equal("a.b", Assert.Single(Assert.Single(Find(unbroken, "c").Lines).Fragments).Run.Text);

        var mixed = UnorderedList("<table id=t><tr><td id=c>a.b-c</td></tr></table>", width: 10).Root!;
        Assert.Equal(26, Find(mixed, "t").Content.Width);
        Assert.Equal(20, Find(mixed, "c").Content.Width);
        Assert.Equal(["a.b-", "c"], Find(mixed, "c").Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void AsciiInfixHyphenBreaksPreserveSourceIdentity()
    {
        var (document, styles) = Page("<p id=x>aa.bb-cc</p>");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 30, 200,
            cancellationToken: Cancellation).Root!, "x");
        var fragments = box.Lines.SelectMany(line => line.Fragments).ToArray();
        Assert.Equal(["aa.bb-", "cc"], fragments.Select(fragment => fragment.Run.Text));
        Assert.All(fragments, fragment => Assert.Same(source, fragment.Source));
    }

    [Theory]
    [InlineData("a..b")]
    [InlineData("a,,b")]
    [InlineData("a::b")]
    [InlineData("a;;b")]
    [InlineData("a.\u00e9")]
    [InlineData("\u00e9.a")]
    [InlineData("a._b")]
    [InlineData("a<span>.</span>b")]
    [InlineData("a.<span>b</span>")]
    public void OtherInfixPunctuationAndCrossNodeCasesRemainUnsupported(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            Assert.Throws<UnsupportedLayoutException>(() =>
                Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));
        }
    }

    [Fact]
    public void AsciiInfixRunsShareExactTextShapingAndHyphenWorkLimits()
    {
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 3,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 2,
            MaxLines = 1,
            MaxLineBreakOperations = 1
        };
        Assert.NotNull(Layout("<p>a.b</p>", width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a.b</p>", width: 10,
            options: exact with { MaxTextCharacters = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a.b</p>", width: 10,
            options: exact with { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a.b</p>", width: 10,
            options: exact with { MaxShapingCalls = 1 }));
        Assert.NotNull(Layout("<p>a.b c.d</p>", width: 15, options: new() { MaxLines = 2 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            Layout("<p>a.b c.d</p>", width: 15, options: new() { MaxLines = 1 }));

        var mixed = new LayoutOptions { MaxLineBreakOperations = 29 };
        Assert.NotNull(Layout("<p>aa-bb.cc</p>", width: 25, options: mixed).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb.cc</p>", width: 25,
            options: mixed with { MaxLineBreakOperations = 28 }));
        Assert.NotNull(Layout("<p>aa-bb.cc</p><p>aa-bb.cc</p>", width: 25,
            options: mixed with { MaxLineBreakOperations = 58 }).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb.cc</p><p>aa-bb.cc</p>", width: 25,
            options: mixed with { MaxLineBreakOperations = 57 }));
    }

    [Fact]
    public void AsciiInfixRunsObserveCancellationFromTheShaper()
    {
        var (document, styles) = Page("<p>a.b</p>");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelingShaper(cancellation), 10, 200, cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("normal", "a/b", 10, "a/b")]
    [InlineData("normal", "and/or", 15, "and/or")]
    [InlineData("normal", "aa/bb", 25, "aa/bb")]
    [InlineData("normal", "aa/bb", 24, "aa/bb")]
    [InlineData("normal", "A/z", 10, "A/z")]
    [InlineData("normal", "a/b/c", 10, "a/b/c")]
    [InlineData("normal", "go and/or", 30, "go|and/or")]
    [InlineData("normal", "a-b/c", 10, "a-|b/c")]
    [InlineData("normal", "a/b-c", 20, "a/b-|c")]
    [InlineData("normal", "a/b-d/e", 20, "a/b-|d/e")]
    [InlineData("normal", "a/b.", 10, "a/b.")]
    [InlineData("pre-line", "a/b\nc/d", 10, "a/b|c/d")]
    public void InternalAsciiSolidusStaysUnbrokenInWrappingText(
        string mode, string text, double width, string expected)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width).Root!, "x");
        var actual = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(expected.Split('|'), actual);
        Assert.Equal(text.Replace("\n", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal),
            string.Concat(actual).Replace(" ", "", StringComparison.Ordinal));
    }

    [Fact]
    public void SolidusWordOverflowsAsOneShapedRunAndRetainsItsSource()
    {
        var (document, styles) = Page("<p id=x>a/b</p>");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 10, 200,
            cancellationToken: Cancellation).Root!, "x");
        var fragment = Assert.Single(Assert.Single(box.Lines).Fragments);
        Assert.Same(source, fragment.Source);
        Assert.Equal("a/b", fragment.Run.Text);
        Assert.Equal(15, fragment.Run.Width);
        Assert.Equal(10, box.Content.Width);
    }

    [Fact]
    public void MixedHyphenAndSolidusFragmentsRetainTheirSource()
    {
        var (document, styles) = Page("<p id=x>aa-bb/cc</p>");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 25, 200,
            cancellationToken: Cancellation).Root!, "x");
        var fragments = box.Lines.SelectMany(line => line.Fragments).ToArray();
        Assert.Equal(["aa-", "bb/cc"], fragments.Select(fragment => fragment.Run.Text));
        Assert.All(fragments, fragment => Assert.Same(source, fragment.Source));
    }

    [Fact]
    public void SolidusWordContributesItsFullWidthToTableIntrinsicSizing()
    {
        var root = UnorderedList("<table id=t><tr><td id=c>a/b</td></tr></table>", width: 10).Root!;
        Assert.Equal(21, Find(root, "t").Content.Width);
        var cell = Find(root, "c");
        Assert.Equal(15, cell.Content.Width);
        Assert.Equal("a/b", Assert.Single(Assert.Single(cell.Lines).Fragments).Run.Text);

        var mixed = UnorderedList("<table id=t><tr><td id=c>a/b-c</td></tr></table>", width: 10).Root!;
        Assert.Equal(26, Find(mixed, "t").Content.Width);
        Assert.Equal(20, Find(mixed, "c").Content.Width);
        Assert.Equal(["a/b-", "c"], Find(mixed, "c").Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/a")]
    [InlineData("a/")]
    [InlineData("a//b")]
    [InlineData("1/a")]
    [InlineData("a/1")]
    [InlineData("a/\u00e9")]
    [InlineData("\u00e9/a")]
    [InlineData("a / b")]
    [InlineData("a/<span>b</span>")]
    [InlineData("a<span>/b</span>")]
    [InlineData("a<span>/</span>b")]
    public void OtherSolidusAndCrossNodeCasesRemainExplicitlyUnsupported(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var error = Assert.Throws<UnsupportedLayoutException>(() =>
                Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));
            Assert.Contains("solidus", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SolidusWordsRespectExactTextAndShapingLimitsWithoutBreakSearch()
    {
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 3,
            MaxShapedGlyphs = 3,
            MaxShapingCalls = 2,
            MaxLines = 1,
            MaxLineBreakOperations = 1
        };
        Assert.NotNull(Layout("<p>a/b</p>", width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a/b</p>", width: 10,
            options: exact with { MaxTextCharacters = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a/b</p>", width: 10,
            options: exact with { MaxShapedGlyphs = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a/b</p>", width: 10,
            options: exact with { MaxShapingCalls = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Layout("<p>a/b</p>", width: 10,
            options: exact with { MaxLineBreakOperations = 0 }));
    }

    [Fact]
    public void MixedHyphenAndSolidusBreakSearchSharesExactLimits()
    {
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 8,
            MaxShapedGlyphs = 16,
            MaxShapingCalls = 5,
            MaxLines = 2,
            MaxLineBreakOperations = 29
        };
        Assert.NotNull(Layout("<p>aa-bb/cc</p>", width: 25, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p>", width: 25,
            options: exact with { MaxTextCharacters = 7 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p>", width: 25,
            options: exact with { MaxShapedGlyphs = 15 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p>", width: 25,
            options: exact with { MaxShapingCalls = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p>", width: 25,
            options: exact with { MaxLines = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p>", width: 25,
            options: exact with { MaxLineBreakOperations = 28 }));
        Assert.NotNull(Layout("<p>aa-bb/cc</p><p>aa-bb/cc</p>", width: 25,
            options: new() { MaxLineBreakOperations = 58 }).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb/cc</p><p>aa-bb/cc</p>", width: 25,
            options: new() { MaxLineBreakOperations = 57 }));
    }

    [Fact]
    public void SolidusLayoutObservesCancellationFromTheShaper()
    {
        var (document, styles) = Page("<p>a/b</p>");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelingShaper(cancellation), 10, 200, cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("-10", 15)]
    [InlineData("-10", 10)]
    [InlineData("-1,000.25", 45)]
    [InlineData("-1,000.25", 20)]
    [InlineData("2026-10-31", 50)]
    [InlineData("2026-10-31", 24)]
    [InlineData("1/2", 15)]
    [InlineData("1/2", 10)]
    [InlineData("24/7", 20)]
    [InlineData("24/7", 10)]
    [InlineData("a-1", 15)]
    [InlineData("a-1", 10)]
    [InlineData("-1/2", 10)]
    [InlineData("1/2/3", 10)]
    [InlineData("1-2", 10)]
    public void BoundedNumericTextUnbreakableWordsKeepSourceAndExactGeometry(string text, double width)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var (document, styles) = Page("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}");
            var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
            var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), width, 200,
                cancellationToken: Cancellation).Root!, "x");
            var fragment = Assert.Single(Assert.Single(box.Lines).Fragments);
            Assert.Same(source, fragment.Source);
            Assert.Equal(text, fragment.Run.Text);
            Assert.Equal(text.Length * 5, fragment.Run.Width);
            Assert.Equal(width, box.Content.Width);
        }
    }

    [Theory]
    [InlineData("1-a", 15, "1-a")]
    [InlineData("1-a", 14, "1-|a")]
    [InlineData("1-a", 5, "1-|a")]
    [InlineData("a-1-b", 25, "a-1-b")]
    [InlineData("a-1-b", 24, "a-1-|b")]
    [InlineData("a-1-b", 20, "a-1-|b")]
    [InlineData("a-1-b", 10, "a-1-|b")]
    [InlineData("1-a-2-b", 35, "1-a-2-b")]
    [InlineData("1-a-2-b", 34, "1-a-2-|b")]
    [InlineData("1-a-2-b", 30, "1-a-2-|b")]
    [InlineData("1-a-2-b", 20, "1-|a-2-|b")]
    [InlineData("1-a-2-b", 10, "1-|a-2-|b")]
    [InlineData("-1-a-2-b", 15, "-1-|a-2-|b")]
    [InlineData("1/2-3-a/b", 20, "1/2-3-|a/b")]
    [InlineData("A-9-Z", 10, "A-9-|Z")]
    public void BoundedNumericTextBreaksOnlyAfterHyphensFollowedByLetters(
        string text, double width, string expected)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var (document, styles) = Page("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}");
            var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
            var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), width, 200,
                cancellationToken: Cancellation).Root!, "x");
            var fragments = box.Lines.SelectMany(line => line.Fragments).ToArray();
            Assert.Equal(expected.Split('|'), box.Lines.Select(line =>
                string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
            Assert.Equal(text, string.Concat(fragments.Select(fragment => fragment.Run.Text)));
            Assert.All(fragments, fragment => Assert.Same(source, fragment.Source));
        }
    }

    [Theory]
    [InlineData("normal", "-10 1/2", 35, "-10 1/2")]
    [InlineData("normal", "-10 1/2", 34, "-10|1/2")]
    [InlineData("normal", "x 1-a", 20, "x 1-|a")]
    [InlineData("normal", "x 1-a", 15, "x|1-a")]
    [InlineData("normal", "x 1-a", 10, "x|1-|a")]
    [InlineData("normal", "-10<br>1/2", 15, "-10|1/2")]
    [InlineData("pre-line", "-10\n1/2", 15, "-10|1/2")]
    [InlineData("pre-line", "a-1-b\n24/7", 20, "a-1-|b|24/7")]
    public void BoundedNumericTextKeepsSpaceAndForcedBreakBehavior(
        string mode, string html, double width, string expected)
    {
        var box = Find(Layout("<p id=x>" + html + "</p>", "#x{white-space:" + mode + "}", width).Root!, "x");
        Assert.Equal(expected.Split('|'), box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Theory]
    [InlineData("nowrap", "a-1-b", "a-1-b")]
    [InlineData("nowrap", "a--b 1/a -ab", "a--b 1/a -ab")]
    [InlineData("pre", "a-1-b\n24/7", "a-1-b|24/7")]
    [InlineData("pre", "a--b 1/a -ab", "a--b 1/a -ab")]
    public void BoundedNumericTextDoesNotAlterNonwrappingModes(string mode, string text, string expected)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", 10).Root!, "x");
        Assert.Equal(expected.Split('|'), box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Theory]
    [InlineData("-ab")]
    [InlineData("-")]
    [InlineData("ab-")]
    [InlineData("-1-")]
    [InlineData("a--b")]
    [InlineData("1--2")]
    [InlineData("--10")]
    [InlineData("-\u00e9")]
    [InlineData("-\u00b2")]
    [InlineData("\u00e9-1")]
    [InlineData("1-\u00e9")]
    [InlineData("\u00b2-1")]
    [InlineData("1-\u00b2")]
    [InlineData("/1")]
    [InlineData("1/")]
    [InlineData("1//2")]
    [InlineData("1/2/")]
    [InlineData("1/a")]
    [InlineData("a/1")]
    [InlineData("1/\u00e9")]
    [InlineData("\u00e9/1")]
    [InlineData("1/\u00b2")]
    [InlineData("\u00b2/1")]
    [InlineData("1 / 2")]
    [InlineData("-<span>1</span>")]
    [InlineData("a-<span>1</span>")]
    [InlineData("1<span>-1</span>")]
    [InlineData("1<span>-a</span>")]
    [InlineData("1/<span>2</span>")]
    [InlineData("1<span>/2</span>")]
    [InlineData("1<span>/</span>2")]
    public void BoundedNumericTextKeepsUnsupportedNeighborsAndNodeBoundaries(string text)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            Assert.Throws<UnsupportedLayoutException>(() =>
                Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));
        }
    }

    [Theory]
    [InlineData("-10")]
    [InlineData("2026-10-31")]
    [InlineData("1/2")]
    [InlineData("24/7")]
    [InlineData("a-1")]
    public void BoundedNumericTextWithoutBreaksRetainsExactSharedLimits(string text)
    {
        var html = "<p>" + text + "</p>";
        var exact = new LayoutOptions
        {
            MaxTextCharacters = text.Length,
            MaxShapedGlyphs = text.Length,
            MaxShapingCalls = 2,
            MaxLines = 1,
            MaxLineBreakOperations = 1
        };
        Assert.NotNull(Layout(html, width: 5, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 5, options: exact with { MaxTextCharacters = text.Length - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 5, options: exact with { MaxShapedGlyphs = text.Length - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 5, options: exact with { MaxShapingCalls = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Layout(html, width: 5, options: exact with { MaxLineBreakOperations = 0 }));
    }

    [Theory]
    [InlineData("a-1-b", 10, 5, 2, 16)]
    [InlineData("1-a-2-b", 25, 9, 3, 43)]
    public void BoundedNumericTextMixedBreakSearchRetainsExactSharedLimits(
        string text, int glyphs, int calls, int lines, long work)
    {
        var html = "<p>" + text + "</p>";
        var exact = new LayoutOptions
        {
            MaxTextCharacters = text.Length,
            MaxShapedGlyphs = glyphs,
            MaxShapingCalls = calls,
            MaxLines = lines,
            MaxLineBreakOperations = work
        };
        Assert.NotNull(Layout(html, width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 10, options: exact with { MaxTextCharacters = text.Length - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 10, options: exact with { MaxShapedGlyphs = glyphs - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 10, options: exact with { MaxShapingCalls = calls - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 10, options: exact with { MaxLines = lines - 1 }));
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, width: 10, options: exact with { MaxLineBreakOperations = work - 1 }));
        Assert.NotNull(Layout(html + html, width: 10, options: new() { MaxLineBreakOperations = work * 2 }).Root);
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html + html, width: 10, options: new() { MaxLineBreakOperations = work * 2 - 1 }));
    }

    [Theory]
    [InlineData("-10", 10, 21, 15, "-10")]
    [InlineData("1/2", 10, 21, 15, "1/2")]
    [InlineData("24/7", 10, 26, 20, "24/7")]
    [InlineData("2026-10-31", 10, 56, 50, "2026-10-31")]
    [InlineData("a-1", 10, 21, 15, "a-1")]
    [InlineData("1-a", 10, 16, 10, "1-|a")]
    [InlineData("a-1-b", 10, 26, 20, "a-1-|b")]
    [InlineData("a-1-b", 30, 30, 24, "a-1-|b")]
    [InlineData("a-1-b", 31, 31, 25, "a-1-b")]
    [InlineData("1-a-2-b", 10, 26, 20, "1-|a-2-|b")]
    [InlineData("1-a-2-b", 36, 36, 30, "1-a-2-|b")]
    [InlineData("1-a-2-b", 41, 41, 35, "1-a-2-b")]
    [InlineData("1/2-3-a/b", 10, 36, 30, "1/2-3-|a/b")]
    public void BoundedNumericTextTableIntrinsicAndFinalWidthsUseTheSameOpportunities(
        string text, double viewport, double tableWidth, double cellWidth, string expected)
    {
        foreach (var mode in new[] { "normal", "pre-line" })
        {
            var root = UnorderedList("<table id=t><tr><td id=c>" + text + "</td></tr></table>",
                "td{white-space:" + mode + "}", width: viewport).Root!;
            var table = Find(root, "t");
            var cell = Find(root, "c");
            var source = Assert.IsType<DomText>(cell.Element.ChildNodes[0]);
            Assert.Equal(tableWidth, table.Content.Width);
            Assert.Equal(cellWidth, cell.Content.Width);
            Assert.Equal(expected.Split('|'), cell.Lines.Select(line =>
                string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
            Assert.All(cell.Lines.SelectMany(line => line.Fragments),
                fragment => Assert.Same(source, fragment.Source));

            var paragraph = Find(Layout("<p id=x>" + text + "</p>",
                "#x{white-space:" + mode + "}", width: cellWidth).Root!, "x");
            Assert.Equal(expected.Split('|'), paragraph.Lines.Select(line =>
                string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
        }
    }

    [Fact]
    public void BoundedNumericTextTableMeasurementAndFinalLayoutShareExactLimits()
    {
        const string html = "<table><tr><td>a-1-b</td></tr></table>";
        var exact = new LayoutOptions
        {
            MaxBoxes = 6,
            MaxNodes = 12,
            MaxDepth = 7,
            MaxLines = 5,
            MaxTextCharacters = 10,
            MaxShapedGlyphs = 25,
            MaxShapingCalls = 12,
            MaxLineBreakOperations = 38
        };
        Assert.NotNull(UnorderedList(html, width: 10, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxBoxes = 5 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxNodes = 11 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxDepth = 6 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxLines = 4 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxTextCharacters = 9 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxShapedGlyphs = 24 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxShapingCalls = 11 }));
        Assert.Throws<LayoutLimitException>(() => UnorderedList(html, width: 10, options: exact with { MaxLineBreakOperations = 37 }));
    }

    [Theory]
    [InlineData(false, "-10", "-10")]
    [InlineData(true, "1/2", "1/2")]
    [InlineData(false, "a-1-b", "a-1-b")]
    [InlineData(false, "a-1-b", "a-1-")]
    [InlineData(true, "a-1-b", "a-1-")]
    public void BoundedNumericTextObservesCancellationDuringShapingAndTableMeasurement(
        bool table, string text, string canceledText)
    {
        var html = table ? "<table><tr><td>" + text + "</td></tr></table>" : "<p>" + text + "</p>";
        var document = HtmlParser.Parse("<!doctype html>" + html, cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, cancellationToken: Cancellation);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var shaper = new CancelOnTextShaper(cancellation, canceledText);
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            shaper, 10, 200, cancellationToken: cancellation.Token));
        Assert.True(shaper.CanceledOnText);
    }

    [Fact]
    public void BoundedNumericTextWrappingIsDeterministicAcrossRepeatedLayouts()
    {
        var (document, styles) = Page("<p id=x>1-a-2-b</p>");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var first = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 10, 200,
            cancellationToken: Cancellation).Root!, "x");
        var second = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 10, 200,
            cancellationToken: Cancellation).Root!, "x");
        Assert.Equal(first.Lines.Select(line => line.Bounds), second.Lines.Select(line => line.Bounds));
        Assert.Equal(first.Lines.SelectMany(line => line.Fragments)
            .Select(fragment => (fragment.Run.Text, fragment.X, fragment.Baseline)),
            second.Lines.SelectMany(line => line.Fragments)
                .Select(fragment => (fragment.Run.Text, fragment.X, fragment.Baseline)));
        Assert.All(second.Lines.SelectMany(line => line.Fragments), fragment => Assert.Same(source, fragment.Source));
    }

    [Theory]
    [InlineData("normal", "aa-bb", 25, "aa-bb")]
    [InlineData("normal", "aa-bb", 24, "aa-|bb")]
    [InlineData("normal", "aa-bb", 15, "aa-|bb")]
    [InlineData("normal", "aa-bb", 10, "aa-|bb")]
    [InlineData("normal", "a-b-c", 20, "a-b-|c")]
    [InlineData("normal", "a-b-c", 10, "a-|b-|c")]
    [InlineData("normal", "x aa-bb", 25, "x aa-|bb")]
    [InlineData("normal", "x aa-bb", 20, "x|aa-|bb")]
    [InlineData("normal", "aaa b-c", 10, "aaa|b-|c")]
    [InlineData("normal", "aa-bb cc-dd", 25, "aa-bb|cc-dd")]
    [InlineData("normal", "aa-bb.", 15, "aa-|bb.")]
    [InlineData("pre-line", "a-b\nc-d", 10, "a-|b|c-|d")]
    public void InternalAsciiHyphensProvideSoftWrapOpportunities(
        string mode, string text, double width, string expected)
    {
        var box = Find(Layout("<p id=x>" + text + "</p>", "#x{white-space:" + mode + "}", width).Root!, "x");
        var actual = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(expected.Split('|'), actual);
        Assert.Equal(text.Replace("\n", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal),
            string.Concat(actual).Replace(" ", "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("pre-line")]
    [InlineData("pre-wrap")]
    [InlineData("break-spaces")]
    public void InternalU2010HyphensProvideSoftWrapOpportunities(string mode)
    {
        var (document, styles) = Page("<p id=x>aa\u2010bb</p>", "#x{white-space:" + mode + "}");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 15, 200,
            cancellationToken: Cancellation).Root!, "x");
        var lines = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(["aa\u2010", "bb"], lines);
        Assert.All(box.Lines.SelectMany(line => line.Fragments), fragment => Assert.Same(source, fragment.Source));
    }

    [Fact]
    public void MultipleU2010HyphensAndTableIntrinsicSizingUseTheSameBreaks()
    {
        var box = Find(Layout("<p id=x>aa\u2010bb\u2010cc</p>", width: 15).Root!, "x");
        Assert.Equal(["aa\u2010", "bb\u2010", "cc"], box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));

        var root = UnorderedList("<table id=t><tr><td id=c>aa\u2010bb</td></tr></table>", width: 10).Root!;
        var cell = Find(root, "c");
        Assert.Equal(15, cell.Content.Width);
        Assert.Equal(["aa\u2010", "bb"], cell.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Theory]
    [InlineData("pre")]
    [InlineData("nowrap")]
    public void U2010HyphensDoNotCreateWrapsWhenWrappingIsDisabled(string mode)
    {
        var box = Find(Layout("<p id=x>aa\u2010bb</p>", "#x{white-space:" + mode + "}", 10).Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal("aa\u2010bb", string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
    }

    [Fact]
    public void U2010HyphenDoesNotBreakBeforeAnAsciiDigit()
    {
        var box = Find(Layout("<p id=x>aa\u20101</p>", width: 10).Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal("aa\u20101", string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
    }

    [Fact]
    public void U2010HyphensShareGreedyFittingWithWbrOpportunities()
    {
        var box = Find(Layout("<p id=x>aa\u2010bb<wbr>cc</p>", width: 15).Root!, "x");
        Assert.Equal(["aa\u2010", "bb", "cc"], box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void U2010HyphenBreakSearchSharesTheExactLineBreakBudget()
    {
        var exact = new LayoutOptions { MaxLineBreakOperations = 17 };
        Assert.NotNull(Layout("<p>aa\u2010bb</p>", width: 15, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa\u2010bb</p>", width: 15,
            options: exact with { MaxLineBreakOperations = 16 }));
    }

    [Fact]
    public void U2010HyphenBreakSearchObservesCancellationFromTheShaper()
    {
        var (document, styles) = Page("<p>aa\u2010bb</p>");
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelingShaper(cancellation), 15, 200, cancellationToken: cancellation.Token));
    }

    [Fact]
    public void AnUnwrappedHyphenatedWordRemainsOneShapedRun()
    {
        var box = Find(Layout("<p id=x>aa-bb</p>", width: 25).Root!, "x");
        var fragment = Assert.Single(Assert.Single(box.Lines).Fragments);
        Assert.Equal("aa-bb", fragment.Run.Text);
        Assert.Equal(25, fragment.Run.Width);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("pre-line")]
    [InlineData("pre-wrap")]
    [InlineData("break-spaces")]
    public void SoftHyphensAreInvisibleUnlessTheirWrappingOpportunityIsChosen(string mode)
    {
        var (document, styles) = Page("<p id=x>aa\u00ADbb</p>", "#x{white-space:" + mode + "}");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 15, 200,
            cancellationToken: Cancellation).Root!, "x");
        var lineText = box.Lines.Select(line => string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(["aa\u00AD", "bb"], lineText);
        Assert.All(box.Lines.SelectMany(line => line.Fragments), fragment => Assert.Same(source, fragment.Source));
    }

    [Theory]
    [InlineData("pre")]
    [InlineData("nowrap")]
    public void SoftHyphensRemainInvisibleWhenWrappingIsDisabled(string mode)
    {
        var box = Find(Layout("<p id=x>aa\u00ADbb</p>", "#x{white-space:" + mode + "}", 15).Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal("aabb", string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Single(line.Fragments);
    }

    [Fact]
    public void HtmlSoftHyphenEntityUsesTheSameConditionalBreak()
    {
        var box = Find(Layout("<p id=x>aa&shy;bb</p>", width: 15).Root!, "x");
        Assert.Equal(["aa\u00AD", "bb"], box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void MultipleSoftHyphensKeepTheirOffsetsAfterEarlierBreaks()
    {
        var box = Find(Layout("<p id=x>a\u00ADbc\u00ADd</p>", width: 10).Root!, "x");
        Assert.Equal(["a\u00AD", "bc\u00AD", "d"], box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void SoftHyphenAndWbrOpportunitiesShareGreedyLineFitting()
    {
        var box = Find(Layout("<p id=x>aa\u00ADbb<wbr>cc</p>", width: 15).Root!, "x");
        Assert.Equal(["aa\u00AD", "bb", "cc"], box.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void SoftHyphensContributeVisibleHyphensToAutomaticTableMinimumContentWidth()
    {
        var root = UnorderedList("<table id=t><tr><td id=c>aa\u00ADbb</td></tr></table>", width: 10).Root!;
        var cell = Find(root, "c");
        Assert.Equal(15, cell.Content.Width);
        Assert.Equal(["aa\u00AD", "bb"], cell.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Fact]
    public void SoftHyphenBreakSearchSharesTheExactLineBreakBudget()
    {
        var exact = new LayoutOptions { MaxLineBreakOperations = 23 };
        Assert.NotNull(Layout("<p>aa\u00ADbb</p>", width: 15, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa\u00ADbb</p>", width: 15,
            options: exact with { MaxLineBreakOperations = 22 }));
    }

    [Fact]
    public void SoftHyphenBreakSearchObservesCancellationFromTheShaper()
    {
        var (document, styles) = Page("<p>aa\u00ADbb</p>");
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelingShaper(cancellation), 15, 200, cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("\u00ADab")]
    [InlineData("ab\u00AD")]
    [InlineData("a\u00AD\u00ADb")]
    [InlineData("a\u00AD中")]
    public void SoftHyphensOutsideSupportedAsciiWordsRemainExplicitlyUnsupported(string text) =>
        Assert.Throws<UnsupportedLayoutException>(() => Layout("<p>" + text + "</p>"));

    [Fact]
    public void BrokenHyphenatedFragmentsRetainTheirSourceTextNode()
    {
        var (document, styles) = Page("<p id=x>aa-bb</p>");
        var source = Assert.IsType<DomText>(document.GetElementById("x")!.ChildNodes[0]);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 15, 200,
            cancellationToken: Cancellation).Root!, "x");
        Assert.All(box.Lines.SelectMany(line => line.Fragments), fragment => Assert.Same(source, fragment.Source));
    }

    [Fact]
    public void HyphenatedTextContributesItsWidestUnbreakablePartToTableIntrinsicWidth()
    {
        var root = UnorderedList("<table id=t><tr><td id=c>aa-bb</td></tr></table>", width: 10).Root!;
        Assert.Equal(21, Find(root, "t").Content.Width);
        var cell = Find(root, "c");
        Assert.Equal(15, cell.Content.Width);
        Assert.Equal(["aa-", "bb"], cell.Lines.Select(line =>
            string.Concat(line.Fragments.Select(fragment => fragment.Run.Text))));
    }

    [Theory]
    [InlineData("-ab")]
    [InlineData("ab-")]
    [InlineData("a--b")]
    [InlineData("a-b//c")]
    [InlineData("a-<span>b</span>")]
    public void OtherHyphenAndCrossNodeCasesRemainExplicitlyUnsupported(string text) =>
        Assert.Throws<UnsupportedLayoutException>(() => Layout("<p>" + text + "</p>"));

    [Theory]
    [InlineData("\u2010ab")]
    [InlineData("ab\u2010")]
    [InlineData("a\u2010\u2010b")]
    public void U2010HyphensOutsideSupportedAsciiWordsRemainExplicitlyUnsupported(string text) =>
        Assert.Throws<UnsupportedLayoutException>(() => Layout("<p>" + text + "</p>"));

    [Fact]
    public void U2010NextToUnsupportedTextStillFailsExplicitly() =>
        Assert.Throws<UnsupportedTextException>(() => Layout("<p>a\u2010中</p>"));

    [Fact]
    public void HyphenBreakWorkAndExistingTextLimitsHaveExactSharedBoundaries()
    {
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 5,
            MaxShapedGlyphs = 10,
            MaxShapingCalls = 5,
            MaxLines = 2,
            MaxLineBreakOperations = 17
        };
        Assert.NotNull(Layout("<p>aa-bb</p>", width: 15, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxTextCharacters = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxShapedGlyphs = 9 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxShapingCalls = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxLines = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxLineBreakOperations = 16 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Layout("<p>aa-bb</p>", width: 15,
            options: exact with { MaxLineBreakOperations = 0 }));
        var shared = new LayoutOptions { MaxLineBreakOperations = 34 };
        Assert.NotNull(Layout("<p>aa-bb</p><p>aa-bb</p>", width: 15, options: shared).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>aa-bb</p><p>aa-bb</p>", width: 15,
            options: shared with { MaxLineBreakOperations = 33 }));
    }

    [Fact]
    public void HyphenBreakSearchObservesCancellationFromTheShaper()
    {
        var (document, styles) = Page("<p>aa-bb</p>");
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelingShaper(cancellation), 15, 200, cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("normal", "a-b//c")]
    [InlineData("pre-line", "a-b//c")]
    [InlineData("normal", "a\u2011b")]
    [InlineData("pre-line", "a\u2011b")]
    [InlineData("normal", "a\u2013b")]
    [InlineData("pre-line", "a\u2013b")]
    public void WrappingPunctuationStillRequiresSupportedLineBreakAnalysis(string mode, string text) =>
        Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));

    [Theory]
    [InlineData("nowrap", "\u202E")]
    [InlineData("pre", "\u202E")]
    [InlineData("nowrap", "\u4E00")]
    [InlineData("pre", "\u4E00")]
    public void NonWrappingTextRetainsUnsupportedScriptAndControlFailures(string mode, string text) =>
        Assert.Throws<UnsupportedTextException>(() =>
            Layout("<p>" + text + "</p>", "p{white-space:" + mode + "}"));

    [Fact]
    public void NonWrappingPunctuationHasIdenticalIntrinsicMinimumAndMaximumWidths()
    {
        var root = UnorderedList("<table id=t><tr><td id=c>a-b/c</td></tr></table>",
            "td{white-space:nowrap}", width: 10).Root!;
        Assert.Equal(31, Find(root, "t").Content.Width);
        Assert.Equal(25, Find(root, "c").Content.Width);
        Assert.Single(Find(root, "c").Lines);
    }

    [Theory]
    [InlineData("nowrap")]
    [InlineData("pre")]
    public void NonWrappingPunctuationStillChargesExactTextAndShapingLimits(string mode)
    {
        var css = "p{white-space:" + mode + "}";
        Assert.NotNull(Layout("<p>a-b/c</p>", css, options: new()
        {
            MaxTextCharacters = 5,
            MaxShapedGlyphs = 5,
            MaxShapingCalls = 2,
            MaxLines = 1
        }).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a-b/c</p>", css,
            options: new() { MaxTextCharacters = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a-b/c</p>", css,
            options: new() { MaxShapedGlyphs = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a-b/c</p>", css,
            options: new() { MaxShapingCalls = 1 }));
    }

    [Fact]
    public void BrBreaksAndPreservedSpacesHaveExplicitLineGeometry()
    {
        var box = Find(Layout("<p id=x>a<br>b<br></p>").Root!, "x");
        Assert.Equal(2, box.Lines.Count);
        var pre = Find(Layout("<p id=x> a  </p>", "#x{white-space:pre}").Root!, "x");
        Assert.Equal(" a  ", string.Concat(pre.Lines[0].Fragments.Select(f => f.Run.Text)));
        Assert.Equal(20, pre.Lines[0].Fragments.Sum(f => f.Run.Width));
    }

    [Theory]
    [InlineData("normal", 40, 5)]
    [InlineData("normal", 42, 6)]
    [InlineData("pre-line", 41, 5.5)]
    public void JustificationDistributesSpaceAcrossSoftWrappedLines(string mode, double width, double spaceWidth)
    {
        var box = Find(Layout("<p id=x>aa bb cc dd</p>",
            "#x{text-align:justify;white-space:" + mode + "}", width).Root!, "x");
        Assert.Equal(2, box.Lines.Count);
        var fragments = box.Lines[0].Fragments;
        Assert.Equal(["aa", " ", "bb", " ", "cc"], fragments.Select(fragment => fragment.Run.Text));
        Assert.Equal([0, 10, 10 + spaceWidth, 20 + spaceWidth, 20 + 2 * spaceWidth],
            fragments.Select(fragment => fragment.X));
        Assert.Equal([10, spaceWidth, 10, spaceWidth, 10], fragments.Select(fragment => fragment.Run.Width));
        Assert.All(fragments.Where(fragment => fragment.Run.Text == " "),
            fragment => Assert.Equal(spaceWidth, Assert.Single(fragment.Run.Glyphs).Advance));
        Assert.Equal(width, fragments[^1].X + fragments[^1].Run.Width);
        var last = Assert.Single(box.Lines[1].Fragments);
        Assert.Equal("dd", last.Run.Text);
        Assert.Equal(0, last.X);
    }

    [Theory]
    [InlineData("<br>", "normal")]
    [InlineData("\n", "pre-line")]
    public void JustificationLeavesForcedAndFinalLinesStartAligned(string separator, string mode)
    {
        var box = Find(Layout("<p id=x>aa bb cc" + separator + "dd ee</p>",
            "#x{text-align:justify;white-space:" + mode + "}", width: 28).Root!, "x");
        Assert.Equal(3, box.Lines.Count);
        Assert.Equal(28, box.Lines[0].Fragments[^1].X + box.Lines[0].Fragments[^1].Run.Width);
        Assert.Equal("cc", Assert.Single(box.Lines[1].Fragments).Run.Text);
        Assert.Equal(0, box.Lines[1].Fragments[0].X);
        Assert.Equal(["dd", " ", "ee"], box.Lines[2].Fragments.Select(fragment => fragment.Run.Text));
        Assert.Equal(25, box.Lines[2].Fragments[^1].X + box.Lines[2].Fragments[^1].Run.Width);
    }

    [Theory]
    [InlineData("nowrap")]
    [InlineData("pre")]
    public void JustificationDoesNotIntroduceBreaksInNonWrappingModes(string mode)
    {
        var box = Find(Layout("<p id=x>aa bb cc</p>",
            "#x{text-align:justify;white-space:" + mode + "}", width: 10).Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal("aa bb cc", string.Concat(line.Fragments.Select(fragment => fragment.Run.Text)));
        Assert.Equal(40, line.Fragments.Sum(fragment => fragment.Run.Width));
    }

    [Fact]
    public void JustificationPreservesSourcesStylesAndHyphenBreaks()
    {
        var (document, styles) = Page("<p id=x>aa <span id=y>bb</span> cc</p>", "#x{text-align:justify}");
        var paragraph = document.GetElementById("x")!;
        var firstSource = Assert.IsType<DomText>(paragraph.ChildNodes[0]);
        var span = document.GetElementById("y")!;
        var secondSource = Assert.IsType<DomText>(span.ChildNodes[0]);
        var root = StaticLayout.Layout(document, styles, new MetricsShaper(), 28, 200,
            cancellationToken: Cancellation).Root!;
        var fragments = Find(root, "x").Lines[0].Fragments;
        Assert.Equal(["aa", " ", "bb"], fragments.Select(fragment => fragment.Run.Text));
        Assert.Same(firstSource, fragments[0].Source);
        Assert.Same(firstSource, fragments[1].Source);
        Assert.Same(secondSource, fragments[2].Source);
        Assert.Same(styles.Styles[span], fragments[2].Style);
        Assert.Equal(8, fragments[1].Run.Width);
        Assert.Equal(28, fragments[2].X + fragments[2].Run.Width);

        var hyphen = Find(Layout("<p id=x>a b-cd</p>", "#x{text-align:justify}", width: 22).Root!, "x");
        Assert.Equal(["a", " ", "b-"], hyphen.Lines[0].Fragments.Select(fragment => fragment.Run.Text));
        Assert.Equal(7, hyphen.Lines[0].Fragments[1].Run.Width);
        Assert.Equal(22, hyphen.Lines[0].Fragments[^1].X + hyphen.Lines[0].Fragments[^1].Run.Width);
        Assert.Equal("cd", Assert.Single(hyphen.Lines[1].Fragments).Run.Text);
    }

    [Fact]
    public void JustificationRetainsInlineStrutsAcrossWrappedLines()
    {
        var box = Find(Layout("<p id=x>aa <span>bb cc dd</span></p>",
            "#x{text-align:justify}span{font-size:20px;line-height:20px}", width: 38).Root!, "x");
        Assert.Equal(3, box.Lines.Count);
        Assert.All(box.Lines, line => Assert.Equal(20, line.Bounds.Height));
        Assert.Equal(8, box.Lines[0].Fragments[1].Run.Width);
        Assert.Equal(38, box.Lines[0].Fragments[^1].X + box.Lines[0].Fragments[^1].Run.Width);
        Assert.Equal("cc", Assert.Single(box.Lines[1].Fragments).Run.Text);
        Assert.Equal("dd", Assert.Single(box.Lines[2].Fragments).Run.Text);
    }

    [Fact]
    public void JustificationDistributesFractionalSlackWithoutChangingTextOrClusters()
    {
        var box = Find(Layout("<p id=x>a b c d e</p>", "#x{text-align:justify}", width: 37).Root!, "x");
        var fragments = box.Lines[0].Fragments;
        Assert.Equal("a b c d", string.Concat(fragments.Select(fragment => fragment.Run.Text)));
        var spaces = fragments.Where(fragment => fragment.Run.Text == " ").ToArray();
        Assert.Equal(3, spaces.Length);
        Assert.All(spaces, fragment =>
        {
            Assert.Equal(5 + 2.0 / 3, fragment.Run.Width, 10);
            Assert.Equal(fragment.Run.Width, Assert.Single(fragment.Run.Glyphs).Advance, 10);
            Assert.Equal(0, fragment.Run.Glyphs[0].Cluster);
        });
        Assert.Equal(37, fragments[^1].X + fragments[^1].Run.Width, 10);
    }

    [Fact]
    public void JustificationKeepsEqualSpaceWidthsAtLargeFiniteWidths()
    {
        var (document, styles) = Page("<p id=x>a b c d</p>", "#x{text-align:justify}");
        var result = StaticLayout.Layout(document, styles, new WideMetricsShaper(),
            3_800_000_000_000_000d, 200, cancellationToken: Cancellation);
        var line = Find(result.Root!, "x").Lines[0];
        var spaces = line.Fragments.Where(fragment => fragment.Run.Text == " ").ToArray();
        Assert.Equal(2, spaces.Length);
        Assert.Equal(spaces[0].Run.Width, spaces[1].Run.Width);
        Assert.All(spaces, fragment => Assert.Equal(fragment.Run.Width, Assert.Single(fragment.Run.Glyphs).Advance));
    }

    [Fact]
    public void JustificationIncludesInlineWidgetPositionsAndKeepsTableIntrinsicSizing()
    {
        var widget = Find(Layout("<p id=x>a <input> b c</p>",
            "#x{text-align:justify}input{display:inline-block;width:10px;height:10px}", width: 25).Root!, "x");
        var first = widget.Lines[0];
        Assert.Equal(10, first.Fragments[1].Run.Width);
        Assert.Equal(new LayoutRect(15, 0, 10, 10), Assert.Single(first.Widgets).Bounds);

        const string html = "<table id=t><tr><td id=c>a b c</td></tr></table>";
        var justified = UnorderedList(html, "td{text-align:justify}", width: 25).Root!;
        var left = UnorderedList(html, "td{text-align:left}", width: 25).Root!;
        Assert.Equal(Find(left, "t").Content.Width, Find(justified, "t").Content.Width);
        var cell = Find(justified, "c");
        Assert.Equal(2, cell.Lines.Count);
        Assert.Equal(cell.Content.X + cell.Content.Width,
            cell.Lines[0].Fragments[^1].X + cell.Lines[0].Fragments[^1].Run.Width);
    }

    [Fact]
    public void JustificationLeavesUnbreakableOverflowAndNoOpportunityLinesUnstretched()
    {
        var box = Find(Layout("<p id=x>abcdef gh</p>", "#x{text-align:justify}", width: 10).Root!, "x");
        Assert.Equal(2, box.Lines.Count);
        Assert.Equal(30, Assert.Single(box.Lines[0].Fragments).Run.Width);
        Assert.Equal(0, box.Lines[0].Fragments[0].X);
        Assert.Equal(0, box.Lines[1].Fragments[0].X);
    }

    [Fact]
    public void JustificationRejectsUnsupportedNoBreakSpaceExpansion()
    {
        Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p>a\u00a0b c d</p>", "p{text-align:justify}", width: 28));
        var exact = Find(Layout("<p id=x>a\u00a0b c d</p>", "#x{text-align:justify}", width: 25).Root!, "x");
        Assert.Equal(25, exact.Lines[0].Fragments[^1].X + exact.Lines[0].Fragments[^1].Run.Width);
        var oneLine = Find(Layout("<p id=x>a\u00a0b</p>", "#x{text-align:justify}", width: 30).Root!, "x");
        Assert.Equal("a\u00a0b", Assert.Single(Assert.Single(oneLine.Lines).Fragments).Run.Text);
    }

    [Fact]
    public void JustificationRejectsShapersWithoutSpaceGlyphs()
    {
        var (document, styles) = Page("<p>a b c</p>", "p{text-align:justify}");
        Assert.Throws<UnsupportedLayoutException>(() => StaticLayout.Layout(document, styles,
            new GlyphlessSpaceShaper(), 18, 200, cancellationToken: Cancellation));
    }

    [Fact]
    public void JustificationObservesCancellationBeforeScanningTheLine()
    {
        var (document, styles) = Page("<p>a b c</p>", "p{text-align:justify}");
        using var canceled = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(document, styles,
            new CancelOnStrutShaper(canceled), 18, 200, cancellationToken: canceled.Token));
    }

    [Theory]
    [InlineData("text-justify:inter-character")]
    public void UnsupportedJustificationPropertiesRemainExplicitDiagnostics(string declaration)
    {
        Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p>a b</p>", "p{text-align:justify;" + declaration + "}"));
    }

    [Fact]
    public void JustificationUsesSharedExactWorkAndRenderingBudgets()
    {
        const string html = "<p>a b c</p>";
        const string css = "p{text-align:justify}";
        var exact = new LayoutOptions
        {
            MaxTextCharacters = 5,
            MaxShapedGlyphs = 5,
            MaxShapingCalls = 7,
            MaxLines = 2,
            MaxLineBreakOperations = 3
        };
        Assert.NotNull(Layout(html, css, width: 18, options: exact).Root);
        Assert.Throws<LayoutLimitException>(() => Layout(html, css, width: 18,
            options: exact with { MaxTextCharacters = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, css, width: 18,
            options: exact with { MaxShapedGlyphs = 4 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, css, width: 18,
            options: exact with { MaxShapingCalls = 6 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, css, width: 18,
            options: exact with { MaxLines = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout(html, css, width: 18,
            options: exact with { MaxLineBreakOperations = 2 }));

        Assert.NotNull(Layout("<p>a b-cd</p>", css, width: 22,
            options: new() { MaxLineBreakOperations = 17 }).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>a b-cd</p>", css, width: 22,
            options: new() { MaxLineBreakOperations = 16 }));
    }

    [Theory]
    [InlineData("left", 0)]
    [InlineData("right", 90)]
    [InlineData("center", 45)]
    [InlineData("end", 90)]
    public void TextAlignUsesActualRunWidth(string align, double expected)
    {
        var box = Find(Layout("<p id=x>ab</p>", "#x{text-align:" + align + "}").Root!, "x");
        Assert.Equal(expected, box.Lines[0].Fragments[0].X);
    }

    [Theory]
    [InlineData("left", 0, 0)]
    [InlineData("center", 1, 16)]
    [InlineData("right", 2, 32)]
    [InlineData("justify", 0, 0)]
    public void AlignHintPositionsWrappedAndLastLinesExactly(string align, double firstX, double lastX)
    {
        var box = Find(Layout("<p id=x align=" + align + ">aa bb cc dd</p>", width: 42).Root!, "x");
        Assert.Equal(2, box.Lines.Count);
        Assert.Equal(firstX, box.Lines[0].Fragments[0].X);
        Assert.Equal(lastX, Assert.Single(box.Lines[1].Fragments).X);
        if (align == "justify")
        {
            Assert.Equal([0, 10, 16, 26, 32], box.Lines[0].Fragments.Select(f => f.X));
            Assert.Equal(42, box.Lines[0].Fragments[^1].X + box.Lines[0].Fragments[^1].Run.Width);
        }
    }

    [Fact]
    public void TextAlignLastOverridesOnlyTheLastWrappedLine()
    {
        var box = Find(Layout("<p id=x>aa bb cc dd</p>", "#x{text-align:left;text-align-last:right}",
            width: 42).Root!, "x");

        Assert.Equal(2, box.Lines.Count);
        Assert.Equal(0, box.Lines[0].Fragments[0].X);
        Assert.Equal(32, box.Lines[1].Fragments[0].X);
    }

    [Fact]
    public void TextAlignLastAppliesBeforeForcedBreaksAndAtTheBlockEnd()
    {
        var box = Find(Layout("<p id=x>aa<br>bb</p>", "#x{text-align:left;text-align-last:center}",
            width: 42).Root!, "x");

        Assert.Equal(2, box.Lines.Count);
        Assert.Equal([16, 16], box.Lines.Select(line => line.Fragments[0].X));
    }

    [Fact]
    public void TextAlignLastJustifiesStretchableContentAndCentersWhenItCannotStretch()
    {
        var justified = Find(Layout("<p id=x>aa bb cc dd ee</p>", "#x{text-align-last:justify}",
            width: 42).Root!, "x");
        var justifiedLastLine = justified.Lines[^1];
        Assert.Equal(2, justified.Lines.Count);
        Assert.Equal(0, justifiedLastLine.Fragments[0].X);
        Assert.Equal(42, justifiedLastLine.Fragments[^1].X + justifiedLastLine.Fragments[^1].Run.Width);

        var centered = Find(Layout("<p id=x>aa bb cc dd</p>", "#x{text-align-last:justify}",
            width: 42).Root!, "x");
        Assert.Equal(16, centered.Lines[^1].Fragments[0].X);
    }

    [Fact]
    public void TextAlignLastJustificationDoesNotAffectAutomaticTableIntrinsicSizing()
    {
        var cell = Find(UnorderedList("<table><tbody><tr><td id=x>dd ee</td></tr></tbody></table>",
            "td{text-align-last:justify}", width: 100).Root!, "x");

        Assert.InRange(cell.Content.Width, 0, 100);
    }

    [Fact]
    public void TextIndentOffsetsAndNarrowsOnlyTheFirstFormattedLine()
    {
        var box = Find(Layout("<p id=x>aa bb cc</p>", "#x{text-indent:10px}", width: 30).Root!, "x");

        Assert.Equal(2, box.Lines.Count);
        Assert.Equal(10, box.Lines[0].Fragments[0].X);
        Assert.Equal(0, box.Lines[1].Fragments[0].X);
        Assert.Equal(new LayoutRect(0, 0, 30, 10), box.Lines[0].Bounds);
        Assert.Equal(new LayoutRect(0, 10, 30, 10), box.Lines[1].Bounds);
    }

    [Theory]
    [InlineData("-5px", -5)]
    [InlineData("10%", 3)]
    public void TextIndentSupportsNegativeAndPercentageFirstLineOffsets(string indent, double expectedX)
    {
        var box = Find(Layout("<p id=x>aa bb cc</p>", "#x{text-indent:" + indent + "}", width: 30).Root!, "x");

        Assert.Equal(expectedX, box.Lines[0].Fragments[0].X);
        Assert.Equal(0, box.Lines[1].Fragments[0].X);
    }

    [Fact]
    public void PixelTextIndentContributesToAutomaticTableIntrinsicSizing()
    {
        var cell = Find(UnorderedList("<table><tbody><tr><td id=x>a</td></tr></tbody></table>",
            "td{text-indent:10px}", width: 20).Root!, "x");

        Assert.True(cell.Content.Width >= 15);
        Assert.Equal(cell.Content.X + 10, cell.Lines[0].Fragments[0].X);
    }

    [Fact]
    public void PercentageTextIndentFailsExplicitlyInAutomaticTableIntrinsicSizing()
    {
        Assert.Throws<UnsupportedLayoutException>(() =>
            UnorderedList("<table><tbody><tr><td id=x>a</td></tr></tbody></table>",
                "td{text-indent:10%}", width: 100));
    }

    [Fact]
    public void JustifyAlignHintPreservesUnsupportedNoBreakSpaceBoundary()
    {
        Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p align=justify>a\u00a0b c d</p>", width: 28));
    }

    [Fact]
    public void MixedFontRunsAlignBaselinesAndRespectLeading()
    {
        var box = Find(Layout("<p id=x>a <span id=big>b</span></p>", "#big{font-size:20px;line-height:20px}").Root!, "x");
        var line = Assert.Single(box.Lines);
        Assert.Equal(20, line.Bounds.Height);
        Assert.Equal(16, line.Baseline);
        Assert.All(line.Fragments, f => Assert.Equal(16, f.Baseline));
    }

    [Fact]
    public void PhrasingRelativeSizesDriveWrappingMetricsAndSharedBaselines()
    {
        var document = HtmlParser.Parse("<!doctype html><p id=x><big>aa</big> <small>b c</small></p>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, [new("*{margin:0}body{font-size:30px;line-height:1}")],
            cancellationToken: Cancellation);
        Assert.Empty(styles.Diagnostics);
        var box = Find(StaticLayout.Layout(document, styles, new MetricsShaper(), 64, 200,
            cancellationToken: Cancellation).Root!, "x");

        Assert.Equal(2, box.Lines.Count);
        var first = box.Lines[0];
        var second = box.Lines[1];
        var big = Assert.Single(first.Fragments, fragment => fragment.Run.Text == "aa").Run;
        var small = Assert.Single(first.Fragments, fragment => fragment.Run.Text == "b").Run;
        var wrapped = Assert.Single(second.Fragments, fragment => fragment.Run.Text == "c").Run;
        Assert.Equal(36, big.FontSize);
        Assert.Equal(36, big.Width);
        Assert.Equal(25, small.FontSize);
        Assert.Equal(12.5, small.Width);
        Assert.Equal(25, wrapped.FontSize);
        Assert.Equal(12.5, wrapped.Width);
        Assert.Equal(36, first.Bounds.Height, 9);
        Assert.Equal(28.8, first.Baseline, 9);
        Assert.Equal(30, second.Bounds.Height, 9);
        Assert.Equal(60, second.Baseline, 9);
        Assert.All(first.Fragments, fragment => Assert.Equal(first.Baseline, fragment.Baseline, 9));
        Assert.All(second.Fragments, fragment => Assert.Equal(second.Baseline, fragment.Baseline, 9));
        Assert.Throws<LayoutLimitException>(() => StaticLayout.Layout(document, styles, new MetricsShaper(), 64, 200,
            new() { MaxLines = 1 }, Cancellation));
    }

    [Fact]
    public void PhrasingRelativeSizesUseNativeFaceMetricsWithoutChangingBaselineAlignment()
    {
        using var font = new TextFont(Path.Combine(AppContext.BaseDirectory, "Data", "NotoSans.ttf"));
        var fonts = new FontSet();
        fonts.Register("serif", font);
        var document = HtmlParser.Parse("<!doctype html><p id=x><big>office</big> <small>sample</small></p>",
            cancellationToken: Cancellation).Document;
        var styles = CssStyleEngine.Compute(document, [new("*{margin:0}body{font-size:30px;line-height:1}")],
            cancellationToken: Cancellation);
        Assert.Empty(styles.Diagnostics);
        var box = Find(StaticLayout.Layout(document, styles, fonts, 300, 200,
            cancellationToken: Cancellation).Root!, "x");
        var line = Assert.Single(box.Lines);
        var big = Assert.Single(line.Fragments, fragment => fragment.Run.Text == "office");
        var small = Assert.Single(line.Fragments, fragment => fragment.Run.Text == "sample");
        var expectedBig = font.Shape("office", 36, Cancellation);
        var expectedSmall = font.Shape("sample", 25, Cancellation);

        Assert.Equal(font.Identity, big.Run.FontIdentity);
        Assert.Equal(font.Identity, small.Run.FontIdentity);
        Assert.Equal(expectedBig.FontSize, big.Run.FontSize);
        Assert.Equal(expectedSmall.FontSize, small.Run.FontSize);
        Assert.Equal(expectedBig.Width, big.Run.Width);
        Assert.Equal(expectedSmall.Width, small.Run.Width);
        Assert.Equal(expectedBig.Metrics, big.Run.Metrics);
        Assert.Equal(expectedSmall.Metrics, small.Run.Metrics);
        Assert.Equal(line.Baseline, big.Baseline);
        Assert.Equal(line.Baseline, small.Baseline);
    }

    [Fact]
    public void InlineGroupsBeforeAndAfterBlocksCreateAnonymousLineGroups()
    {
        var box = Find(Layout("<div id=x>before<p>inside</p>after</div>").Root!, "x");
        Assert.Equal(2, box.Lines.Count);
        Assert.Equal(0, box.Lines[0].Bounds.Y);
        Assert.Equal(10, Assert.Single(box.Children).BorderBox.Y);
        Assert.Equal(20, box.Lines[1].Bounds.Y);
        Assert.Equal(30, box.Content.Height);
    }

    [Fact]
    public void InlineBackgroundsProduceOneMergedFragmentPerWrappedLine()
    {
        var paragraph = Find(Layout("<p id=p><span>ab cd ef</span></p>",
            "span{background-color:red}", width: 20).Root!, "p");

        Assert.Equal(3, paragraph.Lines.Count);
        Assert.Equal(new LayoutInlineBackground(new(0, 0, 10, 10), new CssColor(255, 0, 0)),
            Assert.Single(paragraph.Lines[0].InlineBackgrounds));
        Assert.Equal(new LayoutInlineBackground(new(0, 10, 10, 10), new CssColor(255, 0, 0)),
            Assert.Single(paragraph.Lines[1].InlineBackgrounds));
        Assert.Equal(new LayoutInlineBackground(new(0, 20, 10, 10), new CssColor(255, 0, 0)),
            Assert.Single(paragraph.Lines[2].InlineBackgrounds));
    }

    [Fact]
    public void NestedInlineBackgroundsMergeTextAndKeepAncestorPaintOrder()
    {
        var paragraph = Find(Layout("<p id=p><span>A <b>B</b> C</span></p>",
            "span{background-color:red}b{background-color:blue}").Root!, "p");

        Assert.Equal(new[]
        {
            new LayoutInlineBackground(new(0, 0, 25, 10), new CssColor(255, 0, 0)),
            new LayoutInlineBackground(new(10, 0, 5, 10), new CssColor(0, 0, 255))
        }, paragraph.Lines.Single().InlineBackgrounds);
    }

    [Fact]
    public void InlineBackgroundWorkLimitBoundsOwnerVisits()
    {
        const string html = "<p id=p><span>a b</span></p>";
        const string css = "span{background-color:red}";
        var exact = Layout(html, css, options: new() { MaxInlineBackgroundOperations = 3 });
        Assert.Single(Find(exact.Root!, "p").Lines.Single().InlineBackgrounds);
        Assert.Throws<LayoutLimitException>(() =>
            Layout(html, css, options: new() { MaxInlineBackgroundOperations = 2 }));
    }

    [Theory]
    [InlineData("<p><span><input></span></p>", "span{background-color:red}input{display:inline-block}")]
    [InlineData("<p><input></p>", "input{display:inline-block;background-color:red}")]
    public void InlineBackgroundsOnOrAroundWidgetsRemainUnsupported(string html, string css)
    {
        var exception = Assert.Throws<UnsupportedLayoutException>(() => Layout(html, css));
        Assert.Equal("Backgrounds on or around atomic inline widgets require deferred widget paint geometry.",
            exception.Message);
    }

    [Fact]
    public void InlineBackgroundRejectsNonpositiveFragmentHeight()
    {
        var exception = Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p><span>x</span></p>", "span{background-color:red;line-height:0}"));
        Assert.Equal("Inline backgrounds require positive inline line-box height.", exception.Message);
    }

    [Fact]
    public void BackgroundOnLineBreakRemainsExplicitlyUnsupported()
    {
        var exception = Assert.Throws<UnsupportedLayoutException>(() =>
            Layout("<p><br></p>", "br{background-color:red}"));
        Assert.Equal("Backgrounds on line-break elements require deferred break-fragment geometry.",
            exception.Message);
    }

    [Fact]
    public void InlineFormControlsAreAtomicAndWrapWithTextFlow()
    {
        var root = Layout("<body id=container><input id=a><input id=b></body>",
            "input{display:inline-block;width:25px;height:12px}", width: 40).Root!;
        var lines = Find(root, "container").Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(0, lines[0].Widgets.Single().Bounds.X);
        Assert.Equal(25, lines[0].Widgets.Single().Bounds.Width);
        Assert.Equal(12, lines[0].Widgets.Single().Bounds.Height);
        Assert.Equal(lines[0].Bounds.Height, lines[1].Widgets.Single().Bounds.Y);
    }

    [Theory]
    [InlineData("<span><div>x</div></span>", "")]
    [InlineData("<span>x</span>", "span{display:inline-block}")]
    [InlineData("<span>x</span>", "span{padding:1px}")]
    [InlineData("<p>a<span> b</span></p>", "span{white-space:pre-wrap}")]
    [InlineData("<p dir=rtl>x</p>", "")]
    [InlineData("<p>\u05D0</p>", "")]
    [InlineData("<p>ab<span>cd</span></p>", "")]
    [InlineData("<p>\t</p>", "p{white-space:pre}")]
    [InlineData("<p>-ab</p>", "")]
    [InlineData("<p lang=de>x</p>", "")]
    [InlineData("<p>a <span>bb cc</span></p>", "span{white-space:nowrap}")]
    [InlineData("<img>", "")]
    [InlineData("<input>", "")]
    [InlineData("<button>x</button>", "")]
    [InlineData("<input type=hidden>", "input{display:block}")]
    [InlineData("<ul><li>x</li></ul>", "")]
    public void DeferredAlgorithmsNeverReturnApproximateGeometry(string html, string css)
    {
        var exception = Record.Exception(() => Layout(html, css));
        Assert.True(exception is UnsupportedLayoutException or UnsupportedTextException, exception?.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" type=search")]
    [InlineData(" type=password")]
    [InlineData(" type=SUBMIT")]
    [InlineData(" type=reset")]
    [InlineData(" type=bogus")]
    public void BlockTextAndSubmitInputsUseOneLineHeightWithoutChildren(string type)
    {
        var root = Layout($"<form id=f><input id=x{type} value='not painted'><button id=b>go</button></form>",
            "form,input,button{display:block} input{border:1px solid;padding:2px}").Root!;
        var input = Find(root, "x");
        Assert.Equal(new LayoutRect(3, 3, 94, 10), input.Content);
        Assert.Equal(16, input.BorderBox.Height);
        Assert.Empty(input.Lines);
        Assert.Empty(input.Children);
        var button = Find(root, "b");
        Assert.Equal(16, button.BorderBox.Y);
        Assert.Single(button.Lines);
    }

    [Fact]
    public void EmptyInlineStrutsParticipateButDoNotCreateStandaloneLines()
    {
        var box = Find(Layout("<p id=x>a<span></span></p>", "span{font-size:20px;line-height:20px}").Root!, "x");
        Assert.Equal(20, Assert.Single(box.Lines).Bounds.Height);
        Assert.Empty(Find(Layout("<p id=x><span></span></p>").Root!, "x").Lines);
        var wrapped = Find(Layout("<p id=x><span><em>aa bb</em></span></p>",
            "span{font-size:20px;line-height:20px} em{font-size:10px;line-height:10px}", width: 24).Root!, "x");
        Assert.Equal(2, wrapped.Lines.Count);
        Assert.All(wrapped.Lines, line => Assert.Equal(20, line.Bounds.Height));
    }

    [Fact]
    public void ExactFitUnbreakableOverflowAndNegativeLeadingHaveMeasuredOutputs()
    {
        var fit = Find(Layout("<p id=x>aa bb</p>", width: 25).Root!, "x");
        Assert.Single(fit.Lines);
        Assert.Equal(25, fit.Lines[0].Fragments.Sum(f => f.Run.Width));
        var overflow = Find(Layout("<p id=x>unbroken</p>", width: 10).Root!, "x");
        Assert.Single(overflow.Lines);
        Assert.Equal(40, overflow.Lines[0].Fragments[0].Run.Width);
        var leading = Find(Layout("<p id=x>a</p>", "#x{line-height:0}").Root!, "x");
        Assert.Equal(0, leading.Content.Height);
        Assert.Equal(3, leading.Lines[0].Baseline);
    }

    [Fact]
    public void CssDiagnosticsAndNodeBudgetsAreNotSilentlyBypassed()
    {
        var (doc, styles) = Page("<p>x</p>", "p{float:left}");
        Assert.Throws<UnsupportedLayoutException>(() => StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 200, cancellationToken: Cancellation));
        Assert.NotNull(Layout("<p>x</p>", options: new() { MaxNodes = 4 }).Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>x</p>", options: new() { MaxNodes = 3 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Layout("<p>x</p>", width: double.NaN));
        var empty = new DomDocument();
        Assert.Null(StaticLayout.Layout(empty, CssStyleEngine.Compute(empty, cancellationToken: Cancellation),
            new MetricsShaper(), 100, 100, cancellationToken: Cancellation).Root);
    }

    [Fact]
    public void LimitsCancellationAndMissingStylesFailExplicitly()
    {
        var (doc, styles) = Page("<p>x</p>");
        var result = StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 200,
            new() { MaxBoxes = 3, MaxLines = 1, MaxTextCharacters = 1, MaxShapedGlyphs = 1, MaxShapingCalls = 2 }, Cancellation);
        Assert.NotNull(result.Root);
        Assert.Throws<LayoutLimitException>(() => Layout("<p>x</p>", options: new() { MaxBoxes = 2 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>x<br>y</p>", options: new() { MaxLines = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>xy</p>", options: new() { MaxTextCharacters = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>xy</p>", options: new() { MaxShapedGlyphs = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>x</p>", options: new() { MaxShapingCalls = 1 }));
        Assert.Throws<LayoutLimitException>(() => Layout("<p>x</p>", options: new() { MaxDepth = 2 }));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 200, cancellationToken: canceled.Token));
        doc.Body!.AppendChild(doc.CreateElement("div"));
        Assert.Throws<InvalidOperationException>(() => StaticLayout.Layout(doc, styles, new MetricsShaper(), 100, 200, cancellationToken: Cancellation));
    }

    [Fact]
    public void NativeShapingFeedsLayoutWithoutDisplayOrRasterization()
    {
        using var font = new TextFont(Path.Combine(AppContext.BaseDirectory, "Data", "NotoSans.ttf"));
        var fonts = new FontSet();
        fonts.Register("serif", font);
        var (doc, styles) = Page("<p id=x>office sample text</p>");
        var result = StaticLayout.Layout(doc, styles, fonts, 60, 200, cancellationToken: Cancellation);
        var box = Find(result.Root!, "x");
        Assert.True(box.Lines.Count >= 2);
        var office = box.Lines[0].Fragments[0].Run;
        Assert.Equal("office", office.Text);
        Assert.True(office.Glyphs.Count < office.Text.Length);
        Assert.Equal(font.Shape("office", 10, Cancellation).Width, office.Width);
    }

    [Fact]
    public void NormalLineHeightUsesNativeFontExtentsAndGap()
    {
        using var font = new TextFont(Path.Combine(AppContext.BaseDirectory, "Data", "NotoSans.ttf"));
        var fonts = new FontSet();
        fonts.Register("serif", font);
        var (doc, styles) = Page("<p id=x>a</p>", "*{font-size:16px;line-height:normal}");
        var result = StaticLayout.Layout(doc, styles, fonts, 100, 200, cancellationToken: Cancellation);
        var line = Assert.Single(Find(result.Root!, "x").Lines);
        Assert.Equal(21.796875, line.Bounds.Height);
        Assert.Equal(17.109375, line.Baseline);
    }

    private sealed class CancelOnTextShaper(CancellationTokenSource cancellation, string expected) : ITextShaper
    {
        public bool CanceledOnText { get; private set; }

        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            var run = new MetricsShaper().Shape(text, request, cancellationToken);
            if (text == expected)
            {
                CanceledOnText = true;
                cancellation.Cancel();
            }
            return run;
        }
    }

    private sealed class CancelingShaper(CancellationTokenSource cancellation) : ITextShaper
    {
        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            var run = new MetricsShaper().Shape(text, request, cancellationToken);
            cancellation.Cancel();
            return run;
        }
    }

    private sealed class GlyphlessSpaceShaper : ITextShaper
    {
        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            var run = new MetricsShaper().Shape(text, request, cancellationToken);
            return text == " " ? run with { Glyphs = [] } : run;
        }
    }

    private sealed class CancelOnStrutShaper(CancellationTokenSource cancellation) : ITextShaper
    {
        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            var run = new MetricsShaper().Shape(text, request, cancellationToken);
            if (text.Length == 0) { cancellation.Cancel(); }
            return run;
        }
    }

    private sealed class WideMetricsShaper : ITextShaper
    {
        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            var run = new MetricsShaper().Shape(text, request, cancellationToken);
            if (text.Length == 0) { return run; }
            var width = text == " " ? 5.3 : 1_000_000_000_000_000d;
            return run with { Width = width, Glyphs = [run.Glyphs[0] with { Advance = width }] };
        }
    }

    private sealed class MetricsShaper : ITextShaper
    {
        public ShapedRun Shape(string text, TextFontRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var glyphs = text.Select((c, i) => new ShapedGlyph(c, i, request.Size / 2, 0, 0)).ToList().AsReadOnly();
            return new(text, "deterministic", request.Size, glyphs, text.Length * request.Size / 2,
                new(request.Size * .8, request.Size * .2, 0));
        }
    }
}
