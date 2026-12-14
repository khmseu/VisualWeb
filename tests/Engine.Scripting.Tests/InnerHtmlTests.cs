using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class InnerHtmlTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModerateInnerHtmlReplacementPreservesUnrelatedAndAffectedLiveCursors(bool affected)
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate($$"""
            (() => {
                document.body.innerHTML = '<i></i>'.repeat(128);
                const unrelated = document.createDocumentFragment();
                unrelated.appendChild(document.createComment('unrelated'));
                const root = {{(affected ? "document.body" : "unrelated")}};
                const child = root.firstChild, range = document.createRange();
                range.selectNodeContents(root);
                const iterator = document.createNodeIterator(root);
                iterator.nextNode(); iterator.nextNode();
                document.body.innerHTML = '<b></b>'.repeat(128);
                return document.body.firstChild.localName === 'b'
                    && document.body.lastChild.localName === 'b'
                    && range.startContainer === root && range.startOffset === 0
                    && range.endContainer === root && range.endOffset === {{(affected ? 0 : 1)}}
                    && iterator.referenceNode === {{(affected ? "root" : "child")}}
                    && !iterator.pointerBeforeReferenceNode;
            })()
            """, Cancellation).Boolean);
        Assert.Equal(128, document.Body!.ChildNodes.Count);
    }

    [Fact]
    public void ModerateFlatInnerHtmlWithoutObserversFitsMutationWorkBudget()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                document.body.innerHTML = '<i></i>'.repeat(128);
                document.body.innerHTML = '<b></b>'.repeat(128);
                return document.body.firstChild.localName === 'b'
                    && document.body.lastChild.localName === 'b';
            })()
            """, Cancellation).Boolean);
        Assert.Equal(128, document.Body!.ChildNodes.Count);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static DomDocument Document()
    {
        var document = new DomDocument();
        var html = document.CreateElement("html");
        document.AppendChild(html);
        html.AppendChild(document.CreateElement("head"));
        html.AppendChild(document.CreateElement("body"));
        return document;
    }

    [Fact]
    public void GetterAndSetterUseHtmlSerializationAndContextualParsing()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.True(host.Evaluate("""
            (() => {
                const body = document.body;
                body.innerHTML = '<p title="a&amp;&quot;">A &amp; B<br><script>globalThis.fragmentRan=true;if(a<b){x&y}</script></p>';
                return body.innerHTML === '<p title="a&amp;&quot;">A &amp; B<br><script>globalThis.fragmentRan=true;if(a<b){x&y}</script></p>'
                    && body.firstChild.localName === 'p' && typeof fragmentRan === 'undefined';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void SetterUsesContextAndTemplateContentAndNullConversion()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        var actual = host.Evaluate("""
            (() => {
                const table = document.createElement('table');
                table.innerHTML = '<tr><td>cell</td></tr>';
                const textarea = document.createElement('textarea');
                textarea.innerHTML = '<b>&amp;';
                const undefinedValue = document.createElement('div');
                undefinedValue.innerHTML = undefined;
                const select = document.createElement('select');
                select.innerHTML = '<option>one<option>two';
                const template = document.createElement('template');
                template.innerHTML = '<b>inert</b>';
                document.body.appendChild(table);
                document.body.appendChild(textarea);
                document.body.appendChild(select);
                document.body.appendChild(template);
                table.innerHTML = null;
                return [table.innerHTML, textarea.innerHTML, undefinedValue.innerHTML, select.innerHTML, template.innerHTML,
                    String(template.firstChild), String(template.content)].join('|');
            })()
            """, Cancellation).Text;
        Assert.Equal("|&lt;b&gt;&amp;|undefined|<option>one</option><option>two</option>|<b>inert</b>|null|undefined", actual);
        Assert.Empty(document.Body!.ChildNodes.OfType<DomElement>().First(e => e.LocalName == "table").ChildNodes);
        var templateElement = Assert.IsType<DomTemplateElement>(document.Body.Descendants().OfType<DomTemplateElement>().Single());
        Assert.Same(templateElement.Content.OwnerDocument, templateElement.Content.FirstChild!.OwnerDocument);
    }

    [Fact]
    public void ReceiverBrandPrecedesConversionAndSymbolConversionErrorsPropagate()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.True(host.Evaluate("""
            (() => {
                let converted = false;
                const value = {toString() {converted = true; return '<b>ok</b>';}};
                const descriptor = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(document.body), 'innerHTML');
                let badReceiver = false, symbol = false, preserved = false;
                try { descriptor.set.call({}, value); } catch (e) { badReceiver = e instanceof TypeError; }
                try { document.body.innerHTML = Symbol(); } catch (e) { symbol = e instanceof TypeError; }
                const marker = {};
                try { document.body.innerHTML = {toString() {throw marker;}}; } catch (e) { preserved = e === marker; }
                return badReceiver && symbol && preserved && !converted && document.body.innerHTML === '';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void UnsupportedParseAndCanceledOrLimitedReplacementLeaveOldChildren()
    {
        var document = Document();
        var frame = document.CreateElement("frameset");
        document.Body!.AppendChild(frame);
        frame.AppendChild(document.CreateTextNode("old"));
        var oldText = frame.FirstChild;
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                const frame = document.body.firstChild;
                let unsupported = false;
                try { frame.innerHTML = '<b>new</b>'; }
                catch (e) { unsupported = e instanceof TypeError && e.message.includes('not implemented'); }
                return unsupported && frame.textContent === 'old';
            })()
            """, Cancellation).Boolean);

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => host.ExecuteClassic("document.body.innerHTML='<b>new</b>'", canceled.Token));
        Assert.Same(frame, document.Body.FirstChild);
        Assert.Same(oldText, frame.FirstChild);
        Assert.Equal("old", Assert.IsType<DomText>(oldText).Data);
    }

    [Fact]
    public void InputAndAttributeLimitsFailBeforeReplacingExistingChildren()
    {
        var document = Document();
        var body = document.Body!;
        var old = document.CreateTextNode("old");
        body.AppendChild(old);
        using var host = new V8ScriptHost(document: document);
        var tooManyAttributes = "<i " + string.Join(" ", Enumerable.Range(0, 129).Select(i => $"a{i}=x")) + ">new</i>";
        host.ExecuteClassic("let failed=false;try{document.body.innerHTML="
            + System.Text.Json.JsonSerializer.Serialize(tooManyAttributes)
            + ";}catch(e){failed=e instanceof TypeError}", Cancellation);
        Assert.True(host.Evaluate("failed&&document.body.innerHTML==='old'", Cancellation).Boolean);
        Assert.Same(old, body.FirstChild);

        Assert.Throws<ScriptExecutionException>(() => host.ExecuteClassic("document.body.innerHTML='x'.repeat(65537)", Cancellation));
        Assert.Same(old, body.FirstChild);
        Assert.Equal("old", old.Data);
    }

    [Fact]
    public void OuterHtmlSerializesAndReplacesUsingParentContext()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                document.body.innerHTML = '<table><tbody><tr><td id="target">old</td></tr></tbody></table>';
                const target = document.getElementById('target');
                const row = target.parentNode;
                const serialized = target.outerHTML;
                target.outerHTML = '<td id="replacement">new</td>';
                const replacement = document.getElementById('replacement');
                return serialized === '<td id="target">old</td>'
                    && target.parentNode === null
                    && replacement.parentNode === row
                    && replacement.textContent === 'new';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void OuterHtmlUsesBodyContextForFragmentParentsAndNoOpsWhenDetached()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.Equal("converted|body-text|detached", host.Evaluate("""
            (() => {
                const fragment = document.createDocumentFragment();
                const table = document.createElement('table');
                fragment.appendChild(table);
                table.outerHTML = '<tr><td>ignored in body context</td></tr>';
                let converted = false;
                table.outerHTML = {toString() {converted = true; return '<b>detached</b>';}};
                const bodyContext = fragment.firstChild?.nodeType === 3
                    && fragment.firstChild.textContent === 'ignored in body context';
                return [converted ? 'converted' : 'not converted', bodyContext ? 'body-text' : 'wrong-context',
                    table.parentNode === null ? 'detached' : 'parented'].join('|');
            })()
            """, Cancellation).Text);
    }

    [Fact]
    public void OuterHtmlRejectsDocumentParentAndReplacesWithForeignElements()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                let documentParentRejected = false;
                try { document.documentElement.outerHTML = '<div>replacement</div>'; }
                catch (error) { documentParentRejected = error instanceof TypeError; }
                document.body.innerHTML = '<p id="target">old</p>';
                const target = document.getElementById('target');
                target.outerHTML = '<svg><circle></circle></svg>';
                const replacement = document.body.firstChild;
                return documentParentRejected
                    && document.documentElement.localName === 'html'
                    && target.parentNode === null
                    && replacement.localName === 'svg'
                    && replacement.firstChild.localName === 'circle';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertAdjacentHtmlInsertsMultipleNodesAtAllPositions()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.True(host.Evaluate("""
            (() => {
                document.body.innerHTML = '<div id="target">middle</div>';
                const target = document.getElementById('target');
                const result = target.insertAdjacentHTML('BEFOREBEGIN', '<i>1</i><b>2</b>');
                target.insertAdjacentHTML('afterbegin', '<em>3</em>');
                target.insertAdjacentHTML('beforeend', '<strong>4</strong>');
                target.insertAdjacentHTML('afterend', '<span>5</span><span>6</span>');
                return result === undefined && document.body.innerHTML ===
                    '<i>1</i><b>2</b><div id="target"><em>3</em>middle<strong>4</strong></div><span>5</span><span>6</span>';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertAdjacentHtmlUsesContextForTableFragmentAndTemplate()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document);
        Assert.True(host.Evaluate("""
            (() => {
                const row = document.createElement('tr');
                row.insertAdjacentHTML('beforeend', '<td>cell</td>');
                const fragment = document.createDocumentFragment();
                const target = document.createElement('table');
                fragment.appendChild(target);
                target.insertAdjacentHTML('beforebegin', '<tr><td>body text</td></tr>');
                const template = document.createElement('template');
                template.insertAdjacentHTML('beforeend', '<b>ordinary child</b>');
                const html = document.documentElement;
                html.insertAdjacentHTML('afterbegin', '<tr><td>html context</td></tr>');
                return row.firstChild.localName === 'td' && row.textContent === 'cell'
                    && fragment.firstChild.nodeType === 3 && fragment.firstChild.textContent === 'body text'
                    && template.firstChild.localName === 'b' && template.innerHTML === ''
                    && html.firstChild.nodeType === 3 && html.firstChild.textContent === 'html context';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertAdjacentHtmlChecksConversionOrderAndFailuresBeforeMutation()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.True(host.Evaluate("""
            (() => {
                const target = document.createElement('p');
                document.body.appendChild(target);
                const method = target.insertAdjacentHTML;
                let order = '', invalid = false, detached = false, badReceiver = false, missing = false;
                try { method.call({}, {toString() {order += 'bad'; return 'beforeend';}}, 'x'); }
                catch (e) { badReceiver = e instanceof TypeError; }
                try { method.call(target, 'beforeend'); } catch (e) { missing = e instanceof TypeError; }
                try { method.call(target, {toString() {order += 'p'; return 'wrong';}},
                    {toString() {order += 's'; return 'x';}}); } catch (e) { invalid = e instanceof SyntaxError; }
                try { document.createElement('p').insertAdjacentHTML('beforebegin', 'x'); }
                catch (e) { detached = e instanceof TypeError; }
                let documentParent = false;
                try { document.documentElement.insertAdjacentHTML('afterend', 'x'); }
                catch (e) { documentParent = e instanceof TypeError; }
                target.insertAdjacentHTML('beforeend', '<svg><circle></circle></svg>');
                return badReceiver && missing && invalid && detached && documentParent && order === 'ps'
                    && target.parentNode === document.body
                    && target.firstChild.localName === 'svg'
                    && target.firstChild.firstChild.localName === 'circle';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertAdjacentHtmlAttributeLimitLeavesDestinationUnchanged()
    {
        var document = Document();
        var target = document.CreateElement("p");
        document.Body!.AppendChild(target);
        using var host = new V8ScriptHost(document: document);
        var markup = "<i " + string.Join(" ", Enumerable.Range(0, 129).Select(i => $"a{i}=x")) + ">x</i>";
        host.ExecuteClassic("let rejected=false;try{document.body.firstChild.insertAdjacentHTML('beforeend',"
            + System.Text.Json.JsonSerializer.Serialize(markup) + ");}catch(e){rejected=e instanceof TypeError}", Cancellation);
        Assert.True(host.Evaluate("rejected", Cancellation).Boolean);
        Assert.Empty(target.ChildNodes);
    }

    [Fact]
    public void InsertAdjacentHtmlUsesParentAfterConversionAndLeavesScriptsInert()
    {
        using var host = new V8ScriptHost(document: Document());
        Assert.True(host.Evaluate("""
            (() => {
                document.body.innerHTML = '<div id="first"><p id="target"></p></div><div id="second"></div>';
                const target = document.getElementById('target');
                const second = document.getElementById('second');
                target.insertAdjacentHTML('beforebegin', {
                    toString() {second.appendChild(target); return '<script>globalThis.insertedRan = true</script><b>ok</b>';}
                });
                return second.firstChild.localName === 'script' && target.previousSibling.localName === 'b'
                    && typeof insertedRan === 'undefined';
            })()
            """, Cancellation).Boolean);
    }

    [Fact]
    public void InsertAdjacentHtmlDestinationLimitAndCancellationPreserveTree()
    {
        var document = Document();
        var target = document.CreateElement("div");
        document.Body!.AppendChild(target);
        for (var index = 0; index < 8191; index++) { target.AppendChild(document.CreateElement("i")); }
        using var host = new V8ScriptHost(document: document);
        host.ExecuteClassic("document.body.firstChild.insertAdjacentHTML('beforeend','<b></b>')", Cancellation);
        Assert.Equal(8192, target.ChildNodes.Count);
        Assert.True(host.Evaluate("""
            (() => {
                try { document.body.firstChild.insertAdjacentHTML('beforeend', '<b></b>'); }
                catch (e) { return e instanceof TypeError; }
                return false;
            })()
            """, Cancellation).Boolean);
        Assert.Equal(8192, target.ChildNodes.Count);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            host.ExecuteClassic("document.body.firstChild.insertAdjacentHTML('afterbegin','<b></b>')", canceled.Token));
        Assert.Equal(8192, target.ChildNodes.Count);
    }
}
