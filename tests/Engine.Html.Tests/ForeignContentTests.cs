using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Html.Tests;

public sealed class ForeignContentTests
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string MathMlNamespace = "http://www.w3.org/1998/Math/MathML";
    private const string XLinkNamespace = "http://www.w3.org/1999/xlink";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    [Fact]
    public void ParsesSvgAdjustedNamesAttributesAndNamespacedAttributes()
    {
        var document = HtmlParser.Parse(
            "<svg viewbox='0 0 1 1' preserveAspectRatio='xMidYMid' xlink:href='#x' xml:lang='en' xmlns='urn:svg' xmlns:xlink='urn:x'><foreignObject><p>html</p></foreignObject></svg>",
            cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var svg = Assert.IsType<DomElement>(document.Body!.FirstChild);
        Assert.Equal(SvgNamespace, svg.NamespaceUri);
        Assert.Equal("svg", svg.LocalName);
        Assert.Equal("0 0 1 1", svg.GetAttribute("viewBox"));
        Assert.Equal("xMidYMid", svg.GetAttribute("preserveAspectRatio"));
        Assert.Equal("foreignObject", Assert.IsType<DomElement>(svg.FirstChild).LocalName);

        var attributes = svg.AttributeIdentities;
        Assert.Contains(attributes, attribute => attribute.LocalName == "href"
            && attribute.NamespaceUri == XLinkNamespace && attribute.Prefix == "xlink");
        Assert.Contains(attributes, attribute => attribute.LocalName == "lang"
            && attribute.NamespaceUri == XmlNamespace && attribute.Prefix == "xml");
        Assert.Contains(attributes, attribute => attribute.LocalName == "xlink"
            && attribute.NamespaceUri == XmlnsNamespace && attribute.Prefix == "xmlns");
        Assert.Contains(attributes, attribute => attribute.LocalName == "xmlns"
            && attribute.NamespaceUri == XmlnsNamespace && attribute.Prefix is null);

        var foreignObject = Assert.IsType<DomElement>(svg.FirstChild);
        var htmlParagraph = Assert.IsType<DomElement>(foreignObject.FirstChild);
        Assert.Equal(DomElement.HtmlNamespace, htmlParagraph.NamespaceUri);
    }

    [Fact]
    public void ParsesMathMlAndIntegrationBreakoutAndForeignFragments()
    {
        var document = HtmlParser.Parse(
            "<math><mi definitionurl='x'>x<p>html</p></mi><annotation-xml encoding='text/html'><div>html</div></annotation-xml></math><svg><g><p>breakout</p></g></svg>",
            cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var math = Assert.IsType<DomElement>(document.Body!.FirstChild);
        Assert.Equal(MathMlNamespace, math.NamespaceUri);
        var mi = Assert.IsType<DomElement>(math.FirstChild);
        Assert.Equal("definitionURL", Assert.Single(mi.AttributeIdentities).LocalName);
        Assert.Equal(DomElement.HtmlNamespace, Assert.IsType<DomElement>(mi.LastChild).NamespaceUri);
        var annotation = Assert.IsType<DomElement>(mi.NextSibling);
        Assert.Equal(DomElement.HtmlNamespace, Assert.IsType<DomElement>(annotation.FirstChild).NamespaceUri);
        Assert.Contains(document.Body.Descendants().OfType<DomElement>(), element =>
            element.LocalName == "p" && element.NamespaceUri == DomElement.HtmlNamespace);

        var svg = document.Body.Descendants().OfType<DomElement>().First(element =>
            element.NamespaceUri == SvgNamespace);
        var fragment = HtmlParser.ParseFragment("<circle/>", svg, cancellationToken: TestContext.Current.CancellationToken).Fragment;
        var circle = Assert.IsType<DomElement>(fragment.FirstChild);
        Assert.Equal(SvgNamespace, circle.NamespaceUri);
        Assert.Same(document, circle.OwnerDocument);
        Assert.Same(fragment, circle.ParentNode);

        var mathFragment = HtmlParser.ParseFragment("<mi>x</mi>", math, cancellationToken: TestContext.Current.CancellationToken).Fragment;
        Assert.Equal(MathMlNamespace, Assert.IsType<DomElement>(mathFragment.FirstChild).NamespaceUri);
    }

    [Fact]
    public void ForeignAttributeIdentitySurvivesCloneEqualityAndObserverRecords()
    {
        var root = Assert.IsType<DomElement>(HtmlParser.Parse("<svg xlink:href='#x'/>",
            cancellationToken: TestContext.Current.CancellationToken).Document.Body!.FirstChild);
        var clone = Assert.IsType<DomElement>(root.CloneNode(deep: true, TestContext.Current.CancellationToken));
        Assert.True(root.IsEqualNode(clone, TestContext.Current.CancellationToken));
        Assert.Equal(root.AttributeIdentities, clone.AttributeIdentities);
        var range = root.OwnerDocument!.CreateRange();
        range.SelectNode(root);
        var rangeCopy = Assert.IsType<DomElement>(range.CloneContents(TestContext.Current.CancellationToken).FirstChild);
        Assert.Equal(root.AttributeIdentities, rangeCopy.AttributeIdentities);

        var observer = new DomAttributeObserver();
        observer.Observe(root, includeOldValue: true);
        var mutationObserver = new DomMutationObserver();
        mutationObserver.Observe(root, includeOldValue: true);
        root.SetAttributeCancellable("xlink:href", "#changed", TestContext.Current.CancellationToken);
        var record = Assert.Single(observer.TakeRecords());
        Assert.Equal(XLinkNamespace, record.AttributeNamespace);
        Assert.Equal("href", record.AttributeName);
        Assert.Equal("#x", record.OldValue);
        Assert.Equal(XLinkNamespace,
            Assert.Single(mutationObserver.TakeRecords()).AttributeRecord!.AttributeNamespace);
    }

    [Fact]
    public void ExistingHtmlAttributesRemainAsciiCaseInsensitiveAndOrdered()
    {
        var element = HtmlParser.Parse("<div ID='a' class='b'></div>",
            cancellationToken: TestContext.Current.CancellationToken).Document.Body!.FirstChild as DomElement;
        Assert.NotNull(element);
        Assert.Equal("a", element.GetAttribute("id"));
        Assert.Equal(new[] { "id", "class" }, element.Attributes.Keys);
    }

    [Fact]
    public void ForeignCdataHonorsLimitsAndCancellation()
    {
        var parsed = HtmlParser.Parse("<svg><![CDATA[a<b]]></svg>",
            cancellationToken: TestContext.Current.CancellationToken).Document;
        var svg = Assert.IsType<DomElement>(parsed.Body!.FirstChild);
        Assert.Equal("a<b", svg.TextContent);

        Assert.Throws<HtmlLimitException>(() => HtmlParser.Parse("<svg><g></g></svg>",
            new HtmlParserOptions { MaxDepth = 2 }, TestContext.Current.CancellationToken));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => HtmlParser.Parse("<svg/>",
            cancellationToken: cancellation.Token));
    }

    [Fact]
    public void MathMlTextIntegrationEndTagUsesForeignRecoveryBeforeHtmlContent()
    {
        var document = HtmlParser.Parse(
            "<math><mi><svg><title></mi><p id=after>html</p></math><p id=outside>outside</p>",
            cancellationToken: TestContext.Current.CancellationToken).Document;
        var body = document.Body!;
        var math = Assert.IsType<DomElement>(body.FirstChild);
        var after = Assert.IsType<DomElement>(math.NextSibling);
        var outside = Assert.IsType<DomElement>(after.NextSibling);

        Assert.Equal(MathMlNamespace, math.NamespaceUri);
        Assert.Equal(DomElement.HtmlNamespace, after.NamespaceUri);
        Assert.Equal(DomElement.HtmlNamespace, outside.NamespaceUri);
        Assert.Equal("after", after.GetAttribute("id"));
        Assert.Equal("outside", outside.GetAttribute("id"));
        Assert.DoesNotContain(math.Descendants().OfType<DomElement>(), element =>
            element.GetAttribute("id") == "after");
    }

    [Fact]
    public void CdataIsEnabledAtForeignIntegrationPointsAndMathMlFragments()
    {
        var document = HtmlParser.Parse(
            "<svg><foreignObject><![CDATA[svg<a]]></foreignObject></svg>",
            cancellationToken: TestContext.Current.CancellationToken);
        var foreignObject = Assert.IsType<DomElement>(
            Assert.IsType<DomElement>(document.Document.Body!.FirstChild).FirstChild);
        Assert.Equal("svg<a", foreignObject.TextContent);
        Assert.DoesNotContain(document.Errors, error => error.Code == "cdata-in-html-content");

        var math = Assert.IsType<DomElement>(HtmlParser.Parse("<math><mi>x</mi></math>",
            cancellationToken: TestContext.Current.CancellationToken).Document.Body!.FirstChild);
        var mi = Assert.IsType<DomElement>(math.FirstChild);
        var fragment = HtmlParser.ParseFragment("<![CDATA[math<b]]>", mi,
            cancellationToken: TestContext.Current.CancellationToken).Fragment;
        Assert.Equal("math<b", fragment.TextContent);
    }

    [Fact]
    public void UnknownForeignAttributePrefixesRemainUnnamespacedQualifiedNames()
    {
        var root = Assert.IsType<DomElement>(HtmlParser.Parse("<svg foo:bar='v'/>",
            cancellationToken: TestContext.Current.CancellationToken).Document.Body!.FirstChild);
        var unknown = Assert.Single(root.AttributeIdentities);
        Assert.Equal("foo:bar", unknown.QualifiedName);
        Assert.Equal("foo:bar", unknown.LocalName);
        Assert.Null(unknown.Prefix);
        Assert.Null(unknown.NamespaceUri);

        var clone = Assert.IsType<DomElement>(root.CloneNode(deep: true,
            TestContext.Current.CancellationToken));
        Assert.True(root.IsEqualNode(clone, TestContext.Current.CancellationToken));
        Assert.Equal(root.AttributeIdentities, clone.AttributeIdentities);
    }
}
