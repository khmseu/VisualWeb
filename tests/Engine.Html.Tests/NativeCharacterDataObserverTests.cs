using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Html.Tests;

public sealed class NativeCharacterDataObserverTests
{
    [Fact]
    public void ParserFosterTextMutationUsesCheckedObservation()
    {
        var document = new DomDocument();
        var observer = new DomCharacterDataObserver();
        DomText? target = null;
        HtmlParser.Parse("<!doctype html><body>before<table><script></script>after</table>",
            null, TestContext.Current.CancellationToken, document, _ =>
            {
                target = Assert.IsType<DomText>(document.Body!.FirstChild);
                observer.Observe(target, true);
            });
        Assert.NotNull(target);
        Assert.Equal("beforeafter", target.Data);
        Assert.Equal("before", Assert.Single(observer.TakeRecords()).OldValue);
    }
}
