using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.ClearScript;
using Microsoft.ClearScript.JavaScript;
using Microsoft.ClearScript.V8;
using VisualWeb.Core.Url;
using VisualWeb.Engine.Dom;

namespace VisualWeb.Engine.Scripting;

/// <summary>One thread's private V8 context with optional bounded DOM and page-global facades.</summary>
/// <remarks>References: clearscript-v8; <see href="https://github.com/microsoft/ClearScript">ClearScript</see>.
/// Spec: ecmascript; <see href="https://tc39.es/ecma262/#sec-ecmascript-language-scripts-and-modules">scripts</see>.
/// Deadlines and heap monitoring supplement, not replace, renderer OS resource limits.</remarks>
public sealed class V8ScriptHost : IDisposable
{
    private long executionStarted;
    public const int MaxSourceCharacters = 64 * 1024;
    public const int MaxResultCharacters = 16 * 1024;
    public const int MaxBatchScripts = 64;
    public const int MaxBatchSourceCharacters = 256 * 1024;
    public const int MaxPendingMicrotasks = 1024;
    public const int MaxMicrotasksPerExecution = 4096;
    public const int MaxEventListeners = 1024;
    public const int MaxEventInvocationsPerExecution = 4096;
    public const int MaxNestedEventDispatches = 32;
    public const ulong MaxArrayBufferBytes = 16 * 1024 * 1024;
    public const ulong MonitoredHeapBytes = 32 * 1024 * 1024;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly V8ScriptEngine engine;
    private readonly ScriptObject evaluate;
    private readonly TimeSpan timeout;
    private readonly UrlBindings urls;
    private readonly DomBindings? dom;
    private readonly ScriptObject? microtasks;
    private readonly ScriptObject? events;
    private readonly ScriptObject? moduleCompletion;
    private readonly ScriptObject? wrapNode;
    private readonly ScriptObject? traversalFilterInvoker;
    private readonly ScriptObject? nativeMutation;
    private readonly ScriptObject? formStateHydrator;
    private readonly ScriptObject? formStateResetter;
    private readonly ScriptObject? formStateReader;
    private CancellationToken taskCancellation;
    private bool taskActive;
    private bool nativeActionActive;
    private readonly bool documentLifecycle;
    private const string PageWindowBootstrap = """
        (() => {
            const global = globalThis;
            Object.defineProperty(global, 'window', {value:global, writable:true, configurable:true});
            Object.defineProperty(global, 'webkitURL', {value:global.URL, writable:true, configurable:true});
        })()
        """;
    private bool initialDocumentExecuted;
    private bool poisoned;
    private bool disposed;

    /// <summary>Creates a bounded V8 host with optional document and page globals.</summary>
    /// <param name="documentUrl">The associated loaded-page URL exposed by the read-only Document URL attributes.</param>
    /// <param name="documentBaseUrlProvider">The live document base URL resolver used by Node.baseURI and hyperlink URL properties.</param>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#dom-document-url">Document.URL</see> and
    /// <see href="https://dom.spec.whatwg.org/#dom-document-documenturi">Document.documentURI</see>.
    /// <see href="https://dom.spec.whatwg.org/#dom-node-baseuri">Node.baseURI</see> and the HTML document base URL
    /// algorithm (<see href="https://html.spec.whatwg.org/multipage/urls-and-fetching.html#document-base-urls">document base URLs</see>).
    /// Local spec IDs: dom, html.</remarks>
    public V8ScriptHost(TimeSpan? timeout = null, DomDocument? document = null, bool enableMicrotasks = false,
        bool enableEvents = false, bool enableDocumentLifecycle = false, bool enableWindow = false,
        BrowserUrl? documentUrl = null,
        Func<CancellationToken, Action<string>, BrowserUrl?>? documentBaseUrlProvider = null,
        BrowserUrl? documentFallbackBaseUrl = null)
    {
        if (enableDocumentLifecycle && (document is null || !enableEvents || !enableMicrotasks))
        { throw new ArgumentException("Document lifecycle requires a bound document, events and microtasks."); }
        if (enableWindow && document is null)
        { throw new ArgumentException("Window globals require a bound document."); }
        if (documentUrl is not null && document is null)
        { throw new ArgumentException("A document URL requires a bound document.", nameof(documentUrl)); }
        if (documentBaseUrlProvider is not null && (document is null || documentUrl is null))
        { throw new ArgumentException("A document base URL provider requires a bound document URL.", nameof(documentBaseUrlProvider)); }
        documentLifecycle = enableDocumentLifecycle;
        urls = new UrlBindings();
        this.timeout = timeout ?? TimeSpan.FromSeconds(2);
        if (this.timeout <= TimeSpan.Zero || this.timeout > TimeSpan.FromSeconds(30)) { throw new ArgumentOutOfRangeException(nameof(timeout)); }
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsWindows())
            || RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
        {
            throw new PlatformNotSupportedException("The V8 host requires Linux or Windows x64/arm64 native assets.");
        }
        engine = new V8ScriptEngine("VisualWeb", new V8RuntimeConstraints
        {
            MaxNewSpaceSize = 16,
            MaxOldSpaceSize = 128,
            HeapExpansionMultiplier = 1,
            MaxArrayBufferAllocation = MaxArrayBufferBytes
        }, V8ScriptEngineFlags.DisableGlobalMembers);
        try
        {
            engine.AllowReflection = false;
            engine.DocumentSettings.AccessFlags = DocumentAccessFlags.None;
            engine.MaxRuntimeHeapSize = new UIntPtr(MonitoredHeapBytes);
            engine.RuntimeHeapSizeSampleInterval = TimeSpan.FromMilliseconds(10);
            engine.RuntimeHeapSizeViolationPolicy = V8RuntimeViolationPolicy.Interrupt;
            engine.MaxRuntimeStackUsage = new UIntPtr(128 * 1024);
            engine.EnableRuntimeInterruptPropagation = true;
            engine.Execute("delete globalThis.SharedArrayBuffer; delete globalThis.Atomics; delete globalThis.WebAssembly;");
            engine.AddHostObject("__visualwebUrl", new Func<string, int, string, string>(urls.Invoke));
            engine.Execute(UrlBindings.Bootstrap);
            if (enableWindow) { engine.Execute(PageWindowBootstrap); }
            // Capture pristine intrinsics before scripts can replace global functions.
            evaluate = (ScriptObject)engine.Evaluate("""
                (() => {
                    const run = eval, text = String, same = Object.is;
                    return source => {
                        const value = run(source);
                        if (value === null) return 'null:';
                        const type = typeof value;
                        if (type === 'undefined') return 'undefined:';
                        if (type === 'boolean') return value ? 'boolean:true' : 'boolean:false';
                        if (type === 'number') return 'number:' + (same(value, -0) ? '-0' : text(value));
                        if (type === 'string' || type === 'bigint') {
                            const result = text(value);
                            return result.length > 16384 ? 'limit:' : type + ':' + result;
                        }
                        return 'unsupported:';
                    };
                })()
                """);
            if (enableEvents) { events = (ScriptObject)engine.Evaluate(EventBindings.Bootstrap); }
            if (enableMicrotasks) { microtasks = (ScriptObject)engine.Evaluate(MicrotaskBindings.Bootstrap); }
            if (document is not null)
            {
                dom = new(document, documentUrl, documentBaseUrlProvider,
                    documentFallbackBaseUrl ?? documentUrl, enableMicrotasks);
                engine.AddHostObject("__visualwebDom", new Func<string, int, int, int, string, string, int, string>(dom.InvokeScript));
                using var installDom = (ScriptObject)engine.Evaluate(DomBindings.Bootstrap);
                using var installClasses = (ScriptObject)engine.Evaluate(ClassTokenBindings.Bootstrap);
                wrapNode = installDom.InvokeAsFunction(events, documentLifecycle, installClasses, documentUrl?.Href,
                    documentBaseUrlProvider is not null, microtasks) as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private wrapper lookup.");
                traversalFilterInvoker = wrapNode.GetProperty("invokeTraversalFilter") as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private traversal filter callback.");
                nativeMutation = wrapNode.GetProperty("nativeMutation") as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private native mutation controller.");
                formStateHydrator = wrapNode.GetProperty("hydrateFormControlState") as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private form-state hydrator.");
                formStateResetter = wrapNode.GetProperty("resetFormControlValues") as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private form-state resetter.");
                formStateReader = wrapNode.GetProperty("readFormControlDeltas") as ScriptObject
                    ?? throw new InvalidOperationException("DOM bootstrap did not return its private form-state reader.");
                dom.SetTraversalFilterInvoker((filterKey, nodeIdentity) =>
                {
                    var result = traversalFilterInvoker.InvokeAsFunction(filterKey, nodeIdentity);
                    return result is int code
                        ? code
                        : throw new InvalidOperationException("Private traversal filter returned a non-primitive result.");
                });
            }
            if (enableDocumentLifecycle) { moduleCompletion = (ScriptObject)engine.Evaluate(ModuleEvaluationBindings.Bootstrap); }
        }
        catch { moduleCompletion?.Dispose(); formStateReader?.Dispose(); formStateResetter?.Dispose(); formStateHydrator?.Dispose(); nativeMutation?.Dispose(); traversalFilterInvoker?.Dispose(); wrapNode?.Dispose(); urls.Dispose(); dom?.Dispose(); engine.Dispose(); throw; }
    }

    /// <summary>Run a trusted managed DOM action, publishing observer notifications only after it returns.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#mutation-observers"/>.
    /// This host-only operation is never exposed to pages. It shares an active parser task's deadline and
    /// budgets, or starts one finite task. Observed nodes must belong to the bound document.
    /// Distinct caller cancellation is linked through the action and notification checkpoint.
    /// Native quota failures invalidate the task even when caught by the action.
    /// The action must not enter JavaScript; direct DOM library writes
    /// outside this API retain their unscoped compatibility behavior. Native side effects are not rolled back.</remarks>
    public void ExecuteTrustedNativeMutation(Action<CancellationToken> action, CancellationToken cancellationToken = default)
        => ExecuteTrustedNativeMutation(action, cancellationToken, checkpoint: true);

    private void ExecuteTrustedNativeMutation(Action<CancellationToken> action, CancellationToken cancellationToken,
        bool checkpoint)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(action);
        if (dom is null) { throw new InvalidOperationException("Native mutation requires a bound document."); }
        if (!checkpoint && !taskActive)
        { throw new InvalidOperationException("Deferred native mutation checkpoints require an active host task."); }
        void Mutate(CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, cancellationToken);
            var previous = dom.SetNativeCancellation(linked.Token);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                CheckExecutionDeadline();
                if (!dom.HasMutationObservers)
                {
                    // Native-only work needs no scheduler entry/reservation.
                    try { nativeActionActive = true; dom.MutateNative(action, false); }
                    finally { nativeActionActive = false; }
                    linked.Token.ThrowIfCancellationRequested();
                    CheckExecutionDeadline();
                    return;
                }
                var available = nativeMutation!.InvokeAsFunction("begin");
                string dirty;
                try
                {
                    nativeActionActive = true;
                    dirty = dom.MutateNative(action, available is int code && code == 1);
                    linked.Token.ThrowIfCancellationRequested();
                }
                catch
                {
                    nativeMutation.InvokeAsFunction("cancel");
                    throw;
                }
                finally { nativeActionActive = false; }
                // Native scopes have returned. Both tokens also govern the notification checkpoint.
                using var interrupt = linked.Token.Register(engine.Interrupt);
                nativeMutation.InvokeAsFunction("commit", dirty);
                linked.Token.ThrowIfCancellationRequested();
                if (checkpoint)
                {
                    CheckEvents("checkpoint");
                    CheckMicrotasks("checkpoint");
                }
                linked.Token.ThrowIfCancellationRequested();
                CheckExecutionDeadline();
            }
            finally { dom.SetNativeCancellation(previous); }
        }
        try
        {
            if (taskActive) { Mutate(taskCancellation); }
            else { Run(token => { Mutate(token); return 0; }, cancellationToken); }
        }
        catch (Exception exception)
        {
            dom.FailNative(exception);
            poisoned = true;
            if (cancellationToken.IsCancellationRequested)
            { throw new OperationCanceledException("Native mutation canceled; isolate invalidated.", exception, cancellationToken); }
            throw;
        }
    }

    /// <summary>Dispatch bounded trusted beforematch events and remove still-present until-found states.</summary>
    /// <remarks>Specs: html, dom;
    /// <see href="https://html.spec.whatwg.org/multipage/interaction.html#ancestor-revealing">ancestor revealing</see> and
    /// <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">event dispatch</see>.
    /// The inclusive ancestor snapshot is supplied target-outward. Connectivity and the exact ASCII keyword are
    /// rechecked after each synchronous event; all resulting mutation-observer/microtask work shares one task.
    /// This is a browser-owned fragment-reveal hook, not general event scheduling.</remarks>
    public int RevealHiddenUntilFound(DomElement target, IReadOnlyList<DomElement> ancestors,
        CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(ancestors);
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("beforematch requires a completed initial document lifecycle."); }
        dom!.CheckTarget(target);
        var identities = new string[ancestors.Count];
        for (var index = 0; index < ancestors.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ancestor = ancestors[index];
            dom.CheckTarget(ancestor);
            identities[index] = dom.TargetIdentity(ancestor);
        }
        try
        {
            return Run(token =>
            {
                var dispatched = 0;
                for (var index = 0; index < ancestors.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var ancestor = ancestors[index];
                    if (!target.IsConnected) { break; }
                    if (!ancestor.IsConnected || !IsHiddenUntilFound(ancestor)) { continue; }
                    using var receiver = wrapNode!.InvokeAsFunction(identities[index]) as ScriptObject
                        ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                    var status = events!.InvokeAsFunction("beforematch", receiver);
                    CheckEvents("checkpoint");
                    if (status is not int code || code != 0)
                    { throw new InvalidOperationException("Private beforematch dispatch returned an invalid status."); }
                    dispatched++;
                    if (!target.IsConnected) { break; }
                    if (ancestor.IsConnected && IsHiddenUntilFound(ancestor))
                    {
                        ExecuteTrustedNativeMutation(
                            cancellation => ancestor.RemoveAttributeCancellable("hidden", cancellation),
                            token, checkpoint: false);
                    }
                }
                return dispatched;
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }

        static bool IsHiddenUntilFound(DomElement element)
        {
            if (element.GetAttribute("hidden") is not { Length: 11 } value) { return false; }
            foreach (var character in value)
            {
                if (!char.IsAscii(character)) { return false; }
            }
            return value.Equals("until-found", StringComparison.OrdinalIgnoreCase);
        }
    }

    public ScriptValue Evaluate(string source, CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ValidateSource(source);
        return Copy(Run(() => evaluate.InvokeAsFunction(source), cancellationToken));
    }

    /// <summary>Execute one classic script in the context's persistent global environment.</summary>
    /// <remarks>Spec: ecmascript; <see href="https://tc39.es/ecma262/#sec-scriptevaluation">ScriptEvaluation</see>.
    /// Completion values are deliberately discarded; use Evaluate for copied primitive observations.</remarks>
    public void ExecuteClassic(string source, CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ValidateSource(source);
        Run(() => { engine.Execute(source); return 0; }, cancellationToken);
    }

    /// <summary>Execute a prevalidated snapshot of classic scripts in order under one deadline.</summary>
    /// <remarks>Spec: ecmascript; <see href="https://tc39.es/ecma262/#sec-scriptevaluation">ScriptEvaluation</see>.
    /// Stops at the first error; earlier side effects are not rolled back. This is not HTML scheduling.</remarks>
    public void ExecuteClassicBatch(IReadOnlyList<string> sources, CancellationToken cancellationToken = default)
        => ExecuteBatch(sources, false, cancellationToken);

    /// <summary>Execute initial inline classics and finite document readiness events under one task budget.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/#the-end">the end</see>.
    /// Post-parse approximation only: no parser-blocking scripts, full Window
    /// interface, Window/load or persistent event loop.</remarks>
    public void ExecuteInitialDocumentBatch(IReadOnlyList<string> sources, CancellationToken cancellationToken = default)
    {
        CheckUsable();
        if (!documentLifecycle) { throw new InvalidOperationException("Document lifecycle was not enabled for this host."); }
        if (initialDocumentExecuted) { throw new InvalidOperationException("Initial document lifecycle has already executed."); }
        ExecuteBatch(sources, true, cancellationToken);
    }

    /// <summary>Execute parser-blocking classics and finite document readiness under one task budget.</summary>
    /// <remarks>Spec: html;
    /// <see href="https://html.spec.whatwg.org/multipage/parsing.html#tree-construction">tree construction</see>,
    /// <see href="https://html.spec.whatwg.org/multipage/scripting.html#prepare-the-script-element">prepare the script element</see>,
    /// and <see href="https://html.spec.whatwg.org/#the-end">the end</see>.
    /// One task deadline, cancellation registration, DOM budget and aggregate script count/character limit cover
    /// parsing, each source and lifecycle checkpoints.
    /// The parser callback must not perform renderer-owned network I/O.</remarks>
    public void ExecuteInitialDocumentParserBatch(Action<Action<string>, CancellationToken> parse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parse);
        ExecuteInitialDocumentParserBatch((executeClassic, queueModule, token) => parse(executeClassic, token),
            cancellationToken);
    }

    /// <summary>Execute classic scripts during parsing, then import-free modules before DOMContentLoaded.</summary>
    /// <remarks>Specs: html, ecmascript;
    /// <see href="https://html.spec.whatwg.org/multipage/scripting.html#prepare-the-script-element">prepare the script element</see>,
    /// <see href="https://html.spec.whatwg.org/multipage/webappapis.html#run-a-module-script">run a module script</see>,
    /// and <see href="https://tc39.es/ecma262/#sec-moduleevaluation">ModuleEvaluation</see>.
    /// Module evaluation promises, including top-level await, must settle within this task's deadline and cancellation.
    /// Modules receive no loader or network access; all sources share the parser batch's count and character limits.</remarks>
    public void ExecuteInitialDocumentParserBatch(
        Action<Action<string>, Action<string>, CancellationToken> parse,
        CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(parse);
        if (!documentLifecycle) { throw new InvalidOperationException("Document lifecycle was not enabled for this host."); }
        if (initialDocumentExecuted) { throw new InvalidOperationException("Initial document lifecycle has already executed."); }
        var scripts = 0;
        var characters = 0;
        var modules = new List<string>();
        try
        {
            Run(deadlineToken =>
            {
                initialDocumentExecuted = true;
                void QueueModule(string source)
                {
                    deadlineToken.ThrowIfCancellationRequested();
                    ValidateSource(source);
                    if (scripts >= MaxBatchScripts) { throw new ScriptLimitException("Module-script batch count limit exceeded."); }
                    var total = checked(characters + source.Length);
                    if (total > MaxBatchSourceCharacters) { throw new ScriptLimitException("Module-script batch character limit exceeded."); }
                    CheckExecutionDeadline();
                    characters = total;
                    scripts++;
                    modules.Add(source);
                }

                parse(
                    source =>
                    {
                        deadlineToken.ThrowIfCancellationRequested();
                        ValidateSource(source);
                        if (scripts >= MaxBatchScripts) { throw new ScriptLimitException("Script batch count limit exceeded."); }
                        var total = checked(characters + source.Length);
                        if (total > MaxBatchSourceCharacters) { throw new ScriptLimitException("Script batch character limit exceeded."); }
                        CheckExecutionDeadline();
                        characters = total;
                        scripts++;
                        engine.Execute(source);
                        CheckEvents("checkpoint");
                        CheckMicrotasks("checkpoint");
                    },
                    QueueModule,
                    deadlineToken);
                CheckLifecycleStage("interactive", deadlineToken);
                foreach (var module in modules) { ExecuteModule(module, deadlineToken); }
                CheckLifecycleStage("dom-content-loaded", deadlineToken);
                CheckLifecycleStage("complete", deadlineToken);
                return 0;
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    private void CheckLifecycleStage(string stage, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckEvents(stage);
        CheckEvents("checkpoint");
        CheckMicrotasks("checkpoint");
    }

    private void ExecuteModule(string source, CancellationToken cancellationToken)
    {
        CheckExecutionDeadline();
        using var module = engine.Compile(new DocumentInfo { Category = ModuleCategory.Standard }, source);
        using var evaluation = engine.Evaluate(module) as ScriptObject
            ?? throw new ScriptExecutionException("Inline module evaluation did not return a completion promise.");
        using var readCompletion = moduleCompletion!.InvokeAsFunction(evaluation) as ScriptObject
            ?? throw new InvalidOperationException("Module completion monitor did not return a private reader.");
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckExecutionDeadline();
            var status = readCompletion.InvokeAsFunction();
            if (status is not int state) { throw new InvalidOperationException("Module completion monitor returned an invalid state."); }
            if (state == 1)
            {
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
                return;
            }
            if (state == 2)
            {
                poisoned = true;
                throw new ScriptExecutionException("Inline module evaluation rejected; navigation cannot be committed.");
            }
            if (state != 0) { throw new InvalidOperationException("Module completion monitor returned an unknown state."); }
            cancellationToken.WaitHandle.WaitOne(1);
        }
    }

    /// <summary>Dispatch one trusted, bubbling, cancelable <c>click</c> Event at a connected bound-document element.</summary>
    /// <remarks>Specs: dom, html;
    /// <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">dispatch</see>,
    /// <see href="https://dom.spec.whatwg.org/#dom-event-preventdefault">preventDefault</see> and
    /// <see href="https://html.spec.whatwg.org/multipage/links.html#links-created-by-a-and-area-elements">link activation</see>.
    /// Browser-owned link activation hook only: a plain Event (not MouseEvent/PointerEvent), finite event,
    /// microtask and DOM budgets under one task deadline, and a microtask checkpoint after dispatch rather than
    /// after each listener. Returns false when a listener canceled the event. Any failure invalidates the host.</remarks>
    public bool DispatchTrustedClick(DomElement target, CancellationToken cancellationToken = default) =>
        DispatchTrustedLinkEvent(target, "click", cancellationToken);

    /// <summary>Hydrate browser-owned state, dispatch one trusted click and collect changed primitive state.</summary>
    /// <remarks>Hydration, event listeners, microtasks and delta serialization share the existing event deadline.
    /// When supplied, trusted managed reset callbacks select the current form after click and collect
    /// resettable identities after an allowed reset, within the same task and budgets.
    /// Spec: html; <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#resetting-a-form">resetting a form</see>.
    /// Renderer-local DOM objects are used only inside this renderer and never cross IPC.</remarks>
    public ScriptFormControlEventResult DispatchTrustedClick(DomElement target,
        IReadOnlyList<ScriptFormControlState> states, CancellationToken cancellationToken = default,
        Func<DomElement?>? resetOwner = null, Func<DomElement, CancellationToken, IReadOnlyList<int>>? resetControls = null)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(states);
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("Trusted clicks require a completed initial document lifecycle."); }
        dom!.CheckTarget(target);
        dom.HydrateSelectStates(states);
        if (states.Count > 1024) { throw new ScriptLimitException("Form-state control count limit exceeded."); }
        var ids = new HashSet<int>();
        var payload = JsonSerializer.Serialize(states.Select(state =>
        {
            if (state.ControlId is < 1 or > 4096 || !ids.Add(state.ControlId))
            { throw new ScriptLimitException("Invalid or duplicate form-state control identity."); }
            var handle = dom.TargetIdentity(state.Element);
            return new
            {
                id = state.ControlId,
                handle,
                state.Kind,
                state.Value,
                state.Checked,
                selectedOptions = state.SelectedOptions,
                state.OptionValues,
                state.Multiple,
                state.RadioGroup
            };
        }));
        try
        {
            return Run(() =>
            {
                var hydrated = formStateHydrator!.InvokeAsFunction(payload);
                if (hydrated is not int count || count != states.Count)
                { throw new InvalidOperationException("Private form-state hydration returned an invalid result."); }
                using var receiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(target)) as ScriptObject
                    ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                var status = events!.InvokeAsFunction("click", receiver);
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
                if (status is not int code || code is not (0 or 3))
                { throw new InvalidOperationException("Private click dispatch returned an invalid status."); }
                IReadOnlyList<int>? resetIds = null;
                if (code == 0 && resetOwner?.Invoke() is { } form)
                {
                    using var formReceiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(form)) as ScriptObject
                        ?? throw new InvalidOperationException("Private form wrapper lookup failed.");
                    var resetStatus = events.InvokeAsFunction("reset", formReceiver);
                    CheckEvents("checkpoint");
                    CheckMicrotasks("checkpoint");
                    if (resetStatus is not int resetCode || resetCode is not (0 or 3))
                    { throw new InvalidOperationException("Private reset dispatch returned an invalid status."); }
                    if (resetCode == 0)
                    {
                        var collected = (resetControls ?? throw new InvalidOperationException("Reset control collector is missing."))(form, taskCancellation);
                        if (collected is null || collected.Count > 1024)
                        { throw new ScriptLimitException("Invalid reset control identity count."); }
                        var snapshot = collected.ToArray();
                        var resetIdentities = new HashSet<int>();
                        if (snapshot.Length > 1024 || snapshot.Any(id => id is < 1 or > 4096 || !resetIdentities.Add(id)))
                        { throw new ScriptLimitException("Invalid or duplicate reset control identity."); }
                        resetIds = snapshot;
                        formStateResetter!.InvokeAsFunction(JsonSerializer.Serialize(resetIds));
                        CheckExecutionDeadline();
                    }
                }
                var result = formStateReader!.InvokeAsFunction();
                if (result is not string json)
                { throw new InvalidOperationException("Private form-state reader returned a non-primitive result."); }
                var deltas = JsonSerializer.Deserialize<ScriptFormControlStateDelta[]>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidOperationException("Private form-state reader returned invalid JSON.");
                return new ScriptFormControlEventResult(code == 0, deltas.Concat(dom.ReadSelectStateDeltas()).ToArray())
                { ResetControlIds = resetIds };
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    /// <summary>Hydrate browser-owned state and dispatch bounded trusted input/change events.</summary>
    public ScriptFormControlEventResult DispatchTrustedFormControlEvents(DomElement target,
        IReadOnlyList<ScriptFormControlState> states, IReadOnlyList<string> eventTypes,
        CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(eventTypes);
        if (eventTypes.Count is < 1 or > 2
            || eventTypes.Any(type => type is not ("input" or "change"))
            || eventTypes.Distinct(StringComparer.Ordinal).Count() != eventTypes.Count
            || eventTypes.Count == 2 && (eventTypes[0] != "input" || eventTypes[1] != "change"))
        { throw new ArgumentOutOfRangeException(nameof(eventTypes)); }
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("Trusted form-control events require a completed initial document lifecycle."); }
        dom!.CheckTarget(target);
        if (states.Count > 1024) { throw new ScriptLimitException("Form-state control count limit exceeded."); }
        var targetState = states.SingleOrDefault(state => ReferenceEquals(state.Element, target));
        if (targetState is null || targetState.Kind is not ("text" or "search" or "tel" or "url" or "password"
            or "textarea" or "checkbox" or "radio" or "select"))
        { throw new InvalidOperationException("Form-control event target is not in the hydrated supported state."); }
        dom.HydrateSelectStates(states);
        var ids = new HashSet<int>();
        var payload = JsonSerializer.Serialize(states.Select(state =>
        {
            if (state.ControlId is < 1 or > 4096 || !ids.Add(state.ControlId))
            { throw new ScriptLimitException("Invalid or duplicate form-state control identity."); }
            return new
            {
                id = state.ControlId,
                handle = dom.TargetIdentity(state.Element),
                state.Kind,
                state.Value,
                state.Checked,
                selectedOptions = state.SelectedOptions,
                state.OptionValues,
                state.Multiple,
                state.RadioGroup
            };
        }));
        try
        {
            return Run(() =>
            {
                var hydrated = formStateHydrator!.InvokeAsFunction(payload, targetState.ControlId);
                if (hydrated is not int count || count != states.Count)
                { throw new InvalidOperationException("Private form-state hydration returned an invalid result."); }
                using var receiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(target)) as ScriptObject
                    ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                foreach (var eventType in eventTypes)
                {
                    var status = events!.InvokeAsFunction(eventType, receiver);
                    CheckEvents("checkpoint");
                    CheckMicrotasks("checkpoint");
                    if (status is not int code || code != 0)
                    { throw new InvalidOperationException("Private form-control event dispatch returned an invalid status."); }
                }
                var result = formStateReader!.InvokeAsFunction();
                if (result is not string json)
                { throw new InvalidOperationException("Private form-state reader returned a non-primitive result."); }
                var deltas = JsonSerializer.Deserialize<ScriptFormControlStateDelta[]>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidOperationException("Private form-state reader returned invalid JSON.");
                return new ScriptFormControlEventResult(true, deltas.Concat(dom.ReadSelectStateDeltas()).ToArray());
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    /// <summary>Hydrate bounded control state and dispatch a trusted bubbling, cancelable submit Event at its form.</summary>
    public ScriptFormControlEventResult DispatchTrustedFormSubmit(DomElement form,
        IReadOnlyList<ScriptFormControlState> states, CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(states);
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("Trusted submit events require a completed initial document lifecycle."); }
        dom!.CheckTarget(form);
        if (form.LocalName != "form") { throw new InvalidOperationException("Trusted submit target is not a form."); }
        dom.HydrateSelectStates(states);
        if (states.Count > 1024) { throw new ScriptLimitException("Form-state control count limit exceeded."); }
        var ids = new HashSet<int>();
        var payload = JsonSerializer.Serialize(states.Select(state =>
        {
            if (state.ControlId is < 1 or > 4096 || !ids.Add(state.ControlId))
            { throw new ScriptLimitException("Invalid or duplicate form-state control identity."); }
            return new
            {
                id = state.ControlId,
                handle = dom.TargetIdentity(state.Element),
                state.Kind,
                state.Value,
                state.Checked,
                selectedOptions = state.SelectedOptions,
                state.OptionValues,
                state.Multiple,
                state.RadioGroup
            };
        }));
        try
        {
            return Run(() =>
            {
                var hydrated = formStateHydrator!.InvokeAsFunction(payload);
                if (hydrated is not int count || count != states.Count)
                { throw new InvalidOperationException("Private form-state hydration returned an invalid result."); }
                using var receiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(form)) as ScriptObject
                    ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                var status = events!.InvokeAsFunction("submit", receiver);
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
                if (status is not int code || code is not (0 or 3))
                { throw new InvalidOperationException("Private submit dispatch returned an invalid status."); }
                var result = formStateReader!.InvokeAsFunction();
                if (result is not string json)
                { throw new InvalidOperationException("Private form-state reader returned a non-primitive result."); }
                var deltas = JsonSerializer.Deserialize<ScriptFormControlStateDelta[]>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidOperationException("Private form-state reader returned invalid JSON.");
                return new ScriptFormControlEventResult(code == 0,
                    deltas.Concat(dom.ReadSelectStateDeltas()).ToArray());
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    /// <summary>Dispatch one trusted, bubbling, cancelable plain <c>auxclick</c> Event at a bound-document element.</summary>
    /// <remarks>Spec: pointerevents4; <see href="https://www.w3.org/TR/pointerevents4/#click-auxclick-and-contextmenu">click and auxclick events</see>.
    /// This bounded hook does not implement PointerEvent or pointer metadata.</remarks>
    public bool DispatchTrustedAuxClick(DomElement target, CancellationToken cancellationToken = default) =>
        DispatchTrustedLinkEvent(target, "auxclick", cancellationToken);

    /// <summary>Dispatch one trusted, non-bubbling, non-cancelable plain focus or blur Event.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">event dispatch</see>.
    /// This bounded hook does not implement FocusEvent, relatedTarget, view, or automatic focus management.</remarks>
    public void DispatchTrustedFocusEvent(DomElement target, string eventType,
        CancellationToken cancellationToken = default)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(target);
        if (eventType is not ("focus" or "blur")) { throw new ArgumentOutOfRangeException(nameof(eventType)); }
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("Trusted focus events require a completed initial document lifecycle."); }
        dom!.CheckTarget(target);
        try
        {
            Run(() =>
            {
                using var receiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(target)) as ScriptObject
                    ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                var status = events!.InvokeAsFunction(eventType, receiver);
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
                if (status is not int code || code != 0)
                { throw new InvalidOperationException("Private focus event dispatch returned an invalid status."); }
                return 0;
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    private bool DispatchTrustedLinkEvent(DomElement target, string eventType, CancellationToken cancellationToken)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(target);
        if (!documentLifecycle || !initialDocumentExecuted)
        { throw new InvalidOperationException("Trusted clicks require a completed initial document lifecycle."); }
        dom!.CheckTarget(target);
        try
        {
            return Run(() =>
            {
                using var receiver = wrapNode!.InvokeAsFunction(dom.TargetIdentity(target)) as ScriptObject
                    ?? throw new InvalidOperationException("Private DOM wrapper lookup failed.");
                var status = events!.InvokeAsFunction(eventType, receiver);
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
                if (status is not int code || code is not (0 or 3))
                { throw new InvalidOperationException("Private link event dispatch returned an invalid status."); }
                return code == 0;
            }, cancellationToken);
        }
        catch { poisoned = true; throw; }
    }

    private void ExecuteBatch(IReadOnlyList<string> sources, bool completeDocument, CancellationToken cancellationToken)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count > MaxBatchScripts) { throw new ScriptLimitException("Classic-script batch count limit exceeded."); }
        var snapshot = new string[sources.Count];
        var characters = 0;
        for (var index = 0; index < snapshot.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = sources[index];
            ValidateSource(source);
            characters = checked(characters + source.Length);
            if (characters > MaxBatchSourceCharacters) { throw new ScriptLimitException("Classic-script batch character limit exceeded."); }
            snapshot[index] = source;
        }
        Run(() =>
        {
            if (completeDocument) { initialDocumentExecuted = true; }
            foreach (var source in snapshot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CheckExecutionDeadline();
                engine.Execute(source);
                CheckEvents("checkpoint");
                CheckMicrotasks("checkpoint");
            }
            if (completeDocument)
            {
                foreach (var stage in new[] { "interactive", "dom-content-loaded", "complete" })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    CheckEvents(stage);
                    CheckEvents("checkpoint");
                    CheckMicrotasks("checkpoint");
                }
            }
            return 0;
        }, cancellationToken);
    }

    private static void ValidateSource(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > MaxSourceCharacters) { throw new ScriptLimitException("Script source character limit exceeded."); }
    }

    private T Run<T>(Func<T> execute, CancellationToken cancellationToken) =>
        Run(_ => execute(), cancellationToken);

    private T Run<T>(Func<CancellationToken, T> execute, CancellationToken cancellationToken)
    {
        if (taskActive) { throw new InvalidOperationException("A host task is already active."); }
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var interrupt = deadline.Token.Register(engine.Interrupt);
        executionStarted = Stopwatch.GetTimestamp();
        deadline.CancelAfter(timeout);
        urls.Begin(deadline.Token);
        dom?.Begin(deadline.Token, executionStarted, timeout);
        taskCancellation = deadline.Token;
        taskActive = true;
        try
        {
            T result;
            try
            {
                CheckEvents("begin");
                CheckMicrotasks("begin");
                result = execute(deadline.Token);
                CheckEvents("end");
                CheckMicrotasks("end");
            }
            catch (ScriptEngineException exception) when (!exception.IsFatal && !deadline.IsCancellationRequested)
            {
                CheckEvents("end");
                CheckMicrotasks("end");
                throw;
            }
            finally
            {
                // Drain an in-flight interrupt before returning or preserving a nonfatal-error context.
                deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                interrupt.Dispose();
            }
            deadline.Token.ThrowIfCancellationRequested();
            CheckExecutionDeadline();
            return result;
        }
        catch (Exception exception) when (exception is ScriptInterruptedException or OperationCanceledException)
        {
            poisoned = true;
            if (cancellationToken.IsCancellationRequested) { throw new OperationCanceledException("V8 execution canceled; isolate invalidated.", exception, cancellationToken); }
            throw new ScriptLimitException(deadline.IsCancellationRequested
                ? "V8 execution deadline exceeded; isolate invalidated."
                : "V8 execution interrupted by a resource limit; isolate invalidated.", exception);
        }
        catch (ScriptEngineException exception)
        {
            if (deadline.IsCancellationRequested)
            {
                poisoned = true;
                if (cancellationToken.IsCancellationRequested) { throw new OperationCanceledException("V8 execution canceled; isolate invalidated.", exception, cancellationToken); }
                throw new ScriptLimitException("V8 execution deadline exceeded; isolate invalidated.", exception);
            }
            if (exception.ScriptException is null
                && exception.Message.Contains("V8 runtime has exceeded its memory limit", StringComparison.OrdinalIgnoreCase))
            {
                poisoned = true;
                throw new ScriptLimitException("V8 runtime heap limit exceeded; isolate invalidated.", exception);
            }
            if (exception.IsFatal || microtasks is not null || events is not null) { poisoned = true; }
            throw new ScriptExecutionException("V8 execution failed: " + Bounded(exception.Message), exception);
        }
        finally { taskActive = false; taskCancellation = default; }
    }

    private void CheckExecutionDeadline()
    {
        if (dom?.TraversalFailure is { } traversalFailure)
        {
            poisoned = true;
            throw new ScriptLimitException(traversalFailure + "; isolate invalidated.");
        }
        // Timer callbacks can be delayed; never accept an expired finite task at a checkpoint.
        if (Stopwatch.GetElapsedTime(executionStarted) < timeout) { return; }
        poisoned = true;
        throw new ScriptLimitException("V8 execution deadline exceeded; isolate invalidated.");
    }

    private void CheckMicrotasks(string operation)
    {
        CheckExecutionDeadline();
        if (microtasks is null) { return; }
        var status = microtasks.InvokeAsFunction(operation);
        if (status is int code && code == 0) { return; }
        poisoned = true;
        if (status is int limit && limit == 2)
        { throw new ScriptLimitException("queueMicrotask resource limit exceeded; isolate invalidated."); }
        throw new ScriptExecutionException("queueMicrotask callback failed or native checkpoint remained pending; isolate invalidated.");
    }

    private void CheckEvents(string operation)
    {
        CheckExecutionDeadline();
        if (events is null) { return; }
        var status = events.InvokeAsFunction(operation);
        if (status is int code && code == 0) { return; }
        poisoned = true;
        if (status is int limit && limit == 2)
        { throw new ScriptLimitException("Event resource limit exceeded; isolate invalidated."); }
        CheckMicrotasks("checkpoint");
        throw new ScriptExecutionException("Event listener failed; isolate invalidated.");
    }

    private static ScriptValue Copy(object? value)
    {
        if (value is not string copied) { throw new InvalidOperationException("V8 primitive copier returned an invalid value."); }
        var separator = copied.IndexOf(':');
        if (separator < 0) { throw new InvalidOperationException("V8 primitive copier returned an invalid tag."); }
        var text = copied[(separator + 1)..];
        return copied[..separator] switch
        {
            "undefined" => new(ScriptValueKind.Undefined),
            "null" => new(ScriptValueKind.Null),
            "boolean" => new(ScriptValueKind.Boolean, Boolean: text == "true"),
            "number" => new(ScriptValueKind.Number, Number: text switch
            {
                "NaN" => double.NaN,
                "Infinity" => double.PositiveInfinity,
                "-Infinity" => double.NegativeInfinity,
                "-0" => BitConverter.Int64BitsToDouble(long.MinValue),
                _ => double.Parse(text, CultureInfo.InvariantCulture)
            }),
            "string" => new(ScriptValueKind.String, Text: text),
            "bigint" => new(ScriptValueKind.BigInt, Text: text),
            "limit" => throw new ScriptLimitException("Script result character limit exceeded."),
            "unsupported" => throw new UnsupportedScriptValueException("Only copied primitives may leave the V8 context; objects, functions and symbols are unsupported."),
            _ => throw new InvalidOperationException("V8 primitive copier returned an unknown tag.")
        };
    }

    private static string Bounded(string text) => text.Length <= MaxResultCharacters ? text : text[..MaxResultCharacters];
    private void Check()
    {
        if (thread != Environment.CurrentManagedThreadId) { throw new InvalidOperationException("V8 host must stay on its creating thread."); }
        ObjectDisposedException.ThrowIf(disposed, this);
    }
    private void CheckUsable()
    {
        Check();
        if (nativeActionActive) { throw new InvalidOperationException("Native mutation cannot reenter JavaScript."); }
        if (poisoned) { throw new InvalidOperationException("Interrupted V8 host is invalid; dispose it and create a fresh isolate."); }
    }
    public void Dispose()
    {
        if (disposed) { return; }
        Check();
        if (nativeActionActive) { throw new InvalidOperationException("Native mutation cannot dispose its active host."); }
        disposed = true;
        try
        {
            try
            {
                try { events?.Dispose(); }
                finally
                {
                    try { moduleCompletion?.Dispose(); }
                    finally
                    {
                        try { microtasks?.Dispose(); }
                        finally
                        {
                            try { nativeMutation?.Dispose(); }
                            finally
                            {
                                try { traversalFilterInvoker?.Dispose(); }
                                finally
                                {
                                    try { formStateReader?.Dispose(); }
                                    finally
                                    {
                                        try { formStateResetter?.Dispose(); }
                                        finally
                                        {
                                            try { formStateHydrator?.Dispose(); }
                                            finally { wrapNode?.Dispose(); }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            finally { evaluate.Dispose(); }
        }
        finally
        {
            try { engine.Dispose(); }
            finally
            {
                try { dom?.Dispose(); }
                finally { urls.Dispose(); }
            }
        }
    }
}
