using System.Reflection;
using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class NodeIteratorTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void TraversalIncludesRootReversesLiveAndDetachIsANoop()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const r=document.createDocumentFragment(), a=document.createElement('a'),
                    t=document.createTextNode('x'), b=document.createElement('b');
                r.appendChild(a); a.appendChild(t); r.appendChild(b);
                const i=document.createNodeIterator(r);
                if(i.root!==r || i.referenceNode!==r || !i.pointerBeforeReferenceNode ||
                    i.whatToShow!==4294967295 || i.filter!==null || i.previousNode()!==null) return false;
                for(const n of [r,a,t,b]) if(i.nextNode()!==n || i.referenceNode!==n ||
                    i.pointerBeforeReferenceNode) return false;
                if(i.nextNode()!==null || i.referenceNode!==b) return false;
                if(i.detach()!==undefined || i.previousNode()!==b || !i.pointerBeforeReferenceNode) return false;
                const c=document.createComment('c'); r.appendChild(c);
                return i.nextNode()===b && i.nextNode()===c && i.root===r;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FiltersAreLiveCallableOrObjectAndRejectDoesNotPrune()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const r=document.createElement('r'), a=document.createElement('a'), b=document.createElement('b');
                r.appendChild(a); a.appendChild(b); a.appendChild(document.createTextNode('masked'));
                let seen=[], receiver, i;
                const filter=function(n) {"use strict"; receiver=this; seen.push(n); return n===a?2:1;};
                i=document.createNodeIterator(r,1,filter);
                if(i.filter!==filter || i.nextNode()!==r || i.nextNode()!==b || i.nextNode()!==null ||
                    receiver!==undefined || seen.length!==3) return false;
                let gets=0, conversions=0, thisValue;
                const object={get acceptNode(){++gets; return function(n) {
                    thisValue=this; return {valueOf(){++conversions; return n===r?3:65537.9;}};
                }}};
                i=document.createNodeIterator(r,1,object);
                if(gets || i.filter!==object || i.nextNode()!==a || gets!==2 || conversions!==2 ||
                    thisValue!==object) return false;
                object.acceptNode; // Dynamic getter, not a captured operation.
                if(i.nextNode()!==b || gets!==4 || conversions!==3 ||
                    document.createNodeIterator(r,0,()=>{throw 1}).nextNode()!==null) return false;
                const changing={acceptNode(){return 3;}};
                const live=document.createNodeIterator(r,1,changing);
                if(live.nextNode()!==null) return false;
                changing.acceptNode=()=>1;
                return live.nextNode()===r;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void ExistingNodeTypesAndMasksPreserveWrapperIdentity()
    {
        var document = new DomDocument();
        var comment = document.CreateComment("c");
        var instruction = document.CreateProcessingInstruction("p", "d");
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        var text = document.CreateTextNode("t");
        document.AppendChild(comment); document.AppendChild(instruction); document.AppendChild(doctype);
        document.AppendChild(root); root.AppendChild(text);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                const i=document.createNodeIterator(document);
                const expected=[document,document.firstChild,document.firstChild.nextSibling,document.doctype,
                    document.documentElement,document.documentElement.firstChild];
                for(const node of expected) if(i.nextNode()!==node) return false;
                const masked=document.createNodeIterator(document,NodeFilter.SHOW_PROCESSING_INSTRUCTION |
                    NodeFilter.SHOW_COMMENT | NodeFilter.SHOW_DOCUMENT_TYPE);
                return masked.nextNode()===expected[1] && masked.nextNode()===expected[2] &&
                    masked.nextNode()===expected[3] && masked.nextNode()===null;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void PreRemovalRepairTracksBothPointerDirectionsReplacementMoveAndNormalization()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const r=document.createElement('r'), a=document.createTextNode('a'), b=document.createTextNode('b'),
                    c=document.createElement('c'), other=document.createElement('other');
                r.appendChild(a); r.appendChild(b); r.appendChild(c);
                const after=document.createNodeIterator(r), before=document.createNodeIterator(r);
                after.nextNode(); after.nextNode(); after.nextNode();
                before.nextNode(); before.nextNode(); before.nextNode(); before.previousNode();
                b.remove();
                if(after.referenceNode!==a || after.pointerBeforeReferenceNode ||
                    before.referenceNode!==c || !before.pointerBeforeReferenceNode) return false;
                r.insertBefore(b,c); after.nextNode();
                other.appendChild(b);
                if(after.referenceNode!==a || after.nextNode()!==c) return false;
                const replacement=document.createElement('replacement'); r.replaceChild(replacement,c);
                if(after.referenceNode!==a || after.nextNode()!==replacement) return false;
                r.insertBefore(b,replacement); after.previousNode(); after.previousNode();
                r.normalize();
                if(after.referenceNode!==replacement || !after.pointerBeforeReferenceNode ||
                    a.data!=='ab' || b.parentNode!==null) return false;
                r.textContent='new';
                return after.referenceNode===r && !after.pointerBeforeReferenceNode &&
                    after.nextNode()===r.firstChild && r.firstChild.data==='new';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void FilterMutationAndReturnConversionRepairProspectiveCursor()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const r=document.createElement('r'), text=document.createTextNode('hidden'),
                    a=document.createElement('a'), b=document.createElement('b');
                r.appendChild(text); r.appendChild(a); r.appendChild(b);
                const i=document.createNodeIterator(r,1,n=>({valueOf(){
                    if(n===a) n.remove();
                    return 1;
                }}));
                if(i.nextNode()!==r || i.nextNode()!==a || i.referenceNode!==text ||
                    i.pointerBeforeReferenceNode || i.nextNode()!==b) return false;
                const j=document.createNodeIterator(r,1,n=>{
                    if(n===b){ n.appendChild(document.createElement('inserted')); return 3; }
                    return 1;
                });
                return j.nextNode()===r && j.nextNode()===b.firstChild;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void CallbackExceptionsRemainExactAndReentrancyCanBeCaught()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const r=document.createElement('r'), marker={}, filter={get acceptNode(){throw marker;}};
                let i=document.createNodeIterator(r,1,filter);
                try{i.nextNode();return false}catch(e){if(e!==marker)return false}
                if(i.referenceNode!==r || !i.pointerBeforeReferenceNode) return false;
                let rejected=false;
                i=document.createNodeIterator(r,1,()=>{
                    try{i.nextNode();}catch(e){rejected=e instanceof TypeError}
                    return 1;
                });
                if(i.nextNode()!==r || !rejected) return false;
                const inner=document.createTreeWalker(r,1,()=>{throw marker});
                r.appendChild(document.createElement('a'));
                const outer=document.createNodeIterator(r,1,()=>{
                    try{inner.firstChild()}catch(e){if(e!==marker)throw 'wrong'}
                    throw undefined;
                });
                try{outer.nextNode();return false}catch(e){if(e!==undefined)return false}
                return outer.referenceNode===r && outer.pointerBeforeReferenceNode;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void ConversionOrderingBrandsReadonlyShapeAndPrivacyArePreserved()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                let conversions=0;const r=document.createElement('r');
                for(const f of [
                    ()=>document.createNodeIterator(),
                    ()=>document.createNodeIterator({}, {valueOf(){conversions++;return 1}}),
                    ()=>document.createNodeIterator.call({},r,{valueOf(){conversions++;return 1}})
                ]){try{f();return false}catch(e){if(!(e instanceof TypeError))return false}}
                if(conversions) return false;
                try{document.createNodeIterator(r,{valueOf(){conversions++;return 1}},1);return false}
                catch(e){if(!(e instanceof TypeError)||conversions!==1)return false}
                for(const mask of [1n,Symbol()]){
                    try{document.createNodeIterator(r,mask);return false}catch(e){if(!(e instanceof TypeError))return false}
                }
                const i=document.createNodeIterator(r,-1,null), p=Object.getPrototypeOf(i);
                if(i.whatToShow!==4294967295 || document.createNodeIterator(r,null).whatToShow!==0 ||
                    document.createNodeIterator(r,4294967298.9).whatToShow!==2) return false;
                for(const property of ['root','referenceNode','pointerBeforeReferenceNode','filter','whatToShow']){
                    const d=Object.getOwnPropertyDescriptor(p,property);
                    if(d.set!==undefined) return false;
                    try{d.get.call({});return false}catch(e){if(!(e instanceof TypeError))return false}
                }
                for(const method of ['nextNode','previousNode','detach']){
                    try{i[method].call(Object.create(i));return false}catch(e){if(!(e instanceof TypeError))return false}
                }
                const invoke=Reflect.apply;
                WeakMap.prototype.get=()=>0; Map.prototype.get=()=>r; Function.prototype.call=()=>{};
                try{invoke(p.nextNode,{},[]);return false}catch(e){if(!(e instanceof TypeError))return false}
                return Object.isFrozen(p) && i.nextNode()===r && !('__visualwebDom' in globalThis) &&
                    Object.getOwnPropertyNames(i).length===0 &&
                    Object.getOwnPropertyNames(p).sort().join(',')===
                        'detach,filter,nextNode,pointerBeforeReferenceNode,previousNode,referenceNode,root,whatToShow';
            })()
            """, Cancellation).Boolean);
    }

    [Theory]
    [InlineData("({acceptNode:1})")]
    [InlineData("(()=>Symbol())")]
    [InlineData("(()=>1n)")]
    public void CallbackConversionErrorsDoNotPublishCursor(string filter)
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate($$$"""
            (()=>{const i=document.createNodeIterator(document,256,{{{filter}}});
                try{i.nextNode();return false}catch(e){
                    return e instanceof TypeError && i.referenceNode===document && i.pointerBeforeReferenceNode;
                }})()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void AdoptionRejectsAllMembersButNativeRemovalRepairsHostOwnedReferences()
    {
        var document = new DomDocument();
        var root = document.CreateElement("r");
        var child = document.CreateElement("a");
        root.AppendChild(child); document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let r=document.documentElement, child=r.firstChild, i=document.createNodeIterator(r);i.nextNode();i.nextNode();", Cancellation);
        new DomDocument().AdoptNode(child);
        Assert.True(host.Evaluate("i.referenceNode===r && i.nextNode()===null", Cancellation).Boolean);
        new DomDocument().AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{for(const f of [()=>i.root,()=>i.referenceNode,()=>i.pointerBeforeReferenceNode,
                ()=>i.whatToShow,()=>i.filter,()=>i.nextNode(),()=>i.previousNode(),()=>i.detach(),
                ()=>document.createNodeIterator(r,{valueOf(){return 1}})]){
                    try{f();return false}catch(e){if(!(e instanceof TypeError))return false}
                }return true})()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void LifetimeRetentionIsExactAcrossTasksAndDisposalClearsPrivateOwners()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let first;", Cancellation);
        for (var index = 0; index < 1024; index++)
        {
            host.ExecuteClassic(index == 0 ? "first=document.createNodeIterator(document);" :
                "document.createNodeIterator(document);", Cancellation);
        }
        Assert.True(host.Evaluate("first.root===document", Cancellation).Boolean);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{document.createNodeIterator(document)}catch(e){}", Cancellation));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
        var list = (System.Collections.IList)Field(Bindings(host), "iterators");
        Assert.Equal(1024, list.Count);
        host.Dispose();
        Assert.Empty(list);
        using var replacement = new V8ScriptHost(document: document);
        Assert.True(replacement.Evaluate("document.createNodeIterator(document).root===document", Cancellation).Boolean);
    }

    [Fact]
    public void RegistrationWorkIsChargedAndFailedRegistrationIsNotRetained()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("for(let n=0;n<180;n++)document.createNodeIterator(document);", Cancellation);
        Assert.Equal(64980, UsedWork(host)); // Sum(4*n + 3), n=0..179.
        Assert.Equal(180, ((System.Collections.IList)Field(Bindings(host), "iterators")).Count);
        using var failed = new V8ScriptHost(document: new DomDocument());
        Assert.Throws<ScriptLimitException>(() => failed.ExecuteClassic(
            "for(let n=0;n<181;n++){try{document.createNodeIterator(document)}catch(e){}}", Cancellation));
        Assert.Equal(180, ((System.Collections.IList)Field(Bindings(failed), "iterators")).Count);
        Assert.Equal(65536, UsedWork(failed));
    }

    [Fact]
    public void CallbackQuotaIsExactSharedAndCaughtFailureInvalidatesTheTask()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("let i=document.createNodeIterator(document,256,()=>1);", Cancellation);
        host.ExecuteClassic("for(let n=0;n<4094;n++)i.detach();i.nextNode();", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
            "for(let n=0;n<4095;n++)i.detach();try{i.previousNode()}catch(e){}", Cancellation));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void FailureCaughtInsideFilterStillPreventsNativeCursorPublication()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        host.ExecuteClassic("""
            let i=document.createNodeIterator(document,256,()=>{
                try{for(let n=0;n<4096;n++)document.hasChildNodes()}catch(e){}
                return 1;
            });
            """, Cancellation);
        var native = Native(host, 0);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("i.nextNode()", Cancellation));
        Assert.True(native.PointerBeforeReferenceNode);
        Assert.Same(native.Root, native.ReferenceNode);
    }

    [Fact]
    public void PerTraversalWorkAllows8192ButNot8193AndDoesNotAdvance()
    {
        using (var host = new V8ScriptHost(document: Chain(1639)))
        {
            Assert.True(host.Evaluate("""
                (()=>{const r=document.documentElement,i=document.createNodeIterator(r,0);
                    return i.nextNode()===null && i.referenceNode===r && i.pointerBeforeReferenceNode})()
                """, Cancellation).Boolean);
        }
        using (var host = new V8ScriptHost(document: Chain(1640)))
        {
            host.ExecuteClassic("let i=document.createNodeIterator(document.documentElement,0);", Cancellation);
            var native = Native(host, 0);
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{i.nextNode()}catch(e){}", Cancellation));
            Assert.Same(native.Root, native.ReferenceNode);
            Assert.True(native.PointerBeforeReferenceNode);
        }
    }

    [Fact]
    public void TreeWalkersAndIteratorsShareExactly65536WorkAcrossBatchSources()
    {
        using var host = new V8ScriptHost(document: Chain(1001));
        host.ExecuteClassicBatch([
            "let r=document.documentElement,w=document.createTreeWalker(r,0),i=document.createNodeIterator(document.getElementById('leaf'));",
            "for(let n=0;n<13;n++)w.firstChild();",
            "for(let n=0;n<520;n++)i.nextNode();"
        ], Cancellation); // Registration 3 + 13*5001 + 520 == 65536.
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassicBatch([
            "for(let n=0;n<13;n++)w.firstChild();",
            "for(let n=0;n<523;n++)i.nextNode();",
            "try{i.nextNode()}catch(e){}"
        ], Cancellation));
    }

    [Fact]
    public void ProspectiveReferenceIdentityFailureNeverPublishesNativeCursor()
    {
        var document = new DomDocument();
        var root = document.CreateElement("r");
        var hidden = document.CreateTextNode("masked");
        var child = document.CreateElement("child");
        root.AppendChild(hidden); root.AppendChild(child); document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let r=document.documentElement, i=document.createNodeIterator(r,1,n=>{
                if(n!==r){n.remove();for(let k=0;k<1022;k++)document.createElement('x');}
                return 1;
            });i.nextNode();
            """, Cancellation);
        var native = Native(host, 0);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{i.nextNode()}catch(e){}", Cancellation));
        Assert.Null(child.ParentNode); // Completed callback mutation is not rolled back.
        Assert.Same(root, native.ReferenceNode);
        Assert.False(native.PointerBeforeReferenceNode);
    }

    [Theory]
    [InlineData("p.normalize()")]
    [InlineData("p.textContent='new'")]
    [InlineData("p.innerHTML='<b>new</b>'")]
    [InlineData("b.remove()")]
    [InlineData("p.replaceChild(document.createTextNode('replacement'),b)")]
    [InlineData("p.appendChild(fragment)")]
    public void MutationAndTraversalShareExactTaskWorkAndMutationFailureIsAtomic(string mutation)
    {
        using var measured = MutationHost();
        measured.ExecuteClassic(mutation, Cancellation);
        var cost = UsedWork(measured);
        Assert.InRange(cost, 1, 8525);
        // Repair also scans the other iterator's deep root/reference ancestry.
        // Leave enough work for that full, correctly charged preflight.
        var prefix = cost <= 5524 ? "for(let n=0;n<12;n++)w.firstChild();" :
            "for(let n=0;n<11;n++)w.firstChild();w.currentNode=document.getElementById('leaf');w.parentNode();";
        var prefixCost = cost <= 5524 ? 12 * 5001 : 11 * 5001 + 2000;
        var filler = 65536 - prefixCost - cost;
        Assert.InRange(filler, 0, 4090);

        using var exact = MutationHost();
        exact.ExecuteClassic($"{prefix}for(let n=0;n<{filler};n++)leaf.nextNode();{mutation};", Cancellation);
        Assert.Equal(65536, UsedWork(exact));

        using var failed = MutationHost();
        var iterator = Native(failed, 1);
        var parent = iterator.Root;
        var children = parent.ChildNodes.ToArray();
        var data = children.OfType<DomCharacterData>().Select(node => node.Data).ToArray();
        var existing = ((System.Collections.IList)Field(Bindings(failed), "nodes")).Cast<DomNode>().ToArray();
        var existingParents = existing.Select(node => node.ParentNode).ToArray();
        var existingOwners = existing.Select(node => node.OwnerDocument).ToArray();
        var reference = iterator.ReferenceNode;
        Assert.Throws<ScriptLimitException>(() => failed.ExecuteClassic(
            $"{prefix}for(let n=0;n<{filler + 1};n++)leaf.nextNode();try{{{mutation}}}catch(e){{}}", Cancellation));
        Assert.Equal(children, parent.ChildNodes);
        Assert.Equal(data, children.OfType<DomCharacterData>().Select(node => node.Data));
        Assert.Equal(existingParents, existing.Select(node => node.ParentNode));
        Assert.Equal(existingOwners, existing.Select(node => node.OwnerDocument));
        Assert.Same(reference, iterator.ReferenceNode);
        Assert.False(iterator.PointerBeforeReferenceNode);
        Assert.Throws<InvalidOperationException>(() => failed.Evaluate("1", Cancellation));
    }

    [Fact]
    public void PerMutationWorkLimitFailsBeforeRemovingAnyChild()
    {
        var document = new DomDocument();
        var root = document.CreateElement("r"); document.AppendChild(root);
        for (var index = 0; index < 8191; index++) { root.AppendChild(document.CreateComment("x")); }
        var last = root.LastChild;
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let p=document.documentElement,i=document.createNodeIterator(p);", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{p.lastChild.remove()}catch(e){}", Cancellation));
        Assert.Equal(8191, root.ChildNodes.Count);
        Assert.Same(root, last!.ParentNode);
        Assert.Same(root, Native(host, 0).ReferenceNode);
        Assert.True(Native(host, 0).PointerBeforeReferenceNode);
    }

    [Fact]
    public void DeadlineCancellationAndPreCanceledTasksCannotPublishCursor()
    {
        using (var host = new V8ScriptHost(timeout: TimeSpan.FromMilliseconds(150), document: new DomDocument()))
        {
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
                "let i=document.createNodeIterator(document,256,()=>{while(true){}});i.nextNode();", Cancellation));
        }
        using (var host = new V8ScriptHost(timeout: TimeSpan.FromSeconds(5), document: new DomDocument()))
        using (var source = CancellationTokenSource.CreateLinkedTokenSource(Cancellation))
        {
            host.ExecuteClassic("let i=document.createNodeIterator(document,256,()=>{while(true){}});", Cancellation);
            var native = Native(host, 0);
            source.CancelAfter(TimeSpan.FromMilliseconds(150));
            Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("i.nextNode()", source.Token));
            Assert.True(native.PointerBeforeReferenceNode);
            Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
        }
        using (var host = new V8ScriptHost(document: new DomDocument()))
        using (var source = new CancellationTokenSource())
        {
            host.ExecuteClassic("let i=document.createNodeIterator(document);", Cancellation);
            source.Cancel();
            Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("i.nextNode()", source.Token));
            Assert.True(host.Evaluate("i.pointerBeforeReferenceNode", Cancellation).Boolean);
        }
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
    private static object Bindings(V8ScriptHost host) => Field(host, "dom");
    private static DomNodeIterator Native(V8ScriptHost host, int index)
        => Assert.IsType<DomNodeIterator>(((System.Collections.IList)Field(Bindings(host), "iterators"))[index]);
    private static int UsedWork(V8ScriptHost host)
    {
        var work = Field(Bindings(host), "iteratorWork");
        return (int)work.GetType().GetProperty("Used", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(work)!;
    }
    private static V8ScriptHost MutationHost()
    {
        var host = new V8ScriptHost(document: Chain(1001));
        host.ExecuteClassic("""
            let p=document.createElement('p'),a=document.createTextNode('a'),b=document.createTextNode('b'),
                fragment=document.createDocumentFragment();
            p.appendChild(a);p.appendChild(b);fragment.appendChild(document.createElement('inserted'));
            let w=document.createTreeWalker(document.documentElement,0),
                leaf=document.createNodeIterator(document.getElementById('leaf')),i=document.createNodeIterator(p);
            i.nextNode();i.nextNode();i.nextNode();
            """, Cancellation);
        return host;
    }
    private static DomDocument Chain(int count)
    {
        var document = new DomDocument();
        var root = document.CreateElement("r"); document.AppendChild(root);
        var leaf = root;
        for (var index = 1; index < count; index++)
        {
            var next = document.CreateElement("x"); leaf.AppendChild(next); leaf = next;
        }
        leaf.SetAttribute("id", "leaf");
        return document;
    }
}
