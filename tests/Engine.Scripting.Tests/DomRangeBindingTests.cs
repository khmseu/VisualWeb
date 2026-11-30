using System.Reflection;
using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class DomRangeBindingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void CreationConstantsReadonlyPropertiesAndReceiverBrandsAreBounded()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const range=document.createRange(), p=Object.getPrototypeOf(range);
                if(range.startContainer!==document || range.endContainer!==document ||
                    range.startContainer!==range.startContainer || range.startOffset!==0 ||
                    range.endOffset!==0 || !range.collapsed || range.constructor!==Range ||
                    Object.prototype.toString.call(range)!=='[object Range]') return false;
                if(range.START_TO_START!==0 || range.START_TO_END!==1 ||
                    range.END_TO_END!==2 || range.END_TO_START!==3 ||
                    Range.START_TO_START!==0 || Range.START_TO_END!==1 ||
                    Range.END_TO_END!==2 || Range.END_TO_START!==3) return false;
                if(Range.prototype!==p || Range.prototype.collapse.length!==0 ||
                    Range.prototype.setStart.length!==2 || Range.prototype.compareBoundaryPoints.length!==2) return false;
                if(globalThis.__visualwebDom!==undefined) return false;
                try { new Range(); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                for(const name of ['startContainer','startOffset','endContainer','endOffset','collapsed']) {
                    const descriptor=Object.getOwnPropertyDescriptor(p,name);
                    if(!descriptor || typeof descriptor.get!=='function' || descriptor.set!==undefined) return false;
                    try { descriptor.get.call({}); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                }
                try { p.setStart.call({},document,0); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                return true;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void WebIdlConversionsUtf16BoundariesAndDifferentRootsMatchNativeRange()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('A🐈B');
                root.appendChild(text); document.appendChild(root);
                const range=document.createRange(), other=document.createRange();
                let conversions=0;
                range.setStart(text,{valueOf(){++conversions;return 2.9;}});
                range.setEnd(text,3);
                if(conversions!==1 || range.startOffset!==2 || range.endOffset!==3 || range.collapsed) return false;
                if(range.compareBoundaryPoints(Range.START_TO_START,other)!==1) return false;
                if(range.compareBoundaryPoints(Range.END_TO_START,other)!==1) return false;
                range.collapse();
                if(!range.collapsed || range.startOffset!==3 || range.endOffset!==3) return false;
                const detached=document.createDocumentFragment();
                range.setStart(detached,0);
                if(range.startContainer!==detached || range.endContainer!==detached ||
                    range.startOffset!==0 || range.endOffset!==0) return false;
                try { range.compareBoundaryPoints(Range.START_TO_START,other); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                const before=[range.startContainer,range.startOffset,range.endContainer,range.endOffset];
                try { range.setStart(text,-1); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                if(range.startContainer!==before[0] || range.startOffset!==before[1] ||
                    range.endContainer!==before[2] || range.endOffset!==before[3]) return false;
                let offsetRead=false;
                try { range.setStart({}, {valueOf(){offsetRead=true;return 0;}}); return false; }
                catch(e) { if(!(e instanceof TypeError) || offsetRead) return false; }
                let howRead=false;
                try { range.compareBoundaryPoints({valueOf(){howRead=true;return 0;}},{}); return false; }
                catch(e) { if(!(e instanceof TypeError) || !howRead) return false; }
                return true;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void BoundEndpointsStayLiveAcrossDataSplitNormalizeAndTreeMutations()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('A🐈B');
                root.appendChild(text); document.appendChild(root);
                const range=document.createRange();
                range.setStart(text,1); range.setEnd(text,3);
                text.insertData(0,'x');
                if(range.startOffset!==2 || range.endOffset!==4) return false;
                const suffix=text.splitText(3);
                if(range.endContainer!==suffix || range.endOffset!==1 || range.startOffset!==2) return false;
                root.normalize();
                if(range.endContainer!==text || range.endOffset!==4 || range.startOffset!==2) return false;
                range.setStart(root,0); range.setEnd(root,1);
                const first=document.createElement('first'), second=document.createElement('second');
                root.insertBefore(first,root.firstChild);
                if(range.startOffset!==0 || range.endOffset!==2) return false;
                root.replaceChild(second,first);
                if(range.startOffset!==0 || range.endOffset!==2) return false;
                second.remove();
                if(range.startOffset!==0 || range.endOffset!==1) return false;
                const other=document.createElement('other');
                root.appendChild(other);
                range.setStart(second,0);
                other.appendChild(second);
                return range.startContainer===second && range.endContainer===second &&
                    range.startOffset===0 && range.endOffset===0;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void RangeRetentionIsBoundedAndDisposalReleasesHostOwnership()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let first;", Cancellation);
        for (var index = 0; index < 300; index++)
        {
            host.ExecuteClassic(index == 0 ? "first=document.createRange();" :
                "document.createRange();", Cancellation);
        }
        Assert.True(host.Evaluate("first.collapsed && first.startContainer===document", Cancellation).Boolean);
        var ranges = (System.Collections.IList)Field(Bindings(host), "ranges");
        Assert.Equal(300, ranges.Count);
        host.Dispose();
        Assert.Empty(ranges);
        using var replacement = new V8ScriptHost(document: document);
        Assert.True(replacement.Evaluate("document.createRange().collapsed", Cancellation).Boolean);

        using var exhausted = new V8ScriptHost(document: new DomDocument());
        var retained = (System.Collections.IList)Field(Bindings(exhausted), "ranges");
        var created = 0;
        for (; created < 1024; created++)
        {
            try { exhausted.ExecuteClassic("document.createRange()", Cancellation); }
            catch (ScriptLimitException) { break; }
        }
        Assert.InRange(created, 1, 1023);
        Assert.Equal(created, retained.Count);
        exhausted.Dispose();
        Assert.Empty(retained);
    }

    [Fact]
    public void EndpointIdentityReservationFailsBeforePublishingRangeChanges()
    {
        var document = new DomDocument();
        var parent = document.CreateElement("parent");
        var target = document.CreateElement("target");
        var sibling = document.CreateElement("sibling");
        target.SetAttribute("id", "target");
        sibling.SetAttribute("id", "sibling");
        parent.AppendChild(target);
        parent.AppendChild(sibling);
        document.AppendChild(parent);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let range=document.createRange(), target=document.getElementById('target'),
                sibling=document.getElementById('sibling');
            range.setStart(target,0);
            """, Cancellation);
        parent.RemoveChild(target);
        var native = Native(host, 0);
        Assert.Same(parent, native.StartContainer);
        Assert.Same(parent, native.EndContainer);
        Assert.Equal(0, native.StartOffset);
        Assert.Equal(0, native.EndOffset);

        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            let retained=[];
            for(let n=0;n<1022;n++) retained.push(document.createElement('x'));
            try { range.setEnd(sibling,1); } catch(e) {}
            """, Cancellation));
        Assert.Same(parent, native.StartContainer);
        Assert.Same(parent, native.EndContainer);
        Assert.Equal(0, native.StartOffset);
        Assert.Equal(0, native.EndOffset);
        Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
    }

    [Fact]
    public void AdoptedBoundariesRejectTheirOriginalScriptOwner()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.createElement('root'), text=document.createTextNode('x'),
                range=document.createRange();
            root.appendChild(text);
            range.setStart(text,0);
            """, Cancellation);
        var root = Assert.IsAssignableFrom<DomNode>(((System.Collections.IList)Field(Bindings(host), "nodes"))[0]);
        var foreign = new DomDocument();
        foreign.AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{try{range.startContainer;return false}catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void PreCancelledRangeTaskLeavesNativeBoundariesUnchanged()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let range=document.createRange(),text=document.documentElement.firstChild;range.setStart(text,1);", Cancellation);
        var native = Native(host, 0);
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.setStart(text,2)", source.Token));
        Assert.Same(text, native.StartContainer);
        Assert.Equal(1, native.StartOffset);
        Assert.Same(text, native.EndContainer);
        Assert.Equal(1, native.EndOffset);
        Assert.True(host.Evaluate("range.startOffset===1", Cancellation).Boolean);
    }

    [Fact]
    public void RangeMutationPreflightUsesTheSharedExactBudgetAndFailsAtomically()
    {
        using var measured = new V8ScriptHost(document: Chain(1001));
        PrepareRangeBudgetHost(measured);
        measured.ExecuteClassicBatch([
            "for(let n=0;n<12;n++)walker.firstChild();",
            "root.appendChild(document.createComment('marker'));"
        ], Cancellation);
        var mutationCost = UsedWork(measured);
        using var probe = new V8ScriptHost(document: Chain(1001));
        PrepareRangeBudgetHost(probe);
        probe.ExecuteClassicBatch([
            "for(let n=0;n<12;n++)walker.firstChild();",
            "for(let n=0;n<100;n++)iterator.nextNode();",
            "root.appendChild(document.createComment('marker'));"
        ], Cancellation);
        var iteratorCost = (UsedWork(probe) - mutationCost) / 100;
        var remaining = 65536 - mutationCost;
        var filler = remaining / iteratorCost;
        Assert.InRange(filler, 0, 4090);
        Assert.True(remaining % iteratorCost == 0,
            $"remaining={remaining}, iteratorCost={iteratorCost}, mutationCost={mutationCost}");

        using var exact = new V8ScriptHost(document: Chain(1001));
        PrepareRangeBudgetHost(exact);
        exact.ExecuteClassicBatch([
            "for(let n=0;n<12;n++)walker.firstChild();",
            $"for(let n=0;n<{filler};n++)iterator.nextNode();",
            "root.appendChild(document.createComment('marker'));"
        ], Cancellation);
        Assert.Equal(65536, UsedWork(exact));

        using var failed = new V8ScriptHost(document: Chain(1001));
        PrepareRangeBudgetHost(failed, includeSecondRange: true);
        var parent = NativeDocumentRoot(failed);
        var originalChildren = parent.ChildNodes.ToArray();
        Assert.Throws<ScriptLimitException>(() => failed.ExecuteClassicBatch([
            "for(let n=0;n<12;n++)walker.firstChild();",
            $"for(let n=0;n<{filler};n++)iterator.nextNode();",
            "try{root.appendChild(document.createComment('marker'))}catch(e){}"
        ], Cancellation));
        Assert.Equal(originalChildren, parent.ChildNodes);
        Assert.Same(parent, Native(failed, 0).StartContainer);
        Assert.Equal(65536, UsedWork(failed));
        Assert.Throws<InvalidOperationException>(() => failed.Evaluate("1", Cancellation));
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
    private static object Bindings(V8ScriptHost host) => Field(host, "dom");
    private static DomRange Native(V8ScriptHost host, int index)
        => Assert.IsType<DomRange>(((System.Collections.IList)Field(Bindings(host), "ranges"))[index]);
    private static DomElement NativeDocumentRoot(V8ScriptHost host)
        => Assert.IsType<DomElement>(((DomDocument)Field(Bindings(host), "document")).DocumentElement);
    private static DomDocument Chain(int depth)
    {
        var document = new DomDocument();
        var root = document.CreateElement("n");
        document.AppendChild(root);
        for (var index = 1; index < depth; index++)
        {
            var child = document.CreateElement("n");
            root.AppendChild(child);
            root = child;
        }
        return document;
    }

    private static void PrepareRangeBudgetHost(V8ScriptHost host, bool includeSecondRange = false)
    {
        var second = includeSecondRange
            ? "let range2=document.createRange();range2.setStart(root,0);"
            : "";
        host.ExecuteClassic($"""
            let root=document.documentElement,range=document.createRange();
            range.setStart(root,0);
            let walker=document.createTreeWalker(root,0),
                iterator=document.createNodeIterator(document.createDocumentFragment(),0);
            {second}
            """, Cancellation);
    }

    private static int UsedWork(V8ScriptHost host)
    {
        var work = Field(Bindings(host), "iteratorWork");
        return (int)work.GetType().GetProperty("Used", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(work)!;
    }
}
