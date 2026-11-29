using System.Reflection;
using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class TreeWalkerTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void NavigationIsLiveAndPreservesNodeIdentity()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('div'), a = document.createElement('a'),
                    t = document.createTextNode('x'), b = document.createElement('b');
                root.appendChild(a); a.appendChild(t); root.appendChild(b);
                const w = document.createTreeWalker(root, 1);
                if (w.root !== root || w.currentNode !== root || w.whatToShow !== 1 || w.filter !== null) return false;
                if (w.firstChild() !== a || w.nextNode() !== b || w.previousNode() !== a) return false;
                if (w.parentNode() !== root || w.lastChild() !== b || w.previousSibling() !== a ||
                    w.nextSibling() !== b || w.nextSibling() !== null || w.currentNode !== b) return false;
                root.removeChild(b); w.currentNode = root;
                return w.lastChild() === a && w.nextNode() === null;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void CallableAndObjectFiltersApplyWhatToShowSkipRejectAndReturnIdentity()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root');
                const skipped = document.createElement('skip');
                const hidden = document.createElement('hidden');
                const accepted = document.createElement('accepted');
                const rejected = document.createElement('reject');
                const descendant = document.createElement('descendant');
                root.appendChild(skipped); skipped.appendChild(hidden); hidden.appendChild(accepted);
                root.appendChild(rejected); rejected.appendChild(descendant);
                let callableThis, objectThis, calls = 0;
                const callable = function(node) {
                    "use strict";
                    callableThis = this;
                    ++calls;
                    if (node === skipped || node === hidden) return NodeFilter.FILTER_SKIP;
                    if (node === rejected) return NodeFilter.FILTER_REJECT;
                    return NodeFilter.FILTER_ACCEPT;
                };
                const w = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT, callable);
                if (w.filter !== callable || w.root !== root) return false;
                const first = w.firstChild();
                if (first !== accepted || callableThis !== undefined) return false;
                const objectFilter = {
                    acceptNode(node) {
                        objectThis = this;
                        return node === rejected ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT;
                    }
                };
                const objectWalker = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT, objectFilter);
                return objectWalker.filter === objectFilter &&
                    objectWalker.firstChild() === skipped && objectThis === objectFilter &&
                    objectWalker.nextSibling() === null && calls === 3 &&
                    NodeFilter.SHOW_ALL === 4294967295 && Object.isFrozen(NodeFilter);
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void NodeTypeMaskSkipsCallbackAndInvalidFilterResultsAreUnsignedShorts()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root');
                const text = document.createTextNode('hidden');
                const element = document.createElement('child');
                root.appendChild(text); root.appendChild(element);
                let calls = 0;
                const masked = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT, () => {
                    ++calls; return NodeFilter.FILTER_ACCEPT;
                });
                if (masked.firstChild() !== element || calls !== 1) return false;
                const none = document.createTreeWalker(root, 0, () => { ++calls; return 1; });
                if (none.nextNode() !== null || calls !== 1) return false;
                const converted = document.createTreeWalker(root, 1, node =>
                    node === element ? 65537.9 : NodeFilter.FILTER_REJECT);
                return converted.firstChild() === element;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void MissingObjectOperationAndCallbackReturnConversionErrorsAreCatchingScriptErrors()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root');
                root.appendChild(document.createElement('child'));
                const bad = document.createTreeWalker(root, 1, {acceptNode: 1});
                let missing;
                try { bad.firstChild(); } catch (error) { missing = error instanceof TypeError; }
                const symbol = document.createTreeWalker(root, 1, () => Symbol());
                let conversion;
                try { symbol.firstChild(); } catch (error) { conversion = error instanceof TypeError; }
                let invalid;
                try { document.createTreeWalker(root, 1, 1); }
                catch (error) { invalid = error instanceof TypeError; }
                return missing && conversion && bad.currentNode === root &&
                    symbol.currentNode === root && invalid;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterCallbacksFollowLiveMutationAndRetainFacadeIdentity()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root');
                const skipped = document.createElement('skip');
                root.appendChild(skipped);
                const same = root.firstChild;
                let calls = 0;
                const filter = node => {
                    ++calls;
                    if (node === skipped) {
                        const inserted = document.createElement('inserted');
                        node.appendChild(inserted);
                        return 3;
                    }
                    return 1;
                };
                const walker = document.createTreeWalker(root, 1, filter);
                return walker.firstChild() === same.firstChild &&
                    walker.currentNode === same.firstChild && calls === 2;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterExceptionsAreCaughtAsOriginalValuesAndDoNotPublishCursor()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("""
            const root = document.createElement('root'), child = document.createElement('child');
            root.appendChild(child);
            const marker = {};
            let calls = 0;
            const walker = document.createTreeWalker(root, 1, node => {
                ++calls;
                if (node === child && calls === 1) throw marker;
                return 1;
            });
            let caught;
            try { walker.firstChild(); } catch (error) { caught = error; }
            """, Cancellation);
        Assert.True(host.Evaluate("""
            caught === marker && walker.currentNode === root && walker.firstChild() === child &&
                walker.currentNode === child && calls === 2
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterObjectGetterAndReturnConversionUseWebIdlCallbackSemantics()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root'), child = document.createElement('child');
                root.appendChild(child);
                let converted = 0, invoked = 0, receiver;
                const filter = {
                    get acceptNode() {
                        ++invoked;
                        return function(node) {
                            receiver = this;
                            return { valueOf() { ++converted; return 65537.9; } };
                        };
                    }
                };
                const walker = document.createTreeWalker(root, 1, filter);
                if (invoked !== 0 || walker.filter !== filter) return false;
                if (walker.firstChild() !== child) return false;
                if (invoked !== 1 || converted !== 1 || receiver !== filter) return false;

                let numericConversions = 0;
                const bad = document.createTreeWalker(root, 1, {
                    acceptNode() { return { valueOf() { ++numericConversions; return 2; } }; }
                });
                return bad.firstChild() === null && numericConversions === 1;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterRecursionIsRejectedButCanBeCaughtByTheCallback()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root'), child = document.createElement('child');
                root.appendChild(child);
                let rejected = false, calls = 0, walker;
                walker = document.createTreeWalker(root, 1, node => {
                    ++calls;
                    try { walker.nextNode(); }
                    catch (error) { rejected = error instanceof TypeError; }
                    return 1;
                });
                return walker.firstChild() === child && walker.currentNode === child &&
                    rejected && calls === 1;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterInvocationsShareTheCallbackQuotaAndCaughtLimitIsLatched()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            const root = document.createElement('root');
            root.appendChild(document.createElement('child'));
            const walker = document.createTreeWalker(root, 1, () => 1);
            for (let i = 0; i < 1366; ++i) {
                try { walker.currentNode = root; walker.firstChild(); } catch (error) {}
            }
            """, Cancellation));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void FilterBridgeRemainsPrivateAndDoesNotExposeManagedObjects()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('root');
                const filter = node => node === root ? 1 : 3;
                const walker = document.createTreeWalker(root, 1, filter);
                const proto = Object.getPrototypeOf(walker);
                const names = Object.getOwnPropertyNames(proto).sort().join(',');
                return walker.filter === filter && walker.nextNode() === null &&
                    names === 'currentNode,filter,firstChild,lastChild,nextNode,nextSibling,parentNode,previousNode,previousSibling,root,whatToShow' &&
                    !('__visualwebDom' in globalThis) &&
                    Object.getOwnPropertyNames(document).includes('createTreeWalker');
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterExecutionHonorsDeadlineAndCancellation()
    {
        using (var host = new V8ScriptHost(timeout: TimeSpan.FromMilliseconds(150), document: new DomDocument()))
        {
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
                const root = document.createElement('root'), child = document.createElement('child');
                root.appendChild(child);
                const walker = document.createTreeWalker(root, 1, () => { while (true) {} });
                walker.firstChild();
                """, Cancellation));
        }

        using (var host = new V8ScriptHost(timeout: TimeSpan.FromSeconds(5), document: new DomDocument()))
        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation))
        {
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(150));
            Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("""
                const root = document.createElement('root'), child = document.createElement('child');
                root.appendChild(child);
                const walker = document.createTreeWalker(root, 1, () => { while (true) {} });
                walker.firstChild();
                """, cancellation.Token));
        }
    }

    [Fact]
    public void FilterConversionFollowsRequiredArgumentAndUnsignedConversions()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                let seen = 0, root = document.createElement('x');
                try { document.createTreeWalker({}, {valueOf(){seen++;return 1}}, {}); return false; }
                catch (e) { if (!(e instanceof TypeError) || seen) return false; }
                try { document.createTreeWalker(root, {valueOf(){seen++;return -1}}, 1); return false; }
                catch (e) { if (!(e instanceof TypeError) || seen !== 1) return false; }
                try { document.createTreeWalker(root, 1n, {}); return false; }
                catch (e) { if (!(e instanceof TypeError)) return false; }
                const marker={};
                try { document.createTreeWalker(root, {valueOf(){throw marker}}, {}); return false; }
                catch (e) { if (e!==marker) return false; }
                const child=document.createElement('child'); root.appendChild(child);
                let getters=0;
                const filter={get acceptNode(){++getters;throw marker}};
                const walker=document.createTreeWalker(root, 1, filter);
                if (walker.filter!==filter || getters!==0) return false;
                try { walker.firstChild(); return false; }
                catch (e) { if (e!==marker || getters!==1 || walker.currentNode!==root) return false; }
                try { document.createTreeWalker.call({}, root, {valueOf(){seen++;return 1}}, null); return false; }
                catch (e) { if (!(e instanceof TypeError) || seen!==1) return false; }
                return document.createTreeWalker(root).whatToShow === 4294967295 &&
                    document.createTreeWalker(root, undefined, undefined).whatToShow === 4294967295 &&
                    document.createTreeWalker(root, -1, null).whatToShow === 4294967295 &&
                    document.createTreeWalker(root, null).whatToShow === 0 &&
                    document.createTreeWalker(root, 4294967298.75).whatToShow === 2 &&
                    document.createTreeWalker(root, Infinity).whatToShow === 0;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void TreeWalkerReceiversAndCurrentNodeRequirePrivateNodeBrands()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root = document.createElement('x'), w = document.createTreeWalker(root);
                const p = Object.getPrototypeOf(w);
                for (const name of ['root','filter','whatToShow'])
                    if (Object.getOwnPropertyDescriptor(p,name).set !== undefined) return false;
                for (const name of ['root','filter','whatToShow','currentNode']) {
                    try { Object.getOwnPropertyDescriptor(p, name).get.call({}); return false; }
                    catch (e) { if (!(e instanceof TypeError)) return false; }
                }
                for (const bad of [null, undefined, {}, Object.create(root)]) {
                    try { w.currentNode = bad; return false; }
                    catch (e) { if (!(e instanceof TypeError)) return false; }
                }
                try { w.nextNode.call({}); return false; } catch (e) { if (!(e instanceof TypeError)) return false; }
                try { document.createTreeWalker(); return false; } catch(e) { if (!(e instanceof TypeError)) return false; }
                const detached = document.createTextNode('detached');
                w.currentNode = detached;
                return w.currentNode === detached && w.root === root;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void RetainedWalkersHaveExactHostLifetimeLimitAndCaughtLimitIsLatched()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("let ws=[];for(let i=0;i<1024;i++)ws.push(document.createTreeWalker(document));", Cancellation);
        Assert.True(host.Evaluate("ws.length===1024 && ws[0]!==ws[1] && ws[1023].root===document", Cancellation).Boolean);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "try { document.createTreeWalker(document); } catch(e) {}", Cancellation));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void DisposingHostClearsRetainedWalkers()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("let w=document.createTreeWalker(document.createElement('root'));", Cancellation);
        var bindings = typeof(V8ScriptHost).GetField("dom", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        var walkers = (System.Collections.IList)bindings.GetType()
            .GetField("walkers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bindings)!;
        Assert.Single(walkers);
        host.Dispose();
        Assert.Empty(walkers);
    }

    [Fact]
    public void CaughtIdentityFailureDoesNotPublishNativeCursor()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement, w=document.createTreeWalker(root);
            for(let i=0;i<1023;i++) document.createElement('x');
            """, Cancellation);
        var bindings = typeof(V8ScriptHost).GetField("dom", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        var walkers = (System.Collections.IList)bindings.GetType()
            .GetField("walkers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bindings)!;
        var nativeWalker = Assert.IsType<DomTreeWalker>(walkers[0]);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try { w.firstChild(); } catch(e) {}", Cancellation));
        Assert.Same(root, nativeWalker.CurrentNode);
    }

    [Fact]
    public void AdoptedRootAndCurrentAreRejectedAndDetachedNodesRemainUsable()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child); document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, child=root.firstChild, w=document.createTreeWalker(root); w.currentNode=child;", Cancellation);
        root.RemoveChild(child);
        Assert.True(host.Evaluate("w.currentNode===child && w.parentNode()===null", Cancellation).Boolean);
        new DomDocument().AdoptNode(child);
        Assert.True(host.Evaluate("""
            (() => { for(const f of [()=>w.currentNode,()=>w.root,()=>w.nextNode(),()=>{w.currentNode=root}])
                {try{f();return false}catch(e){if(!(e instanceof TypeError))return false}} return true; })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void RootAdoptionAndConversionSideEffectsAreValidatedAfterConversion()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, w=document.createTreeWalker(root);", Cancellation);
        new DomDocument().AdoptNode(root);
        Assert.True(host.Evaluate("""
            (() => {
                let converted=0;
                try { document.createTreeWalker(root,{valueOf(){converted++;return 1}},null);return false; }
                catch(e) { if (!(e instanceof TypeError) || converted!==1) return false; }
                for(const f of [()=>w.root,()=>w.whatToShow,()=>w.filter,()=>w.nextNode()])
                    {try{f();return false}catch(e){if(!(e instanceof TypeError))return false}}
                return true;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void IntrinsicAndPrototypeTamperingCannotForgeWalkers()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const w=document.createTreeWalker(document), p=Object.getPrototypeOf(w), invoke=Reflect.apply;
                WeakMap.prototype.get=()=>0; WeakMap.prototype.set=()=>{};
                Map.prototype.get=()=>document; Function.prototype.call=()=>{};
                try { invoke(p.nextNode,{},[]); return false; } catch(e) {if (!(e instanceof TypeError)) return false;}
                return Object.isFrozen(p) && w.root===document && w.nextNode()===null;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void SharedWorkLimitIsExactAcrossWalkersAndBatchSources()
    {
        var (document, leaf) = Chain(1000);
        leaf.SetAttribute("id", "leaf");
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassicBatch([
            "let r=document.documentElement, a=document.createTreeWalker(r,0), b=document.createTreeWalker(r,0);",
            "for(let i=0;i<6;i++)a.firstChild();",
            "for(let i=0;i<7;i++)b.firstChild();",
            "b.currentNode=document.getElementById('leaf');for(let i=0;i<523;i++)b.firstChild();"
        ], Cancellation);
        // A separate task gets a fresh budget: 13 * 5001 + 523 == 65536.
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassicBatch([
            "b.currentNode=r;for(let i=0;i<13;i++)a.firstChild();",
            "b.currentNode=document.getElementById('leaf');for(let i=0;i<523;i++)b.firstChild();",
            "try { b.firstChild(); } catch(e) {}"
        ], Cancellation));
    }

    [Fact]
    public void PerCallTraversalWorkIsBounded()
    {
        var (document, _) = Chain(1639);
        using var host = new V8ScriptHost(document: document);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            let w=document.createTreeWalker(document.documentElement,0);
            try { w.firstChild(); } catch(e) {}
            """, Cancellation));
    }

    [Fact]
    public void PerCallWorkAllowsExactly8192AndRejects8193WithoutAdvancing()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        DomElement? last = null;
        for (var i = 0; i < 8191; i++)
        {
            last = document.CreateElement("x");
            if (i == 8189) { last.SetAttribute("id", "target"); }
            root.AppendChild(last);
        }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let w=document.createTreeWalker(document.documentElement);
            w.currentNode=document.getElementById('target');
            let success=w.nextSibling()===w.currentNode;
            """, Cancellation);
        Assert.True(host.Evaluate("success", Cancellation).Boolean);
        root.AppendChild(document.CreateElement("extra"));
        var bindings = typeof(V8ScriptHost).GetField("dom", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        var walkers = (System.Collections.IList)bindings.GetType()
            .GetField("walkers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bindings)!;
        var nativeWalker = Assert.IsType<DomTreeWalker>(walkers[0]);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{w.nextSibling()}catch(e){}", Cancellation));
        Assert.Same(last, nativeWalker.CurrentNode);
    }

    [Fact]
    public void CallbackQuotaIsSharedWithWalkerOperationsAndLatched()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("""
            let w=document.createTreeWalker(document);
            for(let i=0;i<4095;i++)w.parentNode();
            """, Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { for(let i=0;i<4097;i++)w.parentNode(); } catch(e) {}
            """, Cancellation));
    }

    [Fact]
    public void PreCanceledExecutionNeverStartsTraversal()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("let w=document.createTreeWalker(document);", Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("w.nextNode()", canceled.Token));
        Assert.True(host.Evaluate("w.currentNode===document", Cancellation).Boolean);
    }

    private static (DomDocument Document, DomElement Leaf) Chain(int count)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        var parent = root;
        for (var i = 0; i < count; i++)
        {
            var child = document.CreateElement("x");
            parent.AppendChild(child);
            parent = child;
        }
        return (document, parent);
    }
}
