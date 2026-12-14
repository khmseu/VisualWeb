using System.Reflection;
using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class DomRangeBindingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void StaticRangeKeepsBoundaryIdentityAndOffsetsAfterMutation()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('abc'),
                    other=document.createTextNode('xyz');
                root.appendChild(text);
                const snapshot=new StaticRange({startContainer:text,startOffset:1,endContainer:text,endOffset:3}),
                    detached=new StaticRange({startContainer:other,startOffset:99,endContainer:text,endOffset:0}),
                    collapsed=new StaticRange({startContainer:root,startOffset:4294967295,endContainer:root,endOffset:-1});
                text.deleteData(0,2); root.removeChild(text);
                return snapshot instanceof StaticRange && Object.prototype.toString.call(snapshot)==='[object StaticRange]' &&
                    snapshot.startContainer===text && snapshot.endContainer===text &&
                    snapshot.startOffset===1 && snapshot.endOffset===3 && !snapshot.collapsed &&
                    detached.startContainer===other && detached.startOffset===99 &&
                    detached.endContainer===text && detached.endOffset===0 &&
                    collapsed.collapsed && collapsed.startOffset===4294967295 &&
                    collapsed.endOffset===4294967295 && !('isValid' in snapshot);
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void StaticRangeConvertsRequiredDictionaryMembersInOrderAndChecksBrands()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                let order='', caught=0;
                const init={
                    get endContainer(){order+='e';return document},
                    get endOffset(){order+='f';return {valueOf(){order+='v';return -1}}},
                    get startContainer(){order+='s';return document},
                    get startOffset(){order+='t';return 4294967297}
                };
                const r=new StaticRange(init);
                const getter=Object.getOwnPropertyDescriptor(StaticRange.prototype,'startContainer').get;
                for(const action of [
                    ()=>StaticRange(init), ()=>new StaticRange(), ()=>new StaticRange(null),
                    ()=>new StaticRange(1), ()=>new StaticRange({}),
                    ()=>new StaticRange({...init,startOffset:undefined}),
                    ()=>new StaticRange({...init,startContainer:{}}),
                    ()=>new StaticRange({...init,endOffset:Symbol()}),
                    ()=>getter.call({}), ()=>getter.call(document.createRange())
                ]) {try{action()}catch(e){if(e instanceof TypeError)caught++}}
                const converted=new StaticRange({startContainer:document,startOffset:null,
                    endContainer:document,endOffset:NaN});
                return order.startsWith('efvst') && r.startOffset===1 && r.endOffset===4294967295 &&
                    converted.collapsed && caught===10 && StaticRange.length===1;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void StaticRangeRejectsDoctypeAndBothAdoptedEndpoints()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("a");
        var second = document.CreateTextNode("b");
        root.AppendChild(first);
        root.AppendChild(second);
        document.AppendChild(doctype);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let first=document.documentElement.firstChild, second=first.nextSibling,
                init={startContainer:first,startOffset:0,endContainer:second,endOffset:1},
                range=new StaticRange(init),
                startRange=new StaticRange({startContainer:first,startOffset:0,endContainer:document,endOffset:0}),
                doctype=document.doctype;
            """, Cancellation);
        Assert.True(host.Evaluate("""
            (()=>{let count=0;for(const init of [
                {startContainer:doctype,startOffset:0,endContainer:first,endOffset:0},
                {startContainer:first,startOffset:0,endContainer:doctype,endOffset:0}
            ])try{new StaticRange(init)}catch(e){if(e instanceof TypeError)count++}return count===2})()
            """, Cancellation).Boolean);
        new DomDocument().AdoptNode(second);
        Assert.True(host.Evaluate("""
            (()=>{let count=0;for(const action of [()=>range.startContainer,()=>range.endOffset,
                ()=>range.collapsed,()=>new StaticRange(init)])
                try{action()}catch(e){if(e instanceof TypeError)count++}return count===4})()
            """, Cancellation).Boolean);
        new DomDocument().AdoptNode(first);
        Assert.True(host.Evaluate("""
            (()=>{try{startRange.endContainer;return false}catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
        Assert.Equal(2, ((System.Collections.IList)Field(Bindings(host), "staticRanges")).Count);
    }

    [Fact]
    public void StaticRangeRetentionIsBoundedAndDisposalReleasesIt()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let init={startContainer:document,startOffset:0,endContainer:document,endOffset:0};
            """, Cancellation);
        for (var batch = 0; batch < 4; batch++)
        {
            host.ExecuteClassic("for(let i=0;i<256;i++)new StaticRange(init);", Cancellation);
        }
        var retained = (System.Collections.IList)Field(Bindings(host), "staticRanges");
        Assert.Equal(1024, retained.Count);
        Assert.Throws<ScriptLimitException>(() =>
            host.ExecuteClassic("try{new StaticRange(init)}catch(e){}", Cancellation));
        Assert.Equal(1024, retained.Count);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
        host.Dispose();
        Assert.Empty(retained);
    }

    [Fact]
    public void StaticRangeCancellationDoesNotRetainAResult()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => host.ExecuteClassic("""
            new StaticRange({startContainer:document,startOffset:0,endContainer:document,endOffset:0})
            """, canceled.Token));
        Assert.Empty(((System.Collections.IList)Field(Bindings(host), "staticRanges")).Cast<object>());
    }

    [Fact]
    public void SurroundContentsPreservesNodeIdentityListenersAndLiveRanges()
    {
        using var host = new V8ScriptHost(document: new DomDocument(), enableEvents: true);
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createDocumentFragment(), text=document.createTextNode('abcdef'),
                    selected=document.createElement('selected'), wrapper=document.createElement('wrapper'),
                    old=document.createTextNode('old'), range=document.createRange(), other=document.createRange();
                root.appendChild(text); root.appendChild(selected); wrapper.appendChild(old);
                let hits=0; selected.addEventListener('ping',()=>hits++);
                range.selectNode(selected); other.selectNodeContents(selected);
                if(range.surroundContents(wrapper)!==undefined || root.lastChild!==wrapper ||
                    wrapper.firstChild!==selected || old.parentNode!==null ||
                    range.startContainer!==root || range.startOffset!==1 || range.endOffset!==2 ||
                    other.startContainer!==root || other.startOffset!==1) return false;
                selected.dispatchEvent(new Event('ping'));
                try { Range.prototype.surroundContents.call({}, wrapper); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                try { range.surroundContents(); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                return hits===1 && Range.prototype.surroundContents.length===1;
            })()
            """, Cancellation).Boolean);
    }

    [Theory]
    [InlineData(1020, true)]
    [InlineData(1021, false)]
    public void SurroundContentsReservesProjectedParentIdentityBeforeMutation(int retained, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        var marker = document.CreateElement("marker");
        marker.SetAttribute("id", "marker");
        root.AppendChild(text);
        root.AppendChild(marker);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let marker=document.getElementById('marker'), text=marker.previousSibling,
                wrapper=document.createElement('wrapper'), range=document.createRange();
            range.setStart(text,1);range.setEnd(text,2);
            """, Cancellation);
        host.ExecuteClassic($"for(let i=0;i<{retained};i++)document.createTextNode('');", Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("range.surroundContents(wrapper);", Cancellation);
            Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal("a", text.Data);
            Assert.Equal("b", root.ChildNodes[1].TextContent);
            Assert.Same(root, Native(host, 0).StartContainer);
        }
        else
        {
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.surroundContents(wrapper)}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal([text, marker], root.ChildNodes);
            Assert.Equal("abc", text.Data);
            Assert.Same(text, Native(host, 0).StartContainer);
            Assert.Equal(1, Native(host, 0).StartOffset);
            Assert.Equal(2, Native(host, 0).EndOffset);
        }
    }

    [Theory]
    [InlineData(65536, true)]
    [InlineData(65537, false)]
    public void SurroundContentsChecksCopiedAndSplitTextBeforeMutation(int length, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode(new string('x', length));
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let text=document.documentElement.firstChild, wrapper=document.createElement('wrapper'),
                range=document.createRange();range.setStart(text,1);range.setEnd(text,2);
            """, Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("range.surroundContents(wrapper);", Cancellation);
            Assert.Equal("x", root.ChildNodes[1].TextContent);
            Assert.Equal(length - 2, root.LastChild!.TextContent!.Length);
        }
        else
        {
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.surroundContents(wrapper)}catch(e){}", Cancellation));
            Assert.Equal([text], root.ChildNodes);
            Assert.Equal(length, text.Length);
            Assert.Same(text, Native(host, 0).StartContainer);
        }
    }

    [Fact]
    public void SurroundContentsRejectsInvalidContainmentAndAdoptedWrapper()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        var text = document.CreateTextNode("abc");
        var end = document.CreateTextNode("def");
        child.AppendChild(text);
        root.AppendChild(child);
        root.AppendChild(end);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (()=>{const r=document.createRange(), root=document.documentElement,
                text=root.firstChild.firstChild, end=root.lastChild, wrapper=document.createElement('wrapper');
                r.setStart(text,1);r.setEnd(end,1);
                try{r.surroundContents(wrapper);return false}
                catch(e){return e instanceof TypeError && root.firstChild.firstChild===text &&
                    text.data==='abc' && end.data==='def'}})()
            """, Cancellation).Boolean);
        host.ExecuteClassic("let wrapper=document.createElement('wrapper'), r=document.createRange();", Cancellation);
        var wrapper = Assert.IsType<DomElement>(((System.Collections.IList)Field(Bindings(host), "nodes"))[
            ((System.Collections.IList)Field(Bindings(host), "nodes")).Count - 1]);
        new DomDocument().AdoptNode(wrapper);
        Assert.True(host.Evaluate("""
            (()=>{try{r.surroundContents(wrapper);return false}catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
        Assert.Equal([child, end], root.ChildNodes);
    }

    [Fact]
    public void SurroundContentsKeepsExistingWrapperAndTreeUnchangedWhenWorkIsExhausted()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        root.AppendChild(text);
        for (var index = 0; index < 3000; index++) { root.AppendChild(document.CreateComment("")); }
        var wrapper = document.CreateElement("wrapper");
        var old = document.CreateTextNode("old");
        wrapper.AppendChild(old);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement, text=root.firstChild, r=document.createRange(),
                wrapper=document.createElement('unused');r.setStart(text,1);r.setEnd(text,2);
            """, Cancellation);
        // Bind the existing wrapper without traversing the large destination.
        root.InsertBefore(wrapper, root.FirstChild);
        host.ExecuteClassic("wrapper=root.firstChild;", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{r.surroundContents(wrapper)}catch(e){}", Cancellation));
        Assert.Same(wrapper, root.FirstChild);
        Assert.Same(old, wrapper.FirstChild);
        Assert.Equal("abc", text.Data);
        Assert.Same(text, Native(host, 0).StartContainer);
        Assert.Equal(1, Native(host, 0).StartOffset);
        Assert.Equal(2, Native(host, 0).EndOffset);
    }

    [Fact]
    public void SurroundContentsCancellationDoesNotModifyTree()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let text=document.documentElement.firstChild, wrapper=document.createElement('wrapper'),
                range=document.createRange();range.setStart(text,1);range.setEnd(text,2);
            """, Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => host.ExecuteClassic("range.surroundContents(wrapper)", canceled.Token));
        Assert.Equal([text], root.ChildNodes);
        Assert.Equal("abc", text.Data);
        Assert.Same(text, Native(host, 0).StartContainer);
    }

    [Fact]
    public void ContextualFragmentUsesStartNodeContextAndReturnsDetachedInertContent()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                const range=document.createRange(), table=document.createElement('table'),
                    text=document.createTextNode('x'), comment=document.createComment('x'),
                    fragment=document.createDocumentFragment(), html=document.createElement('html');
                table.appendChild(text); table.appendChild(comment);
                range.selectNodeContents(table);
                const a=range.createContextualFragment('<tr><td>A</td></tr>');
                range.setStart(text,0);
                const b=range.createContextualFragment('<tr><td>B</td></tr>');
                range.setStart(comment,0);
                const c=range.createContextualFragment('<tr><td>C</td></tr>');
                range.selectNodeContents(fragment);
                const d=range.createContextualFragment('<p>D<script>globalThis.ran=true</script></p>');
                document.appendChild(html); range.selectNodeContents(html);
                const e=range.createContextualFragment('<p>E</p>');
                range.selectNodeContents(document);
                const f=range.createContextualFragment('<p>F</p>');
                fragment.appendChild(d);
                return a.firstChild.localName==='tbody' && b.firstChild.localName==='tbody' &&
                    c.firstChild.localName==='tbody' && fragment.firstChild.localName==='p' &&
                    e.firstChild.localName==='p' && f.firstChild.localName==='p' &&
                    a.ownerDocument===document && a.parentNode===null && typeof ran==='undefined' &&
                    Range.prototype.createContextualFragment.length===1;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void ContextualFragmentUsesFrameContextAndPreservesOwnershipAndTreeIdentity()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const frame=document.createElement('frame'), existing=document.createElement('keep'),
                    range=document.createRange();
                frame.appendChild(existing);
                range.selectNodeContents(frame);
                const fragment=range.createContextualFragment('<b>before<p>inside</b>after</p>'),
                    bold=fragment.firstChild, paragraph=fragment.lastChild,
                    nestedBold=paragraph.firstChild, target=document.createElement('target');
                if(fragment.ownerDocument!==document || fragment.parentNode!==null ||
                    bold.nextSibling!==paragraph || paragraph.nextSibling!==null ||
                    bold.localName!=='b' || bold.textContent!=='before' ||
                    paragraph.localName!=='p' || nestedBold.localName!=='b' ||
                    nestedBold.textContent!=='inside' || paragraph.lastChild.data!=='after' ||
                    frame.firstChild!==existing || existing.nextSibling!==null || existing.parentNode!==frame)
                    return false;
                target.appendChild(fragment);
                return target.firstChild===bold && target.lastChild===paragraph &&
                    bold.ownerDocument===document && fragment.firstChild===null &&
                    frame.firstChild===existing && existing.nextSibling===null;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void ContextualFragmentFrameScriptsStayInertAndForeignContextsUseBoundedParsing()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const frame=document.createElement('frame'), range=document.createRange(),
                    target=document.createElement('html');
                document.appendChild(target);
                range.selectNodeContents(frame);
                const fragment=range.createContextualFragment(
                    '<script>globalThis.frameFragmentScriptRan=true</script>' +
                    '<script src="https://example.invalid/frame-fragment.js"></script>');
                const inline=fragment.firstChild, external=fragment.lastChild;
                if(fragment.ownerDocument!==document || fragment.parentNode!==null ||
                    inline.localName!=='script' || inline.textContent!=='globalThis.frameFragmentScriptRan=true' ||
                    external.localName!=='script' || external.getAttribute('src')!=='https://example.invalid/frame-fragment.js' ||
                    typeof globalThis.frameFragmentScriptRan!=='undefined') return false;
                target.appendChild(fragment);
                if(target.firstChild!==inline || target.lastChild!==external || fragment.firstChild!==null ||
                    typeof globalThis.frameFragmentScriptRan!=='undefined') return false;
                const foreignContexts=document.createElement('div');
                foreignContexts.innerHTML='<svg><g></g></svg><math><mrow></mrow></math>';
                target.appendChild(foreignContexts);
                range.selectNodeContents(foreignContexts.firstChild.firstChild);
                const svgFragment=range.createContextualFragment('<circle></circle>');
                range.selectNodeContents(foreignContexts.lastChild.firstChild);
                const mathFragment=range.createContextualFragment('<mn>2</mn>');
                if(svgFragment.firstChild.localName!=='circle' ||
                    mathFragment.firstChild.localName!=='mn') return false;
                range.selectNodeContents(document.createElement('frameset'));
                try { range.createContextualFragment('<b>unsupported</b>'); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                return typeof globalThis.frameFragmentScriptRan==='undefined' &&
                    frame.firstChild===null;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void ContextualFragmentChecksBrandConversionAndUnsupportedContext()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const range=document.createRange(), frame=document.createElement('frameset');
                let converted=false, brand=false, missing=false, symbol=false, unsupported=false;
                try { Range.prototype.createContextualFragment.call({}, {toString(){converted=true;return ''}}); }
                catch(e) { brand=e instanceof TypeError; }
                try { range.createContextualFragment(); } catch(e) { missing=e instanceof TypeError; }
                try { range.createContextualFragment(Symbol()); } catch(e) { symbol=e instanceof TypeError; }
                range.selectNodeContents(frame);
                try { range.createContextualFragment('<b>bad</b>'); }
                catch(e) { unsupported=e instanceof TypeError && e.message.includes('not implemented'); }
                range.selectNodeContents(document);
                const a=range.createContextualFragment(null), b=range.createContextualFragment(undefined);
                const table=document.createElement('table');
                const c=range.createContextualFragment({toString(){
                    range.selectNodeContents(table); return '<tr><td>changed</td></tr>';
                }});
                return brand && missing && symbol && unsupported && !converted &&
                    a.textContent==='null' && b.textContent==='undefined' && a!==b &&
                    c.firstChild.localName==='tbody';
            })()
            """, Cancellation).Boolean);
    }

    [Theory]
    [InlineData(1023, true)]
    [InlineData(1024, false)]
    public void ContextualFragmentIdentityLimitLatchesEvenWhenCaught(int retained, bool succeeds)
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic($"let range=document.createRange(); for(let i=0;i<{retained};i++)document.createTextNode('');", Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("let result=range.createContextualFragment('<p>x</p>');", Cancellation);
            Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        }
        else
        {
            Assert.Throws<ScriptLimitException>(() =>
                host.ExecuteClassic("try{range.createContextualFragment('<p>x</p>')}catch(e){}", Cancellation));
        }
        Assert.Empty(document.ChildNodes);
        Assert.Same(document, Native(host, 0).StartContainer);
    }

    [Fact]
    public void ContextualFragmentParserLimitLatchesWithoutPublishingAResult()
    {
        var document = new DomDocument();
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let range=document.createRange();", Cancellation);
        var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
        Assert.Throws<ScriptLimitException>(() =>
            host.ExecuteClassic("try{range.createContextualFragment('<b>'.repeat(513))}catch(e){}", Cancellation));
        Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Empty(document.ChildNodes);
        Assert.Same(document, Native(host, 0).StartContainer);
    }

    [Fact]
    public void ContextualFragmentRejectsAdoptedRangesAndCancellation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let range=document.createRange(), root=document.documentElement;", Cancellation);
        root.Remove();
        host.ExecuteClassic("range.selectNodeContents(root);", Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.createContextualFragment('<b>x</b>')", canceled.Token));
        new DomDocument().AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{try {range.createContextualFragment('<b>x</b>');return false}
                catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
        Assert.Empty(root.ChildNodes);
    }

    [Fact]
    public void ExtractContentsMovesExistingWrappersAndPreservesListenersWhileRepairingCursors()
    {
        using var host = new V8ScriptHost(document: new DomDocument(), enableEvents: true);
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createDocumentFragment(), left=document.createElement('left'),
                    middle=document.createElement('middle'), right=document.createElement('right'),
                    first=document.createTextNode('A🐈B'), last=document.createComment('xyz'),
                    range=document.createRange(), other=document.createRange();
                root.appendChild(left); root.appendChild(middle); root.appendChild(right);
                left.appendChild(first); middle.appendChild(document.createTextNode('inside')); right.appendChild(last);
                let hits=0; middle.addEventListener('ping',()=>hits++);
                other.selectNodeContents(middle);
                const iterator=document.createNodeIterator(root);
                iterator.nextNode(); iterator.nextNode(); iterator.nextNode(); iterator.nextNode();
                range.setStart(first,2); range.setEnd(last,2);
                const copy=range.extractContents(), l=copy.firstChild, r=copy.lastChild;
                if(copy.nodeType!==11 || copy.ownerDocument!==document || copy.parentNode!==null ||
                    l===left || l.firstChild.data!=='\uDC08B' || l.nextSibling!==middle ||
                    r===right || r.firstChild.data!=='xy' || first.data!=='A\uD83D' || last.data!=='z' ||
                    root.firstChild!==left || root.lastChild!==right || middle.parentNode!==copy ||
                    range.startContainer!==root || range.startOffset!==1 || !range.collapsed ||
                    other.startContainer!==root || other.startOffset!==1 || iterator.referenceNode!==first) return false;
                middle.dispatchEvent(new Event('ping'));
                const empty=range.extractContents();
                try { Range.prototype.extractContents.call({}); return false; }
                catch(e) { return e instanceof TypeError && hits===1 && !empty.hasChildNodes() &&
                    empty!==copy && Range.prototype.extractContents.length===0; }
            })()
            """, Cancellation).Boolean);
    }

    [Theory]
    [InlineData(1019, true)]
    [InlineData(1020, false)]
    public void ExtractContentsReservesResultAndProjectedBoundaryTogether(int retained, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("abc");
        var middle = document.CreateElement("middle");
        middle.SetAttribute("id", "middle");
        var last = document.CreateTextNode("xyz");
        root.AppendChild(first); root.AppendChild(middle); root.AppendChild(last);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let middle=document.getElementById('middle'), first=middle.previousSibling,
                last=middle.nextSibling, range=document.createRange();
            range.setStart(first,1); range.setEnd(last,2);
            """, Cancellation);
        host.ExecuteClassic($"for(let i=0;i<{retained};i++) document.createTextNode('');", Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("let result=range.extractContents();", Cancellation);
            Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal("a", first.Data);
            Assert.Equal("z", last.Data);
            Assert.True(host.Evaluate("middle.parentNode===result && range.startContainer===document.documentElement", Cancellation).Boolean);
        }
        else
        {
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.extractContents()}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal([first, middle, last], root.ChildNodes);
            Assert.Equal("abc", first.Data);
            Assert.Equal("xyz", last.Data);
            Assert.Same(first, Native(host, 0).StartContainer);
            Assert.Same(last, Native(host, 0).EndContainer);
        }
    }

    [Theory]
    [InlineData(65536, true)]
    [InlineData(65537, false)]
    public void ExtractContentsChecksPartialDataBeforeAnyWrite(int length, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode(new string('x', length));
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let text=document.documentElement.firstChild, range=document.createRange();
            range.setStart(text,1); range.setEnd(text,2);
            """, Cancellation);
        if (succeeds)
        {
            Assert.True(host.Evaluate("range.extractContents().firstChild.data==='x' && range.collapsed", Cancellation).Boolean);
            Assert.Equal(length - 1, text.Length);
        }
        else
        {
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.extractContents()}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal(length, text.Length);
            Assert.Equal(1, Native(host, 0).StartOffset);
            Assert.Equal(2, Native(host, 0).EndOffset);
        }
    }

    [Fact]
    public void ExtractContentsChecksPartialAncestorAttributesAndRejectsDoctype()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("html");
        var partial = document.CreateElement("partial");
        for (var index = 0; index < 129; index++) { partial.SetAttribute("a" + index, "v"); }
        var text = document.CreateTextNode("abc");
        partial.AppendChild(text);
        root.AppendChild(partial);
        document.AppendChild(doctype);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (()=>{let r=document.createRange();r.selectNode(document.doctype);
                try{r.extractContents();return false}catch(e){return e instanceof TypeError &&
                    document.doctype!==null && r.startOffset===0 && r.endOffset===1}})()
            """, Cancellation).Boolean);
        host.ExecuteClassic("""
            let root=document.documentElement, text=root.firstChild.firstChild, range=document.createRange();
            range.setStart(text,1); range.setEnd(root,1);
            """, Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.extractContents()}catch(e){}", Cancellation));
        Assert.Same(partial, root.FirstChild);
        Assert.Equal("abc", text.Data);
        Assert.Same(text, Native(host, 1).StartContainer);
    }

    [Fact]
    public void ExtractContentsWorkFailureLeavesTreeAndCursorsUnchanged()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 4000; index++) { root.AppendChild(document.CreateComment("x")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let range=document.createRange();range.selectNodeContents(document.documentElement);", Cancellation);
        var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.extractContents()}catch(e){}", Cancellation));
        Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Equal(4000, root.ChildNodes.Count);
        Assert.Same(root, Native(host, 0).StartContainer);
        Assert.Equal(4000, Native(host, 0).EndOffset);
    }

    [Fact]
    public void ExtractContentsRejectsAdoptedRangeAndPreCanceledExecution()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        root.AppendChild(document.CreateTextNode("abc"));
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, range=document.createRange();", Cancellation);
        root.Remove();
        host.ExecuteClassic("range.selectNodeContents(root);", Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.extractContents()", canceled.Token));
        Assert.Equal("abc", root.TextContent);
        var foreign = new DomDocument();
        foreign.AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{try {range.extractContents();return false} catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
        Assert.Equal("abc", root.TextContent);
    }

    [Fact]
    public void CloneContentsReturnsDetachedCopiesWithoutChangingLiveRangesOrIterators()
    {
        using var host = new V8ScriptHost(document: new DomDocument(), enableEvents: true);
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createDocumentFragment(), left=document.createElement('left'),
                    middle=document.createElement('middle'), right=document.createElement('right'),
                    first=document.createTextNode('A🐈B'), last=document.createComment('xyz'),
                    range=document.createRange(), other=document.createRange();
                root.appendChild(left); root.appendChild(middle); root.appendChild(right);
                left.appendChild(first); middle.setAttribute('id','m');
                middle.appendChild(document.createTextNode('inside')); right.appendChild(last);
                let hits=0; middle.addEventListener('ping',()=>hits++);
                other.selectNodeContents(middle);
                const iterator=document.createNodeIterator(root);
                iterator.nextNode(); iterator.nextNode(); iterator.nextNode(); iterator.nextNode();
                range.setStart(first,2); range.setEnd(last,2);
                const copy=range.cloneContents(), l=copy.firstChild, m=l.nextSibling, r=copy.lastChild;
                if(copy.nodeType!==11 || copy.ownerDocument!==document || copy.parentNode!==null ||
                    l.firstChild.data!=='\uDC08B' || m.getAttribute('id')!=='m' ||
                    m.firstChild.data!=='inside' || r.firstChild.data!=='xy' ||
                    m===middle || m.firstChild===middle.firstChild ||
                    range.startContainer!==first || range.startOffset!==2 ||
                    range.endContainer!==last || range.endOffset!==2 ||
                    other.startContainer!==middle || iterator.referenceNode!==middle) return false;
                m.dispatchEvent(new Event('ping')); middle.dispatchEvent(new Event('ping'));
                range.collapse(true);
                const empty=range.cloneContents();
                try { Range.prototype.cloneContents.call({}); return false; }
                catch(e) { return e instanceof TypeError && hits===1 && !empty.hasChildNodes() &&
                    empty!==copy && Range.prototype.cloneContents.length===0 &&
                    root.firstChild===left && last.data==='xyz'; }
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void CloneContentsRejectsContainedDoctypeWithoutChangingSource()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        document.AppendChild(doctype);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (()=>{let range=document.createRange();range.selectNode(document.doctype);
                try {range.cloneContents();return false}
                catch(e){return e instanceof TypeError && range.startContainer===document &&
                    range.startOffset===0 && range.endOffset===1 && document.doctype!==null}})()
            """, Cancellation).Boolean);
        Assert.Same(doctype, document.FirstChild);
    }

    [Theory]
    [InlineData(65536, true)]
    [InlineData(65537, false)]
    public void CloneContentsEnforcesCopiedPayloadBudget(int length, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode(new string('x', length));
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, range=document.createRange(); range.selectNodeContents(root);", Cancellation);
        if (succeeds)
        {
            Assert.True(host.Evaluate("range.cloneContents().firstChild.length===65536", Cancellation).Boolean);
        }
        else
        {
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.cloneContents()}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
        }
        Assert.Same(text, root.FirstChild);
        Assert.Equal(length, text.Length);
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void CloneContentsChecksAttributesBeforePublishing(int attributes, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        for (var index = 0; index < attributes; index++) { child.SetAttribute("a" + index, "v"); }
        root.AppendChild(child);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, range=document.createRange(); range.selectNodeContents(root);", Cancellation);
        if (succeeds)
        {
            Assert.True(host.Evaluate("range.cloneContents().firstChild.getAttributeNames().length===128", Cancellation).Boolean);
        }
        else
        {
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.cloneContents()}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        }
        Assert.Same(child, root.FirstChild);
        Assert.Equal(attributes, child.Attributes.Count);
    }

    [Theory]
    [InlineData(1022, true)]
    [InlineData(1023, false)]
    public void CloneContentsReservesResultIdentity(int retained, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, range=document.createRange(); range.selectNodeContents(root);", Cancellation);
        host.ExecuteClassic($"for(let i=0;i<{retained};i++) document.createTextNode('');", Cancellation);
        if (succeeds)
        {
            Assert.True(host.Evaluate("!range.cloneContents().hasChildNodes()", Cancellation).Boolean);
        }
        else
        {
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.cloneContents()}catch(e){}", Cancellation));
            Assert.Same(root, Native(host, 0).StartContainer);
            Assert.Empty(root.ChildNodes);
        }
    }

    [Fact]
    public void CloneContentsChecksInertTemplatePayloadBeforePublication()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var template = Assert.IsType<DomTemplateElement>(document.CreateElement("template"));
        var text = template.Content.OwnerDocument!.CreateTextNode(new string('x', 65537));
        template.Content.AppendChild(text);
        root.AppendChild(template);
        document.AppendChild(root);
        using (var host = new V8ScriptHost(document: document))
        {
            host.ExecuteClassic("let range=document.createRange();range.selectNodeContents(document.documentElement);", Cancellation);
            var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.cloneContents()}catch(e){}", Cancellation));
            Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Same(text, template.Content.FirstChild);
        }
    }

    [Fact]
    public void CloneContentsLatchesWorkFailureWithoutPublishingAFragment()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 4000; index++) { root.AppendChild(document.CreateComment("x")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let range=document.createRange();range.selectNodeContents(document.documentElement);", Cancellation);
        var count = ((System.Collections.IList)Field(Bindings(host), "nodes")).Count;
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("try{range.cloneContents()}catch(e){}", Cancellation));
        Assert.Equal(count, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Equal(4000, root.ChildNodes.Count);
        Assert.Same(root, Native(host, 0).StartContainer);
    }

    [Fact]
    public void CloneContentsRejectsAdoptedRangeAndPreCanceledExecution()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let root=document.documentElement, range=document.createRange();", Cancellation);
        root.Remove();
        host.ExecuteClassic("range.selectNodeContents(root);", Cancellation);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.cloneContents()", canceled.Token));
        Assert.True(host.Evaluate("range.cloneContents().ownerDocument===document", Cancellation).Boolean);
        var foreign = new DomDocument();
        foreign.AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{try {range.cloneContents();return false} catch(e){return e instanceof TypeError}})()
            """, Cancellation).Boolean);
        Assert.Same(foreign, root.OwnerDocument);
    }

    [Fact]
    public void InsertNodeSplitsTextMovesNodesAndTransfersFragmentsWithLiveRepair()
    {
        using var host = new V8ScriptHost(document: new DomDocument(), enableEvents: true);
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('A🐈B'),
                    moved=document.createElement('moved'), range=document.createRange(), other=document.createRange();
                root.appendChild(text); root.appendChild(moved);
                let events=0;
                moved.addEventListener('ping',()=>events++);
                const iterator=document.createNodeIterator(root);
                iterator.nextNode(); iterator.nextNode(); iterator.nextNode();
                range.setStart(text,2); range.setEnd(text,3);
                other.setStart(root,1);
                if(range.insertNode(moved)!==undefined) return false;
                const suffix=moved.nextSibling;
                if(text.data!=='A\uD83D' || suffix.data!=='\uDC08B' ||
                    range.startContainer!==text || range.startOffset!==2 ||
                    range.endContainer!==suffix || range.endOffset!==1 ||
                    other.startOffset!==3 || iterator.referenceNode!==suffix) return false;
                moved.dispatchEvent(new Event('ping'));
                const fragment=document.createDocumentFragment(), a=document.createElement('a'),
                    b=document.createElement('b');
                fragment.appendChild(a); fragment.appendChild(b);
                range.setStart(root,1); range.collapse(true); range.insertNode(fragment);
                if(fragment.firstChild!==null || a.nextSibling!==b || b.nextSibling!==moved ||
                    range.startContainer!==root || range.startOffset!==1 ||
                    range.endContainer!==root || range.endOffset!==3 || events!==1) return false;
                return Range.prototype.insertNode.length===1;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertNodeValidatesBrandsAndHierarchyBeforeMutation()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('abcd'),
                    range=document.createRange();
                root.appendChild(text); range.setStart(text,2);
                for (const action of [
                    ()=>Range.prototype.insertNode.call({},root), ()=>range.insertNode(),
                    ()=>range.insertNode(null), ()=>range.insertNode({}),
                    ()=>range.insertNode(root), ()=>range.insertNode(text)
                ]) {
                    try { action(); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                }
                return text.data==='abcd' && root.firstChild===text && root.lastChild===text &&
                    range.startContainer===text && range.startOffset===2 && range.collapsed;
            })()
            """, Cancellation).Boolean);
    }

    [Theory]
    [InlineData(true, 1020, true)]
    [InlineData(false, 1020, true)]
    [InlineData(true, 1021, false)]
    [InlineData(false, 1021, false)]
    public void InsertNodeReservesProjectedParentOrSuffixIdentityBeforeMutation(bool collapsed, int retained, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abcd");
        var marker = document.CreateElement("marker");
        marker.SetAttribute("id", "marker");
        root.AppendChild(text);
        root.AppendChild(marker);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let marker=document.getElementById('marker'), text=marker.previousSibling,
                inserted=document.createElement('inserted'), range=document.createRange();
            range.setStart(text,1);
            """, Cancellation);
        if (!collapsed) { host.ExecuteClassic("range.setEnd(text,3);", Cancellation); }
        host.ExecuteClassic($"let retained=[];for(let n=0;n<{retained};n++) retained.push(document.createElement('x'));", Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("range.insertNode(inserted);", Cancellation);
            Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
            Assert.Equal("a", text.Data);
            Assert.Equal(4, root.ChildNodes.Count);
            Assert.True(host.Evaluate(collapsed
                ? "range.endContainer===marker.parentNode && range.endOffset===2"
                : "range.endContainer===inserted.nextSibling && range.endOffset===2", Cancellation).Boolean);
            return;
        }
        Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { range.insertNode(inserted); } catch(e) {}
            """, Cancellation));
        Assert.Equal([text, marker], root.ChildNodes);
        Assert.Equal("abcd", text.Data);
        Assert.Same(text, Native(host, 0).StartContainer);
        Assert.Same(text, Native(host, 0).EndContainer);
        Assert.Equal(collapsed ? 1 : 3, Native(host, 0).EndOffset);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void InsertNodeWorkFailureDoesNotPublishTreeOrRangeRepairs()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 4000; index++) { root.AppendChild(document.CreateComment("x")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement, range=document.createRange(), inserted=document.createElement('x');
            range.setStart(root,0);
            """, Cancellation);
        var children = root.ChildNodes.ToArray();
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { range.insertNode(inserted); } catch(e) {}
            """, Cancellation));
        Assert.Equal(children, root.ChildNodes);
        Assert.Same(root, Native(host, 0).StartContainer);
        Assert.Equal(0, Native(host, 0).StartOffset);
        Assert.True(Native(host, 0).Collapsed);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Theory]
    [InlineData(65536, true)]
    [InlineData(65537, false)]
    public void InsertNodeChecksSplitStorageBeforeMutation(int length, bool succeeds)
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var text = document.CreateTextNode(new string('x', length));
        root.AppendChild(text);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement,text=root.firstChild,range=document.createRange(),
                inserted=document.createElement('inserted');
            range.setStart(text,1);
            """, Cancellation);
        if (succeeds)
        {
            host.ExecuteClassic("range.insertNode(inserted);", Cancellation);
            Assert.Equal(1, text.Length);
            Assert.Equal(length - 1, Assert.IsType<DomText>(root.LastChild).Length);
        }
        else
        {
            Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic(
                "try { range.insertNode(inserted); } catch(e) {}", Cancellation));
            Assert.Equal(length, text.Length);
            Assert.Equal([text], root.ChildNodes);
            Assert.True(Native(host, 0).Collapsed);
        }
    }

    [Fact]
    public void InsertNodeRejectsAdoptedOperandAndHonorsCancellation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var child = document.CreateElement("child");
        root.AppendChild(child);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement, child=root.firstChild, range=document.createRange();
            range.setStart(root,0);
            """, Cancellation);
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.insertNode(child)", canceled.Token));
        }
        Assert.Equal([child], root.ChildNodes);
        var foreign = new DomDocument();
        foreign.AdoptNode(child);
        Assert.True(host.Evaluate("""
            (()=>{try { range.insertNode(child); return false; }
                catch(e) { return e instanceof TypeError && range.startOffset===0; }})()
            """, Cancellation).Boolean);
        Assert.Empty(root.ChildNodes);
    }

    [Fact]
    public void DeleteContentsUsesLiveRangesAndIteratorsAndPreservesDetachedListeners()
    {
        using var host = new V8ScriptHost(document: new DomDocument(), enableEvents: true);
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createDocumentFragment(), left=document.createElement('left'),
                    removed=document.createElement('removed'), right=document.createElement('right'),
                    first=document.createTextNode('A🐈B'), last=document.createTextNode('xyz'),
                    range=document.createRange(), other=document.createRange();
                root.appendChild(left); root.appendChild(removed); root.appendChild(right);
                left.appendChild(first); removed.appendChild(document.createTextNode('middle'));
                right.appendChild(last);
                let events=0;
                removed.addEventListener('ping',()=>events++);
                other.selectNodeContents(removed);
                const iterator=document.createNodeIterator(root);
                if(iterator.nextNode()!==root || iterator.nextNode()!==left ||
                    iterator.nextNode()!==first || iterator.nextNode()!==removed) return false;
                range.setStart(first,1); range.setEnd(last,2);
                if(range.deleteContents()!==undefined || first.data!=='A' || last.data!=='z' ||
                    removed.parentNode!==null || range.startContainer!==root || range.startOffset!==1 ||
                    !range.collapsed || other.startContainer!==root || other.startOffset!==1 ||
                    iterator.referenceNode!==first || iterator.pointerBeforeReferenceNode) return false;
                removed.dispatchEvent(new Event('ping'));
                if(events!==1 || range.deleteContents()!==undefined) return false;
                const comment=document.createComment('abcd');
                range.selectNodeContents(comment); range.setStart(comment,1); range.setEnd(comment,3);
                range.deleteContents();
                if(comment.data!=='ad' || range.startContainer!==comment ||
                    range.startOffset!==1 || !range.collapsed || Range.prototype.deleteContents.length!==0) return false;
                try { Range.prototype.deleteContents.call({}); return false; }
                catch(e) { return e instanceof TypeError; }
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void DeleteContentsPreflightsResultStorageAndLatchesCaughtFailure()
    {
        static (DomDocument Document, DomText Text) Document(int length)
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            var text = document.CreateTextNode(new string('x', length));
            root.AppendChild(text);
            document.AppendChild(root);
            return (document, text);
        }

        var exact = Document(65537);
        using (var host = new V8ScriptHost(document: exact.Document))
        {
            host.ExecuteClassic("""
                let r=document.createRange(), t=document.documentElement.firstChild;
                r.setStart(t,0);r.setEnd(t,1);r.deleteContents();
                """, Cancellation);
            Assert.Equal(65536, exact.Text.Length);
        }
        var over = Document(65538);
        using var failed = new V8ScriptHost(document: over.Document);
        failed.ExecuteClassic("""
            let r=document.createRange(), t=document.documentElement.firstChild;
            r.setStart(t,0);r.setEnd(t,1);
            """, Cancellation);
        Assert.Throws<ScriptLimitException>(() => failed.ExecuteClassic("""
            try { r.deleteContents(); } catch(e) {}
            """, Cancellation));
        Assert.Equal(65538, over.Text.Length);
        Assert.Equal(0, Native(failed, 0).StartOffset);
        Assert.Equal(1, Native(failed, 0).EndOffset);
        Assert.Throws<InvalidOperationException>(() => failed.Evaluate("1", Cancellation));
    }

    [Fact]
    public void DeleteContentsReservesNewBoundaryIdentityBeforeAnyMutation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var left = document.CreateElement("left");
        var right = document.CreateElement("right");
        var first = document.CreateTextNode("abc");
        var last = document.CreateTextNode("xyz");
        left.SetAttribute("id", "left");
        right.SetAttribute("id", "right");
        left.AppendChild(first);
        right.AppendChild(last);
        root.AppendChild(left);
        root.AppendChild(right);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let r=document.createRange(), a=document.getElementById('left').firstChild,
                b=document.getElementById('right').firstChild;
            r.setStart(a,1);r.setEnd(b,2);
            let retained=[];
            for(let n=0;n<1020;n++) retained.push(document.createElement('x'));
            """, Cancellation);
        Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { r.deleteContents(); } catch(e) {}
            """, Cancellation));
        Assert.Equal("abc", first.Data);
        Assert.Equal("xyz", last.Data);
        Assert.Equal([left, right], root.ChildNodes);
        Assert.Same(first, Native(host, 0).StartContainer);
        Assert.Same(last, Native(host, 0).EndContainer);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void DeleteContentsChecksBothPartialCharacterDataResultsBeforeMutation()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var first = document.CreateTextNode("abc");
        var last = document.CreateTextNode(new string('x', 65538));
        root.AppendChild(first);
        root.AppendChild(last);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement,r=document.createRange();
            r.setStart(root.firstChild,1);r.setEnd(root.lastChild,1);
            """, Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { r.deleteContents(); } catch(e) {}
            """, Cancellation));
        Assert.Equal("abc", first.Data);
        Assert.Equal(65538, last.Length);
        Assert.Same(first, Native(host, 0).StartContainer);
        Assert.Same(last, Native(host, 0).EndContainer);
    }

    [Fact]
    public void DeleteContentsFailsAtomicallyWhenOperationWorkIsExhausted()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 300; index++) { root.AppendChild(document.CreateComment("x")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let root=document.documentElement,r=document.createRange();
            r.selectNodeContents(root);
            """, Cancellation);
        var children = root.ChildNodes.ToArray();
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { r.deleteContents(); } catch(e) {}
            """, Cancellation));
        Assert.Equal(children, root.ChildNodes);
        Assert.Same(root, Native(host, 0).StartContainer);
        Assert.Equal(0, Native(host, 0).StartOffset);
        Assert.Equal(300, Native(host, 0).EndOffset);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void StringifierUsesLiveTextAndPrivateReceiverBrand()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createDocumentFragment(), a=document.createTextNode('A🐈B'),
                    nested=document.createElement('n'), b=document.createTextNode('middle'),
                    c=document.createTextNode('XYZ'), range=document.createRange();
                root.appendChild(a); root.appendChild(document.createComment('ignored'));
                root.appendChild(nested); nested.appendChild(b);
                nested.appendChild(document.createProcessingInstruction('x','ignored')); root.appendChild(c);
                range.setStart(a,1); range.setEnd(a,2);
                if(range.toString().length!==1 || range.toString().charCodeAt(0)!==0xD83D) return false;
                range.setStart(a,1); range.setEnd(c,2);
                if(String(range)!=='🐈BmiddleXY' || range.toString()!=='🐈BmiddleXY') return false;
                range.setStart(root,1); range.setEnd(root,3);
                if(`${range}`!=='middle') return false;
                range.selectNode(b); b.replaceData(0,6,'new');
                if(range.toString()!=='new') return false;
                range.collapse();
                if(range.toString()!=='' || Range.prototype.toString.length!==0) return false;
                try { Range.prototype.toString.call({}); return false; }
                catch(e) { return e instanceof TypeError; }
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void StringifierEnforcesExactOutputLimitAndLatchesCaughtFailure()
    {
        static DomDocument Document(int length)
        {
            var document = new DomDocument();
            var root = document.CreateElement("root");
            root.AppendChild(document.CreateTextNode(new string('x', length)));
            document.AppendChild(root);
            return document;
        }

        using var exact = new V8ScriptHost(document: Document(65536));
        Assert.True(exact.Evaluate("""
            (()=>{const r=document.createRange();r.selectNodeContents(document.documentElement);
                return r.toString().length===65536;})()
            """, Cancellation).Boolean);
        using var over = new V8ScriptHost(document: Document(65537));
        Assert.Throws<ScriptLimitException>(() => over.ExecuteClassic("""
            const r=document.createRange();r.selectNodeContents(document.documentElement);
            try { r.toString(); } catch(e) {}
            """, Cancellation));
        Assert.Throws<InvalidOperationException>(() => over.Evaluate("1", Cancellation));
    }

    [Fact]
    public void StringifierSharesWorkBudgetAndLatchesCaughtExhaustion()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 1000; index++) { root.AppendChild(document.CreateComment("")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("let r=document.createRange();r.selectNodeContents(document.documentElement);", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { for(let n=0;n<100;n++) r.toString(); } catch(e) {}
            """, Cancellation));
        Assert.Equal(65536, UsedWork(host));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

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
                const constructed=new Range();
                if(constructed.startContainer!==document || !constructed.collapsed) return false;
                try { Range(); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                for(const name of ['startContainer','startOffset','endContainer','endOffset','collapsed',
                    'commonAncestorContainer']) {
                    const descriptor=Object.getOwnPropertyDescriptor(p,name);
                    if(!descriptor || typeof descriptor.get!=='function' || descriptor.set!==undefined) return false;
                    try { descriptor.get.call({}); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                }
                try { p.setStart.call({},document,0); return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                for(const name of ['selectNode','selectNodeContents','setStartBefore','setEndAfter',
                    'cloneRange','isPointInRange','comparePoint','intersectsNode']) {
                    try { p[name].call({},document,0); return false; }
                    catch(e) { if(!(e instanceof TypeError)) return false; }
                }
                return true;
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void SelectionCloneInspectionAndConstructorFollowTheBoundedDomSubset()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), before=document.createElement('before'),
                    text=document.createTextNode('A🐈B'), after=document.createElement('after');
                root.appendChild(before); root.appendChild(text); root.appendChild(after);
                document.appendChild(root);
                const range=document.createRange();
                range.setStartBefore(text); range.setEndAfter(text);
                if(range.startContainer!==root || range.startOffset!==1 ||
                    range.endContainer!==root || range.endOffset!==2) return false;
                range.selectNode(after);
                if(range.startContainer!==root || range.startOffset!==2 ||
                    range.endContainer!==root || range.endOffset!==3) return false;
                range.selectNodeContents(text);
                if(range.startContainer!==text || range.startOffset!==0 ||
                    range.endContainer!==text || range.endOffset!==4) return false;
                range.setStartAfter(before); range.setEndBefore(after);
                if(range.startContainer!==root || range.startOffset!==1 ||
                    range.endContainer!==root || range.endOffset!==2) return false;
                if(range.commonAncestorContainer!==root || !range.isPointInRange(root,1) ||
                    !range.isPointInRange(root,2) || range.isPointInRange(root,0) ||
                    range.comparePoint(root,0)!==-1 || range.comparePoint(root,1)!==0 ||
                    range.comparePoint(root,3)!==1 || !range.intersectsNode(text) ||
                    range.intersectsNode(before) || range.intersectsNode(after)) return false;
                if(Range.prototype.selectNode.length!==1 ||
                    Range.prototype.selectNodeContents.length!==1 ||
                    Range.prototype.setStartBefore.length!==1 ||
                    Range.prototype.setEndAfter.length!==1 ||
                    Range.prototype.cloneRange.length!==0 ||
                    Range.prototype.detach.length!==0 ||
                    Range.prototype.isPointInRange.length!==2 ||
                    Range.prototype.comparePoint.length!==2 ||
                    Range.prototype.intersectsNode.length!==1) return false;
                const clone=range.cloneRange();
                if(clone===range || clone.startContainer!==root || clone.startOffset!==1 ||
                    clone.endOffset!==2 || clone.commonAncestorContainer!==root) return false;
                clone.setStart(text,1);
                if(range.startContainer!==root || range.startOffset!==1 ||
                    clone.startContainer!==text || clone.startOffset!==1) return false;
                clone.detach();
                if(clone.startContainer!==text || clone.startOffset!==1) return false;
                return true;
            })()
            """, Cancellation).Boolean);
        Assert.Equal(2, ((System.Collections.IList)Field(Bindings(host), "ranges")).Count);
    }

    [Fact]
    public void SelectionAndPointQueriesHandleDetachedRootsDoctypesAndWebIdlOrder()
    {
        var document = new DomDocument();
        var doctype = document.CreateDocumentType("html");
        var root = document.CreateElement("root");
        var text = document.CreateTextNode("abc");
        root.AppendChild(text);
        document.AppendChild(doctype);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                const range=document.createRange(), fragment=document.createDocumentFragment(),
                    child=document.createElement('child'), parentless=document.createElement('parentless');
                fragment.appendChild(child);
                range.selectNode(child);
                if(range.startContainer!==fragment || range.startOffset!==0 ||
                    range.endContainer!==fragment || range.endOffset!==1) return false;
                range.selectNodeContents(child);
                if(range.startContainer!==child || range.endContainer!==child ||
                    range.startOffset!==0 || range.endOffset!==0 ||
                    range.commonAncestorContainer!==child || !range.isPointInRange(child,0) ||
                    !range.intersectsNode(child) || range.intersectsNode(parentless)) return false;
                let offsetRead=false;
                try { range.comparePoint(document, {valueOf(){offsetRead=true;return 0;}}); return false; }
                catch(e) { if(!(e instanceof TypeError) || !offsetRead) return false; }
                let invalidNodeOffsetRead=false;
                try { range.isPointInRange({}, {valueOf(){invalidNodeOffsetRead=true;return 0;}}); return false; }
                catch(e) { if(!(e instanceof TypeError) || invalidNodeOffsetRead) return false; }
                let beforeRead=false;
                try { range.setStartBefore({valueOf(){beforeRead=true;return parentless;}}); return false; }
                catch(e) { if(!(e instanceof TypeError) || beforeRead) return false; }
                try { range.setEndBefore(parentless); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                try { range.selectNodeContents(document.doctype); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                range.selectNode(document.doctype);
                if(range.startContainer!==document || range.startOffset!==0 ||
                    range.endContainer!==document || range.endOffset!==1) return false;
                range.setStart(document.documentElement.firstChild,0);
                const foreign=document.createDocumentFragment();
                try { range.comparePoint(foreign, {valueOf(){return 0;}}); return false; }
                catch(e) { if(!(e instanceof TypeError)) return false; }
                if(range.isPointInRange(foreign,0) || range.intersectsNode(foreign)) return false;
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
    public void TextSplittingRepairsParentAndDetachedRangeBoundaries()
    {
        using var host = new V8ScriptHost(document: new DomDocument());
        Assert.True(host.Evaluate("""
            (() => {
                const root=document.createElement('root'), text=document.createTextNode('abcd');
                root.appendChild(text);
                const range=document.createRange();
                range.setStart(root,1);
                text.splitText(2);
                if(range.startOffset!==2 || range.endOffset!==2) return false;
                const detached=document.createTextNode('abcd');
                range.setStart(detached,3);
                const suffix=detached.splitText(2);
                return range.startContainer===detached && range.endContainer===detached &&
                    range.startOffset===2 && range.endOffset===2 && suffix.data==='cd';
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
                const clone=range.cloneRange();
                text.insertData(0,'x');
                if(range.startOffset!==2 || range.endOffset!==4 ||
                    clone.startOffset!==2 || clone.endOffset!==4) return false;
                const suffix=text.splitText(3);
                if(range.endContainer!==suffix || range.endOffset!==1 || range.startOffset!==2 ||
                    clone.endContainer!==suffix || clone.endOffset!==1 || clone.startOffset!==2) return false;
                root.normalize();
                if(range.endContainer!==text || range.endOffset!==4 || range.startOffset!==2 ||
                    clone.endContainer!==text || clone.endOffset!==4 || clone.startOffset!==2) return false;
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
        host.ExecuteClassic("let first, firstClone;", Cancellation);
        for (var index = 0; index < 300; index++)
        {
            host.ExecuteClassic(index == 0 ? "first=document.createRange();firstClone=first.cloneRange();" :
                "document.createRange();", Cancellation);
        }
        Assert.True(host.Evaluate("first.collapsed && first.startContainer===document && firstClone.collapsed", Cancellation).Boolean);
        var ranges = (System.Collections.IList)Field(Bindings(host), "ranges");
        Assert.Equal(301, ranges.Count);
        host.Dispose();
        Assert.Empty(ranges);
        using var replacement = new V8ScriptHost(document: document);
        Assert.True(replacement.Evaluate("document.createRange().collapsed", Cancellation).Boolean);

        using var exhausted = new V8ScriptHost(document: new DomDocument());
        var retained = (System.Collections.IList)Field(Bindings(exhausted), "ranges");
        exhausted.ExecuteClassic("let seed=document.createRange();", Cancellation);
        var cloned = 0;
        for (; cloned < 1024; cloned++)
        {
            try { exhausted.ExecuteClassic("seed.cloneRange()", Cancellation); }
            catch (ScriptLimitException) { break; }
        }
        Assert.InRange(cloned, 1, 1023);
        Assert.Equal(cloned + 1, retained.Count);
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
            range.setStart(text,0); range.setEnd(text,1);
            """, Cancellation);
        var root = Assert.IsAssignableFrom<DomNode>(((System.Collections.IList)Field(Bindings(host), "nodes"))[0]);
        var foreign = new DomDocument();
        foreign.AdoptNode(root);
        Assert.True(host.Evaluate("""
            (()=>{
                try { range.startContainer; return false; } catch(e) { if(!(e instanceof TypeError)) return false; }
                try { range.deleteContents(); return false; } catch(e) { return e instanceof TypeError; }
            })()
            """, Cancellation).Boolean);
        Assert.Equal("x", Assert.IsType<DomText>(Native(host, 0).StartContainer).Data);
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
        host.ExecuteClassic("""
            let range=document.createRange(),text=document.documentElement.firstChild;
            range.setStart(text,1);range.setEnd(text,3);
            """, Cancellation);
        var native = Native(host, 0);
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.setStart(text,2)", source.Token));
        Assert.Throws<OperationCanceledException>(() => host.ExecuteClassic("range.deleteContents()", source.Token));
        Assert.Same(text, native.StartContainer);
        Assert.Equal(1, native.StartOffset);
        Assert.Same(text, native.EndContainer);
        Assert.Equal(3, native.EndOffset);
        Assert.Equal("abc", text.Data);
        Assert.True(host.Evaluate("range.startOffset===1", Cancellation).Boolean);
    }

    [Fact]
    public void SelectionPreflightFailureCannotPublishEitherBoundaryOrRetainClone()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        document.AppendChild(root);
        for (var index = 0; index < 8000; index++)
        {
            root.AppendChild(document.CreateElement("n"));
        }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let range=document.createRange(), root=document.documentElement, target=root.lastChild;
            """, Cancellation);
        var native = Native(host, 0);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { range.selectNode(target); } catch(e) {}
            """, Cancellation));
        Assert.Same(document, native.StartContainer);
        Assert.Equal(0, native.StartOffset);
        Assert.Same(document, native.EndContainer);
        Assert.Equal(0, native.EndOffset);
        Assert.Single(((System.Collections.IList)Field(Bindings(host), "ranges")).Cast<object>());
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void BeforeAfterSelectionPreflightsParentIdentityBeforeChangingBoundary()
    {
        var document = new DomDocument();
        var root = document.CreateElement("root");
        var target = document.CreateElement("target");
        target.SetAttribute("id", "target");
        root.AppendChild(target);
        document.AppendChild(root);
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("""
            let range=document.createRange(), target=document.getElementById('target');
            let fillers=[];
            for(let n=0;n<1023;n++) fillers.push(document.createElement('f'));
            """, Cancellation);
        var native = Native(host, 0);
        Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            try { range.setStartBefore(target); } catch(e) {}
            """, Cancellation));
        Assert.Same(document, native.StartContainer);
        Assert.Equal(0, native.StartOffset);
        Assert.Same(document, native.EndContainer);
        Assert.Equal(0, native.EndOffset);
        Assert.Equal(1024, ((System.Collections.IList)Field(Bindings(host), "nodes")).Count);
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

    [Fact]
    public void RangePointQueriesShareTheExactTaskBudgetWithNodeIterator()
    {
        using var queryProbe = new V8ScriptHost(document: RangeBudgetChain(1001));
        PrepareRangeBudgetHost(queryProbe);
        queryProbe.ExecuteClassic("let target=document.getElementById('target');", Cancellation);
        queryProbe.ExecuteClassicBatch(["range.intersectsNode(target);"], Cancellation);
        var queryCost = UsedWork(queryProbe);
        Assert.True(queryCost > 0);

        using var iteratorProbe = new V8ScriptHost(document: RangeBudgetChain(1001));
        PrepareRangeBudgetHost(iteratorProbe);
        iteratorProbe.ExecuteClassicBatch(["for(let n=0;n<100;n++)iterator.nextNode();"], Cancellation);
        var iteratorWork = UsedWork(iteratorProbe);
        Assert.True(iteratorWork % 100 == 0);
        var iteratorCost = iteratorWork / 100;
        var queryCount = 1;
        var filler = -1;
        while (queryCount < 1024)
        {
            var remaining = 65536 - queryCost * queryCount;
            if (remaining >= 0 && remaining % iteratorCost == 0
                && remaining / iteratorCost <= 4095 - queryCount)
            {
                filler = remaining / iteratorCost;
                break;
            }
            queryCount++;
        }
        Assert.True(queryCount < 1024, $"queryCost={queryCost}, iteratorCost={iteratorCost}");
        Assert.InRange(filler, 0, 4095 - queryCount);

        using var exact = new V8ScriptHost(document: RangeBudgetChain(1001));
        PrepareRangeBudgetHost(exact);
        exact.ExecuteClassic("let target=document.getElementById('target');", Cancellation);
        exact.ExecuteClassicBatch([
            $"for(let n=0;n<{queryCount};n++)range.intersectsNode(target);",
            $"for(let n=0;n<{filler};n++)iterator.nextNode();"
        ], Cancellation);
        Assert.Equal(65536, UsedWork(exact));

        using var failed = new V8ScriptHost(document: RangeBudgetChain(1001));
        PrepareRangeBudgetHost(failed);
        failed.ExecuteClassic("let target=document.getElementById('target');", Cancellation);
        var native = Native(failed, 0);
        Assert.Throws<ScriptLimitException>(() => failed.ExecuteClassicBatch([
            $"for(let n=0;n<{queryCount};n++)range.intersectsNode(target);",
            $"for(let n=0;n<{filler + 1};n++)iterator.nextNode();"
        ], Cancellation));
        Assert.Equal(65536, UsedWork(failed));
        Assert.Same(NativeDocumentRoot(failed), native.StartContainer);
        Assert.Same(native.StartContainer, native.EndContainer);
        Assert.Equal(0, native.StartOffset);
        Assert.Equal(0, native.EndOffset);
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

    private static DomDocument RangeBudgetChain(int depth)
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
        root.SetAttribute("id", "target");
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
