using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using VisualWeb.Core.Url;
using VisualWeb.Engine.Css;
using VisualWeb.Engine.Dom;
using VisualWeb.Engine.Html;

namespace VisualWeb.Engine.Scripting;

/// <summary>Private primitive-only live DOM callback and branded JavaScript facade bootstrap.</summary>
/// <remarks>Specs: dom, html, webidl;
/// <see href="https://dom.spec.whatwg.org/#dom-node-textcontent">textContent</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-nonelementparentnode-getelementbyid">ID lookup</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-setattribute">attributes</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-toggleattribute">toggleAttribute</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-id">id reflection</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-characterdata">CharacterData</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-text">Text splitting and wholeText</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-normalize">normalize</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-clonenode">node cloning</see>,
/// <see href="https://dom.spec.whatwg.org/#concept-node-pre-insert">tree mutation</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-childnode-remove">self removal</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-doctype">doctype lookup</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-documenttype">doctype metadata</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-createelement">node factories</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-createcomment">comment factory</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-createprocessinginstruction">processing instruction factory</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-processinginstruction-target">processing instruction target</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-contains">contains</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-getrootnode">getRootNode</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-issamenode">isSameNode</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-isequalnode">isEqualNode</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-nodename">nodeName</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-ownerdocument">ownerDocument</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-url">Document.URL</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-document-documenturi">Document.documentURI</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-node-baseuri">Node.baseURI</see>,
/// <see href="https://html.spec.whatwg.org/multipage/urls-and-fetching.html#document-base-urls">HTML document base URLs</see>,
/// <see href="https://html.spec.whatwg.org/multipage/links.html#api-for-hyperlink-elements">hyperlink URL components</see>,
/// <see href="https://html.spec.whatwg.org/multipage/links.html#dom-hyperlink-href">hyperlink href</see>,
/// <see href="https://html.spec.whatwg.org/multipage/links.html#dom-a-target">hyperlink target</see>,
/// <see href="https://html.spec.whatwg.org/multipage/semantics.html#dom-base-href">base href</see>,
/// <see href="https://html.spec.whatwg.org/multipage/semantics.html#dom-base-target">base target</see>,
/// <see href="https://html.spec.whatwg.org/multipage/parsing.html#the-insertadjacenthtml()-method">insertAdjacentHTML</see>,
/// <see href="https://html.spec.whatwg.org/multipage/dynamic-markup-insertion.html#dom-range-createcontextualfragment">Range.createContextualFragment</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-staticrange">StaticRange</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-tagname">Element names</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-getattributenames">attribute name snapshots</see>,
/// <see href="https://dom.spec.whatwg.org/#dom-element-hasattributes">attribute presence</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-parentnode">element children</see>,
/// <see href="https://dom.spec.whatwg.org/#interface-nondocumenttypechildnode">element siblings</see>,
/// <see href="https://webidl.spec.whatwg.org/#es-DOMString">DOMString conversion</see>.</remarks>
internal sealed class DomBindings : IDisposable
{
    private sealed class OptionSelectedness(bool selected)
    {
        public bool Selected { get; set; } = selected;
        public bool Dirty { get; set; }
    }

    private sealed record SelectBridgeState(int ControlId, DomElement Select, bool Multiple,
        DomElement[] InitialOptions, string[] InitialValues, bool[] InitialSelected);

    internal const int MaxHandles = 1024;
    internal const int MaxCalls = 4096;
    internal const int MaxNodes = 8192;
    internal const int MaxWalkers = 1024;
    internal const int MaxIterators = 1024;
    internal const int MaxRanges = 1024;
    internal const int MaxStaticRanges = 1024;
    internal const int MaxWalkerTaskWork = 65536;
    internal const int MaxTextCharacters = 65536;
    internal const int MaxAttributes = 128;
    private static readonly ConditionalWeakTable<DomDocument, DomBindings> Owners = new();
    private readonly DomDocument document;
    private readonly BrowserUrl? documentUrl;
    private readonly BrowserUrl? documentFallbackBaseUrl;
    private readonly Func<CancellationToken, Action<string>, BrowserUrl?>? documentBaseUrlProvider;
    private readonly Dictionary<DomNode, int> identities = [];
    private readonly List<DomNode> nodes = [];
    private readonly List<DomTreeWalker> walkers = [];
    private readonly List<DomNodeIterator> iterators = [];
    private readonly List<DomRange> ranges = [];
    private readonly List<DomStaticRange> staticRanges = [];
    private readonly DomMutationObserverGroup? mutationObservers;
    private readonly List<DomMutationObserver> observerList = [];
    private readonly ConditionalWeakTable<DomElement, OptionSelectedness> optionSelectedness = new();
    private readonly List<SelectBridgeState> selectBridgeStates = [];
    // One private filter invoker: walker keys are nonnegative, iterator keys
    // are -(native iterator identity + 1). No callback object leaves V8.
    private Func<int, string, int>? invokeTraversalFilter;
    private DomNodeIterator.TraversalWork iteratorWork = new(MaxWalkerTaskWork);
    private DomTreeWalker.TraversalWork walkerWork = new(MaxWalkerTaskWork);
    private string? traversalFailure;
    private int calls;
    private int characters;
    private CancellationToken cancellation;
    private long executionStarted;
    private TimeSpan executionTimeout;
    private static readonly CssOptions QueryOptions = new()
    {
        MaxInputCharacters = 4096,
        MaxTokens = 8192,
        MaxDepth = 64,
        MaxElements = MaxNodes,
        MaxMatchOperations = 65536
    };

    internal DomBindings(DomDocument document, BrowserUrl? documentUrl,
        Func<CancellationToken, Action<string>, BrowserUrl?>? documentBaseUrlProvider,
        BrowserUrl? documentFallbackBaseUrl, bool enableMutationObservers)
    {
        this.document = document;
        this.documentUrl = documentUrl;
        this.documentFallbackBaseUrl = documentFallbackBaseUrl;
        this.documentBaseUrlProvider = documentBaseUrlProvider;
        if (enableMutationObservers) { mutationObservers = new DomMutationObserverGroup(); }
        lock (Owners)
        {
            if (Owners.TryGetValue(document, out _)) { throw new InvalidOperationException("Document already belongs to a V8 host."); }
            Owners.Add(document, this);
        }
    }

    internal void Begin(CancellationToken cancellationToken, long started, TimeSpan timeout)
    {
        calls = 0; characters = 0; cancellation = cancellationToken;
        executionStarted = started; executionTimeout = timeout;
        iteratorWork = new(MaxWalkerTaskWork);
        walkerWork = new(MaxWalkerTaskWork, iteratorWork); traversalFailure = null;
    }

    internal string? TraversalFailure => traversalFailure;
    internal bool HasMutationObservers => observerList.Count != 0;
    internal void FailNative(Exception exception) => traversalFailure ??= exception.Message;
    internal CancellationToken SetNativeCancellation(CancellationToken token)
    {
        var previous = cancellation;
        cancellation = token;
        return previous;
    }

    private void CheckNativeCheckpoint()
    {
        cancellation.ThrowIfCancellationRequested();
        if (traversalFailure is not null) { throw new ScriptLimitException(traversalFailure); }
        CheckWalkerDeadline();
    }

    internal string MutateNative(Action<CancellationToken> action, bool schedulingAvailable)
    {
        CheckNativeCheckpoint();
        if (++calls > MaxCalls) { throw new ScriptLimitException("DOM callback count limit exceeded."); }
        using var publication = mutationObservers?.BeginPublicationScope(schedulingAvailable, PrepareNativeRecords);
        using var mutation = DomNodeIterator.BeginMutationPreflight(MaxNodes, iteratorWork, cancellation,
            count =>
            {
                CheckNativeCheckpoint();
                if (count > MaxTextCharacters || count > 4 * MaxTextCharacters - characters)
                {
                    var failure = new ScriptLimitException("DOM callback text limit exceeded.");
                    FailNative(failure);
                    throw failure;
                }
                characters += count;
            }, CheckNativeCheckpoint, FailNative, mutationObservers);
        action(cancellation);
        CheckNativeCheckpoint();
        return publication?.PublishedIndices() ?? "";
    }

    internal void SetTraversalFilterInvoker(Func<int, string, int> invoker)
        => invokeTraversalFilter = invoker ?? throw new ArgumentNullException(nameof(invoker));

    internal void HydrateSelectStates(IReadOnlyList<ScriptFormControlState> states)
    {
        var prepared = new List<(ScriptFormControlState State, DomElement[] Options, string[] Values)>();
        foreach (var state in states.Where(state => state.Kind == "select"))
        {
            if (state.ControlId is < 1 or > 4096 || state.Element.LocalName != "select"
                || state.OptionElements is null || state.SelectedOptions is null || state.OptionValues is null
                || state.OptionElements.Length != state.SelectedOptions.Length
                || state.OptionValues.Length != state.SelectedOptions.Length
                || state.OptionElements.Length > 1024)
            { throw new ScriptLimitException("Invalid bounded select-state snapshot."); }
            var live = SelectOptions(state.Element);
            if (!live.SequenceEqual(state.OptionElements, ReferenceEqualityComparer.Instance))
            { throw new ScriptLimitException("Select option identities changed before event-state hydration."); }
            var values = live.Select(OptionValue).ToArray();
            if (!values.SequenceEqual(state.OptionValues, StringComparer.Ordinal))
            { throw new ScriptLimitException("Select option values changed before event-state hydration."); }
            prepared.Add((state, live, values));
        }
        selectBridgeStates.Clear();
        foreach (var (state, options, values) in prepared)
        {
            for (var index = 0; index < options.Length; index++)
            {
                optionSelectedness.Remove(options[index]);
                optionSelectedness.Add(options[index], new(state.SelectedOptions![index]));
            }
            selectBridgeStates.Add(new(state.ControlId, state.Element, state.Multiple,
                options, values, state.SelectedOptions!.ToArray()));
        }
    }

    internal IReadOnlyList<ScriptFormControlStateDelta> ReadSelectStateDeltas()
    {
        var deltas = new List<ScriptFormControlStateDelta>();
        foreach (var bridge in selectBridgeStates)
        {
            var current = SelectOptions(bridge.Select);
            var values = current.Select(OptionValue).ToArray();
            var selected = current.Select(IsOptionSelected).ToArray();
            var orderChanged = !current.SequenceEqual(bridge.InitialOptions, ReferenceEqualityComparer.Instance);
            if (!orderChanged && values.SequenceEqual(bridge.InitialValues, StringComparer.Ordinal)
                && selected.SequenceEqual(bridge.InitialSelected))
            { continue; }
            deltas.Add(new(bridge.ControlId, "select", null, null, selected, values, bridge.Multiple, null,
                orderChanged));
        }
        return deltas;
    }

    internal string Invoke(string operation, int handle, int other, int reference, string name, string value)
        => InvokeCore(operation, handle, other, reference, name, value);

    internal string InvokeScript(string operation, int handle, int other, int reference, string name, string value, int schedulingAvailable)
    {
        using var scope = mutationObservers?.BeginPublicationScope(schedulingAvailable != 0);
        var result = InvokeCore(operation, handle, other, reference, name, value);
        return (scope?.PublishedIndices() ?? "") + "|" + result;
    }

    private string InvokeCore(string operation, int handle, int other, int reference, string name, string value)
    {
        var cursorTask = iterators.Count != 0 || ranges.Count != 0
            || operation is "iterator-create" or "range-create";
        try
        {
            if (traversalFailure is not null) { throw new ScriptLimitException(traversalFailure); }
            if (++calls > MaxCalls) { throw new ScriptLimitException("DOM callback count limit exceeded."); }
            Budget(name); Budget(value);
            cancellation.ThrowIfCancellationRequested();
            CheckWalkerDeadline();
            // Mutation plans (including observer projection) share task work and
            // in-flight cancellation even when no live cursor has been created.
            using var mutationScope = DomNodeIterator.BeginMutationPreflight(MaxNodes, iteratorWork, cancellation);
            var result = operation switch
            {
                "lookup" => Lookup(value),
                "observer-create" => CreateMutationObserver(),
                "observer-filter-limit" => throw new DomMutationObserverLimitException("DOM mutation observer filter limit exceeded."),
                "observer-observe" => ObserveMutation(handle, other, reference, value),
                "observer-disconnect" => DisconnectMutation(handle),
                "observer-take" or "observer-notify" => SnapshotMutation(handle, operation == "observer-notify"),
                "query-first" or "query-all" or "matches" or "closest" => Query(operation, Node(handle), value),
                "title-get" => Observe(Title()),
                "title-set" => SetTitle(value),
                "text-get" => Observe(Text(Node(handle))),
                "text-set" => SetText(Node(handle), value),
                "innerhtml-get" => InnerHtml(handle),
                "innerhtml-set" => SetInnerHtml(handle, value),
                "outerhtml-get" => OuterHtml(handle),
                "outerhtml-set" => SetOuterHtml(handle, value),
                "insert-adjacent-html" => InsertAdjacentHtml(Element(handle), name, value),
                "node-value-get" => Observe(Node(handle) is DomCharacterData data ? data.Data : null),
                "node-value-set" => SetNodeValue(Node(handle), value),
                "data-get" => Observe(CharacterData(handle).Data),
                "data-length" => Observe(CharacterData(handle).Length.ToString(CultureInfo.InvariantCulture)),
                "data-set" or "data-append" or "data-insert" or "data-delete" or "data-replace" or "data-substring"
                    => CharacterOperation(operation, CharacterData(handle), unchecked((uint)other), unchecked((uint)reference), value),
                "text-split" => SplitText(TextNode(handle), unchecked((uint)other)),
                "whole-text" => WholeText(TextNode(handle)),
                "normalize" => Normalize(Node(handle)),
                "remove-self" => RemoveSelf(Node(handle)),
                "clone-node" => CloneNode(Node(handle), other != 0),
                "attribute-get" => Observe(Element(handle).GetAttribute(name)),
                "attribute-has" => Observe(Element(handle).GetAttribute(name) is null ? "false" : "true"),
                "attributes-has" => Observe(Element(handle).Attributes.Count == 0 ? "false" : "true"),
                "attribute-names" => AttributeNames(Element(handle)),
                "attribute-set" => SetAttribute(Element(handle), name, value),
                "attribute-remove" => RemoveAttribute(Element(handle), name),
                "attribute-toggle" => ToggleAttribute(Element(handle), name, value),
                "form-select-value-get" => SelectValue(Element(handle)),
                "form-select-value-set" => SetSelectValue(Element(handle), value),
                "form-option-selected-get" => Observe(IsOptionSelected(Element(handle)) ? "true" : "false"),
                "form-option-selected-set" => SetOptionSelected(Element(handle), value == "true"),
                "hidden-get" => Observe(Hidden(handle))!,
                "hidden-set-string" => SetHiddenString(Element(handle), value),
                "hyperlink-href-get" => HyperlinkHref(handle),
                "hyperlink-href-set" => SetHyperlinkHref(handle, value),
                "hyperlink-url-get" => HyperlinkUrlComponent(handle, name),
                "hyperlink-url-set" => SetHyperlinkUrlComponent(handle, name, value),
                "base-href-get" => BaseHref(handle),
                "base-href-set" => SetBaseHref(handle, value),
                "class-input" => CheckClassInput(handle),
                "create-element" => Create("element", value),
                "create-text" => Create("text", value),
                "create-comment" => Create("comment", value),
                "create-instruction" => Create("instruction", value, name),
                "instruction-target" => Observe(Instruction(handle).Target),
                "doctype-name" => Observe(Doctype(handle).Name),
                "doctype-public" => Observe(Doctype(handle).PublicId),
                "doctype-system" => Observe(Doctype(handle).SystemId),
                "document-doctype" => DocumentDoctype(),
                "create-fragment" => Create("fragment", ""),
                "walker-create" => CreateWalker(handle, unchecked((uint)other), name == "1"),
                "iterator-create" => CreateIterator(handle, unchecked((uint)other), name == "1"),
                "range-create" => CreateRange(),
                "static-range-create" => CreateStaticRange(handle, other, value, name),
                "static-range-start-container" or "static-range-start-offset" or "static-range-end-container"
                    or "static-range-end-offset" or "static-range-collapsed" => StaticRangeOperation(operation, handle),
                "range-start-container" or "range-start-offset" or "range-end-container" or "range-end-offset"
                    or "range-collapsed" or "range-set-start" or "range-set-end" or "range-collapse" or "range-compare"
                    or "range-set-start-before" or "range-set-start-after" or "range-set-end-before"
                    or "range-set-end-after" or "range-select-node" or "range-select-contents"
                    or "range-clone" or "range-common-ancestor" or "range-is-point" or "range-compare-point"
                    or "range-intersects" or "range-detach" or "range-stringify" or "range-delete-contents" or "range-insert-node"
                    or "range-clone-contents" or "range-extract-contents" or "range-contextual-fragment" or "range-surround-contents"
                    => RangeOperation(operation, handle, other, reference, name, value),
                "iterator-root" or "iterator-reference" or "iterator-pointer" or "iterator-mask" or "iterator-filter"
                    or "iterator-detach" or "iterator-next" or "iterator-previous"
                    => IteratorOperation(operation, handle),
                "walker-root" or "walker-current" or "walker-mask" or "walker-filter" or "walker-set"
                    or "walker-parent" or "walker-first-child" or "walker-last-child" or "walker-previous-sibling"
                    or "walker-next-sibling" or "walker-previous-node" or "walker-next-node"
                    => WalkerOperation(operation, handle, other),
                "document-element" or "document-head" or "document-body" => DocumentRoot(operation),
                "parent" => Identity(Node(handle).ParentNode),
                "parent-element" => Identity(Node(handle).ParentNode as DomElement),
                "root" => Identity(InspectAncestors(Node(handle), null, root: true)),
                "contains" => Observe(other < 0 ? ValidateNullNode(handle) :
                    InspectAncestors(Node(other), Node(handle), root: false) is null ? "false" : "true"),
                "same-node" => Observe(other < 0 ? ValidateNullNode(handle) : Node(handle) == Node(other) ? "true" : "false"),
                "equal-node" => Observe(Node(handle).IsEqualNode(other < 0 ? null : Node(other), MaxNodes,
                    CheckEqualityNode, cancellation) ? "true" : "false"),
                "has-children" => Observe(Node(handle).ChildNodes.Count == 0 ? "false" : "true"),
                "first-element" or "last-element" or "element-count" => ElementChildren(Node(handle), operation),
                "previous-element" => ElementSibling(Node(handle), previous: true),
                "next-element" => ElementSibling(Node(handle), previous: false),
                "first-child" => Identity(Node(handle).FirstChild),
                "last-child" => Identity(Node(handle).LastChild),
                "previous-sibling" => Sibling(Node(handle), previous: true),
                "next-sibling" => Sibling(Node(handle), previous: false),
                "node-type" => Observe(((int)Node(handle).NodeType).ToString(CultureInfo.InvariantCulture)),
                "node-name" => NodeName(Node(handle)),
                "base-uri" => BaseUri(handle),
                "owner-document" => Identity(Node(handle).OwnerDocument),
                "local-name" => Observe(Element(handle).LocalName),
                "tag-name" => NodeName(Element(handle)),
                "namespace-uri" => Observe(Element(handle).NamespaceUri),
                "prefix" => ElementPrefix(handle),
                "connected" => Connected(Node(handle)),
                "append" or "insert" or "remove" or "replace" => Mutate(operation, Node(handle), Node(other),
                    reference < 0 ? null : Node(reference)),
                _ => throw new InvalidOperationException("Unknown private DOM operation.")
            };
            return result is null ? "null:" : "ok:" + result;
        }
        catch (TraversalFilterCallbackException exception)
        { return "throw:" + exception.Identity.ToString(CultureInfo.InvariantCulture); }
        catch (FormatException exception) { return "syntax:" + exception.Message; }
        catch (UnsupportedHtmlException exception) { return "unsupported:" + exception.Message; }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { return "error:DOM operation canceled."; }
        catch (Exception exception) when (exception is DomAttributeObserverLimitException
            or DomCharacterDataObserverLimitException or DomChildListObserverLimitException
            or DomMutationObserverLimitException)
        {
            traversalFailure ??= exception.Message;
            return "error:" + exception.Message;
        }
        catch (ScriptLimitException exception)
        {
            // Preserve recoverable storage/identity validation in cursor-free
            // callers. Native mutation work and observer quotas latch in their
            // dedicated handlers independently of cursor existence.
            if (cursorTask || operation.StartsWith("walker-", StringComparison.Ordinal)
                || operation.StartsWith("static-range-", StringComparison.Ordinal)
                || operation.StartsWith("observer-", StringComparison.Ordinal)
                || exception.Message == "DOM traversal execution deadline exceeded.")
            { traversalFailure ??= exception.Message; }
            return "error:" + exception.Message;
        }
        catch (InvalidOperationException exception) when (exception.Message == "NodeIterator traversal work limit exceeded.")
        {
            traversalFailure ??= exception.Message;
            return "error:" + exception.Message;
        }
        catch (Exception exception) when (exception is DomException or InvalidOperationException
            or CssLimitException or UnsupportedCssException)
        {
            // A string error crosses the bridge, never a CLR exception object or native node.
            return "error:" + exception.Message;
        }
    }

    private string CreateWalker(int rootHandle, uint mask, bool hasFilter)
    {
        var root = Node(rootHandle);
        if (walkers.Count >= MaxWalkers) { throw new ScriptLimitException("TreeWalker retention limit exceeded."); }
        var identity = Observe(walkers.Count.ToString(CultureInfo.InvariantCulture))!;
        CheckWalkerDeadline();
        var walkerId = walkers.Count;
        Func<DomNode, DomFilterResult>? filter = null;
        if (hasFilter) { filter = node => FilterTraversal(walkerId, node); }
        walkers.Add(document.CreateTreeWalker(root, mask, filter));
        return identity;
    }

    private DomFilterResult FilterTraversal(int filterKey, DomNode node)
    {
        CheckWalkerNode(node);
        CheckWalkerDeadline();
        if (++calls > MaxCalls) { throw new ScriptLimitException("DOM callback count limit exceeded."); }
        var result = invokeTraversalFilter?.Invoke(filterKey, Identity(node))
            ?? throw new InvalidOperationException("NodeFilter bridge is unavailable.");
        CheckWalkerDeadline();
        CheckWalkerNode(node);
        if (result < 0) { throw new TraversalFilterCallbackException(-result); }
        return (DomFilterResult)result;
    }

    private string CreateIterator(int rootHandle, uint mask, bool hasFilter)
    {
        var root = Node(rootHandle);
        if (iterators.Count >= MaxIterators) { throw new ScriptLimitException("NodeIterator retention limit exceeded."); }
        var iteratorId = iterators.Count;
        var identity = Observe(iteratorId.ToString(CultureInfo.InvariantCulture))!;
        CheckWalkerDeadline();
        Func<DomNode, DomFilterResult>? filter = hasFilter ? node => FilterTraversal(-iteratorId - 1, node) : null;
        iterators.Add(document.CreateNodeIterator(root, mask, filter));
        return identity;
    }

    private string? IteratorOperation(string operation, int handle)
    {
        if (handle < 0 || handle >= iterators.Count) { throw new InvalidOperationException("Invalid private NodeIterator identity."); }
        var iterator = iterators[handle];
        CheckWalkerNode(iterator.Root);
        CheckWalkerNode(iterator.ReferenceNode);
        if (operation == "iterator-root") { return Identity(iterator.Root); }
        if (operation == "iterator-reference") { return Identity(iterator.ReferenceNode); }
        if (operation == "iterator-pointer") { return Observe(iterator.PointerBeforeReferenceNode ? "true" : "false"); }
        if (operation == "iterator-mask") { return Observe(iterator.WhatToShow.ToString(CultureInfo.InvariantCulture)); }
        if (operation == "iterator-filter") { return null; }
        if (operation == "iterator-detach") { iterator.Detach(); return ""; }
        string? identity = null;
        var result = iterator.Traverse(operation["iterator-".Length..], MaxNodes, iteratorWork, cancellation,
            (node, reference, _) =>
            {
                CheckWalkerNode(iterator.Root);
                identity = IteratorResultIdentity(node, reference);
                CheckWalkerDeadline();
            });
        return result is null ? Identity(null) : identity!;
    }

    private string IteratorResultIdentity(DomNode result, DomNode reference)
    {
        CheckWalkerNode(result); CheckWalkerNode(reference);
        var additions = new List<DomNode>(2);
        foreach (var node in new[] { result, reference })
        {
            if (node != document && !identities.ContainsKey(node) && !additions.Contains(node)) { additions.Add(node); }
        }
        if (additions.Count > MaxHandles - nodes.Count) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        var handle = result == document ? 0 : identities.TryGetValue(result, out var known)
            ? known : nodes.Count + additions.IndexOf(result) + 1;
        var identity = WrapperIdentity(handle, result);
        Budget(identity);
        CheckWalkerDeadline();
        foreach (var node in additions) { nodes.Add(node); identities.Add(node, nodes.Count); }
        return identity;
    }

    private sealed class TraversalFilterCallbackException(int identity) : Exception
    {
        internal int Identity { get; } = identity;
    }

    private void CheckWalkerNode(DomNode node)
    {
        if (node != document && node.OwnerDocument != document)
        { throw new InvalidOperationException("Traversal node was adopted into another document."); }
    }

    private void CheckWalkerDeadline()
    {
        cancellation.ThrowIfCancellationRequested();
        if (traversalFailure is not null) { throw new ScriptLimitException(traversalFailure); }
        if (Stopwatch.GetElapsedTime(executionStarted) >= executionTimeout)
        { throw new ScriptLimitException("DOM traversal execution deadline exceeded."); }
    }

    private string? WalkerOperation(string operation, int handle, int other)
    {
        if (handle < 0 || handle >= walkers.Count) { throw new InvalidOperationException("Invalid private TreeWalker identity."); }
        var walker = walkers[handle];
        CheckWalkerNode(walker.Root);
        CheckWalkerNode(walker.CurrentNode);
        if (operation == "walker-root") { return Identity(walker.Root); }
        if (operation == "walker-current") { return Identity(walker.CurrentNode); }
        if (operation == "walker-mask") { return Observe(walker.WhatToShow.ToString(CultureInfo.InvariantCulture)); }
        if (operation == "walker-filter") { return null; }
        if (operation == "walker-set")
        {
            var value = Node(other);
            CheckWalkerDeadline();
            walker.CurrentNode = value;
            return "";
        }

        string? identity = null;
        try
        {
            var result = walker.Traverse(operation["walker-".Length..], MaxNodes, walkerWork, cancellation, node =>
            {
                CheckWalkerNode(node);
                identity = Identity(node);
                CheckWalkerDeadline();
            });
            return result is null ? Identity(null) : identity!;
        }
        catch (InvalidOperationException exception) when (exception.Message == "TreeWalker traversal work limit exceeded.")
        {
            throw new ScriptLimitException(exception.Message, exception);
        }
    }

    private string? Observe(string? value) { if (value is not null) { Budget(value); } return value; }
    private string InnerHtml(int handle)
        => Observe(HtmlFragmentSerializer.SerializeChildren(Element(handle), MaxNodes, MaxTextCharacters, MaxAttributes, cancellation))!;
    private string OuterHtml(int handle)
        => Observe(HtmlFragmentSerializer.SerializeElement(Element(handle), MaxNodes, MaxTextCharacters, MaxAttributes, cancellation))!;

    private string SetInnerHtml(int handle, string value)
    {
        var element = Element(handle);
        var fragment = ParseMarkupFragment(value, element, "innerHTML");
        DomNode destination = element is DomTemplateElement template ? template.Content : element;
        destination.ReplaceAll(fragment);
        return "";
    }

    private string SetOuterHtml(int handle, string value)
    {
        var element = Element(handle);
        var parent = element.ParentNode;
        if (parent is null) { return ""; }
        if (parent is DomDocument) { throw new InvalidOperationException("An element with a Document parent cannot be replaced."); }

        var context = parent switch
        {
            DomElement parentElement => parentElement,
            DomDocumentFragment => (element.OwnerDocument
                ?? throw new InvalidOperationException("The outerHTML element has no owner document.")).CreateElement("body"),
            _ => throw new InvalidOperationException("The outerHTML parent context is unsupported.")
        };
        var fragment = ParseMarkupFragment(value, context, "outerHTML");
        cancellation.ThrowIfCancellationRequested();
        parent.ReplaceChild(fragment, element);
        return "";
    }

    private string InsertAdjacentHtml(DomElement element, string position, string value)
    {
        var beforeBegin = AsciiEqualsIgnoreCase(position, "beforebegin");
        var afterEnd = AsciiEqualsIgnoreCase(position, "afterend");
        var afterBegin = AsciiEqualsIgnoreCase(position, "afterbegin");
        var beforeEnd = AsciiEqualsIgnoreCase(position, "beforeend");
        if (!beforeBegin && !afterEnd && !afterBegin && !beforeEnd)
        { throw new FormatException("Invalid insertAdjacentHTML position."); }

        DomNode destination;
        if (beforeBegin || afterEnd)
        {
            destination = element.ParentNode
                ?? throw new InvalidOperationException("Adjacent insertion requires a parent.");
            if (destination is DomDocument)
            { throw new InvalidOperationException("Adjacent insertion into a Document is not allowed."); }
        }
        else { destination = element; }

        var context = destination is DomElement { LocalName: not "html" } contextElement
            ? contextElement
            : (element.OwnerDocument
                ?? throw new InvalidOperationException("The element has no owner document.")).CreateElement("body");
        var reference = beforeBegin ? element : afterEnd ? element.NextSibling : afterBegin ? element.FirstChild : null;
        var fragment = ParseMarkupFragment(value, context, "insertAdjacentHTML");
        cancellation.ThrowIfCancellationRequested();
        return Mutate("insert", destination, fragment, reference);
    }

    private DomDocumentFragment ParseMarkupFragment(string value, DomElement context, string operation)
    {
        var parsed = HtmlParser.ParseFragment(value, context, new HtmlParserOptions
        {
            MaxInputCharacters = MaxTextCharacters,
            MaxNodes = MaxNodes,
            MaxDepth = 512,
            MaxErrors = 10_000
        }, cancellation);
        PreflightFragment(parsed.Fragment, operation);
        cancellation.ThrowIfCancellationRequested();
        return parsed.Fragment;
    }

    private void PreflightFragment(DomDocumentFragment fragment, string operation)
    {
        var pending = new Stack<DomNode>(fragment.ChildNodes.Reverse());
        var count = 0;
        while (pending.TryPop(out var node))
        {
            cancellation.ThrowIfCancellationRequested();
            if (++count > MaxNodes) { throw new ScriptLimitException($"DOM {operation} node limit exceeded."); }
            if (node is DomElement element)
            {
                if (element.Attributes.Count > MaxAttributes)
                { throw new ScriptLimitException($"DOM {operation} attribute limit exceeded."); }
                var children = element is DomTemplateElement nestedTemplate
                    ? nestedTemplate.Content.ChildNodes : element.ChildNodes;
                for (var index = children.Count - 1; index >= 0; index--) { pending.Push(children[index]); }
            }
        }
    }
    private string BaseUri(int handle)
    {
        _ = Node(handle);
        var url = documentBaseUrlProvider?.Invoke(cancellation, Budget) ?? documentUrl
            ?? throw new InvalidOperationException("Document base URL is unavailable.");
        return Observe(url.Href)!;
    }
    private DomElement HyperlinkElement(int handle)
    {
        var element = Element(handle);
        if (element.NamespaceUri != DomElement.HtmlNamespace || element.LocalName is not ("a" or "area"))
        { throw new InvalidOperationException("Illegal HTMLHyperlinkElementUtils receiver."); }
        return element;
    }
    private DomElement BaseElement(int handle)
    {
        var element = Element(handle);
        if (element.NamespaceUri != DomElement.HtmlNamespace || element.LocalName != "base")
        { throw new InvalidOperationException("Illegal HTMLBaseElement receiver."); }
        return element;
    }
    private string BaseHref(int handle)
    {
        var element = BaseElement(handle);
        var href = element.GetAttribute("href") ?? "";
        if (href.Length > MaxTextCharacters) { throw new ScriptLimitException("DOM base href input limit exceeded."); }
        Budget(href);
        var fallbackUrl = documentFallbackBaseUrl ?? documentUrl
            ?? throw new InvalidOperationException("Document fallback base URL is unavailable.");
        Budget(fallbackUrl.Href);
        var url = BrowserUrl.ParseResult(href, fallbackUrl).Url;
        return Observe(url?.Href ?? href)!;
    }
    private string SetBaseHref(int handle, string value)
        => SetAttribute(BaseElement(handle), "href", value);
    private string HyperlinkHref(int handle)
    {
        var element = HyperlinkElement(handle);
        var href = element.GetAttribute("href");
        if (href is null) { return Observe("")!; }
        var url = HyperlinkUrl(element, href);
        return Observe(url?.Href ?? href)!;
    }
    private string SetHyperlinkHref(int handle, string value)
        => SetAttribute(HyperlinkElement(handle), "href", value);
    private string HyperlinkUrlComponent(int handle, string name)
    {
        var element = HyperlinkElement(handle);
        var href = element.GetAttribute("href");
        var url = href is null ? null : HyperlinkUrl(element, href);
        var value = name switch
        {
            "origin" => url?.SerializedOrigin ?? "",
            "protocol" => url?.Protocol ?? ":",
            "username" => url?.Username ?? "",
            "password" => url?.Password ?? "",
            "host" => url?.Host ?? "",
            "hostname" => url?.Hostname ?? "",
            "port" => url?.Port ?? "",
            "pathname" => url?.Pathname ?? "",
            "search" => url is { Search.Length: > 1 } ? url.Search : "",
            "hash" => url is { Hash.Length: > 1 } ? url.Hash : "",
            _ => throw new InvalidOperationException("Unknown hyperlink URL component.")
        };
        return Observe(value)!;
    }
    private string SetHyperlinkUrlComponent(int handle, string name, string value)
    {
        var element = HyperlinkElement(handle);
        var href = element.GetAttribute("href");
        if (href is null) { return ""; }
        var url = HyperlinkUrl(element, href);
        if (url is null) { return ""; }
        var mutable = new MutableBrowserUrl(url);
        switch (name)
        {
            case "protocol": mutable.Protocol = value; break;
            case "username": mutable.Username = value; break;
            case "password": mutable.Password = value; break;
            case "host": mutable.Host = value; break;
            case "hostname": mutable.Hostname = value; break;
            case "port": mutable.Port = value; break;
            case "pathname": mutable.Pathname = value; break;
            case "search": mutable.Search = value; break;
            case "hash": mutable.Hash = value; break;
            default: throw new InvalidOperationException("Unknown writable hyperlink URL component.");
        }
        var updatedHref = mutable.Snapshot.Href;
        return updatedHref == url.Href ? "" : SetAttribute(element, "href", updatedHref);
    }
    private BrowserUrl? HyperlinkUrl(DomElement element, string href)
    {
        if (href.Length > MaxTextCharacters) { throw new ScriptLimitException("DOM hyperlink href input limit exceeded."); }
        Budget(href);
        var baseUrl = documentBaseUrlProvider?.Invoke(cancellation, Budget) ?? documentUrl
            ?? throw new InvalidOperationException("Document URL is unavailable.");
        Budget(baseUrl.Href);
        return BrowserUrl.ParseResult(href, baseUrl).Url;
    }

    private void Budget(string value)
    {
        if (value.Length > MaxTextCharacters || (characters += value.Length) > 4 * MaxTextCharacters)
        { throw new ScriptLimitException("DOM callback text limit exceeded."); }
    }
    private IEnumerable<DomElement> Descendants()
        => Traverse(document).OfType<DomElement>();

    private static IEnumerable<DomNode> Traverse(DomNode root)
    {
        var count = 0;
        var pending = new Stack<DomNode>();
        Push(root);
        while (pending.TryPop(out var node))
        {
            if (++count > MaxNodes) { throw new ScriptLimitException("DOM traversal node limit exceeded."); }
            yield return node;
            Push(node);
        }
        void Push(DomNode node)
        {
            if (pending.Count + node.ChildNodes.Count + count > MaxNodes)
            { throw new ScriptLimitException("DOM traversal node limit exceeded."); }
            for (var i = node.ChildNodes.Count - 1; i >= 0; i--) { pending.Push(node.ChildNodes[i]); }
        }
    }
    private string Lookup(string id)
    {
        return Identity(id.Length == 0 ? null : Descendants().FirstOrDefault(e => e.GetAttribute("id") == id));
    }
    private string Query(string operation, DomNode root, string source)
    {
        var selector = CssSelectorList.Parse(source, QueryOptions, cancellation);
        if (selector.Diagnostics.Count != 0) { throw new FormatException("Invalid selector tokenization."); }
        if (operation == "matches")
        {
            if (root is not DomElement element) { throw new InvalidOperationException("Illegal Element receiver."); }
            var matched = selector.Match(element, CssSelectorScope.For(element), cancellation) is not null ? "true" : "false";
            Budget(matched);
            return matched;
        }
        if (operation is "query-first" or "query-all" && root is not (DomDocument or DomElement or DomDocumentFragment))
        { throw new InvalidOperationException("Illegal ParentNode receiver."); }
        if (operation == "closest" && root is not DomElement) { throw new InvalidOperationException("Illegal Element receiver."); }
        IEnumerable<DomElement> candidates = operation == "closest" ? Ancestors(root) : Traverse(root).OfType<DomElement>();
        // DOM scoping root: the query receiver, or closest's original receiver for every inclusive ancestor.
        var matches = selector.Filter(candidates, CssSelectorScope.For(root), cancellation);
        if (operation != "query-all") { return Identity(matches.FirstOrDefault()); }
        var result = matches.Take(MaxHandles + 1).ToList();
        if (result.Count > MaxHandles) { throw new ScriptLimitException("DOM query result limit exceeded."); }
        var added = result.Where(element => !identities.ContainsKey(element)).ToList();
        if (nodes.Count + added.Count > MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        var next = nodes.Count;
        var reserved = added.ToDictionary(element => element, _ => ++next);
        var text = string.Join(",", result.Select(element =>
            WrapperIdentity(identities.TryGetValue(element, out var id) ? id : reserved[element], element)));
        Budget(text);
        foreach (var element in added) { nodes.Add(element); identities.Add(element, nodes.Count); }
        return text;
    }

    private static IEnumerable<DomElement> Ancestors(DomNode root)
    {
        if (root is not DomElement) { throw new InvalidOperationException("Illegal Element receiver."); }
        var count = 0;
        for (DomNode? node = root; node is not null; node = node.ParentNode)
        {
            if (++count > MaxNodes) { throw new ScriptLimitException("DOM ancestor node limit exceeded."); }
            if (node is DomElement element) { yield return element; }
        }
    }
    /// <summary>Private wrapper identity for a trusted host dispatch target; never exposed to page code.</summary>
    internal string TargetIdentity(DomElement element)
    {
        CheckTarget(element);
        return Identity(element);
    }
    internal void CheckTarget(DomElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.OwnerDocument != document || !element.IsConnected)
        { throw new ArgumentException("Dispatch target must be a connected element of the bound document.", nameof(element)); }
    }
    private string Identity(DomNode? node)
    {
        if (node is null) { Budget(""); return ""; }
        if (node == document) { Budget("0:9"); return "0:9"; }
        if (node.OwnerDocument != document) { throw new InvalidOperationException("DOM node belongs to another document."); }
        var known = identities.TryGetValue(node, out var identity);
        if (!known && nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        var result = WrapperIdentity(known ? identity : nodes.Count + 1, node);
        Budget(result);
        if (!known)
        {
            nodes.Add(node); identities.Add(node, nodes.Count);
        }
        return result;
    }
    private static string WrapperIdentity(int identity, DomNode node)
        => identity.ToString(CultureInfo.InvariantCulture) + ":" + (node is DomElement { NamespaceUri: DomElement.HtmlNamespace, LocalName: "a" } ? 12
            : node is DomElement { NamespaceUri: DomElement.HtmlNamespace, LocalName: "area" } ? 13
            : node is DomElement { NamespaceUri: DomElement.HtmlNamespace, LocalName: "base" } ? 14
            : (int)node.NodeType).ToString(CultureInfo.InvariantCulture);
    private DomNode Node(int handle)
    {
        if (handle == 0) { return document; }
        if (handle < 0 || handle > nodes.Count) { throw new InvalidOperationException("Invalid private DOM identity."); }
        var node = nodes[handle - 1];
        if (node.OwnerDocument != document) { throw new InvalidOperationException("DOM node was adopted into another document."); }
        return node;
    }
    private DomElement Element(int handle) => Node(handle) as DomElement
        ?? throw new InvalidOperationException("Illegal Element receiver.");
    private DomCharacterData CharacterData(int handle) => Node(handle) as DomCharacterData
        ?? throw new InvalidOperationException("Illegal CharacterData receiver.");
    private DomText TextNode(int handle) => Node(handle) as DomText
        ?? throw new InvalidOperationException("Illegal Text receiver.");
    private DomProcessingInstruction Instruction(int handle) => Node(handle) as DomProcessingInstruction
        ?? throw new InvalidOperationException("Illegal ProcessingInstruction receiver.");
    private DomDocumentType Doctype(int handle) => Node(handle) as DomDocumentType
        ?? throw new InvalidOperationException("Illegal DocumentType receiver.");
    private string NodeName(DomNode node)
    {
        if (node is DomElement element)
        {
            Budget(element.LocalName);
            return element.NodeName;
        }
        return Observe(node.NodeName)!;
    }
    private string? ElementPrefix(int handle)
    {
        _ = Element(handle);
        return null;
    }
    private string WholeText(DomText text)
    {
        if (text.ParentNode?.ChildNodes.Count > MaxNodes) { throw new ScriptLimitException("DOM text sibling scan limit exceeded."); }
        var result = new System.Text.StringBuilder();
        foreach (var sibling in text.GetContiguousTextNodes())
        {
            cancellation.ThrowIfCancellationRequested();
            if (result.Length + (long)sibling.Length > MaxTextCharacters)
            { throw new ScriptLimitException("DOM wholeText result limit exceeded."); }
            result.Append(sibling.Data);
        }
        return Observe(result.ToString())!;
    }
    private string SplitText(DomText text, uint offset)
    {
        if (offset > text.Length) { throw new DomException(DomError.IndexSize, "Text split offset exceeds its length."); }
        if (text.Length > MaxTextCharacters) { throw new ScriptLimitException("DOM Text split storage limit exceeded."); }
        if (nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        if (text.ParentNode is { } parent)
        {
            CheckAncestors(parent);
            var count = 0;
            foreach (var node in Traverse(parent))
            {
                cancellation.ThrowIfCancellationRequested();
                if (++count >= MaxNodes) { throw new ScriptLimitException("DOM destination subtree limit exceeded."); }
            }
        }
        var result = (nodes.Count + 1).ToString(CultureInfo.InvariantCulture) + ":3";
        Budget(result);
        cancellation.ThrowIfCancellationRequested();
        var created = text.SplitText(offset);
        nodes.Add(created); identities.Add(created, nodes.Count);
        return result;
    }
    private string Normalize(DomNode node)
    {
        node.Normalize(MaxNodes, MaxTextCharacters, Budget, cancellation);
        return "";
    }
    private string RemoveSelf(DomNode node)
    {
        if (node is not (DomElement or DomCharacterData or DomDocumentType))
        { throw new InvalidOperationException("Illegal ChildNode receiver."); }
        if (node.ParentNode is { } parent)
        {
            CheckAncestors(parent);
            foreach (var descendant in Traverse(parent)) { cancellation.ThrowIfCancellationRequested(); }
        }
        cancellation.ThrowIfCancellationRequested();
        node.Remove();
        return "";
    }
    private string CloneNode(DomNode node, bool deep)
    {
        if (node is DomDocument) { throw new InvalidOperationException("Cloning Document wrappers is deferred."); }
        if (nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        var clone = node.CloneNode(deep, MaxNodes, MaxTextCharacters, MaxAttributes, Budget, cancellation);
        return Identity(clone);
    }
    private void CheckEqualityNode(DomNode node)
    {
        if (node != document && node.OwnerDocument != document)
        { throw new InvalidOperationException("DOM equality node belongs to another document."); }
        CheckNodePayload(node);
    }
    private void CheckNodePayload(DomNode node)
    {
        switch (node)
        {
            case DomElement element:
                Budget(element.NamespaceUri); Budget(element.LocalName);
                if (element.Attributes.Count > MaxAttributes) { throw new ScriptLimitException("DOM equality attribute count limit exceeded."); }
                long stored = 0;
                foreach (var attribute in element.Attributes)
                {
                    cancellation.ThrowIfCancellationRequested();
                    stored += attribute.Key.Length + (long)attribute.Value.Length
                        + element.AdditionalAttributeIdentityCharacters(attribute.Key);
                    if (stored > MaxTextCharacters) { throw new ScriptLimitException("DOM equality attribute storage limit exceeded."); }
                    Budget(attribute.Key); Budget(attribute.Value);
                }
                break;
            case DomProcessingInstruction instruction:
                Budget(instruction.Target); Budget(instruction.Data); break;
            case DomCharacterData data:
                Budget(data.Data); break;
            case DomDocumentType doctype:
                Budget(doctype.Name); Budget(doctype.PublicId); Budget(doctype.SystemId); break;
        }
    }
    private string SetNodeValue(DomNode node, string value)
        => node is DomCharacterData data ? CharacterOperation("data-set", data, 0, 0, value) : "";
    private string CharacterOperation(string operation, DomCharacterData data, uint offset, uint count, string value)
    {
        if (operation == "data-set") { offset = 0; count = (uint)data.Length; }
        else if (operation == "data-append") { offset = (uint)data.Length; count = 0; }
        else if (operation == "data-insert") { count = 0; }
        if (offset > data.Length) { throw new DomException(DomError.IndexSize, "CharacterData offset exceeds its length."); }
        var removed = Math.Min(count, (uint)data.Length - offset);
        if (operation == "data-substring")
        {
            if (removed > MaxTextCharacters) { throw new ScriptLimitException("DOM CharacterData result limit exceeded."); }
            return Observe(data.SubstringData(offset, count))!;
        }
        if (operation == "data-delete") { value = ""; }
        if (data.Length - removed + (long)value.Length > MaxTextCharacters)
        { throw new ScriptLimitException("DOM CharacterData storage limit exceeded."); }
        data.ReplaceData(offset, count, value);
        return "";
    }
    private static string? Text(DomNode element)
    {
        if (element is DomDocument or DomDocumentType) { return null; }
        if (element is DomCharacterData data) { return data.Data; }
        var result = new System.Text.StringBuilder();
        foreach (var node in Traverse(element))
        {
            if (node is not DomText text) { continue; }
            if (result.Length + text.Data.Length > MaxTextCharacters) { throw new ScriptLimitException("DOM textContent limit exceeded."); }
            result.Append(text.Data);
        }
        return result.ToString();
    }

    private DomElement[] SelectOptions(DomElement select)
    {
        var result = new List<DomElement>();
        var visited = 0;
        foreach (var node in Traverse(select))
        {
            cancellation.ThrowIfCancellationRequested();
            if (++visited > MaxNodes) { throw new ScriptLimitException("Select option traversal limit exceeded."); }
            if (node is DomElement { LocalName: "option" } option)
            {
                if (result.Count >= 1024) { throw new ScriptLimitException("Select option count limit exceeded."); }
                result.Add(option);
            }
        }
        return result.ToArray();
    }

    private string OptionValue(DomElement option)
    {
        var value = option.GetAttribute("value");
        if (value is not null) { return Observe(value)!; }
        var text = Text(option) ?? "";
        var normalized = string.Join(' ', text.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length > 8192) { throw new ScriptLimitException("Select option value limit exceeded."); }
        return Observe(normalized)!;
    }

    private bool IsOptionSelected(DomElement option)
    {
        if (option.LocalName != "option") { return false; }
        return optionSelectedness.TryGetValue(option, out var state)
            ? state.Selected : option.GetAttribute("selected") is not null;
    }

    private string SetOptionSelected(DomElement option, bool selected)
    {
        if (option.LocalName != "option") { return ""; }
        if (selected)
        {
            DomElement? select = null;
            for (var ancestor = option.ParentNode; ancestor is not null; ancestor = ancestor.ParentNode)
            {
                if (ancestor is DomElement { LocalName: "select" } found) { select = found; break; }
            }
            if (select is not null && select.GetAttribute("multiple") is null)
            {
                foreach (var sibling in SelectOptions(select))
                {
                    if (!ReferenceEquals(sibling, option))
                    {
                        if (!optionSelectedness.TryGetValue(sibling, out var siblingState))
                        {
                            siblingState = new(sibling.GetAttribute("selected") is not null);
                            optionSelectedness.Add(sibling, siblingState);
                        }
                        siblingState.Selected = false;
                        siblingState.Dirty = true;
                    }
                }
            }
        }
        if (!optionSelectedness.TryGetValue(option, out var state))
        {
            state = new(option.GetAttribute("selected") is not null);
            optionSelectedness.Add(option, state);
        }
        state.Selected = selected;
        state.Dirty = true;
        return "";
    }

    private string SelectValue(DomElement select)
    {
        if (select.LocalName != "select") { throw new InvalidOperationException("Illegal HTMLSelectElement receiver."); }
        foreach (var option in SelectOptions(select))
        {
            cancellation.ThrowIfCancellationRequested();
            if (IsOptionSelected(option)) { return OptionValue(option); }
        }
        return Observe("")!;
    }

    private string SetSelectValue(DomElement select, string value)
    {
        if (select.LocalName != "select") { throw new InvalidOperationException("Illegal HTMLSelectElement receiver."); }
        if (value.Length > 8192) { throw new ScriptLimitException("Select value input limit exceeded."); }
        var options = SelectOptions(select);
        var match = -1;
        var values = new string[options.Length];
        for (var index = 0; index < options.Length; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            values[index] = OptionValue(options[index]);
            if (match < 0 && values[index] == value) { match = index; }
        }
        for (var index = 0; index < options.Length; index++)
        { _ = SetOptionSelected(options[index], index == match); }
        return "";
    }

    private string Title()
    {
        var title = Descendants().FirstOrDefault(e => e.LocalName == "title");
        return string.Join(" ", (title is null ? "" : Text(title) ?? "")
            .Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries));
    }
    private string SetTitle(string value)
    {
        var title = Descendants().FirstOrDefault(e => e.LocalName == "title");
        if (title is not null) { _ = Text(title); }
        document.Title = value;
        return "";
    }
    private static string SetText(DomNode element, string value)
    {
        _ = Text(element);
        element.TextContent = value;
        return "";
    }
    private string Create(string kind, string value, string name = "")
    {
        if (nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        return Identity(kind switch
        {
            "element" => document.CreateElement(value),
            "text" => document.CreateTextNode(value),
            "comment" => document.CreateComment(value),
            "instruction" => document.CreateProcessingInstruction(name, value),
            _ => document.CreateDocumentFragment()
        });
    }
    private string SetAttribute(DomElement element, string name, string value)
    {
        CheckAttributeStorage(element, name, value);
        element.SetAttributeCancellable(name, value, cancellation);
        if (element.LocalName == "option" && name == "selected"
            && optionSelectedness.TryGetValue(element, out var selected) && !selected.Dirty)
        { selected.Selected = true; }
        return "";
    }
    private string Hidden(int handle)
    {
        var value = Element(handle).GetAttribute("hidden");
        return value is null ? "false" : AsciiEqualsIgnoreCase(value, "until-found") ? "until-found" : "true";
    }
    private string SetHiddenString(DomElement element, string value)
    {
        if (AsciiEqualsIgnoreCase(value, "until-found")) { return SetAttribute(element, "hidden", "until-found"); }
        return value.Length == 0 ? RemoveAttribute(element, "hidden") : SetAttribute(element, "hidden", "");
    }
    private string AttributeNames(DomElement element)
    {
        if (element.Attributes.Count > MaxAttributes)
        { throw new ScriptLimitException("DOM attribute name count limit exceeded."); }
        var result = new System.Text.StringBuilder();
        foreach (var name in element.Attributes.Keys)
        {
            cancellation.ThrowIfCancellationRequested();
            var prefix = name.Length.ToString(CultureInfo.InvariantCulture) + ":";
            if (result.Length + (long)prefix.Length + name.Length > MaxTextCharacters)
            { throw new ScriptLimitException("DOM attribute name result limit exceeded."); }
            result.Append(prefix); result.Append(name);
        }
        return Observe(result.ToString())!;
    }
    private static void CheckAttributeStorage(DomElement element, string name, string value)
    {
        var count = element.Attributes.Count;
        if (count > MaxAttributes) { throw new ScriptLimitException("DOM attribute count limit exceeded."); }
        long characters = 0;
        var replaced = false;
        foreach (var attribute in element.Attributes)
        {
            if (AsciiEquals(attribute.Key, name)) { replaced = true; continue; }
            characters += attribute.Key.Length + (long)attribute.Value.Length
                + element.AdditionalAttributeIdentityCharacters(attribute.Key);
            if (characters > MaxTextCharacters) { throw new ScriptLimitException("DOM attribute storage limit exceeded."); }
        }
        if (count + (replaced ? 0 : 1) > MaxAttributes || characters + name.Length + value.Length > MaxTextCharacters)
        { throw new ScriptLimitException("DOM attribute storage limit exceeded."); }
    }
    private string ToggleAttribute(DomElement element, string name, string force)
    {
        bool? forced = force switch
        {
            "" => null,
            "true" => true,
            "false" => false,
            _ => throw new InvalidOperationException("Invalid private attribute force.")
        };
        var present = element.GetAttribute(name) is not null;
        if (!present && forced != false) { CheckAttributeStorage(element, name, ""); }
        Budget((forced ?? !present) ? "true" : "false");
        return element.ToggleAttributeCancellable(name, forced, cancellation) ? "true" : "false";
    }
    private static bool AsciiEquals(string left, string right)
    {
        if (left.Length != right.Length) { return false; }
        for (var i = 0; i < left.Length; i++)
        {
            var c = right[i];
            if (left[i] != (c is >= 'A' and <= 'Z' ? c + 32 : c)) { return false; }
        }
        return true;
    }
    private static bool AsciiEqualsIgnoreCase(string left, string right)
    {
        if (left.Length != right.Length) { return false; }
        for (var i = 0; i < left.Length; i++)
        {
            var leftChar = left[i] is >= 'A' and <= 'Z' ? left[i] + 32 : left[i];
            var rightChar = right[i] is >= 'A' and <= 'Z' ? right[i] + 32 : right[i];
            if (leftChar != rightChar) { return false; }
        }
        return true;
    }
    private string RemoveAttribute(DomElement element, string name)
    {
        element.RemoveAttributeCancellable(name, cancellation);
        if (element.LocalName == "option" && name == "selected"
            && optionSelectedness.TryGetValue(element, out var selected) && !selected.Dirty)
        { selected.Selected = false; }
        return "";
    }
    private string CheckClassInput(int handle)
    {
        _ = Element(handle);
        return "";
    }
    private string ValidateNullNode(int handle)
    {
        _ = Node(handle);
        return "false";
    }
    private DomNode? InspectAncestors(DomNode node, DomNode? sought, bool root)
    {
        var count = 0;
        for (DomNode? current = node; current is not null; current = current.ParentNode)
        {
            cancellation.ThrowIfCancellationRequested();
            if (++count > MaxNodes) { throw new ScriptLimitException("DOM ancestor scan limit exceeded."); }
            if (root ? current.ParentNode is null : current == sought) { return current; }
        }
        return null;
    }
    private string ElementChildren(DomNode node, string operation)
    {
        if (node is not (DomDocument or DomElement or DomDocumentFragment))
        { throw new InvalidOperationException("Illegal ParentNode receiver."); }
        if (node.ChildNodes.Count > MaxNodes) { throw new ScriptLimitException("DOM child scan limit exceeded."); }
        DomElement? result = null;
        var count = 0;
        foreach (var child in node.ChildNodes)
        {
            cancellation.ThrowIfCancellationRequested();
            if (child is not DomElement element) { continue; }
            count++;
            if (operation == "first-element") { return Identity(element); }
            result = element;
        }
        return operation == "element-count" ? Observe(count.ToString(CultureInfo.InvariantCulture))! : Identity(result);
    }
    private string ElementSibling(DomNode node, bool previous)
    {
        if (node is not (DomElement or DomCharacterData))
        { throw new InvalidOperationException("Illegal NonDocumentTypeChildNode receiver."); }
        if (node.ParentNode is not { } parent) { return Identity(null); }
        if (parent.ChildNodes.Count > MaxNodes) { throw new ScriptLimitException("DOM sibling scan limit exceeded."); }
        DomElement? preceding = null;
        var found = false;
        foreach (var child in parent.ChildNodes)
        {
            cancellation.ThrowIfCancellationRequested();
            if (child == node)
            {
                if (previous) { return Identity(preceding); }
                found = true;
            }
            else if (child is DomElement element)
            {
                if (found) { return Identity(element); }
                preceding = element;
            }
        }
        return Identity(null);
    }
    private string Sibling(DomNode node, bool previous)
    {
        if (node.ParentNode?.ChildNodes.Count > MaxNodes) { throw new ScriptLimitException("DOM sibling scan limit exceeded."); }
        return Identity(previous ? node.PreviousSibling : node.NextSibling);
    }
    private string DocumentRoot(string operation)
    {
        if (document.ChildNodes.Count > MaxNodes || document.DocumentElement?.ChildNodes.Count > MaxNodes)
        { throw new ScriptLimitException("DOM document root scan limit exceeded."); }
        return Identity(operation switch
        {
            "document-element" => document.DocumentElement,
            "document-head" => document.Head,
            _ => document.Body
        });
    }
    private string DocumentDoctype()
    {
        if (document.ChildNodes.Count > MaxNodes)
        { throw new ScriptLimitException("DOM document doctype scan limit exceeded."); }
        return Identity(document.Doctype);
    }
    private string Connected(DomNode node)
    {
        CheckAncestors(node);
        return Observe(node.IsConnected ? "true" : "false")!;
    }
    private static void CheckAncestors(DomNode node)
    {
        var count = 0;
        for (DomNode? current = node; current is not null; current = current.ParentNode)
        {
            if (++count > MaxNodes) { throw new ScriptLimitException("DOM ancestor scan limit exceeded."); }
        }
    }
    private static string Mutate(string operation, DomNode parent, DomNode child, DomNode? reference)
    {
        CheckMutation(operation, parent, child, reference, split: false);
        switch (operation)
        {
            case "append": parent.AppendChild(child); break;
            case "insert": parent.InsertBefore(child, reference); break;
            case "remove": parent.RemoveChild(child); break;
            case "replace":
                if (reference is null) { throw new InvalidOperationException("replaceChild requires an existing child."); }
                parent.ReplaceChild(child, reference); break;
        }
        return "";
    }

    private static void CheckMutation(string operation, DomNode parent, DomNode child, DomNode? reference, bool split)
    {
        CheckAncestors(parent);
        _ = Traverse(parent).Count();
        _ = Traverse(child).Count();
        if (child.ParentNode?.ChildNodes.Count > MaxNodes) { throw new ScriptLimitException("DOM source child scan limit exceeded."); }
        if (operation is "append" or "insert" or "replace")
        {
            var destination = Traverse(parent).ToHashSet();
            if (operation == "replace" && reference is not null && child != reference)
            {
                destination.Remove(reference);
                foreach (var node in Traverse(reference)) { destination.Remove(node); }
            }
            if (child is not DomDocumentFragment) { Add(child); }
            foreach (var node in Traverse(child)) { Add(node); }
            if (split && destination.Count >= MaxNodes)
            { throw new ScriptLimitException("DOM destination subtree limit exceeded."); }
            void Add(DomNode node)
            {
                if (destination.Add(node) && destination.Count > MaxNodes)
                { throw new ScriptLimitException("DOM destination subtree limit exceeded."); }
            }
        }

    }

    private void CheckProjectedSurrounding(DomNode.MutationPlan plan, DomNode parent)
    {
        var ancestors = 0;
        for (DomNode? node = parent; node is not null; node = plan.Parent(node))
        {
            cancellation.ThrowIfCancellationRequested();
            if (++ancestors > MaxNodes) { throw new ScriptLimitException("DOM ancestor scan limit exceeded."); }
        }
        var pending = new Stack<DomNode>();
        var count = 0;
        Push(parent);
        while (pending.TryPop(out var node))
        {
            cancellation.ThrowIfCancellationRequested();
            count++;
            Push(node);
        }
        void Push(DomNode node)
        {
            var children = plan.Children(node);
            if ((long)pending.Count + children.Count + count > MaxNodes)
            { throw new ScriptLimitException("DOM destination subtree limit exceeded."); }
            for (var index = children.Count - 1; index >= 0; index--) { pending.Push(children[index]); }
        }
    }
    public void Dispose()
    {
        mutationObservers?.Dispose();
        observerList.Clear();
        lock (Owners) { Owners.Remove(document); }
        identities.Clear(); nodes.Clear(); walkers.Clear(); iterators.Clear(); ranges.Clear(); staticRanges.Clear(); invokeTraversalFilter = null;
    }

    private DomMutationObserver MutationObserver(int id)
        => id >= 0 && id < observerList.Count ? observerList[id]
            : throw new InvalidOperationException("Invalid private observer identity.");

    private string CreateMutationObserver()
    {
        var group = mutationObservers ?? throw new InvalidOperationException("Mutation observers are unavailable.");
        var id = observerList.Count;
        var result = Observe(id.ToString(CultureInfo.InvariantCulture))!;
        var observer = group.CreateObserver();
        observerList.Add(observer);
        return result;
    }

    private string ObserveMutation(int id, int target, int flags, string filter)
    {
        string[]? names = null;
        if ((flags & 64) != 0)
        {
            var parsed = new List<string>();
            var offset = 0;
            while (offset < filter.Length)
            {
                iteratorWork.Consume();
                var separator = filter.IndexOf(':', offset);
                if (separator < 0 || !int.TryParse(filter.AsSpan(offset, separator - offset),
                    NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                    || length < 0 || length > filter.Length - separator - 1)
                { throw new InvalidOperationException("Invalid private observer filter."); }
                parsed.Add(filter.Substring(separator + 1, length));
                offset = separator + 1 + length;
            }
            names = parsed.ToArray();
        }
        MutationObserver(id).ObserveWithOptionsCancellable(Node(target), new DomMutationObserverOptions
        {
            Attributes = (flags & 1) != 0,
            CharacterData = (flags & 2) != 0,
            ChildList = (flags & 4) != 0,
            Subtree = (flags & 8) != 0,
            AttributeOldValue = (flags & 16) != 0,
            CharacterDataOldValue = (flags & 32) != 0,
            AttributeFilter = names
        }, cancellation);
        return "";
    }

    private string DisconnectMutation(int id)
    {
        MutationObserver(id).Disconnect();
        return "";
    }

    private string SnapshotMutation(int id, bool notification)
    {
        var observer = MutationObserver(id);
        var records = observer.SnapshotRecordsCancellable(cancellation);
        var candidates = MutationCandidates(records);
        var reserved = ReserveRangeIdentities(candidates);
        string Id(DomNode? node)
        {
            if (node is null) { return ""; }
            if (node == document) { return "0:9"; }
            return WrapperIdentity(identities.TryGetValue(node, out var identity)
                ? identity : nodes.Count + reserved.IndexOf(node) + 1, node);
        }
        var data = records.Select(record =>
        {
            var type = record.Type == DomMutationRecordType.Attributes ? "attributes"
                : record.Type == DomMutationRecordType.CharacterData ? "characterData" : "childList";
            var added = record.ChildListRecord is { } child ? string.Join(',', child.AddedNodes.Select(Id)) : "";
            var removed = record.ChildListRecord is { } list ? string.Join(',', list.RemovedNodes.Select(Id)) : "";
            return "{\"type\":" + JsonText(type) + ",\"target\":" + JsonText(Id(record.Target))
                + ",\"added\":" + JsonText(added) + ",\"removed\":" + JsonText(removed)
                + ",\"previous\":" + JsonText(Id(record.ChildListRecord?.PreviousSibling))
                + ",\"next\":" + JsonText(Id(record.ChildListRecord?.NextSibling))
                + ",\"name\":" + JsonText(record.AttributeRecord?.AttributeName)
                + ",\"namespace\":" + JsonText(record.AttributeRecord?.AttributeNamespace)
                + ",\"old\":" + JsonText(record.AttributeRecord?.OldValue ?? record.CharacterDataRecord?.OldValue)
                + "}";
        });
        var result = "[" + string.Join(',', data) + "]";
        Budget(result);
        CheckWalkerDeadline();
        CommitRangeIdentities(candidates, reserved);
        if (notification) { observer.NotificationCheckpointCancellable(cancellation); }
        else { observer.TakeRecordsCancellable(cancellation); }
        return result;
    }

    private Action PrepareNativeRecords(IEnumerable<DomMutationRecord> records, Func<DomNode, DomDocument> projectedDocument)
    {
        try
        {
            var candidates = MutationCandidates(records);
            foreach (var node in candidates)
            {
                if (projectedDocument(node) != document)
                { throw new InvalidOperationException("Native observed record would leave the bound document."); }
            }
            var reserved = ReserveRangeIdentities(candidates, chargeText: false);
            var text = 0;
            for (var index = 0; index < reserved.Count; index++)
            { text += WrapperIdentity(nodes.Count + index + 1, reserved[index]).Length; }
            if (text > 4 * MaxTextCharacters - characters)
            { throw new ScriptLimitException("DOM callback text limit exceeded."); }
            nodes.EnsureCapacity(nodes.Count + reserved.Count);
            identities.EnsureCapacity(nodes.Count + reserved.Count);
            CheckNativeCheckpoint();
            // This storage-only commit follows the complete plan's last cancellation check.
            // No budget charges, cancellation checks or JavaScript entries occur here.
            return () =>
            {
                characters += text;
                CommitRangeIdentities(candidates, reserved);
            };
        }
        catch (Exception exception)
        {
            FailNative(exception);
            throw;
        }
    }

    private List<DomNode> MutationCandidates(IEnumerable<DomMutationRecord> records)
    {
        var candidates = new List<DomNode>();
        foreach (var record in records)
        {
            iteratorWork.Consume();
            candidates.Add(record.Target);
            if (record.ChildListRecord is { } child)
            {
                foreach (var node in child.AddedNodes) { iteratorWork.Consume(); candidates.Add(node); }
                foreach (var node in child.RemovedNodes) { iteratorWork.Consume(); candidates.Add(node); }
                if (child.PreviousSibling is { } previous) { candidates.Add(previous); }
                if (child.NextSibling is { } next) { candidates.Add(next); }
            }
        }
        return candidates;
    }

    private static string JsonText(string? value)
    {
        if (value is null) { return "null"; }
        var result = new StringBuilder(value.Length + 2).Append('"');
        foreach (var character in value)
        {
            if (character is '"' or '\\') { result.Append('\\').Append(character); }
            else if (character < 0x20 || char.IsSurrogate(character))
            { result.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture)); }
            else { result.Append(character); }
        }
        return result.Append('"').ToString();
    }

    private string CreateStaticRange(int start, int end, string startOffset, string endOffset)
    {
        var startNode = Node(start);
        var endNode = Node(end);
        var range = new DomStaticRange(startNode, uint.Parse(startOffset, NumberStyles.None, CultureInfo.InvariantCulture),
            endNode, uint.Parse(endOffset, NumberStyles.None, CultureInfo.InvariantCulture));
        if (staticRanges.Count >= MaxStaticRanges) { throw new ScriptLimitException("StaticRange retention limit exceeded."); }
        var identity = Observe(staticRanges.Count.ToString(CultureInfo.InvariantCulture))!;
        CheckWalkerDeadline();
        staticRanges.Add(range);
        return identity;
    }

    private string StaticRangeOperation(string operation, int handle)
    {
        if (handle < 0 || handle >= staticRanges.Count)
        { throw new InvalidOperationException("Invalid private StaticRange identity."); }
        var range = staticRanges[handle];
        CheckRangeNode(range.StartContainer);
        CheckRangeNode(range.EndContainer);
        CheckWalkerDeadline();
        return operation switch
        {
            "static-range-start-container" => Identity(range.StartContainer),
            "static-range-start-offset" => Observe(range.StartOffset.ToString(CultureInfo.InvariantCulture))!,
            "static-range-end-container" => Identity(range.EndContainer),
            "static-range-end-offset" => Observe(range.EndOffset.ToString(CultureInfo.InvariantCulture))!,
            "static-range-collapsed" => Observe(range.Collapsed ? "true" : "false")!,
            _ => throw new InvalidOperationException("Unknown private StaticRange operation.")
        };
    }

    private string CreateRange()
    {
        if (ranges.Count >= MaxRanges) { throw new ScriptLimitException("Range retention limit exceeded."); }
        var identity = Observe(ranges.Count.ToString(CultureInfo.InvariantCulture))!;
        CheckWalkerDeadline();
        ranges.Add(document.CreateRange());
        return identity;
    }

    private string? RangeOperation(string operation, int handle, int other, int reference, string name, string value)
    {
        if (handle < 0 || handle >= ranges.Count) { throw new InvalidOperationException("Invalid private Range identity."); }
        var range = ranges[handle];
        CheckRangeOwnership(range);
        switch (operation)
        {
            case "range-start-container": return Identity(range.StartContainer);
            case "range-start-offset": return Observe(range.StartOffset.ToString(CultureInfo.InvariantCulture));
            case "range-end-container": return Identity(range.EndContainer);
            case "range-end-offset": return Observe(range.EndOffset.ToString(CultureInfo.InvariantCulture));
            case "range-collapsed": return Observe(range.Collapsed ? "true" : "false");
            case "range-set-start":
            case "range-set-end":
                {
                    var node = Node(other);
                    var offset = uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
                    var candidates = operation == "range-set-start"
                        ? new[] { node, range.EndContainer } : [range.StartContainer, node];
                    var reservation = ReserveRangeIdentities(candidates);
                    if (operation == "range-set-start") { range.SetStart(node, offset); }
                    else { range.SetEnd(node, offset); }
                    CheckRangeOwnership(range);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    return "";
                }
            case "range-collapse":
                {
                    var toStart = name == "1";
                    var boundary = toStart ? range.StartContainer : range.EndContainer;
                    var reservation = ReserveRangeIdentities([boundary]);
                    range.Collapse(toStart);
                    CheckRangeOwnership(range);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    return "";
                }
            case "range-compare":
                {
                    if (reference < 0 || reference >= ranges.Count)
                    { throw new InvalidOperationException("Invalid private source Range identity."); }
                    var source = ranges[reference];
                    CheckRangeOwnership(source);
                    var comparison = unchecked((DomRangeBoundaryComparison)(ushort)other);
                    return Observe(range.CompareBoundaryPoints(comparison, source).ToString(CultureInfo.InvariantCulture));
                }
            case "range-set-start-before":
            case "range-set-start-after":
            case "range-set-end-before":
            case "range-set-end-after":
                {
                    var node = Node(other);
                    CheckRangeNode(node);
                    var parent = node.ParentNode;
                    var candidates = new List<DomNode>();
                    if (parent is not null)
                    {
                        candidates.Add(parent);
                        candidates.Add(operation is "range-set-start-before" or "range-set-start-after"
                            ? range.EndContainer : range.StartContainer);
                    }
                    var reservation = ReserveRangeIdentities(candidates);
                    switch (operation)
                    {
                        case "range-set-start-before": range.SetStartBefore(node); break;
                        case "range-set-start-after": range.SetStartAfter(node); break;
                        case "range-set-end-before": range.SetEndBefore(node); break;
                        default: range.SetEndAfter(node); break;
                    }
                    CheckRangeOwnership(range);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    return "";
                }
            case "range-select-node":
                {
                    var node = Node(other);
                    CheckRangeNode(node);
                    var parent = node.ParentNode;
                    var reservation = parent is null ? [] : ReserveRangeIdentities([parent]);
                    range.SelectNode(node);
                    CheckRangeOwnership(range);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    return "";
                }
            case "range-select-contents":
                {
                    var node = Node(other);
                    var reservation = ReserveRangeIdentities([node]);
                    range.SelectNodeContents(node);
                    CheckRangeOwnership(range);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    return "";
                }
            case "range-common-ancestor":
                return Identity(range.CommonAncestorContainer);
            case "range-stringify":
                return Observe(range.Stringify(length =>
                {
                    if (length > MaxTextCharacters) { throw new ScriptLimitException("Range stringification text limit exceeded."); }
                }));
            case "range-delete-contents":
                {
                    List<DomNode>? reservation = null;
                    range.DeleteContents(
                        node => reservation = ReserveRangeIdentities([node]),
                        length =>
                        {
                            if (length > MaxTextCharacters)
                            { throw new ScriptLimitException("Range deletion CharacterData storage limit exceeded."); }
                        },
                        CheckWalkerDeadline);
                    if (reservation is not null)
                    {
                        CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation);
                    }
                    return "";
                }
            case "range-insert-node":
                {
                    var node = Node(other);
                    List<DomNode>? reservation = null;
                    range.InsertNode(node,
                        (parent, child, text) =>
                        {
                            if (text is not null && text.Length > MaxTextCharacters)
                            { throw new ScriptLimitException("DOM Text split storage limit exceeded."); }
                            CheckMutation("insert", parent, child, null, text is not null);
                        },
                        (start, end) => reservation = ReserveRangeIdentities([start, end]),
                        CheckWalkerDeadline);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation
                        ?? throw new InvalidOperationException("Range insertion endpoints were not preflighted."));
                    return "";
                }
            case "range-clone-contents":
                {
                    if (nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
                    var copiedNodes = 1;
                    var fragment = range.CloneContents(node =>
                    {
                        if (++copiedNodes > MaxNodes) { throw new ScriptLimitException("DOM clone traversal limit exceeded."); }
                        CheckNodePayload(node);
                    }, cancellation);
                    CheckWalkerDeadline();
                    return Identity(fragment);
                }
            case "range-extract-contents":
                {
                    List<DomNode>? reservation = null;
                    var copiedNodes = 1;
                    var fragment = range.ExtractContents(node =>
                    {
                        if (++copiedNodes > MaxNodes) { throw new ScriptLimitException("DOM clone traversal limit exceeded."); }
                        CheckNodePayload(node);
                    }, (result, start, end) =>
                    {
                        reservation = ReserveRangeIdentities([result, start, end]);
                        CheckWalkerDeadline();
                    }, cancellation);
                    CommitRangeIdentities([fragment, range.StartContainer, range.EndContainer], reservation
                        ?? throw new InvalidOperationException("Range extraction identities were not preflighted."));
                    return WrapperIdentity(identities[fragment], fragment);
                }
            case "range-surround-contents":
                {
                    var node = Node(other);
                    List<DomNode>? reservation = null;
                    var copiedNodes = 1;
                    range.SurroundContents(node, clone =>
                    {
                        if (++copiedNodes > MaxNodes) { throw new ScriptLimitException("DOM clone traversal limit exceeded."); }
                        CheckNodePayload(clone);
                    }, (parent, child, text) =>
                    {
                        if (text is not null && text.Length > MaxTextCharacters)
                        { throw new ScriptLimitException("DOM Text split storage limit exceeded."); }
                        CheckAncestors(parent);
                        foreach (var descendant in Traverse(parent)) { cancellation.ThrowIfCancellationRequested(); }
                        foreach (var descendant in Traverse(child)) { cancellation.ThrowIfCancellationRequested(); }
                        if (child.ParentNode?.ChildNodes.Count > MaxNodes)
                        { throw new ScriptLimitException("DOM source child scan limit exceeded."); }
                    }, (plan, parent, _) =>
                    {
                        CheckProjectedSurrounding(plan, parent);
                        reservation = ReserveRangeIdentities([parent]);
                        CheckWalkerDeadline();
                    }, cancellation);
                    CommitRangeIdentities([range.StartContainer, range.EndContainer], reservation
                        ?? throw new InvalidOperationException("Range surrounding endpoints were not preflighted."));
                    return "";
                }
            case "range-contextual-fragment":
                {
                    if (nodes.Count >= MaxHandles) { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
                    var context = range.StartContainer switch
                    {
                        DomElement element => element,
                        DomText or DomComment => range.StartContainer.ParentNode as DomElement,
                        _ => null
                    };
                    if (context is null || context is { LocalName: "html", NamespaceUri: DomElement.HtmlNamespace })
                    { context = document.CreateElement("body"); }
                    DomDocumentFragment fragment;
                    try { fragment = ParseMarkupFragment(value, context, "createContextualFragment"); }
                    catch (HtmlLimitException exception) { throw new ScriptLimitException(exception.Message, exception); }
                    CheckWalkerDeadline();
                    return Identity(fragment);
                }
            case "range-is-point":
                {
                    var node = Node(other);
                    CheckRangeNode(node);
                    var offset = uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
                    return Observe(range.IsPointInRange(node, offset) ? "true" : "false");
                }
            case "range-compare-point":
                {
                    var node = Node(other);
                    CheckRangeNode(node);
                    var offset = uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
                    return Observe(range.ComparePoint(node, offset).ToString(CultureInfo.InvariantCulture));
                }
            case "range-intersects":
                {
                    var node = Node(other);
                    CheckRangeNode(node);
                    return Observe(range.IntersectsNode(node) ? "true" : "false");
                }
            case "range-detach":
                range.Detach();
                return "";
            case "range-clone":
                {
                    if (ranges.Count >= MaxRanges) { throw new ScriptLimitException("Range retention limit exceeded."); }
                    var identity = Observe(ranges.Count.ToString(CultureInfo.InvariantCulture))!;
                    var reservation = ReserveRangeIdentities([range.StartContainer, range.EndContainer]);
                    CheckWalkerDeadline();
                    var clone = range.CloneRange();
                    CommitRangeIdentities([clone.StartContainer, clone.EndContainer], reservation);
                    ranges.Add(clone);
                    return identity;
                }
            default: throw new InvalidOperationException("Unknown private Range operation.");
        }
    }

    private void CheckRangeOwnership(DomRange range)
    {
        if (range.RegisteredDocument != document)
        { throw new InvalidOperationException("Range was adopted into another document."); }
        CheckRangeNode(range.StartContainer);
        CheckRangeNode(range.EndContainer);
    }

    private void CheckRangeNode(DomNode node)
    {
        if (node != document && node.OwnerDocument != document)
        { throw new InvalidOperationException("Range boundary was adopted into another document."); }
    }

    private List<DomNode> ReserveRangeIdentities(IEnumerable<DomNode> candidates, bool chargeText = true)
    {
        var additions = new List<DomNode>();
        foreach (var node in candidates)
        {
            CheckRangeNode(node);
            if (node != document && !identities.ContainsKey(node) && !additions.Contains(node))
            { additions.Add(node); }
        }
        if (nodes.Count + additions.Count > MaxHandles)
        { throw new ScriptLimitException("DOM wrapper identity limit exceeded."); }
        if (chargeText)
        {
            for (var index = 0; index < additions.Count; index++)
            { Budget(WrapperIdentity(nodes.Count + index + 1, additions[index])); }
        }
        return additions;
    }

    private void CommitRangeIdentities(IEnumerable<DomNode> endpoints, List<DomNode> reserved)
    {
        foreach (var node in endpoints)
        {
            if (node == document || identities.ContainsKey(node)) { continue; }
            if (!reserved.Contains(node))
            { throw new InvalidOperationException("Range endpoint identity was not preflighted."); }
            nodes.Add(node);
            identities.Add(node, nodes.Count);
        }
    }

    internal const string Bootstrap = """
        ((events, lifecycle, installClasses, documentUrl, hasBaseUrlProvider, microtasks) => {
            const bridge = globalThis.__visualwebDom;
            delete globalThis.__visualwebDom;
            const apply = Function.prototype.call.bind(Function.prototype.call);
            const slice = String.prototype.slice, indexOf = String.prototype.indexOf,
                includes = Array.prototype.includes;
            const string = String, charCodeAt = String.prototype.charCodeAt;
            const TypeErrorCtor = TypeError, SyntaxErrorCtor = SyntaxError;
            const create = Object.create, define = Object.defineProperty, freeze = Object.freeze;
            // Snapshot publication must not consult inherited descriptor fields.
            const defineSnapshotValue = (target, key, value, mutable = false) => {
                const descriptor = create(null);
                descriptor.value = value; descriptor.enumerable = true;
                descriptor.writable = descriptor.configurable = mutable;
                define(target, key, descriptor);
            };
            const jsonParse = JSON.parse, isArray = Array.isArray;
            const tryReserve = microtasks && microtasks.tryReserve;
            let notificationQueued = false, reservation = null, callDepth = 0, notifyMutations;
            const pendingObservers = create(null), observerState = create(null);
            const map = new Map(), brands = new WeakMap(), elementBrands = new WeakMap(), parentBrands = new WeakMap(),
                characterBrands = new WeakMap(), textBrands = new WeakMap(), instructionBrands = new WeakMap(),
                childBrands = new WeakMap(), doctypeBrands = new WeakMap(), hyperlinkBrands = new WeakMap(),
                baseBrands = new WeakMap(), rangeBrands = new WeakMap(), staticRangeBrands = new WeakMap(),
                formStateByElement = new WeakMap();
            const hydratedFormStates = [];
            const currentRadioGroup = state => {
                const id = elementBrand(state.element);
                const name = call('attribute-get', id, '', -1, -1, 'name') ?? '';
                if (name.length === 0) return `control:${state.id}`;
                let owner = null;
                const explicit = call('attribute-get', id, '', -1, -1, 'form');
                let root = state.element;
                let node = wrap(call('parent', id));
                while (node) {
                    if (node === document) { root = document; break; }
                    root = node;
                    if (explicit === null && owner === null
                        && call('local-name', elementBrand(node)) === 'form') owner = node;
                    node = wrap(call('parent', elementBrand(node)));
                }
                if (explicit !== null) {
                    const candidate = wrap(call('lookup', 0, explicit));
                    if (candidate && call('local-name', elementBrand(candidate)) === 'form') owner = candidate;
                }
                return `${root === document ? 0 : elementBrand(root)}:${owner ? elementBrand(owner) : 0}:${name.length}:${name}`;
            };
            const Range = function(){
                if (!new.target) throw new TypeErrorCtor('Range constructor requires new');
                return createRangeFacade();
            },
                rangePrototype = Range.prototype;
            const StaticRange = function(init) {
                if (!new.target) throw new TypeErrorCtor('StaticRange constructor requires new');
                required(arguments.length, 1);
                if (init == null || (typeof init !== 'object' && typeof init !== 'function'))
                    throw new TypeErrorCtor('StaticRange requires a dictionary');
                const endNode = init.endContainer;
                if (endNode === undefined) throw new TypeErrorCtor('Missing endContainer');
                const endId = brand(endNode), rawEnd = init.endOffset;
                if (rawEnd === undefined) throw new TypeErrorCtor('Missing endOffset');
                const endOffset = (+rawEnd) >>> 0, startNode = init.startContainer;
                if (startNode === undefined) throw new TypeErrorCtor('Missing startContainer');
                const startId = brand(startNode), rawStart = init.startOffset;
                if (rawStart === undefined) throw new TypeErrorCtor('Missing startOffset');
                const startOffset = (+rawStart) >>> 0;
                const id = +call('static-range-create', startId, string(startOffset), endId, -1, string(endOffset));
                const result = create(staticRangePrototype);
                apply(brandSet, staticRangeBrands, result, id);
                return result;
            }, staticRangePrototype = StaticRange.prototype;
            const mapGet = Map.prototype.get, mapSet = Map.prototype.set;
            const brandGet = WeakMap.prototype.get, brandSet = WeakMap.prototype.set;
            const walkerFilters = new Map(), filterErrors = create(null);
            const document = create(null), prototype = create(null), nodePrototype = create(null),
                hyperlinkPrototype = create(prototype), basePrototype = create(prototype);
            apply(brandSet, brands, document, 0);
            apply(brandSet, parentBrands, document, 0);
            const nodeFilter = create(null);
            for (const [name, value] of [
                ['FILTER_ACCEPT', 1], ['FILTER_REJECT', 2], ['FILTER_SKIP', 3],
                ['SHOW_ALL', 0xFFFFFFFF], ['SHOW_ELEMENT', 0x1], ['SHOW_ATTRIBUTE', 0x2],
                ['SHOW_TEXT', 0x4], ['SHOW_CDATA_SECTION', 0x8], ['SHOW_ENTITY_REFERENCE', 0x10],
                ['SHOW_ENTITY', 0x20], ['SHOW_PROCESSING_INSTRUCTION', 0x40], ['SHOW_COMMENT', 0x80],
                ['SHOW_DOCUMENT', 0x100], ['SHOW_DOCUMENT_TYPE', 0x200],
                ['SHOW_DOCUMENT_FRAGMENT', 0x400], ['SHOW_NOTATION', 0x800]
            ]) define(nodeFilter, name, {value, enumerable: true});
            define(globalThis, 'NodeFilter', {value: freeze(nodeFilter), enumerable: true});
            const call = (operation, handle, value = '', other = -1, reference = -1, name = '') => {
                if (tryReserve && callDepth === 0 && !notificationQueued) reservation = tryReserve();
                ++callDepth;
                let result;
                try {
                    result = bridge(operation, handle, other, reference, name, value,
                        notificationQueued || reservation !== null ? 1 : 0);
                    const separator = apply(indexOf, result, '|');
                    const dirty = apply(slice, result, 0, separator);
                    result = apply(slice, result, separator + 1);
                    if (dirty) {
                        let start = 0;
                        while (start < dirty.length) {
                            let end = apply(indexOf, dirty, ',', start);
                            if (end < 0) end = dirty.length;
                            pendingObservers[+apply(slice, dirty, start, end)] = true;
                            start = end + 1;
                        }
                        if (!notificationQueued) {
                            notificationQueued = true;
                            reservation.commit(notifyMutations);
                            reservation = null;
                        }
                    }
                } finally {
                    if (--callDepth === 0 && reservation !== null) {
                        reservation.cancel();
                        reservation = null;
                    }
                }
                if (result[0] === 'n') return null;
                if (result[0] === 's') throw new SyntaxErrorCtor(apply(slice, result, 7));
                if (result[0] === 'u') throw new TypeErrorCtor('Unsupported HTML: ' + apply(slice, result, 12));
                if (result[0] === 't') {
                    const identity = +apply(slice, result, 6);
                    const exception = filterErrors[identity];
                    delete filterErrors[identity];
                    throw exception;
                }
                if (result[0] !== 'o') throw new TypeErrorCtor(apply(slice, result, 6));
                return apply(slice, result, 3);
            };
            const isTextInputValueKind = kind => kind === 'text' || kind === 'search' || kind === 'tel'
                || kind === 'url' || kind === 'password';
            const isTextValueKind = kind => isTextInputValueKind(kind) || kind === 'textarea';
            const textControlDefaultValue = (id, kind) => kind === 'textarea'
                ? (call('text-get', id) ?? '').replace(/\r\n?/g, '\n')
                : call('attribute-get', id, '', -1, -1, 'value') ?? '';
            const refreshPristineTextControlValue = (state, id) => {
                if (!state.dirty && isTextValueKind(state.kind))
                    state.value = textControlDefaultValue(id, state.kind);
                return state.value;
            };
            const brand = receiver => {
                const id = apply(brandGet, brands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal Node receiver');
                return id;
            };
            const documentBrand = receiver => {
                if (receiver !== document) throw new TypeErrorCtor('Illegal Document receiver');
            };
            const elementBrand = receiver => {
                const id = apply(brandGet, elementBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal Element receiver');
                return id;
            };
            const hyperlinkBrand = receiver => {
                const id = apply(brandGet, hyperlinkBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal HTMLHyperlinkElementUtils receiver');
                return id;
            };
            const baseBrand = receiver => {
                const id = apply(brandGet, baseBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal HTMLBaseElement receiver');
                return id;
            };
            const usv = value => {
                if (typeof value === 'symbol') throw new TypeErrorCtor('Cannot convert a Symbol value to a string');
                const text = string(value);
                let result = '';
                for (let i=0;i<text.length;++i) {
                    const first = apply(charCodeAt, text, i);
                    if (first >= 0xD800 && first <= 0xDBFF) {
                        if (i + 1 < text.length) {
                            const second = apply(charCodeAt, text, i + 1);
                            if (second >= 0xDC00 && second <= 0xDFFF) {
                                result += text[i] + text[++i]; continue;
                            }
                        }
                        result += '\uFFFD';
                    } else if (first >= 0xDC00 && first <= 0xDFFF) result += '\uFFFD';
                    else result += text[i];
                }
                if (result.length > 65536) throw new TypeErrorCtor('DOM string limit exceeded');
                return result;
            };
            const parentBrand = receiver => {
                const id = apply(brandGet, parentBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal ParentNode receiver');
                return id;
            };
            const characterBrand = receiver => {
                const id = apply(brandGet, characterBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal CharacterData receiver');
                return id;
            };
            const textBrand = receiver => {
                const id = apply(brandGet, textBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal Text receiver');
                return id;
            };
            const instructionBrand = receiver => {
                const id = apply(brandGet, instructionBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal ProcessingInstruction receiver');
                return id;
            };
            const childBrand = receiver => {
                const id = apply(brandGet, childBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal ChildNode receiver');
                return id;
            };
            const doctypeBrand = receiver => {
                const id = apply(brandGet, doctypeBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal DocumentType receiver');
                return id;
            };
            const required = (count, minimum) => {
                if (count < minimum) throw new TypeErrorCtor('Not enough arguments');
            };
            if (events) events('register', document, () => null, () => call('node-type', 0));
            if (lifecycle) events('document', document);
            const wrap = value => {
                if (!value) return null;
                const separator = apply(indexOf, value, ':');
                const handle = +apply(slice, value, 0, separator);
                if (handle === 0) return document;
                let wrapper = apply(mapGet, map, handle);
                if (!wrapper) {
                    const type = +apply(slice, value, separator + 1);
                    wrapper = create(type === 12 || type === 13 ? hyperlinkPrototype
                        : type === 14 ? basePrototype : type === 1 ? prototype : nodePrototype);
                    apply(brandSet, brands, wrapper, handle);
                    if (type === 1 || type === 12 || type === 13 || type === 14)
                        apply(brandSet, elementBrands, wrapper, handle);
                    if (type === 12 || type === 13) apply(brandSet, hyperlinkBrands, wrapper, handle);
                    if (type === 14) apply(brandSet, baseBrands, wrapper, handle);
                    if (type === 1 || type === 11 || type === 12 || type === 13 || type === 14)
                        apply(brandSet, parentBrands, wrapper, handle);
                    if (type === 3 || type === 7 || type === 8) apply(brandSet, characterBrands, wrapper, handle);
                    if (type === 3) apply(brandSet, textBrands, wrapper, handle);
                    if (type === 7) apply(brandSet, instructionBrands, wrapper, handle);
                    if (type === 10) apply(brandSet, doctypeBrands, wrapper, handle);
                    if (type === 1 || type === 3 || type === 7 || type === 8 || type === 10 ||
                        type === 12 || type === 13 || type === 14)
                        apply(brandSet, childBrands, wrapper, handle);
                    apply(mapSet, map, handle, wrapper);
                    if (events) events('register', wrapper, () => wrap(call('parent', handle)), () => call('node-type', handle));
                }
                return wrapper;
            };
            const rangeFacade = id => {
                const range = create(rangePrototype);
                apply(brandSet, rangeBrands, range, id);
                return range;
            };
            const createRangeFacade = () => rangeFacade(+call('range-create', 0));
            const walkerBrands = new WeakMap(), walkerPrototype = create(null);
            const walkerBrand = receiver => {
                const id = apply(brandGet, walkerBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal TreeWalker receiver');
                return id;
            };
            for (const [property, operation] of [
                ['root', 'walker-root'], ['currentNode', 'walker-current']
            ]) {
                const descriptor = {enumerable: true, get() {return wrap(call(operation, walkerBrand(this)));}};
                if (property === 'currentNode') descriptor.set = function(value) {
                    const id = walkerBrand(this), node = brand(value);
                    call('walker-set', id, '', node);
                };
                define(walkerPrototype, property, descriptor);
            }
            define(walkerPrototype, 'whatToShow', {enumerable: true,
                get() {return +call('walker-mask', walkerBrand(this));}});
            define(walkerPrototype, 'filter', {enumerable: true,
                get() {
                    const id = walkerBrand(this);
                    call('walker-filter', id);
                    return apply(mapGet, walkerFilters, id) ?? null;
                }});
            for (const [method, operation] of [
                ['parentNode', 'walker-parent'], ['firstChild', 'walker-first-child'],
                ['lastChild', 'walker-last-child'], ['previousSibling', 'walker-previous-sibling'],
                ['nextSibling', 'walker-next-sibling'], ['previousNode', 'walker-previous-node'],
                ['nextNode', 'walker-next-node']
            ]) define(walkerPrototype, method, {enumerable: true, value: function() {
                return wrap(call(operation, walkerBrand(this)));
            }});
            freeze(walkerPrototype);
            const iteratorBrands = new WeakMap(), iteratorPrototype = create(null);
            const iteratorBrand = receiver => {
                const id = apply(brandGet, iteratorBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal NodeIterator receiver');
                return id;
            };
            for (const [property, operation] of [
                ['root', 'iterator-root'], ['referenceNode', 'iterator-reference']
            ]) define(iteratorPrototype, property, {enumerable: true,
                get() {return wrap(call(operation, iteratorBrand(this)));}});
            define(iteratorPrototype, 'pointerBeforeReferenceNode', {enumerable: true,
                get() {return call('iterator-pointer', iteratorBrand(this)) === 'true';}});
            define(iteratorPrototype, 'whatToShow', {enumerable: true,
                get() {return +call('iterator-mask', iteratorBrand(this));}});
            define(iteratorPrototype, 'filter', {enumerable: true, get() {
                const id = iteratorBrand(this);
                call('iterator-filter', id);
                return apply(mapGet, walkerFilters, -id - 1) ?? null;
            }});
            for (const [method, operation] of [
                ['nextNode', 'iterator-next'], ['previousNode', 'iterator-previous']
            ]) define(iteratorPrototype, method, {enumerable: true, value: function() {
                return wrap(call(operation, iteratorBrand(this)));
            }});
            define(iteratorPrototype, 'detach', {enumerable: true, value: function() {
                call('iterator-detach', iteratorBrand(this));
            }});
            freeze(iteratorPrototype);
            const rangeBrand = receiver => {
                const id = apply(brandGet, rangeBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal Range receiver');
                return id;
            };
            const staticRangeBrand = receiver => {
                const id = apply(brandGet, staticRangeBrands, receiver);
                if (id === undefined) throw new TypeErrorCtor('Illegal StaticRange receiver');
                return id;
            };
            define(staticRangePrototype, Symbol.toStringTag, {value: 'StaticRange'});
            for (const [property, operation] of [
                ['startContainer', 'static-range-start-container'], ['startOffset', 'static-range-start-offset'],
                ['endContainer', 'static-range-end-container'], ['endOffset', 'static-range-end-offset'],
                ['collapsed', 'static-range-collapsed']
            ]) define(staticRangePrototype, property, {enumerable: true, get() {
                const result = call(operation, staticRangeBrand(this));
                return property === 'startContainer' || property === 'endContainer'
                    ? wrap(result) : property === 'collapsed' ? result === 'true' : +result;
            }});
            freeze(staticRangePrototype);
            freeze(StaticRange);
            define(rangePrototype, Symbol.toStringTag, {value: 'Range'});
            for (const [property, operation] of [
                ['startContainer', 'range-start-container'], ['startOffset', 'range-start-offset'],
                ['endContainer', 'range-end-container'], ['endOffset', 'range-end-offset'],
                ['collapsed', 'range-collapsed'], ['commonAncestorContainer', 'range-common-ancestor']
            ]) define(rangePrototype, property, {enumerable: true, get() {
                const result = call(operation, rangeBrand(this));
                return property === 'startContainer' || property === 'endContainer'
                    || property === 'commonAncestorContainer'
                    ? wrap(result) : property === 'collapsed' ? result === 'true' : +result;
            }});
            for (const [name, value] of [
                ['START_TO_START', 0], ['START_TO_END', 1], ['END_TO_END', 2], ['END_TO_START', 3]
            ]) {
                define(rangePrototype, name, {value, enumerable: true});
                define(Range, name, {value, enumerable: true});
            }
            define(rangePrototype, 'setStart', {enumerable: true, value: function(node, offset) {
                const id = rangeBrand(this); required(arguments.length, 2);
                const nodeId = brand(node), convertedOffset = (+offset) >>> 0;
                call('range-set-start', id, string(convertedOffset), nodeId);
            }});
            define(rangePrototype, 'setEnd', {enumerable: true, value: function(node, offset) {
                const id = rangeBrand(this); required(arguments.length, 2);
                const nodeId = brand(node), convertedOffset = (+offset) >>> 0;
                call('range-set-end', id, string(convertedOffset), nodeId);
            }});
            for (const [method, operation] of [
                ['setStartBefore', 'range-set-start-before'], ['setStartAfter', 'range-set-start-after'],
                ['setEndBefore', 'range-set-end-before'], ['setEndAfter', 'range-set-end-after'],
                ['selectNode', 'range-select-node'], ['selectNodeContents', 'range-select-contents']
            ]) define(rangePrototype, method, {enumerable: true, value: function(node) {
                const id = rangeBrand(this); required(arguments.length, 1);
                call(operation, id, '', brand(node));
            }});
            define(rangePrototype, 'collapse', {enumerable: true, value: function() {
                const id = rangeBrand(this);
                const toStart = arguments[0];
                const converted = toStart === undefined ? false : !!toStart;
                call('range-collapse', id, '', -1, -1, converted ? '1' : '0');
            }});
            define(rangePrototype, 'compareBoundaryPoints', {enumerable: true, value: function(how, sourceRange) {
                const id = rangeBrand(this); required(arguments.length, 2);
                const convertedHow = (+how) & 0xFFFF, sourceId = rangeBrand(sourceRange);
                return +call('range-compare', id, '', convertedHow, sourceId);
            }});
            define(rangePrototype, 'cloneRange', {enumerable: true, value: function() {
                return rangeFacade(+call('range-clone', rangeBrand(this)));
            }});
            define(rangePrototype, 'detach', {enumerable: true, value: function() {
                call('range-detach', rangeBrand(this));
            }});
            define(rangePrototype, 'isPointInRange', {enumerable: true, value: function(node, offset) {
                const id = rangeBrand(this); required(arguments.length, 2);
                const nodeId = brand(node), convertedOffset = (+offset) >>> 0;
                return call('range-is-point', id, string(convertedOffset), nodeId) === 'true';
            }});
            define(rangePrototype, 'comparePoint', {enumerable: true, value: function(node, offset) {
                const id = rangeBrand(this); required(arguments.length, 2);
                const nodeId = brand(node), convertedOffset = (+offset) >>> 0;
                return +call('range-compare-point', id, string(convertedOffset), nodeId);
            }});
            define(rangePrototype, 'intersectsNode', {enumerable: true, value: function(node) {
                const id = rangeBrand(this); required(arguments.length, 1);
                return call('range-intersects', id, '', brand(node)) === 'true';
            }});
            define(rangePrototype, 'toString', {enumerable: true, value: function() {
                return call('range-stringify', rangeBrand(this));
            }});
            define(rangePrototype, 'deleteContents', {enumerable: true, value: function() {
                call('range-delete-contents', rangeBrand(this));
            }});
            define(rangePrototype, 'insertNode', {enumerable: true, value: function(node) {
                const id = rangeBrand(this); required(arguments.length, 1);
                call('range-insert-node', id, '', brand(node));
            }});
            define(rangePrototype, 'cloneContents', {enumerable: true, value: function() {
                return wrap(call('range-clone-contents', rangeBrand(this)));
            }});
            define(rangePrototype, 'extractContents', {enumerable: true, value: function() {
                return wrap(call('range-extract-contents', rangeBrand(this)));
            }});
            define(rangePrototype, 'surroundContents', {enumerable: true, value: function(node) {
                const id = rangeBrand(this); required(arguments.length, 1);
                call('range-surround-contents', id, '', brand(node));
            }});
            define(rangePrototype, 'createContextualFragment', {enumerable: true, value: function(markup) {
                const id = rangeBrand(this); required(arguments.length, 1);
                return wrap(call('range-contextual-fragment', id, `${markup}`));
            }});
            freeze(rangePrototype);
            freeze(Range);
            const lists = new WeakMap(), listPrototype = create(null);
            const listBrand = receiver => {
                const values = apply(brandGet, lists, receiver);
                if (!values) throw new TypeErrorCtor('Illegal NodeList receiver');
                return values;
            };
            define(listPrototype, 'length', {enumerable: true, get() {return listBrand(this).length;}});
            define(listPrototype, 'item', {enumerable: true, value: function(index) {
                const values = listBrand(this); required(arguments.length, 1);
                return values[(+index) >>> 0] ?? null;
            }});
            define(listPrototype, 'forEach', {enumerable: true, value: function(callback, receiver) {
                const values = listBrand(this);
                if (typeof callback !== 'function') throw new TypeErrorCtor('NodeList forEach requires a callable callback');
                for (let i=0; i<values.length; ++i) apply(callback, receiver, values[i], i, this);
            }});
            const values = function() {
                const items = listBrand(this);
                return (function*(){for(let i=0;i<items.length;++i)yield items[i];})();
            };
            define(listPrototype, 'values', {enumerable: true, value: values});
            define(listPrototype, Symbol.iterator, {value: values});
            define(listPrototype, 'keys', {enumerable: true, value: function() {
                const items = listBrand(this);
                return (function*(){for(let i=0;i<items.length;++i)yield i;})();
            }});
            define(listPrototype, 'entries', {enumerable: true, value: function() {
                const items = listBrand(this);
                return (function*(){for(let i=0;i<items.length;++i)yield [i,items[i]];})();
            }});
            freeze(listPrototype);
            const nodeList = text => {
                const result = create(listPrototype), items = create(null);
                items.length = 0;
                if (text) {
                    let offset = 0;
                    while (offset < text.length) {
                        let end = apply(indexOf, text, ',', offset);
                        if (end < 0) end = text.length;
                        const node = wrap(apply(slice, text, offset, end));
                        const i = items.length;
                        items[items.length++] = node;
                        defineSnapshotValue(result, i, node);
                        offset = end + 1;
                    }
                }
                apply(brandSet, lists, result, items);
                return freeze(result);
            };
            if (microtasks) {
                const observerBrands = new WeakMap(), recordBrands = new WeakMap();
                const recordPrototype = create(null);
                const observerBrand = receiver => {
                    const state = apply(brandGet, observerBrands, receiver);
                    if (state === undefined) throw new TypeErrorCtor('Illegal MutationObserver receiver');
                    return state;
                };
                const recordBrand = receiver => {
                    const state = apply(brandGet, recordBrands, receiver);
                    if (state === undefined) throw new TypeErrorCtor('Illegal MutationRecord receiver');
                    return state;
                };
                for (const field of ['type', 'target', 'addedNodes', 'removedNodes',
                    'previousSibling', 'nextSibling', 'attributeName', 'attributeNamespace', 'oldValue']) {
                    define(recordPrototype, field, {enumerable: true, get() { return recordBrand(this)[field]; }});
                }
                freeze(recordPrototype);
                const makeRecords = data => {
                    const input = jsonParse(data), output = [];
                    for (let i = 0; i < input.length; ++i) {
                        const item = input[i], record = create(recordPrototype), values = create(null);
                        values.type = item.type; values.target = wrap(item.target);
                        values.addedNodes = nodeList(item.added); values.removedNodes = nodeList(item.removed);
                        values.previousSibling = wrap(item.previous); values.nextSibling = wrap(item.next);
                        values.attributeName = item.name; values.attributeNamespace = item.namespace; values.oldValue = item.old;
                        apply(brandSet, recordBrands, record, values);
                        defineSnapshotValue(output, i, record, true);
                    }
                    return output;
                };
                notifyMutations = () => {
                    notificationQueued = false;
                    const snapshot = create(null);
                    for (let i = 0; i < 64; ++i) {
                        if (pendingObservers[i]) { snapshot[i] = true; delete pendingObservers[i]; }
                    }
                    for (let i = 0; i < 64; ++i) if (snapshot[i]) {
                        const state = observerState[i];
                        const records = makeRecords(call('observer-notify', i));
                        if (records.length) apply(state.callback, state.observer, records, state.observer);
                    }
                };
                const MutationObserver = function(callback) {
                    if (!new.target) throw new TypeErrorCtor('MutationObserver constructor requires new');
                    required(arguments.length, 1);
                    if (typeof callback !== 'function') throw new TypeErrorCtor('MutationObserver callback must be callable');
                    const id = +call('observer-create', 0);
                    const state = {id, callback, observer: this};
                    apply(brandSet, observerBrands, this, state);
                    observerState[id] = state;
                };
                const observerPrototype = MutationObserver.prototype;
                define(observerPrototype, 'observe', {enumerable: true, value: function(target, options) {
                    const state = observerBrand(this); required(arguments.length, 2);
                    const targetId = brand(target);
                    if (options == null) options = {};
                    if (typeof options !== 'object' && typeof options !== 'function')
                        throw new TypeErrorCtor('MutationObserver options must be a dictionary');
                    const rawFilter = options.attributeFilter;
                    let filter = '', filterPresent = rawFilter !== undefined, count = 0, characters = 0;
                    if (filterPresent) {
                        if (rawFilter === null || (typeof rawFilter !== 'object' && typeof rawFilter !== 'function'))
                            throw new TypeErrorCtor('MutationObserver attributeFilter must be an object');
                        for (const entry of rawFilter) {
                            const text = `${entry}`;
                            if (++count > 64 || (characters += text.length) > 4096)
                                call('observer-filter-limit', state.id);
                            filter += text.length + ':' + text;
                        }
                    }
                    const rawAttributeOld = options.attributeOldValue;
                    const rawAttributes = options.attributes;
                    const rawCharacter = options.characterData;
                    const rawCharacterOld = options.characterDataOldValue;
                    const rawChild = options.childList;
                    const rawSubtree = options.subtree;
                    const attributeOld = !!rawAttributeOld, characterOld = !!rawCharacterOld;
                    const attributes = rawAttributes === undefined ? rawAttributeOld !== undefined || filterPresent : !!rawAttributes;
                    const character = rawCharacter === undefined ? rawCharacterOld !== undefined : !!rawCharacter;
                    const child = !!rawChild;
                    if ((!attributes && !character && !child) || (!attributes && (attributeOld || filterPresent)) ||
                        (!character && characterOld)) throw new TypeErrorCtor('Invalid MutationObserver options');
                    const flags = (attributes ? 1 : 0) | (character ? 2 : 0) | (child ? 4 : 0) |
                        (rawSubtree ? 8 : 0) | (attributeOld ? 16 : 0) | (characterOld ? 32 : 0) |
                        (filterPresent ? 64 : 0);
                    call('observer-observe', state.id, filter, targetId, flags);
                }});
                define(observerPrototype, 'disconnect', {enumerable: true, value: function() {
                    call('observer-disconnect', observerBrand(this).id);
                }});
                define(observerPrototype, 'takeRecords', {enumerable: true, value: function() {
                    return makeRecords(call('observer-take', observerBrand(this).id));
                }});
                freeze(observerPrototype);
                define(globalThis, 'MutationObserver', {value: MutationObserver, writable: true, configurable: true});
                const MutationRecord = function() { throw new TypeErrorCtor('Illegal constructor'); };
                MutationRecord.prototype = recordPrototype;
                define(globalThis, 'MutationRecord', {value: MutationRecord, writable: true, configurable: true});
            }
            const installQueries = target => {
                define(target, 'querySelector', {enumerable: true, value: function(selectors) {
                    const id = parentBrand(this); required(arguments.length, 1);
                    return wrap(call('query-first', id, `${selectors}`));
                }});
                define(target, 'querySelectorAll', {enumerable: true, value: function(selectors) {
                    const id = parentBrand(this); required(arguments.length, 1);
                    return nodeList(call('query-all', id, `${selectors}`));
                }});
            };
            installQueries(document); installQueries(prototype); installQueries(nodePrototype);
            define(prototype, 'matches', {enumerable: true, value: function(selectors) {
                const id = elementBrand(this); required(arguments.length, 1);
                return call('matches', id, `${selectors}`) === 'true';
            }});
            define(prototype, 'closest', {enumerable: true, value: function(selectors) {
                const id = elementBrand(this); required(arguments.length, 1);
                return wrap(call('closest', id, `${selectors}`));
            }});
            const installNode = target => {
                if (events) events('install', target);
                define(target, 'textContent', {
                    enumerable: true,
                    get() { return call('text-get', brand(this)); },
                    set(value) { const id = brand(this); call('text-set', id, value == null ? '' : `${value}`); }
                });
                define(target, 'nodeValue', {enumerable: true,
                    get() {return call('node-value-get', brand(this));},
                    set(value) {const id=brand(this);call('node-value-set',id,value==null?'':`${value}`);}
                });
                for (const [property, operation] of [
                    ['parentNode', 'parent'], ['parentElement', 'parent-element'], ['firstChild', 'first-child'], ['lastChild', 'last-child'],
                    ['previousSibling', 'previous-sibling'], ['nextSibling', 'next-sibling']
                ]) define(target, property, {enumerable: true, get() { return wrap(call(operation, brand(this))); }});
                define(target, 'nodeType', {enumerable: true, get() {return +call('node-type', brand(this)); }});
                define(target, 'nodeName', {enumerable: true, get() {return call('node-name', brand(this));}});
                define(target, 'ownerDocument', {enumerable: true, get() {return wrap(call('owner-document', brand(this)));}});
                if (hasBaseUrlProvider) define(target, 'baseURI', {
                    enumerable: true,
                    get() {return call('base-uri', brand(this));}
                });
                define(target, 'isConnected', {enumerable: true, get() {return call('connected', brand(this)) === 'true'; }});
                define(target, 'hasChildNodes', {enumerable: true, value: function() {
                    return call('has-children', brand(this)) === 'true';
                }});
                define(target, 'normalize', {enumerable: true, value: function() {
                    call('normalize', brand(this));
                }});
                define(target, 'contains', {enumerable: true, value: function(node) {
                    const id = brand(this); required(arguments.length, 1);
                    return call('contains', id, '', node == null ? -1 : brand(node)) === 'true';
                }});
                define(target, 'isSameNode', {enumerable: true, value: function(node = null) {
                    const id = brand(this);
                    return call('same-node', id, '', node == null ? -1 : brand(node)) === 'true';
                }});
                define(target, 'isEqualNode', {enumerable: true, value: function(node = null) {
                    const id = brand(this);
                    return call('equal-node', id, '', node == null ? -1 : brand(node)) === 'true';
                }});
                define(target, 'getRootNode', {enumerable: true, value: function(options) {
                    const id = brand(this);
                    if (options != null && typeof options !== 'object' && typeof options !== 'function')
                        throw new TypeErrorCtor('getRootNode options must be a dictionary');
                    if (options != null) {const composed = !!options.composed;}
                    return wrap(call('root', id));
                }});
                define(target, 'appendChild', {enumerable: true, value: function(node) {
                    const id = brand(this); required(arguments.length, 1);
                    call('append', id, '', brand(node)); return node;
                }});
                define(target, 'insertBefore', {enumerable: true, value: function(node, reference) {
                    const id = brand(this); required(arguments.length, 2);
                    call('insert', id, '', brand(node), reference == null ? -1 : brand(reference)); return node;
                }});
                define(target, 'removeChild', {enumerable: true, value: function(node) {
                    const id = brand(this); required(arguments.length, 1);
                    call('remove', id, '', brand(node)); return node;
                }});
                define(target, 'replaceChild', {enumerable: true, value: function(node, child) {
                    const id = brand(this); required(arguments.length, 2);
                    call('replace', id, '', brand(node), brand(child)); return child;
                }});
            };
            installNode(document); installNode(prototype); installNode(nodePrototype);
            define(prototype, 'innerHTML', {enumerable: true,
                get() {return call('innerhtml-get', elementBrand(this));},
                set(value) {
                    const id = elementBrand(this);
                    call('innerhtml-set', id, value === null ? '' : `${value}`);
                }
            });
            define(prototype, 'outerHTML', {enumerable: true,
                get() {return call('outerhtml-get', elementBrand(this));},
                set(value) {
                    const id = elementBrand(this);
                    call('outerhtml-set', id, value === null ? '' : `${value}`);
                }
            });
            define(prototype, 'insertAdjacentHTML', {enumerable: true, value: function(position, text) {
                const id = elementBrand(this); required(arguments.length, 2);
                const where = `${position}`, markup = `${text}`;
                call('insert-adjacent-html', id, markup, -1, -1, where);
            }});
            const unscopables=create(null);
            define(unscopables,'remove',{value:true,enumerable:true});
            define(unscopables,'selected',{value:true,enumerable:true});
            freeze(unscopables);
            for(const target of [prototype,nodePrototype]){
                define(target,'remove',{enumerable:true,value:function(){
                    call('remove-self',childBrand(this));
                }});
                define(target,Symbol.unscopables,{value:unscopables});
            }
            for (const [property, operation] of [
                ['localName', 'local-name'], ['tagName', 'tag-name'], ['namespaceURI', 'namespace-uri'], ['prefix', 'prefix']
            ]) define(prototype, property, {enumerable: true, get() {return call(operation, elementBrand(this));}});
            define(nodePrototype, 'data', {enumerable: true,
                get() {return call('data-get', characterBrand(this));},
                set(value) {const id=characterBrand(this);call('data-set',id,value===null?'':`${value}`);}
            });
            define(nodePrototype, 'length', {enumerable: true, get() {return +call('data-length',characterBrand(this));}});
            define(nodePrototype, 'substringData', {enumerable: true, value: function(offset,count) {
                const id=characterBrand(this);required(arguments.length,2);
                const start=(+offset)>>>0, amount=(+count)>>>0;
                return call('data-substring',id,'',start|0,amount|0);
            }});
            define(nodePrototype, 'appendData', {enumerable: true, value: function(value) {
                const id=characterBrand(this);required(arguments.length,1);
                call('data-append',id,`${value}`);
            }});
            define(nodePrototype, 'insertData', {enumerable: true, value: function(offset,value) {
                const id=characterBrand(this);required(arguments.length,2);
                const start=(+offset)>>>0, text=`${value}`;
                call('data-insert',id,text,start|0,0);
            }});
            define(nodePrototype, 'deleteData', {enumerable: true, value: function(offset,count) {
                const id=characterBrand(this);required(arguments.length,2);
                const start=(+offset)>>>0, amount=(+count)>>>0;
                call('data-delete',id,'',start|0,amount|0);
            }});
            define(nodePrototype, 'replaceData', {enumerable: true, value: function(offset,count,value) {
                const id=characterBrand(this);required(arguments.length,3);
                const start=(+offset)>>>0, amount=(+count)>>>0, text=`${value}`;
                call('data-replace',id,text,start|0,amount|0);
            }});
            define(nodePrototype, 'splitText', {enumerable: true, value: function(offset) {
                const id=textBrand(this);required(arguments.length,1);
                const start=(+offset)>>>0;
                return wrap(call('text-split',id,'',start|0));
            }});
            define(nodePrototype, 'wholeText', {enumerable: true, get() {
                return call('whole-text',textBrand(this));
            }});
            define(nodePrototype, 'target', {enumerable: true, get() {
                return call('instruction-target',instructionBrand(this));
            }});
            define(document, 'cloneNode', {enumerable: true, value: function(deep) {
                documentBrand(this);
                if (deep !== undefined && !!deep) throw new TypeErrorCtor('Cloning Document wrappers is deferred');
                return call('clone-node',0,'',0);
            }});
            for (const target of [prototype,nodePrototype]) define(target,'cloneNode',{enumerable:true,value:function(deep){
                const id=brand(this);
                return wrap(call('clone-node',id,'',deep===undefined?0:(deep?1:0)));
            }});
            for (const [property, operation] of [
                ['name', 'doctype-name'], ['publicId', 'doctype-public'], ['systemId', 'doctype-system']
            ]) define(nodePrototype, property, {enumerable: true, get() {
                return call(operation, doctypeBrand(this));
            }});
            for (const target of [document, prototype, nodePrototype]) {
                for (const [property, operation] of [
                    ['firstElementChild', 'first-element'], ['lastElementChild', 'last-element']
                ]) define(target, property, {enumerable: true, get() {
                    return wrap(call(operation, parentBrand(this)));
                }});
                define(target, 'childElementCount', {enumerable: true, get() {
                    return +call('element-count', parentBrand(this));
                }});
            }
            for (const target of [prototype, nodePrototype]) {
                for (const [property, operation] of [
                    ['previousElementSibling', 'previous-element'], ['nextElementSibling', 'next-element']
                ]) define(target, property, {enumerable: true, get() {return wrap(call(operation, brand(this)));}});
            }
            for (const [method, operation] of [
                ['getAttribute', 'attribute-get'], ['hasAttribute', 'attribute-has'], ['removeAttribute', 'attribute-remove']
            ]) define(prototype, method, {enumerable: true, value: function(name) {
                const id = elementBrand(this); required(arguments.length, 1);
                const result = call(operation, id, '', -1, -1, `${name}`);
                return operation === 'attribute-has' ? result === 'true' : operation === 'attribute-remove' ? undefined : result;
            }});
            define(prototype, 'hasAttributes', {enumerable: true, value: function() {
                return call('attributes-has',elementBrand(this))==='true';
            }});
            define(prototype, 'getAttributeNames', {enumerable: true, value: function() {
                const text=call('attribute-names',elementBrand(this)),result=[];
                let offset=0,index=0;
                while(offset<text.length){
                    const separator=apply(indexOf,text,':',offset),length=+apply(slice,text,offset,separator);
                    offset=separator+1;
                    define(result,index++,{value:apply(slice,text,offset,offset+length),
                        enumerable:true,writable:true,configurable:true});
                    offset+=length;
                }
                return result;
            }});
            define(prototype, 'setAttribute', {enumerable: true, value: function(name, value) {
                const id = elementBrand(this); required(arguments.length, 2);
                const convertedName = `${name}`, convertedValue = `${value}`;
                call('attribute-set', id, convertedValue, -1, -1, convertedName);
            }});
            define(prototype, 'toggleAttribute', {enumerable: true, value: function(name, force) {
                const id = elementBrand(this); required(arguments.length, 1);
                const convertedName = `${name}`, convertedForce = force === undefined ? '' : force ? 'true' : 'false';
                return call('attribute-toggle', id, convertedForce, -1, -1, convertedName) === 'true';
            }});
            define(prototype, 'id', {enumerable: true,
                get() {return call('attribute-get', elementBrand(this), '', -1, -1, 'id') ?? '';},
                set(value) {const id = elementBrand(this);call('attribute-set', id, `${value}`, -1, -1, 'id');}
            });
            define(prototype, 'hidden', {enumerable: true,
                get() {
                    const state = call('hidden-get', elementBrand(this), '', -1, -1, 'hidden');
                    return state === 'until-found' ? state : state === 'true';
                },
                set(value) {
                    const id = elementBrand(this);
                    if (value === null || value === undefined || value === false || value === 0 || value !== value || value === '') {
                        call('attribute-remove', id, '', -1, -1, 'hidden');
                    } else if (typeof value === 'string') {
                        call('hidden-set-string', id, value, -1, -1, 'hidden');
                    } else if (typeof value === 'boolean' || typeof value === 'number') {
                        call('attribute-set', id, '', -1, -1, 'hidden');
                    } else {
                        call('hidden-set-string', id, `${value}`, -1, -1, 'hidden');
                    }
                }
            });
            installClasses(prototype, elementBrand, call);
            define(basePrototype, 'target', {enumerable: true,
                get() {return call('attribute-get', baseBrand(this), '', -1, -1, 'target') ?? '';},
                set(value) {const id = baseBrand(this);call('attribute-set', id, `${value}`, -1, -1, 'target');}
            });
            define(hyperlinkPrototype, 'target', {enumerable: true,
                get() {return call('attribute-get', hyperlinkBrand(this), '', -1, -1, 'target') ?? '';},
                set(value) {const id = hyperlinkBrand(this);call('attribute-set', id, `${value}`, -1, -1, 'target');}
            });
            if (documentUrl !== null) {
                define(basePrototype, 'href', {enumerable: true,
                    get() {return call('base-href-get', baseBrand(this));},
                    set(value) {call('base-href-set', baseBrand(this), usv(value));}
                });
                define(hyperlinkPrototype, 'href', {enumerable: true,
                    get() {return call('hyperlink-href-get', hyperlinkBrand(this));},
                    set(value) {call('hyperlink-href-set', hyperlinkBrand(this), usv(value));}
                });
                define(hyperlinkPrototype, 'toString', {enumerable: true, value: function() {
                    return call('hyperlink-href-get', hyperlinkBrand(this));
                }});
                for (const property of [
                    'origin', 'protocol', 'username', 'password', 'host', 'hostname', 'port', 'pathname', 'search', 'hash'
                ]) {
                    const descriptor = {enumerable: true,
                        get() {return call('hyperlink-url-get', hyperlinkBrand(this), '', -1, -1, property);}
                    };
                    if (property !== 'origin') descriptor.set = function(value) {
                        call('hyperlink-url-set', hyperlinkBrand(this), usv(value), -1, -1, property);
                    };
                    define(hyperlinkPrototype, property, descriptor);
                }
            }
            define(prototype, 'value', {enumerable: true,
                get() {
                    const id = elementBrand(this), state = apply(brandGet, formStateByElement, this);
                    if (state) return state.kind === 'select' ? call('form-select-value-get', id)
                        : refreshPristineTextControlValue(state, id);
                    const localName = call('local-name', id);
                    return localName === 'textarea' ? call('text-get', id)
                        : call('attribute-get', id, '', -1, -1, 'value') ?? '';
                },
                set(value) {
                    const state = apply(brandGet, formStateByElement, this);
                    if (!state) return;
                    let converted = `${value}`;
                    if (converted.length > 8192) throw new TypeErrorCtor('Form value limit exceeded');
                    if (state.kind === 'select') {
                        call('form-select-value-set', elementBrand(this), converted);
                        return;
                    }
                    if (!isTextValueKind(state.kind)) return;
                    converted = state.kind === 'textarea' ? converted.replace(/\r\n?/g, '\n')
                        : converted.replace(/[\r\n]/g, '');
                    if (converted.length > 8192) throw new TypeErrorCtor('Form value limit exceeded');
                    state.value = converted;
                    state.dirty = true;
                }
            });
            define(prototype, 'selected', {enumerable: true,
                get() {return call('form-option-selected-get', elementBrand(this)) === 'true';},
                set(value) {call('form-option-selected-set', elementBrand(this), value ? 'true' : 'false');}
            });
            define(prototype, 'checked', {enumerable: true,
                get() {
                    const id = elementBrand(this), state = apply(brandGet, formStateByElement, this);
                    return state ? state.checked : call('attribute-has', id, '', -1, -1, 'checked') === 'true';
                },
                set(value) {
                    const state = apply(brandGet, formStateByElement, this);
                    if (!state || !(state.kind === 'checkbox' || state.kind === 'radio')) return;
                    const checked = !!value;
                    state.checked = checked;
                    if (checked && state.kind === 'radio') {
                        const group = currentRadioGroup(state);
                        for (const other of hydratedFormStates) {
                            if (other !== state && other.kind === 'radio' && currentRadioGroup(other) === group)
                                other.checked = false;
                        }
                    }
                }
            });
            freeze(prototype); freeze(nodePrototype);
            freeze(hyperlinkPrototype); freeze(basePrototype);
            define(document, 'title', {
                enumerable: true,
                get() { documentBrand(this); return call('title-get', 0); },
                set(value) { documentBrand(this); call('title-set', 0, `${value}`); }
            });
            if (documentUrl !== null) {
                for (const property of ['URL', 'documentURI']) define(document, property, {
                    enumerable: true,
                    get() { documentBrand(this); return documentUrl; }
                });
            }
            define(document, 'getElementById', {
                enumerable: true,
                value: function(id) {
                    documentBrand(this); required(arguments.length, 1);
                    return wrap(call('lookup', 0, `${id}`));
                }
            });
            for (const [property, operation] of [
                ['documentElement', 'document-element'], ['head', 'document-head'], ['body', 'document-body'],
                ['doctype', 'document-doctype']
            ]) define(document, property, {enumerable: true, get() {documentBrand(this); return wrap(call(operation, 0)); }});
            for (const [method, operation] of [
                ['createElement', 'create-element'], ['createTextNode', 'create-text'], ['createComment', 'create-comment']
            ]) define(document, method, {enumerable: true, value: function(value) {
                documentBrand(this); required(arguments.length, 1);
                if (operation === 'create-element' && arguments.length > 1 && arguments[1] !== undefined)
                    throw new TypeErrorCtor('createElement options/custom elements are deferred');
                return wrap(call(operation, 0, `${value}`));
            }});
            define(document, 'createDocumentFragment', {enumerable: true, value: function() {
                documentBrand(this); return wrap(call('create-fragment', 0));
            }});
            define(document, 'createRange', {enumerable: true, value: function() {
                documentBrand(this);
                return createRangeFacade();
            }});
            for (const [method, operation, cursorPrototype, cursorBrands, iterator] of [
                ['createTreeWalker', 'walker-create', walkerPrototype, walkerBrands, false],
                ['createNodeIterator', 'iterator-create', iteratorPrototype, iteratorBrands, true]
            ]) define(document, method, {enumerable: true, value: function(root, whatToShow, filter) {
                documentBrand(this); required(arguments.length, 1);
                const rootId = brand(root);
                const mask = whatToShow === undefined ? 0xFFFFFFFF : (+whatToShow) >>> 0;
                const convertedFilter = filter == null ? null : filter;
                if (convertedFilter !== null && typeof convertedFilter !== 'object' &&
                    typeof convertedFilter !== 'function')
                    throw new TypeErrorCtor('Traversal filter must be an object');
                const id = +call(operation, rootId, '', mask | 0, -1, convertedFilter === null ? '0' : '1');
                apply(mapSet, walkerFilters, iterator ? -id - 1 : id, convertedFilter);
                const cursor = create(cursorPrototype);
                apply(brandSet, cursorBrands, cursor, id);
                return cursor;
            }});
            define(document, 'createProcessingInstruction', {enumerable: true, value: function(target, data) {
                documentBrand(this); required(arguments.length, 2);
                const convertedTarget=`${target}`,convertedData=`${data}`;
                return wrap(call('create-instruction',0,convertedData,-1,-1,convertedTarget));
            }});
            define(globalThis, 'document', { value: document, enumerable: true });
            define(globalThis, 'Range', {value: Range, enumerable: true});
            define(globalThis, 'StaticRange', {value: StaticRange, enumerable: true});
            const wrapperLookup = value => wrap(value);
            define(wrapperLookup, 'hydrateFormControlState', {value: (json, editedControlId = 0) => {
                const entries = jsonParse(json);
                if (!Array.isArray(entries) || entries.length > 1024) throw new TypeErrorCtor('Invalid form-state snapshot');
                hydratedFormStates.length = 0;
                for (const entry of entries) {
                    const element = wrap(entry.handle);
                    const previous = apply(brandGet, formStateByElement, element);
                    const previousTextArea = previous?.kind === 'textarea';
                    const currentTextArea = entry.Kind === 'textarea';
                    const wasDirty = isTextValueKind(entry.Kind) && previous && previous.dirty
                        && isTextValueKind(previous.kind) && previousTextArea === currentTextArea;
                    const state = {
                        id: entry.id, element, kind: entry.Kind, value: entry.Value,
                        checked: entry.Checked, selectedOptions: entry.selectedOptions,
                        multiple: entry.Multiple, radioGroup: entry.RadioGroup,
                        optionValues: entry.OptionValues,
                        initialValue: entry.Value, initialChecked: entry.Checked,
                        initialSelectedOptions: entry.selectedOptions === null ? null : entry.selectedOptions.slice(),
                        dirty: !!wasDirty || entry.id === editedControlId && isTextValueKind(entry.Kind)
                    };
                    if (isTextValueKind(state.kind)) {
                        const defaultValue = textControlDefaultValue(elementBrand(element), state.kind);
                        if (!state.dirty && state.value !== defaultValue) state.dirty = true;
                        if (!state.dirty) state.value = defaultValue;
                    }
                    if (state.kind === 'select' && state.optionValues.length !== state.selectedOptions.length)
                        throw new TypeErrorCtor('Select option snapshot mismatch');
                    apply(brandSet, formStateByElement, element, state);
                    hydratedFormStates.push(state);
                }
                return entries.length;
            }});
            define(wrapperLookup, 'resetFormControlValues', {value: json => {
                const ids = jsonParse(json);
                if (!isArray(ids) || ids.length > 1024) throw new TypeErrorCtor('Invalid reset control identities');
                const seen = [];
                for (let i = 0; i < ids.length; ++i) {
                    const id = ids[i];
                    if (typeof id !== 'number' || id < 1 || id > 4096 || id % 1 !== 0 || apply(includes, seen, id))
                        throw new TypeErrorCtor('Invalid or duplicate reset control identity');
                    seen[seen.length] = id;
                }
                // The collector also returns form controls outside the hydrated scripting subset.
                const resets = [];
                for (let i = 0; i < hydratedFormStates.length; ++i) {
                    const state = hydratedFormStates[i];
                    if (apply(includes, ids, state.id) && isTextValueKind(state.kind))
                        resets[resets.length] = [state, textControlDefaultValue(elementBrand(state.element), state.kind)];
                }
                for (let i = 0; i < resets.length; ++i) {
                    const state = resets[i][0], value = resets[i][1];
                    state.dirty = false;
                    state.value = value;
                }
            }});
            define(wrapperLookup, 'readFormControlDeltas', {value: () => {
                const result = [];
                for (const state of hydratedFormStates) {
                    if (isTextValueKind(state.kind))
                        refreshPristineTextControlValue(state, elementBrand(state.element));
                    const changed = state.kind === 'select' ? false
                        : state.kind === 'checkbox' || state.kind === 'radio'
                            ? state.checked !== state.initialChecked : state.value !== state.initialValue;
                    if (!changed) continue;
                    result.push({
                        controlId: state.id, kind: state.kind, value: state.kind === 'select' ? null : state.value,
                        checked: state.kind === 'checkbox' || state.kind === 'radio' ? state.checked : null,
                        selectedOptions: null,
                        optionValues: null,
                        multiple: state.kind === 'select' ? state.multiple : false,
                        radioGroup: state.kind === 'radio' ? state.radioGroup : null
                    });
                }
                return JSON.stringify(result);
            }});
            define(wrapperLookup, 'nativeMutation', {value: (operation, dirty = '') => {
                if (operation === 'begin') {
                    if (callDepth !== 0 || reservation !== null) throw new TypeErrorCtor('Native mutation is nested');
                    if (tryReserve && !notificationQueued) reservation = tryReserve();
                    return notificationQueued || reservation !== null ? 1 : 0;
                }
                try {
                    if (operation === 'commit' && dirty) {
                        let start = 0;
                        while (start < dirty.length) {
                            let end = apply(indexOf, dirty, ',', start);
                            if (end < 0) end = dirty.length;
                            pendingObservers[+apply(slice, dirty, start, end)] = true;
                            start = end + 1;
                        }
                        if (!notificationQueued) {
                            notificationQueued = true;
                            reservation.commit(notifyMutations);
                            reservation = null;
                        }
                    }
                } finally {
                    if (reservation !== null) { reservation.cancel(); reservation = null; }
                }
                return 0;
            }});
            define(wrapperLookup, 'invokeTraversalFilter', {value: (walkerId, nodeIdentity) => {
                const filter = apply(mapGet, walkerFilters, walkerId);
                try {
                    let callback = filter, receiver;
                    if (typeof filter !== 'function') {
                        callback = filter.acceptNode;
                        receiver = filter;
                    }
                    if (typeof callback !== 'function')
                        throw new TypeErrorCtor('NodeFilter acceptNode is not callable');
                    const node = wrap(nodeIdentity);
                    return (+apply(callback, receiver, node)) & 0xFFFF;
                } catch (exception) {
                    filterErrors[1] = exception;
                    return -1;
                }
            }});
            return wrapperLookup;
        })
        """;
}
