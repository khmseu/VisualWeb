using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class NativeCharacterDataObserverTests
{
    [Fact]
    public void ScriptEditsAreObservedAndMutationObserverIsAbsent()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var text = document.CreateTextNode("abc");
        document.AppendChild(root); root.AppendChild(body); body.AppendChild(text);
        var observer = new DomCharacterDataObserver();
        observer.Observe(text, true);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => { const t = document.body.firstChild;
                t.nodeValue = 'x'; t.textContent = 'y'; t.replaceData(0, 1, 'z');
                return typeof MutationObserver === 'undefined'; })()
            """, TestContext.Current.CancellationToken).Boolean);
        Assert.Equal(new[] { "abc", "x", "y" }, observer.TakeRecords().Select(r => r.OldValue));
    }

    [Fact]
    public void CaughtObserverLimitFailureLatchesScriptTask()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var text = document.CreateTextNode("original");
        document.AppendChild(root); root.AppendChild(body); body.AppendChild(text);
        var observer = new DomCharacterDataObserver(maxRecords: 0);
        observer.Observe(text);
        using var host = new V8ScriptHost(document: document);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.firstChild.data = 'changed'; } catch (e) {}", TestContext.Current.CancellationToken));
        Assert.Equal("original", text.Data);
        Assert.Empty(observer.TakeRecords());
    }

    [Fact]
    public void ScriptRangeAndNormalizationUseNativeRecordOrder()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        var first = document.CreateTextNode("abc");
        var second = document.CreateTextNode("def");
        document.AppendChild(root); root.AppendChild(body); body.AppendChild(first); body.AppendChild(second);
        var observer = new DomCharacterDataObserver();
        observer.Observe(first, true); observer.Observe(second, true);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            const r = document.createRange();
            r.setStart(document.body.firstChild, 1);
            r.setEnd(document.body.lastChild, 2);
            r.deleteContents();
            document.body.normalize();
            """, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "abc", "def", "a" }, observer.TakeRecords().Select(r => r.OldValue));
        Assert.Equal("af", first.Data);
    }
}
