using VisualWeb.Engine.Dom;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class ScriptMutationObserverTests
{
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeMoveToForeignDocumentRejectsNewOrQueuedProjectedRecordOwnershipBeforePublication(bool queuedOnly)
    {
        var document = Document();
        var foreign = Document();
        var moving = document.CreateElement("moving");
        document.Body!.AppendChild(moving);
        document.Body.AppendChild(document.CreateElement("tail"));
        foreign.Body!.AppendChild(foreign.CreateElement("existing"));
        var sourceChildren = document.Body.ChildNodes.ToArray();
        var destinationChildren = foreign.Body.ChildNodes.ToArray();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic(queuedOnly
            ? """
                new MutationObserver(()=>{}).observe(document.body,{attributes:true});
                new MutationObserver(()=>{}).observe(document.body.firstChild,{attributes:true});
                """
            : "new MutationObserver(()=>{}).observe(document.body,{attributes:true,childList:true})", Cancellation);
        // Managed-only retention inspection; nothing is exposed to page code.
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var bindings = typeof(V8ScriptHost).GetField("dom", flags)!.GetValue(host)!;
        var identities = (List<DomNode>)bindings.GetType().GetField("nodes", flags)!.GetValue(bindings)!;
        var observer = ((List<DomMutationObserver>)bindings.GetType()
            .GetField("observerList", flags)!.GetValue(bindings)!).Last();
        var beforeIdentities = identities.ToArray();
        IReadOnlyList<DomMutationRecord>? beforeRecords = null;
        IReadOnlyList<DomMutationRecord>? afterRecords = null;
        Exception? moveFailure = null;
        var changed = queuedOnly ? moving : document.Body;
        var failure = Record.Exception(() => host.ExecuteTrustedNativeMutation(token =>
        {
            changed.SetAttribute("completed", "stays");
            beforeRecords = observer.SnapshotRecords();
            moveFailure = Record.Exception(() => foreign.Body.AppendChild(moving));
            afterRecords = observer.SnapshotRecords();
        }, Cancellation));
        Assert.Equal(sourceChildren, document.Body.ChildNodes);
        Assert.Equal(destinationChildren, foreign.Body.ChildNodes);
        Assert.Same(document, moving.OwnerDocument);
        Assert.Same(document.Body, moving.ParentNode);
        Assert.Equal(beforeIdentities, identities);
        Assert.Equal(beforeRecords, afterRecords);
        Assert.Single(afterRecords!);
        Assert.IsType<InvalidOperationException>(moveFailure);
        Assert.IsType<ScriptLimitException>(failure);
        Assert.Equal("stays", changed.GetAttribute("completed"));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void CaughtNativeMoveIdentityFailureReservesNoPartialPlanIdentities()
    {
        var document = Document();
        var left = document.CreateElement("left");
        var right = document.CreateElement("right");
        var moving = document.CreateElement("moving");
        left.AppendChild(moving);
        right.AppendChild(document.CreateElement("tail"));
        document.Body!.AppendChild(left);
        document.Body.AppendChild(right);
        using var host = new V8ScriptHost(TimeSpan.FromSeconds(10), document, enableMicrotasks: true);
        host.ExecuteClassic("""
            new MutationObserver(()=>{}).observe(document.body,{childList:true,subtree:true});
            for(let i=0;i<1021;i++) document.createElement('i');
            """, Cancellation);
        // Inspect managed retention only; no diagnostic or CLR identity table is exposed to pages.
        int IdentityCount()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var bindings = typeof(V8ScriptHost).GetField("dom", flags)!.GetValue(host)!;
            return ((List<DomNode>)bindings.GetType().GetField("nodes", flags)!.GetValue(bindings)!).Count;
        }
        var before = IdentityCount();
        var after = -1;
        var failure = Record.Exception(() => host.ExecuteTrustedNativeMutation(token =>
        {
            Assert.Throws<ScriptLimitException>(() => right.AppendChild(moving));
            after = IdentityCount();
        }, Cancellation));
        Assert.Same(left, moving.ParentNode);
        Assert.Single(left.ChildNodes);
        Assert.Single(right.ChildNodes);
        Assert.Equal(before, after);
        Assert.IsType<ScriptLimitException>(failure);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("document.createElement('valid')", Cancellation));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NestedNativeActionHonorsDistinctCallerCancellationBeforeWrites(bool observe, bool write)
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true,
            enableEvents: true, enableDocumentLifecycle: true);
        using var caller = new CancellationTokenSource();
        var failure = Record.Exception(() => host.ExecuteInitialDocumentParserBatch((execute, module, outer) =>
        {
            if (observe) { execute("new MutationObserver(()=>{}).observe(document.body,{attributes:true})"); }
            host.ExecuteTrustedNativeMutation(token =>
            {
                caller.Cancel();
                if (write) { document.Body!.SetAttribute("canceled", "must-not-publish"); }
            }, caller.Token);
        }, Cancellation));
        Assert.Null(document.Body!.GetAttribute("canceled"));
        Assert.IsType<ScriptLimitException>(failure);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CaughtNativeTextOrRetentionOrWorkQuotaStillFailsTaskAndBlocksLaterWrites(int quota)
    {
        var document = Document();
        var large = document.CreateElement("large");
        if (quota == 2)
        {
            for (var i = 0; i < 9_000; i++) { large.SetAttribute("a" + i, ""); }
        }
        using var host = new V8ScriptHost(TimeSpan.FromSeconds(10), document, enableMicrotasks: true);
        host.ExecuteClassic("new MutationObserver(()=>{}).observe(document.body,{attributes:true})", Cancellation);
        Exception? later = null;
        var failure = Record.Exception(() => host.ExecuteTrustedNativeMutation(token =>
        {
            document.Body!.SetAttribute("completed", "stays");
            if (quota == 1)
            {
                Assert.Throws<DomMutationObserverLimitException>(() =>
                {
                    for (var i = 0; i < 256; i++) { document.Body.SetAttribute("limited", "value"); }
                });
            }
            else if (quota == 0)
            {
                Assert.Throws<ScriptLimitException>(() =>
                    document.Body.SetAttribute("limited", new string('x', 65_537)));
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => document.Body.AppendChild(large));
            }
            later = Record.Exception(() => document.Body.SetAttribute("after", "blocked"));
        }, Cancellation));
        Assert.IsType<ScriptLimitException>(failure);
        Assert.NotNull(later);
        Assert.Equal("stays", document.Body!.GetAttribute("completed"));
        Assert.Null(document.Body.GetAttribute("after"));
        Assert.Empty(document.Body.ChildNodes);
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void DistinctNativeCallerCancellationInterruptsNotificationWithinOriginalParserDeadline()
    {
        var document = Document();
        using var host = new V8ScriptHost(TimeSpan.FromSeconds(10), document, enableMicrotasks: true,
            enableEvents: true, enableDocumentLifecycle: true);
        using var caller = new CancellationTokenSource();
        var started = 0L;
        Assert.Throws<ScriptLimitException>(() => host.ExecuteInitialDocumentParserBatch((execute, module, outer) =>
        {
            execute("new MutationObserver(()=>{while(true){}}).observe(document.body,{attributes:true})");
            host.ExecuteTrustedNativeMutation(token =>
            {
                started = System.Diagnostics.Stopwatch.GetTimestamp();
                caller.CancelAfter(TimeSpan.FromMilliseconds(150));
                document.Body!.SetAttribute("completed", "stays");
            }, caller.Token);
        }, Cancellation));
        Assert.True(caller.IsCancellationRequested);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(3));
        Assert.Equal("stays", document.Body!.GetAttribute("completed"));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void TrustedNativeActionCompletesBeforeNotificationsAndLeavesUnscopedWritesCompatible()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic("""
            let order=[], o=new MutationObserver(rs=>{
                order.push(rs.length+':'+document.body.getAttribute('last'));
                Promise.resolve().then(()=>order.push('promise'));
            });
            o.observe(document.body,{attributes:true});
            """, Cancellation);
        host.ExecuteTrustedNativeMutation(token =>
        {
            document.Body!.SetAttribute("first", "yes");
            document.Body.SetAttribute("last", "done");
        }, Cancellation);
        Assert.Equal("2:done,promise", host.Evaluate("order.join(',')", Cancellation).Text);
        // Low-level library compatibility: records accumulate without implicit JS entry.
        document.Body!.SetAttribute("direct", "yes");
        Assert.Equal(1, host.Evaluate("o.takeRecords().length", Cancellation).Number);
    }

    [Fact]
    public void NativeActionAndNotificationShareDomAndTextBudgetsAndRejectReentry()
    {
        var document = Document();
        using var host = new V8ScriptHost(TimeSpan.FromSeconds(10), document, enableMicrotasks: true);
        // 4,095 cached-target reads fit alone, but not with the action and notification snapshot.
        host.ExecuteClassic("""
            const body=document.body;
            new MutationObserver(()=>{for(let i=0;i<4095;i++) body.getAttribute('x');})
                .observe(body,{attributes:true});
            """, Cancellation);
        Assert.Throws<ScriptExecutionException>(() => host.ExecuteTrustedNativeMutation(token =>
            document.Body!.SetAttribute("x", "written"), Cancellation));
        Assert.Equal("written", document.Body!.GetAttribute("x"));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));

        var textDocument = Document();
        using var textHost = new V8ScriptHost(TimeSpan.FromSeconds(10), textDocument, enableMicrotasks: true);
        textHost.ExecuteClassic("""
            const target=document.body;
            new MutationObserver(()=>{for(let i=0;i<3;i++) target.getAttribute('x');})
                .observe(target,{attributes:true});
            """, Cancellation);
        Assert.Throws<ScriptExecutionException>(() => textHost.ExecuteTrustedNativeMutation(token =>
            textDocument.Body!.SetAttribute("x", new string('x', 65536)), Cancellation));
        Assert.Equal(65536, textDocument.Body!.GetAttribute("x")!.Length);

        using var other = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        Assert.Throws<InvalidOperationException>(() => other.ExecuteTrustedNativeMutation(token =>
            other.ExecuteClassic("1", token), Cancellation));
    }

    [Fact]
    public void ParserNativeWritesPreflightExhaustedTaskCapacityWithoutReset()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true,
            enableEvents: true, enableDocumentLifecycle: true);
        Assert.Throws<DomMutationObserverLimitException>(() => host.ExecuteInitialDocumentParserBatch((execute, token) =>
        {
            execute("""
                new MutationObserver(()=>{}).observe(document.body,{childList:true,attributes:true,attributeFilter:['observed']});
                let n=0; function again(){if(++n<4096) queueMicrotask(again)} queueMicrotask(again);
                """);
            host.ExecuteTrustedNativeMutation(cancellation =>
            {
                document.Body!.RemoveAttribute("absent");
                document.Body.SetAttribute("unobserved", "allowed");
                document.Body.AppendChild(document.CreateElement("p"));
            }, token);
        }, Cancellation));
        Assert.Empty(document.Body!.ChildNodes);
        Assert.Equal("allowed", document.Body.GetAttribute("unobserved"));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void NativeTextAndCancellationLimitsFailBeforeAttributePublication()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic("new MutationObserver(()=>{}).observe(document.body,{attributes:true})", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteTrustedNativeMutation(token =>
            document.Body!.SetAttribute("too-large", new string('x', 65537)), Cancellation));
        Assert.Null(document.Body!.GetAttribute("too-large"));

        var insertionDocument = Document();
        var nested = insertionDocument.CreateElement("p");
        nested.AppendChild(insertionDocument.CreateComment(new string('x', 65537)));
        using var insertionHost = new V8ScriptHost(document: insertionDocument, enableMicrotasks: true);
        insertionHost.ExecuteClassic("new MutationObserver(()=>{}).observe(document.body,{childList:true})", Cancellation);
        Assert.Throws<ScriptLimitException>(() => insertionHost.ExecuteTrustedNativeMutation(token =>
            insertionDocument.Body!.AppendChild(nested), Cancellation));
        Assert.Empty(insertionDocument.Body!.ChildNodes);
        Assert.Null(nested.ParentNode);

        var otherDocument = Document();
        using var other = new V8ScriptHost(document: otherDocument, enableMicrotasks: true);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Assert.Throws<OperationCanceledException>(() => other.ExecuteTrustedNativeMutation(token =>
        {
            canceled.Cancel();
            otherDocument.Body!.SetAttribute("canceled", "no");
        }, canceled.Token));
        Assert.Null(otherDocument.Body!.GetAttribute("canceled"));
    }

    [Fact]
    public void NativeObserverIdentityQuotaFailsBeforeMatchingTreeWrite()
    {
        var document = Document();
        using var host = new V8ScriptHost(TimeSpan.FromSeconds(10), document, enableMicrotasks: true);
        host.ExecuteClassic("""
            const body=document.body;
            new MutationObserver(()=>{}).observe(body,{childList:true});
            for(let i=0;i<1023;i++) document.createElement('i');
            """, Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteTrustedNativeMutation(token =>
            document.Body!.AppendChild(document.CreateElement("p")), Cancellation));
        Assert.Empty(document.Body!.ChildNodes);
    }

    [Fact]
    public void NativeDeadlineExpiresBeforeMatchingWriteAndInvalidatesHost()
    {
        var document = Document();
        using var host = new V8ScriptHost(TimeSpan.FromMilliseconds(500), document, enableMicrotasks: true);
        host.ExecuteClassic("new MutationObserver(()=>{}).observe(document.body,{attributes:true})", Cancellation);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteTrustedNativeMutation(token =>
        {
            Assert.True(token.WaitHandle.WaitOne(TimeSpan.FromSeconds(2)));
            document.Body!.SetAttribute("expired", "no");
        }, Cancellation));
        Assert.Null(document.Body!.GetAttribute("expired"));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void NativeRemovedSubtreeAfterTakeRecordsStillNotifiesAndThenClearsTransients()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic("""
            let child=document.createElement('p'), count=0;
            document.body.appendChild(child);
            let o=new MutationObserver(()=>++count);
            o.observe(document.body,{childList:true,subtree:true,attributes:true});
            """, Cancellation);
        var child = (DomElement)document.Body!.ChildNodes[0];
        document.Body.RemoveChild(child);
        Assert.Equal(1, host.Evaluate("o.takeRecords().length", Cancellation).Number);
        host.ExecuteTrustedNativeMutation(token => child.SetAttribute("detached", "yes"), Cancellation);
        Assert.Equal(1, host.Evaluate("count", Cancellation).Number);
        host.ExecuteTrustedNativeMutation(token => child.SetAttribute("later", "no"), Cancellation);
        Assert.Equal(1, host.Evaluate("count", Cancellation).Number);
    }

    [Fact]
    public void TrustedNativeRemovalIncludesDetachedEditsThenClearsTransients()
    {
        var document = Document();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic("""
            let child=document.createElement('p'), seen='';
            document.body.appendChild(child);
            let o=new MutationObserver(rs=>seen=rs.map(r=>r.type).join(','));
            o.observe(document.body,{childList:true,subtree:true,attributes:true});
            """, Cancellation);
        var child = document.Body!.ChildNodes[0];
        host.ExecuteTrustedNativeMutation(token =>
        {
            document.Body.RemoveChild(child);
            ((DomElement)child).SetAttribute("detached", "yes");
        }, Cancellation);
        Assert.Equal("childList,attributes", host.Evaluate("seen", Cancellation).Text);
        host.ExecuteTrustedNativeMutation(token => ((DomElement)child).SetAttribute("later", "no"), Cancellation);
        Assert.Equal(0, host.Evaluate("o.takeRecords().length", Cancellation).Number);
    }

    [Fact]
    public void ApiRequiresDocumentAndMicrotasks()
    {
        using var plain = new V8ScriptHost(enableMicrotasks: true);
        using var documentOnly = new V8ScriptHost(document: Document());
        using var enabled = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        Assert.Equal("undefined", plain.Evaluate("typeof MutationObserver", Cancellation).Text);
        Assert.Equal("undefined", documentOnly.Evaluate("typeof MutationObserver", Cancellation).Text);
        Assert.Equal("function", enabled.Evaluate("typeof MutationObserver", Cancellation).Text);
    }

    [Fact]
    public void ObserverDeliveryUsesPromiseFifoAndNativeRecordIdentity()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let order = [], child = document.createElement('span'), records;
            let observer = new MutationObserver(function(rs, self) {
                order.push('observer');
                records = rs;
                if (this !== observer || self !== observer) throw Error('receiver');
            });
            observer.observe(document.body, {childList:true});
            Promise.resolve().then(() => order.push('before'));
            document.body.appendChild(child);
            queueMicrotask(() => order.push('after'));
            """, Cancellation);
        Assert.Equal("before,observer,after", host.Evaluate("order.join(',')", Cancellation).Text);
        Assert.True(host.Evaluate("""
            records.length === 1 && records[0].type === 'childList' &&
            records[0].target === document.body && records[0].addedNodes[0] === child &&
            records[0].removedNodes.length === 0 && records[0].attributeName === null &&
            records[0].oldValue === null
            """, Cancellation).Boolean);
    }

    [Fact]
    public void PendingObserversDeliverInCreationOrderAndDrainAtEachTurn()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let order=[], first=new MutationObserver(() => {
                order.push('first');
                document.body.setAttribute('later','yes');
            }), second=new MutationObserver(records => order.push('second:'+records.length));
            first.observe(document.body,{attributes:true,attributeFilter:['first']});
            second.observe(document.body,{attributes:true});
            document.body.setAttribute('second','yes');
            document.body.setAttribute('first','yes');
            """, Cancellation);
        Assert.Equal("first,second:3", host.Evaluate("order.join(',')", Cancellation).Text);
    }

    [Fact]
    public void OptionsRecordsAndTakeRecordsAreBrandedAndCopied()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let calls = 0, o = new MutationObserver(() => ++calls);
            let names = ['title'];
            o.observe(document.body, {attributeOldValue:true, attributeFilter:names});
            names[0] = 'other';
            document.body.setAttribute('title', 'one');
            document.body.setAttribute('title', 'two');
            let rs = o.takeRecords(), r = rs[1];
            let passed = rs.length === 2 && r.type === 'attributes' &&
                r.target === document.body && r.attributeName === 'title' &&
                r.attributeNamespace === null && r.oldValue === 'one' &&
                r.addedNodes.length === 0 && r.removedNodes.length === 0 &&
                o.takeRecords() !== rs;
            try { MutationObserver.prototype.takeRecords.call({}); passed = false; }
            catch (e) { passed &&= e instanceof TypeError; }
            try { o.observe(document.body, {attributes:false, attributeOldValue:true}); passed = false; }
            catch (e) { passed &&= e instanceof TypeError; }
            """, Cancellation);
        Assert.True(host.Evaluate("passed && calls === 0", Cancellation).Boolean);
    }

    [Fact]
    public void CallbackMutationSchedulesLaterCycleAndDisconnectKeepsPendingJob()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let order = [], n = 0;
            let a = new MutationObserver(() => {
                order.push('observer' + ++n);
                if (n === 1) document.body.setAttribute('again', 'yes');
            });
            let b = new MutationObserver(() => order.push('disconnected'));
            a.observe(document.body, {attributes:true});
            b.observe(document.body, {attributes:true});
            document.body.setAttribute('first', 'yes');
            b.disconnect();
            Promise.resolve().then(() => order.push('promise'));
            """, Cancellation);
        Assert.Equal("observer1,promise,observer2", host.Evaluate("order.join(',')", Cancellation).Text);
    }

    [Fact]
    public void DictionaryConversionOrderAndRecordGettersAreBranded()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let seen = [], opts = {};
            for (const name of ['attributeFilter','attributeOldValue','attributes','characterData',
                'characterDataOldValue','childList','subtree']) {
                Object.defineProperty(opts, name, {get() {
                    seen.push(name);
                    return name === 'childList' ? true : undefined;
                }});
            }
            let o = new MutationObserver(() => {});
            o.observe(document.body, opts);
            document.body.appendChild(document.createComment('x'));
            let record = o.takeRecords()[0], branded = false;
            try { Object.getOwnPropertyDescriptor(MutationRecord.prototype, 'type').get.call({}); }
            catch (e) { branded = e instanceof TypeError; }
            """, Cancellation);
        Assert.Equal("attributeFilter,attributeOldValue,attributes,characterData,characterDataOldValue,childList,subtree",
            host.Evaluate("seen.join(',')", Cancellation).Text);
        Assert.True(host.Evaluate("branded && record instanceof MutationRecord", Cancellation).Boolean);
    }

    [Fact]
    public void FullPendingQueueOnlyRejectsMatchingMutationBeforeWrite()
    {
        var document = Document();
        var body = document.DocumentElement!.ChildNodes.OfType<DomElement>().Last();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            let o = new MutationObserver(() => {});
            o.observe(document.body, {attributes:true, attributeFilter:['selected']});
            for (let i=0; i<1024; ++i) queueMicrotask(() => {});
            document.body.setAttribute('other', 'allowed');
            document.body.removeAttribute('missing');
            if (document.body.getAttribute('other') !== 'allowed' || o.takeRecords().length !== 0)
                throw Error('unobserved operation failed');
            try { document.body.setAttribute('selected', 'rejected'); } catch {}
            """, Cancellation));
        Assert.Equal("allowed", body.GetAttribute("other"));
        Assert.Null(body.GetAttribute("selected"));
    }

    [Fact]
    public void ObserverLifetimeLimitIsExactAndCaughtFailureLatches()
    {
        using var exact = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        exact.ExecuteClassic("for(let i=0;i<64;i++){ let o=new MutationObserver(()=>{}); o.disconnect(); }", Cancellation);
        using var over = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        Assert.Throws<ScriptLimitException>(() => over.ExecuteClassic("""
            for(let i=0;i<64;i++){ let o=new MutationObserver(()=>{}); o.disconnect(); }
            try { new MutationObserver(()=>{}); } catch {}
            """, Cancellation));
    }

    [Fact]
    public void AggregateObserverStorageFailureIsAtomic()
    {
        var document = Document();
        var body = document.DocumentElement!.ChildNodes.OfType<DomElement>().Last();
        body.SetAttribute("id", new string('x', 1022));
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        Assert.Throws<ScriptLimitException>(() => host.ExecuteClassic("""
            for(let i=0;i<64;i++)
                new MutationObserver(()=>{}).observe(document.body, {attributes:true,attributeOldValue:true});
            try { document.body.setAttribute('id', 'new'); } catch {}
            """, Cancellation));
        Assert.Equal(new string('x', 1022), body.GetAttribute("id"));
    }

    [Fact]
    public void AggregateObserverStorageAcceptsExactLimit()
    {
        var document = Document();
        var body = document.DocumentElement!.ChildNodes.OfType<DomElement>().Last();
        body.SetAttribute("id", new string('x', 1021));
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true);
        host.ExecuteClassic("""
            let count = 0;
            for(let i=0;i<64;i++)
                new MutationObserver(rs => count += rs.length)
                    .observe(document.body, {attributes:true,attributeOldValue:true});
            document.body.setAttribute('id', 'new');
            """, Cancellation);
        Assert.Equal("new", body.GetAttribute("id"));
        Assert.Equal(64d, host.Evaluate("count", Cancellation).Number);
    }

    [Fact]
    public void RecordStringsPreserveUnpairedUtf16CodeUnits()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let t = document.createTextNode('\ud800'), o = new MutationObserver(()=>{});
            o.observe(t, {characterDataOldValue:true});
            t.data = 'new';
            let old = o.takeRecords()[0].oldValue;
            """, Cancellation);
        Assert.True(host.Evaluate("old.length === 1 && old.charCodeAt(0) === 0xd800", Cancellation).Boolean);
    }

    [Fact]
    public void TakeRecordsPreservesTransientObservationUntilNotification()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let child = document.createElement('span'), delivered = [];
            document.body.appendChild(child);
            let o = new MutationObserver(rs => delivered.push(...rs));
            o.observe(document.body, {subtree:true, childList:true, attributes:true});
            child.remove();
            let removed = o.takeRecords();
            child.setAttribute('seen', 'yes');
            """, Cancellation);
        Assert.True(host.Evaluate("""
            removed.length === 1 && removed[0].removedNodes[0] === child &&
            delivered.length === 1 && delivered[0].target === child &&
            delivered[0].attributeName === 'seen'
            """, Cancellation).Boolean);
        host.ExecuteClassic("child.setAttribute('not-seen','yes');", Cancellation);
        Assert.Equal(1d, host.Evaluate("delivered.length", Cancellation).Number);
    }

    [Fact]
    public void ObserverIgnoresPublicMicrotaskAndPromiseTampering()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let delivered = 0, o = new MutationObserver(rs => delivered += rs.length);
            o.observe(document.body, {attributes:true});
            globalThis.queueMicrotask = () => { throw Error('tampered'); };
            Promise.prototype.then = () => { throw Error('tampered'); };
            globalThis.JSON.parse = () => { throw Error('tampered'); };
            document.body.setAttribute('x', 'y');
            """, Cancellation);
        Assert.Equal(1d, host.Evaluate("delivered", Cancellation).Number);
    }

    [Fact]
    public void CallbackErrorInvalidatesTask()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        Assert.Throws<ScriptExecutionException>(() => host.ExecuteClassic("""
            new MutationObserver(() => { throw Error('callback'); })
                .observe(document.body, {attributes:true});
            document.body.setAttribute('x', 'y');
            """, Cancellation));
        Assert.Throws<InvalidOperationException>(() => host.Evaluate("1", Cancellation));
    }

    [Fact]
    public void SnapshotDescriptorsIgnorePrototypePollutionAndArraySetters()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let body = document.body, child = document.createElement('span');
            let o = new MutationObserver(() => {});
            o.observe(body, {childList:true, attributes:true});
            body.appendChild(child);
            body.setAttribute('id', 'saved');
            let intercepted = 0, descriptor = Object.create(null);
            descriptor.set = () => { ++intercepted; };
            descriptor.configurable = true;
            Object.defineProperty(Array.prototype, '0', descriptor);
            Object.prototype.get = function() {};
            Object.prototype.set = function() {};
            Object.prototype.value = 'polluted';
            let snapshot, failure;
            try { snapshot = o.takeRecords(); } catch(e) { failure = e; }
            delete Object.prototype.get; delete Object.prototype.set; delete Object.prototype.value;
            delete Array.prototype[0];
            let saved = !failure && intercepted === 0 && snapshot.length === 2 &&
                snapshot[0].target === body && snapshot[0].addedNodes[0] === child &&
                snapshot[1].attributeName === 'id' && o.takeRecords().length === 0;
            """, Cancellation);
        Assert.True(host.Evaluate("saved", Cancellation).Boolean);
    }

    [Fact]
    public void FilterSequenceRejectsPrimitivesBeforeIteratorLookupButAcceptsBoxedString()
    {
        using var host = new V8ScriptHost(document: Document(), enableMicrotasks: true);
        host.ExecuteClassic("""
            let o = new MutationObserver(() => {}), reads = 0, later = 0, rejected = false;
            let iterator = Object.getOwnPropertyDescriptor(String.prototype, Symbol.iterator);
            Object.defineProperty(String.prototype, Symbol.iterator, {configurable:true, get() {
                ++reads; return iterator.value;
            }});
            try { o.observe(document.body, {
                attributeFilter:'ab', get attributeOldValue() { ++later; return true; }
            }); } catch(e) { rejected = e instanceof TypeError; }
            let primitiveRejected = rejected && reads === 0 && later === 0;
            o.observe(document.body, {attributeFilter:new String('ab')});
            Object.defineProperty(String.prototype, Symbol.iterator, iterator);
            document.body.setAttribute('a','one');
            let records = o.takeRecords();
            let accepted = records.length === 1 && records[0].attributeName === 'a';
            """, Cancellation);
        Assert.True(host.Evaluate("primitiveRejected && accepted", Cancellation).Boolean);
    }

    [Fact]
    public void NativeQueuedNodeSnapshotWrapsSafelyWithoutAutomaticNotification()
    {
        var document = Document();
        var body = document.DocumentElement!.ChildNodes.OfType<DomElement>().Last();
        using var host = new V8ScriptHost(document: document, enableMicrotasks: true, enableEvents: true);
        host.ExecuteClassic("""
            let deliveries = 0, o = new MutationObserver(() => ++deliveries);
            o.observe(document.body, {childList:true});
            """, Cancellation);
        body.AppendChild(document.CreateElement("span"));
        host.ExecuteClassic("""
            Object.prototype.get = function() {};
            Object.prototype.set = function() {};
            let records, failure;
            try { records = o.takeRecords(); } catch(e) { failure = e; }
            delete Object.prototype.get; delete Object.prototype.set;
            let safe = !failure && deliveries === 0 && records.length === 1 &&
                records[0].addedNodes[0] === document.body.firstChild &&
                records[0].addedNodes[0].localName === 'span';
            """, Cancellation);
        Assert.True(host.Evaluate("safe", Cancellation).Boolean);
    }
}
