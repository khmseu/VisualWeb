using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class NativeAttributeObserverTests
{
    [Fact]
    public void ScriptAttributeChangesQueueNativeRecordsButExposeNoObserver()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(root); root.AppendChild(body);
        var observer = new DomAttributeObserver();
        observer.Observe(body, true);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                document.body.id = 'a';
                document.body.classList.add('x');
                document.body.toggleAttribute('HIDDEN');
                document.body.removeAttribute('id');
                return typeof MutationObserver === 'undefined';
            })()
            """, TestContext.Current.CancellationToken).Boolean);
        var records = observer.TakeRecords();
        Assert.Equal(new[] { "id", "class", "hidden", "id" }, records.Select(record => record.AttributeName));
        Assert.Equal("a", records[3].OldValue);
    }

    [Fact]
    public void FullNativeQueueFailsScriptMutationWithoutPublishingEitherSide()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(root); root.AppendChild(body);
        body.SetAttribute("id", "original");
        var observer = new DomAttributeObserver(maxRecords: 1);
        observer.Observe(body, true);
        body.SetAttribute("class", "kept");
        using var host = new V8ScriptHost(document: document);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.id='changed'; } catch (e) {}", TestContext.Current.CancellationToken));
        Assert.Equal("original", body.GetAttribute("id"));
        Assert.Equal("class", Assert.Single(observer.TakeRecords()).AttributeName);
    }

    [Fact]
    public void ScriptStoragePreflightFailureDoesNotQueueRecord()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(root); root.AppendChild(body);
        for (var index = 0; index < 128; index++) { body.SetAttribute("a" + index, "x"); }
        var observer = new DomAttributeObserver();
        observer.Observe(body, true);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => { try { document.body.setAttribute('overflow', 'x'); return false; }
                catch (e) { return e instanceof TypeError; } })()
            """, TestContext.Current.CancellationToken).Boolean);
        Assert.Null(body.GetAttribute("overflow"));
        Assert.Empty(observer.TakeRecords());
    }
}
