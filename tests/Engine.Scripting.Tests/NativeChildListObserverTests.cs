using System.Diagnostics;
using System.Reflection;
using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class NativeChildListObserverTests
{
    [Fact]
    public void CursorFreeMutationBridgeHonorsExactSharedWorkAndCancellationAndDeadline()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        document.AppendChild(root);
        var observer = new DomChildListObserver();
        observer.Observe(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("const root=document.documentElement;", TestContext.Current.CancellationToken);
        var bindings = Field(host, "dom");
        var rootHandle = ((System.Collections.IList)Field(bindings, "nodes")).IndexOf(root) + 1;
        Assert.True(rootHandle > 0);

        Begin(TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10));
        Assert.Equal("ok:", Invoke());
        var cost = Used();
        Assert.True(cost > 0);
        root.TextContent = "";
        observer.TakeRecords();

        Begin(TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10));
        SetWorkLimit(cost - 1);
        Assert.StartsWith("error:", Invoke());
        Assert.Equal(cost - 1, Used());
        Assert.NotNull(Field(bindings, "traversalFailure"));
        Assert.Empty(root.ChildNodes);
        Assert.Empty(observer.TakeRecords());

        Begin(TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10));
        SetWorkLimit(cost);
        Assert.Equal("ok:", Invoke());
        Assert.Equal(cost, Used());
        Assert.Single(observer.TakeRecords());
        root.TextContent = "";
        observer.TakeRecords();

        using var canceled = new CancellationTokenSource();
        Begin(canceled.Token, TimeSpan.FromSeconds(10));
        canceled.Cancel();
        Assert.Equal("error:DOM operation canceled.", Invoke());
        Assert.Empty(root.ChildNodes);
        Assert.Empty(observer.TakeRecords());

        Begin(TestContext.Current.CancellationToken, TimeSpan.Zero);
        Assert.Equal("error:DOM traversal execution deadline exceeded.", Invoke());
        Assert.NotNull(Field(bindings, "traversalFailure"));
        Assert.Empty(root.ChildNodes);
        Assert.Empty(observer.TakeRecords());
        Assert.Empty(((System.Collections.IList)Field(bindings, "iterators")).Cast<object>());
        Assert.Empty(((System.Collections.IList)Field(bindings, "ranges")).Cast<object>());

        void Begin(CancellationToken token, TimeSpan timeout)
            => bindings.GetType().GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(bindings, [token, Stopwatch.GetTimestamp(), timeout]);
        string Invoke()
            => (string)bindings.GetType().GetMethod("Invoke", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(bindings, ["text-set", rootHandle, -1, -1, "", "x"])!;
        int Used()
        {
            var work = Field(bindings, "iteratorWork");
            return (int)work.GetType().GetProperty("Used", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(work)!;
        }
        void SetWorkLimit(int limit)
        {
            var field = bindings.GetType().GetField("iteratorWork", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var work = Activator.CreateInstance(field.FieldType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, [limit], null)!;
            field.SetValue(bindings, work);
        }
    }

    [Fact]
    public void ObserverWorkWithoutCursorsHasCumulativeTaskBudgetAndLatchesCaughtFailure()
    {
        var document = new DomDocument();
        var root = document.CreateElement("html");
        document.AppendChild(root);
        var observers = Enumerable.Range(0, 64).Select(_ => new DomChildListObserver()).ToArray();
        foreach (var observer in observers) { observer.Observe(root); }
        using var host = new V8ScriptHost(document: document);

        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            const root = document.documentElement;
            for (let n = 0; n < 200; n++) {
                try { root.appendChild(document.createComment('x')); } catch (e) {}
            }
            """, TestContext.Current.CancellationToken));

        Assert.InRange(root.ChildNodes.Count, 1, 199);
        foreach (var observer in observers) { Assert.Equal(root.ChildNodes.Count, observer.TakeRecords().Count); }
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ScriptMutationCreatesNativeRecordsWithoutExposingMutationObserver()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);
        var observer = new DomChildListObserver();
        observer.Observe(body);
        using var host = new V8ScriptHost(document: document);

        Assert.True(host.Evaluate("""
            (() => {
                document.body.appendChild(document.createElement('span'));
                return typeof MutationObserver === 'undefined';
            })()
            """, TestContext.Current.CancellationToken).Boolean);

        var record = Assert.Single(observer.TakeRecords());
        Assert.Same(body, record.Target);
        Assert.Equal("SPAN", Assert.IsType<DomElement>(Assert.Single(record.AddedNodes)).NodeName);
        Assert.Empty(record.RemovedNodes);
    }

    [Fact]
    public void CaughtNativeChildListLimitFailureLatchesScriptTask()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        var body = document.CreateElement("body");
        document.AppendChild(html);
        html.AppendChild(body);
        var observer = new DomChildListObserver(maxRecords: 0);
        observer.Observe(body);
        using var host = new V8ScriptHost(document: document);

        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.body.appendChild(document.createElement('span')); } catch (e) {}", TestContext.Current.CancellationToken));

        Assert.Empty(body.ChildNodes);
        Assert.Empty(observer.TakeRecords());
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
}
