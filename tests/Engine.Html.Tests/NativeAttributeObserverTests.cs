using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Html.Tests;

public sealed class NativeAttributeObserverTests
{
    [Fact]
    public void ParserMergesAttributesIntoAnObservedLiveElement()
    {
        var document = new DomDocument();
        var observer = new DomAttributeObserver();
        HtmlParser.Parse("<html><head><script></script></head><body><html DATA-X='v' DATA-Y='w'>",
            null, TestContext.Current.CancellationToken, document,
            _ => observer.Observe(document.DocumentElement!, true));
        var records = observer.TakeRecords();
        Assert.Equal(new[] { "data-x", "data-y" }, records.Select(record => record.AttributeName));
        Assert.All(records, record => { Assert.Same(document.DocumentElement, record.Target); Assert.Null(record.OldValue); });
    }
}
