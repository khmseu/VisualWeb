using VisualWeb.Core.Url;
using VisualWeb.Engine.Content;
using VisualWeb.Engine.Css;
using VisualWeb.Engine.Dom;
using VisualWeb.Engine.Html;
using VisualWeb.Engine.Layout;
using VisualWeb.Engine.Paint;
using VisualWeb.Engine.Scripting;
using VisualWeb.Engine.Text;
using VisualWeb.Ipc.Contracts;

namespace VisualWeb.PageRendering;

/// <summary>Tab-owned static rendering policy shared by local and process hosts.</summary>
/// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/semantics.html#the-style-element">style element</see>.
/// No network, platform backend or browser chrome dependency.</remarks>
public sealed class StaticPageRenderer : IPageRenderer
{
    private readonly List<TextFont> fonts = [];
    private readonly FontSet text = new();
    private readonly PaintFontRegistry paint;
    private readonly PageRenderOptions options;
    /// <summary>One retained document; opted-in documents also own a creating-thread-affine V8 host and listeners.</summary>
    private sealed class DocumentState(LoadedPage source, HtmlParseResult parsed, int scripts, V8ScriptHost? host)
    {
        public LoadedPage Source { get; } = source;
        public HtmlParseResult Parsed { get; } = parsed;
        public int Scripts { get; } = scripts;
        public V8ScriptHost? Host { get; private set; } = host;
        /// <summary>Anchor elements and destinations of the latest successful render, in link-target order.</summary>
        public IReadOnlyList<(DomElement Anchor, string Url)> Links { get; set; } = [];
        public HashSet<int> Buttons { get; set; } = [];
        public Dictionary<DomElement, int> FocusTargetIds { get; } =
            new((IEqualityComparer<DomElement>)ReferenceEqualityComparer.Instance);
        public Dictionary<int, DomElement> FocusTargets { get; } = [];
        public FormControlIdentities ControlIds { get; } = new();
        public IReadOnlyList<PageFormControl> FormControls { get; set; } = [];
        public int PageEvents { get; set; }
        public Guid PendingSubmitActivation { get; set; }
        public int PendingSubmitterControlId { get; set; }
        public string? Failure { get; private set; }
        public int FocusTargetId(DomElement element)
        {
            if (FocusTargetIds.TryGetValue(element, out var id)) { return id; }
            if (FocusTargetIds.Count >= RendererProtocol.MaxFocusTargetIdsPerDocument)
            { throw new PageNavigationException("Per-document focus-target identity limit exceeded."); }
            id = checked(FocusTargetIds.Count + 1);
            FocusTargetIds.Add(element, id);
            FocusTargets.Add(id, element);
            return id;
        }
        public void Fail(string message) { Failure ??= message; Release(); }
        public void Release()
        {
            var retained = Host;
            Host = null;
            retained?.Dispose();
        }
    }
    /// <summary>Strict bound on trusted page events dispatched into one retained document host.</summary>
    public const int MaxLinkEventsPerDocument = 1024;
    public const int MaxPageEventsPerDocument = MaxLinkEventsPerDocument;
    public const int MaxLinkClicksPerDocument = MaxLinkEventsPerDocument;
    private sealed class LinkTargetData(string url, bool openInNewTab, string? targetName,
        double documentX, double documentY, int? tabIndex, int focusTargetId)
    {
        public string Url { get; } = url;
        public bool OpenInNewTab { get; } = openInNewTab;
        public string? TargetName { get; } = targetName;
        public double DocumentX { get; set; } = documentX;
        public double DocumentY { get; set; } = documentY;
        public int? TabIndex { get; } = tabIndex;
        public int FocusTargetId { get; } = focusTargetId;
        public List<PageLinkRect> Rects { get; } = [];
        public bool IsBlockBoxAnchor { get; set; }
        public PageLinkRect? BlockRectangle { get; set; }
    }
    private sealed record ScrollContainerState(int Index, int ParentIndex, LayoutBox Box, double Offset, double MaxOffset);
    private static readonly HtmlParserOptions DocumentHtmlOptions = new();
    private static readonly char[] AsciiWhitespace = ['\t', '\n', '\f', '\r', ' '];
    private readonly bool executeInlineScripts;
    private DocumentState? committed;
    private DocumentState? candidate;
    private bool disposed;
    public StaticPageRenderer(string fontPath, int maxPixels, bool executeInlineScripts = false,
        string? boldFontPath = null, string? italicFontPath = null, string? boldItalicFontPath = null)
    {
        this.executeInlineScripts = executeInlineScripts;
        options = new() { Html = DocumentHtmlOptions, Paint = new() { MaxPixels = maxPixels } };
        paint = new(options.Paint);
        try
        {
            Register(fontPath, 400, "normal");
            if (boldFontPath is not null) { Register(boldFontPath, 700, "normal"); }
            if (italicFontPath is not null) { Register(italicFontPath, 400, "italic"); }
            if (boldItalicFontPath is not null) { Register(boldItalicFontPath, 700, "italic"); }
        }
        catch { paint.Dispose(); foreach (var font in fonts) { font.Dispose(); } throw; }
        void Register(string path, double weight, string style)
        {
            var font = new TextFont(path);
            fonts.Add(font);
            foreach (var family in new[] { "serif", "sans-serif", "monospace", "VisualWeb" })
            { text.Register(family, font, weight, style); }
            if (!fonts.Take(fonts.Count - 1).Any(existing => existing.Identity == font.Identity)) { paint.Register(font); }
        }
    }
    public Task<BrowserPage> RenderAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
        Task.FromResult(Render(page, viewport, cancellationToken));
    public Task<BrowserPage> RenderAsync(LoadedPage page, PageViewport viewport, PageScriptResourceLoader? scriptLoader,
        CancellationToken cancellationToken) =>
        Task.FromResult(Render(page, viewport, cancellationToken, scriptLoader: scriptLoader));
    public Task<BrowserPage> RenderRetainedAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
        Task.FromResult(Render(page, viewport, cancellationToken, reuseDocument: true));
    public Task<BrowserPage> RevealFragmentAsync(LoadedPage page, string fragment, PageViewport viewport,
        CancellationToken cancellationToken) =>
        Task.FromResult(RevealFragment(page.DocumentId, fragment, viewport, cancellationToken));
    public bool HasDocument(Guid documentId) => committed?.Source.DocumentId == documentId || candidate?.Source.DocumentId == documentId;
    public BrowserPage RevealFragment(Guid documentId, string fragment, PageViewport viewport,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(fragment);
        cancellationToken.ThrowIfCancellationRequested();
        if (fragment.Length is 0 or > RendererProtocol.MaxTextCharacters)
        { throw new PageNavigationException("Fragment identity is empty or exceeds its character limit."); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Fragment reveal requires the committed retained document.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var target = FindFragmentElement(state.Parsed.Document, fragment, options.Html.MaxNodes, cancellationToken);
        if (target is not null)
        {
            var ancestors = HiddenUntilFoundAncestors(target, options.Layout.MaxDepth, cancellationToken);
            if (ancestors.Count != 0)
            {
                try
                {
                    if (state.Host is { } host)
                    {
                        if (ancestors.Count > MaxPageEventsPerDocument - state.PageEvents)
                        {
                            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
                            state.Fail(limit);
                            throw new ScriptLimitException(limit);
                        }
                        state.PageEvents += host.RevealHiddenUntilFound(target, ancestors, cancellationToken);
                    }
                    else
                    {
                        foreach (var ancestor in ancestors)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (!target.IsConnected) { break; }
                            if (ancestor.IsConnected && IsHiddenUntilFound(ancestor))
                            { ancestor.RemoveAttributeCancellable("hidden", cancellationToken); }
                        }
                    }
                }
                catch (Exception exception)
                {
                    if (state.Host is not null)
                    { state.Fail("Page script host invalidated by beforematch reveal; reload explicitly. " + exception.Message); }
                    throw;
                }
            }
        }
        return Render(state.Source, viewport, cancellationToken, reuseDocument: true);
    }
    private static DomElement? FindFragmentElement(DomDocument document, string fragment, int maxNodes,
        CancellationToken cancellationToken)
    {
        var pending = new Stack<DomNode>();
        pending.Push(document);
        DomElement? firstNamedAnchor = null;
        var visited = 0;
        while (pending.TryPop(out var node))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++visited > maxNodes)
            { throw new PageNavigationException("Fragment target DOM scan limit exceeded."); }
            if (node is DomElement element)
            {
                if (element.GetAttribute("id") == fragment) { return element; }
                if (firstNamedAnchor is null && element.LocalName == "a"
                    && element.GetAttribute("name") == fragment)
                { firstNamedAnchor = element; }
            }
            for (var index = node.ChildNodes.Count - 1; index >= 0; index--)
            { pending.Push(node.ChildNodes[index]); }
        }
        return firstNamedAnchor;
    }
    private static IReadOnlyList<DomElement> HiddenUntilFoundAncestors(DomElement target, int maxDepth,
        CancellationToken cancellationToken)
    {
        var ancestors = new List<DomElement>();
        var depth = 0;
        for (DomNode? node = target; node is not null; node = node.ParentNode)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++depth > maxDepth)
            { throw new PageNavigationException("Fragment ancestor depth limit exceeded."); }
            if (node is DomElement element && IsHiddenUntilFound(element)) { ancestors.Add(element); }
        }
        return ancestors.AsReadOnly();
    }
    private static bool IsHiddenUntilFound(DomElement element)
    {
        if (element.GetAttribute("hidden") is not { Length: 11 } value) { return false; }
        foreach (var character in value)
        {
            if (!char.IsAscii(character)) { return false; }
        }
        return value.Equals("until-found", StringComparison.OrdinalIgnoreCase);
    }
    public void CommitDocument(Guid documentId)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (candidate?.Source.DocumentId == documentId)
        {
            var previous = committed;
            committed = candidate; candidate = null;
            previous?.Release();
        }
        else if (committed?.Source.DocumentId != documentId) { throw new PageNavigationException("Document is not retained."); }
    }
    public BrowserPage Render(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken,
        bool reuseDocument = false, PageScriptResourceLoader? scriptLoader = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(page);
        cancellationToken.ThrowIfCancellationRequested();
        if (page.DocumentId == Guid.Empty) { throw new PageNavigationException("Document identity must be nonempty."); }
        DocumentState state;
        if (reuseDocument)
        {
            state = committed?.Source.DocumentId == page.DocumentId ? committed
                : candidate?.Source.DocumentId == page.DocumentId ? candidate
                : throw new PageNavigationException("Retained document was lost; reload explicitly rather than reparsing or rerunning scripts.");
            if (state.Source.Html != page.Html || state.Source.Url.Href != page.Url.Href
                || state.Source.BaseUrl?.Href != page.BaseUrl?.Href
                || state.Source.AboutBaseUrl?.Href != page.AboutBaseUrl?.Href
                || !state.Source.Stylesheets.SequenceEqual(page.Stylesheets))
            { throw new PageNavigationException("Retained document identity does not match its source."); }
            if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        }
        else
        {
            if (HasDocument(page.DocumentId))
            { throw new PageNavigationException("Document identity is already retained; repaint the retained document instead."); }
            if (executeInlineScripts)
            {
                var (parsed, host, scripts) = InlinePageScripts.ParseAndExecute(page.Html, page.Url,
                    page.AboutBaseUrl ?? page.Url, page.BaseUrl,
                    options.Html, scriptLoader, cancellationToken);
                state = new(page, parsed, scripts, host);
            }
            else
            {
                var parsed = HtmlParser.Parse(page.Html, options.Html, cancellationToken);
                state = new(page, parsed, 0, null);
            }
        }
        try { return Publish(state, page, viewport, cancellationToken, reuseDocument); }
        catch { if (!reuseDocument && !ReferenceEquals(candidate, state)) { state.Release(); } throw; }
    }
    public bool DispatchesLinkClicks => executeInlineScripts;
    public bool DispatchesPageFocusEvents => executeInlineScripts;
    public bool DispatchesFormControlEvents => executeInlineScripts;
    public Task<bool> DispatchLinkClickAsync(Guid documentId, int linkIndex, string url, CancellationToken cancellationToken) =>
        DispatchLinkEventAsync(documentId, linkIndex, url, PageLinkEventType.Click, cancellationToken);
    public Task<bool> DispatchLinkEventAsync(Guid documentId, int linkIndex, string url, PageLinkEventType eventType,
        CancellationToken cancellationToken) =>
        Task.FromResult(DispatchLinkEvent(documentId, linkIndex, url, eventType, cancellationToken));
    public Task<bool> DispatchLinkTargetEventAsync(Guid documentId, int focusTargetId, PageLinkEventType eventType,
        CancellationToken cancellationToken) =>
        Task.FromResult(DispatchLinkTargetEvent(documentId, focusTargetId, eventType, cancellationToken));
    public Task<PageFormControlEventResult> DispatchButtonClickAsync(Guid documentId, int focusTargetId,
        IReadOnlyList<PageFormControlState> states, CancellationToken cancellationToken) =>
        Task.FromResult(DispatchButtonClickWithState(documentId, focusTargetId, states, cancellationToken));
    public Task<PageFormControlEventResult> DispatchResetClickAsync(Guid documentId, int focusTargetId,
        IReadOnlyList<PageFormControlState> states, CancellationToken cancellationToken) =>
        Task.FromResult(DispatchResetClickWithState(documentId, focusTargetId, states, cancellationToken));
    public Task<PageFormControlEventResult> DispatchSubmitButtonClickAsync(Guid documentId, int focusTargetId,
        int controlId, Guid activationId, IReadOnlyList<PageFormControlState> states,
        CancellationToken cancellationToken) =>
        Task.FromResult(DispatchSubmitButtonClickWithState(documentId, focusTargetId, controlId,
            activationId, states, cancellationToken));
    public Task<PageFormControlEventResult> DispatchFormControlEventsAsync(Guid documentId, int controlId,
        IReadOnlyList<PageFormControlEventType> eventTypes, IReadOnlyList<PageFormControlState> states,
        CancellationToken cancellationToken, Guid activationId = default) =>
        Task.FromResult(DispatchFormControlEvents(documentId, controlId, eventTypes, states,
            cancellationToken, activationId));
    public Task CancelSubmitActivationAsync(Guid documentId, Guid activationId, CancellationToken cancellationToken) =>
        Task.FromResult(CancelPendingSubmitActivation(documentId, activationId, cancellationToken));
    public Task<bool> DispatchButtonClickAsync(Guid documentId, int focusTargetId, CancellationToken cancellationToken) =>
        Task.FromResult(DispatchButtonClick(documentId, focusTargetId, cancellationToken));
    public Task DispatchPageFocusEventAsync(Guid documentId, int focusTargetId, PageFocusEventType eventType,
        CancellationToken cancellationToken)
    {
        DispatchPageFocusEvent(documentId, focusTargetId, eventType, cancellationToken);
        return Task.CompletedTask;
    }
    /// <summary>Dispatch a trusted link click into the committed document's retained host on the creating thread.</summary>
    public bool DispatchLinkClick(Guid documentId, int linkIndex, string url, CancellationToken cancellationToken) =>
        DispatchLinkEvent(documentId, linkIndex, url, PageLinkEventType.Click, cancellationToken);
    /// <summary>Dispatch a typed trusted link event into the committed document's retained host on the creating thread.</summary>
    /// <remarks>Specs: dom, pointerevents4;
    /// <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">dispatch</see> and
    /// <see href="https://www.w3.org/TR/pointerevents4/#click-auxclick-and-contextmenu">click and auxclick</see>.
    /// The index and destination must match the latest successful render. Returns false when canceled. Failures
    /// and the shared per-document link event bound invalidate the host and make later retained repaints fail explicitly.</remarks>
    public bool DispatchLinkEvent(Guid documentId, int linkIndex, string url, PageLinkEventType eventType,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(url);
        cancellationToken.ThrowIfCancellationRequested();
        if (eventType is not (PageLinkEventType.Click or PageLinkEventType.AuxClick))
        { throw new ArgumentOutOfRangeException(nameof(eventType)); }
        if (!executeInlineScripts) { throw new PageNavigationException("Page link events require the inline-script opt-in."); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Clicked document is not the committed retained document; reload explicitly.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var host = state.Host ?? throw new PageNavigationException("Retained page script host is unavailable; reload explicitly.");
        if (linkIndex < 0 || linkIndex >= state.Links.Count || state.Links[linkIndex].Url != url
            || !state.Links[linkIndex].Anchor.IsConnected || state.Links[linkIndex].Anchor.OwnerDocument != state.Parsed.Document)
        { throw new PageNavigationException("Clicked link no longer matches the retained document; no event was dispatched."); }
        return DispatchLinkTargetEvent(state, host, state.Links[linkIndex].Anchor, eventType, cancellationToken);
    }
    /// <summary>Dispatch a trusted link event by stable renderer-local focus-target identity.</summary>
    public bool DispatchLinkTargetEvent(Guid documentId, int focusTargetId, PageLinkEventType eventType,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (eventType is not (PageLinkEventType.Click or PageLinkEventType.AuxClick))
        { throw new ArgumentOutOfRangeException(nameof(eventType)); }
        if (!executeInlineScripts) { throw new PageNavigationException("Page link events require the inline-script opt-in."); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Clicked document is not the committed retained document; reload explicitly.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var host = state.Host ?? throw new PageNavigationException("Retained page script host is unavailable; reload explicitly.");
        if (focusTargetId is < 1 or > RendererProtocol.MaxFocusTargetIdsPerDocument
            || !state.FocusTargets.TryGetValue(focusTargetId, out var target)
            || !state.Links.Any(link => ReferenceEquals(link.Anchor, target)))
        { throw new PageNavigationException("Clicked target no longer matches a retained rendered link."); }
        if (!target.IsConnected || target.OwnerDocument != state.Parsed.Document)
        { throw new PageNavigationException("Clicked link no longer matches the retained document; no event was dispatched."); }
        return DispatchLinkTargetEvent(state, host, target, eventType, cancellationToken);
    }
    /// <summary>Dispatch a trusted click at a current rendered type=button on the renderer's owning thread.</summary>
    /// <remarks>Specs: html, dom; <see href="https://html.spec.whatwg.org/multipage/form-elements.html#the-button-element">button</see>
    /// and <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">event dispatch</see>.</remarks>
    public bool DispatchButtonClick(Guid documentId, int focusTargetId, CancellationToken cancellationToken)
    {
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Clicked document is not the committed retained document; reload explicitly.");
        var defaults = state.FormControls.Select(control => control.Kind switch
        {
            "text" or "search" or "tel" or "url" or "password" or "textarea" =>
                new PageFormControlState(control.ControlId, control.Kind, control.Value, null, null, null, false, null),
            "checkbox" => new PageFormControlState(control.ControlId, control.Kind, null, control.Checked, null, null, false, null),
            "radio" => new PageFormControlState(control.ControlId, control.Kind, null, control.Checked, null, null, false,
                FormControlStateGroups.RadioGroup(control)),
            "select" => new PageFormControlState(control.ControlId, control.Kind, null, null,
                control.Options.Select(option => option.Selected).ToArray(),
                control.Options.Select(option => option.Value).ToArray(), control.Multiple, null),
            _ => null
        }).Where(value => value is not null).Cast<PageFormControlState>().ToArray();
        return DispatchButtonClickWithState(documentId, focusTargetId, defaults, cancellationToken).DefaultAllowed;
    }

    public PageFormControlEventResult DispatchButtonClickWithState(Guid documentId, int focusTargetId,
        IReadOnlyList<PageFormControlState> states, CancellationToken cancellationToken) =>
        DispatchControlClickWithState(documentId, focusTargetId, states, false, cancellationToken);

    /// <summary>Dispatch reset activation events in the retained renderer with bounded browser state.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#resetting-a-form">resetting a form</see>.</remarks>
    public PageFormControlEventResult DispatchResetClickWithState(Guid documentId, int focusTargetId,
        IReadOnlyList<PageFormControlState> states, CancellationToken cancellationToken) =>
        DispatchControlClickWithState(documentId, focusTargetId, states, true, cancellationToken);

    public PageFormControlEventResult DispatchSubmitButtonClickWithState(Guid documentId, int focusTargetId,
        int controlId, Guid activationId, IReadOnlyList<PageFormControlState> states,
        CancellationToken cancellationToken)
    {
        if (activationId == Guid.Empty || controlId is < 1 or > RendererProtocol.MaxFormControlIdsPerDocument)
        { throw new PageNavigationException("Invalid submit activation identity."); }
        return DispatchControlClickWithState(documentId, focusTargetId, states, false, cancellationToken,
            submit: true, controlId: controlId, activationId: activationId);
    }

    /// <summary>Dispatch browser-owned trusted input/change events at a retained supported form control.</summary>
    public PageFormControlEventResult DispatchFormControlEvents(Guid documentId, int controlId,
        IReadOnlyList<PageFormControlEventType> eventTypes, IReadOnlyList<PageFormControlState> states,
        CancellationToken cancellationToken, Guid activationId = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!executeInlineScripts) { throw new PageNavigationException("Form-control events require the inline-script opt-in."); }
        ArgumentNullException.ThrowIfNull(eventTypes);
        ArgumentNullException.ThrowIfNull(states);
        if (eventTypes.Count is < 1 or > 2
            || eventTypes.Any(type => type is not (PageFormControlEventType.Input or PageFormControlEventType.Change
                or PageFormControlEventType.Submit))
            || eventTypes.Contains(PageFormControlEventType.Submit) && eventTypes.Count != 1
            || eventTypes.Contains(PageFormControlEventType.Submit) != (activationId != Guid.Empty)
            || eventTypes.Distinct().Count() != eventTypes.Count
            || eventTypes.Count == 2 && (eventTypes[0] != PageFormControlEventType.Input
                || eventTypes[1] != PageFormControlEventType.Change))
        { throw new ArgumentOutOfRangeException(nameof(eventTypes)); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Edited document is not the committed retained document; reload explicitly.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var host = state.Host ?? throw new PageNavigationException("Retained page script host is unavailable; reload explicitly.");
        if (eventTypes[0] == PageFormControlEventType.Submit)
        {
            return DispatchFormSubmit(state, host, controlId, activationId, states, cancellationToken);
        }
        var control = state.FormControls.FirstOrDefault(control => control.ControlId == controlId
            && control.Kind is "text" or "search" or "tel" or "url" or "password" or "textarea"
                or "checkbox" or "radio" or "select");
        if (control is null || control.Disabled || control.ReadOnly
            || !state.ControlIds.TryGetElement(controlId, out var target) || target is null
            || !target.IsConnected || target.OwnerDocument != state.Parsed.Document)
        { throw new PageNavigationException("Edited control no longer matches a retained supported form control."); }
        var scriptStates = PrepareFormStates(state, states);
        if (scriptStates.All(item => !ReferenceEquals(item.Element, target)))
        { throw new PageNavigationException("Edited control is missing from the form-state snapshot."); }
        if (state.PageEvents > MaxPageEventsPerDocument - eventTypes.Count)
        {
            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
            state.Fail(limit);
            throw new ScriptLimitException(limit);
        }
        state.PageEvents += eventTypes.Count;
        try
        {
            var result = host.DispatchTrustedFormControlEvents(target, scriptStates,
                eventTypes.Select(type => type == PageFormControlEventType.Input ? "input" : "change").ToArray(),
                cancellationToken);
            var deltas = result.Deltas.Select(delta => new PageFormControlState(
                delta.ControlId, delta.Kind, delta.Value, delta.Checked, delta.SelectedOptions,
                delta.OptionValues, delta.Multiple, delta.RadioGroup, delta.OptionOrderChanged)).ToArray();
            try { RendererProtocol.ValidateFormControlStates(deltas); }
            catch (IpcProtocolException exception)
            { throw new PageNavigationException("Invalid renderer form-state delta: " + exception.Message); }
            return new(result.DefaultAllowed, deltas);
        }
        catch (Exception exception)
        {
            state.Fail("Page script host invalidated by a failed form-control event; reload explicitly. " + exception.Message);
            throw;
        }
    }

    private static PageFormControlEventResult DispatchFormSubmit(DocumentState state, V8ScriptHost host,
        int submitterControlId, Guid activationId, IReadOnlyList<PageFormControlState> states,
        CancellationToken cancellationToken)
    {
        if (state.PendingSubmitActivation != activationId
            || state.PendingSubmitterControlId != submitterControlId)
        { throw new PageNavigationException("Submit activation continuation is stale or mismatched."); }
        state.PendingSubmitActivation = Guid.Empty;
        state.PendingSubmitterControlId = 0;
        var control = state.FormControls.FirstOrDefault(item => item.ControlId == submitterControlId
            && item.Kind is "submit" or "button");
        var target = state.ControlIds.TryGetElement(submitterControlId, out var currentTarget)
            ? currentTarget : null;
        var form = target is null ? null : DomFormControls.FormOwner(target);
        if (control is null || control.Disabled
            || target is null || !target.IsConnected || target.OwnerDocument != state.Parsed.Document
            || target.GetAttribute("disabled") is not null || PageForms.IsDisabledByFieldset(target)
            || !(target.LocalName == "button" && DomFormControls.ButtonType(target) == "submit"
                || target.LocalName == "input" && DomFormControls.InputType(target) == "submit")
            || form is null || !form.IsConnected)
        { return new(false, []); }
        var scriptStates = PrepareFormStates(state, states);
        if (state.PageEvents >= MaxPageEventsPerDocument)
        {
            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
            state.Fail(limit);
            throw new ScriptLimitException(limit);
        }
        state.PageEvents++;
        try
        {
            var result = host.DispatchTrustedFormSubmit(form, scriptStates, cancellationToken);
            var deltas = result.Deltas.Select(delta => new PageFormControlState(
                delta.ControlId, delta.Kind, delta.Value, delta.Checked, delta.SelectedOptions,
                delta.OptionValues, delta.Multiple, delta.RadioGroup, delta.OptionOrderChanged)).ToArray();
            try { RendererProtocol.ValidateFormControlStates(deltas); }
            catch (IpcProtocolException exception)
            { throw new PageNavigationException("Invalid renderer form-state delta: " + exception.Message); }
            return new(result.DefaultAllowed, deltas);
        }
        catch (Exception exception)
        {
            state.Fail("Page script host invalidated by a failed submit event; reload explicitly. " + exception.Message);
            throw;
        }
    }

    public bool CancelPendingSubmitActivation(Guid documentId, Guid activationId,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Submit activation document is not the committed retained document.");
        if (activationId == Guid.Empty) { throw new PageNavigationException("Invalid submit activation identity."); }
        if (state.PendingSubmitActivation != activationId) { return false; }
        state.PendingSubmitActivation = Guid.Empty;
        state.PendingSubmitterControlId = 0;
        return true;
    }

    private PageFormControlEventResult DispatchControlClickWithState(Guid documentId, int focusTargetId,
        IReadOnlyList<PageFormControlState> states, bool reset, CancellationToken cancellationToken,
        bool submit = false, int controlId = 0, Guid activationId = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!executeInlineScripts) { throw new PageNavigationException("Page button events require the inline-script opt-in."); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Clicked document is not the committed retained document; reload explicitly.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var host = state.Host ?? throw new PageNavigationException("Retained page script host is unavailable; reload explicitly.");
        if (!(reset ? state.FormControls.Any(control => control.Kind == "reset" && control.FocusTargetId == focusTargetId)
                : submit
                    ? state.FormControls.Any(control => control.ControlId == controlId
                        && control.FocusTargetId == focusTargetId && control.Kind is "submit" or "button")
                    : state.Buttons.Contains(focusTargetId))
            || !state.FocusTargets.TryGetValue(focusTargetId, out var target)
            || !target.IsConnected || target.OwnerDocument != state.Parsed.Document
            || target.GetAttribute("disabled") is not null || PageForms.IsDisabledByFieldset(target)
            || !(target.LocalName == "button" && DomFormControls.ButtonType(target) == (reset ? "reset" : submit ? "submit" : "button")
                || target.LocalName == "input" && DomFormControls.InputType(target) == (reset ? "reset" : submit ? "submit" : "button")))
        { throw new PageNavigationException("Clicked button no longer matches an enabled retained rendered button."); }
        var scriptStates = PrepareFormStates(state, states);
        if (state.PageEvents >= MaxPageEventsPerDocument)
        {
            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
            state.Fail(limit);
            throw new ScriptLimitException(limit);
        }
        state.PageEvents++;
        if (submit)
        {
            state.PendingSubmitActivation = activationId;
            state.PendingSubmitterControlId = controlId;
        }
        try
        {
            DomElement? ResetOwner()
            {
                if (!target.IsConnected || target.OwnerDocument != state.Parsed.Document
                    || target.GetAttribute("disabled") is not null || PageForms.IsDisabledByFieldset(target)
                    || !(target.LocalName == "button" && DomFormControls.ButtonType(target) == "reset"
                        || target.LocalName == "input" && DomFormControls.InputType(target) == "reset"))
                { return null; }
                var form = DomFormControls.FormOwner(target);
                if (form is null || !form.IsConnected) { return null; }
                if (state.PageEvents >= MaxPageEventsPerDocument)
                { throw new ScriptLimitException("Per-document trusted page event limit exceeded."); }
                state.PageEvents++;
                return form;
            }
            var result = host.DispatchTrustedClick(target, scriptStates, cancellationToken,
                reset ? ResetOwner : null, reset ? (form, token) => CollectResetControlIds(state, form, token) : null);
            if (submit && !result.DefaultAllowed)
            {
                state.PendingSubmitActivation = Guid.Empty;
                state.PendingSubmitterControlId = 0;
            }
            var deltas = result.Deltas.Select(delta => new PageFormControlState(
                delta.ControlId, delta.Kind, delta.Value, delta.Checked, delta.SelectedOptions,
                delta.OptionValues, delta.Multiple, delta.RadioGroup, delta.OptionOrderChanged)).ToArray();
            try { RendererProtocol.ValidateFormControlStates(deltas); }
            catch (IpcProtocolException exception)
            { throw new PageNavigationException("Invalid renderer form-state delta: " + exception.Message); }
            try { if (result.ResetControlIds is { } ids) { RendererProtocol.ValidateResetControlIds(ids); } }
            catch (IpcProtocolException exception)
            { throw new PageNavigationException("Invalid reset control identities: " + exception.Message); }
            return new(result.DefaultAllowed, deltas) { ResetControlIds = result.ResetControlIds };
        }
        catch (Exception exception)
        {
            if (submit)
            {
                state.PendingSubmitActivation = Guid.Empty;
                state.PendingSubmitterControlId = 0;
            }
            state.Fail("Page script host invalidated by a failed button event; reload explicitly. " + exception.Message);
            throw;
        }
    }

    private static IReadOnlyList<int> CollectResetControlIds(DocumentState state, DomElement form,
        CancellationToken cancellationToken)
    {
        var elements = new List<DomElement>();
        var firstIds = new Dictionary<string, DomElement>(StringComparer.Ordinal);
        var visited = 0;
        foreach (var node in state.Parsed.Document.Descendants())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++visited > 8192) { throw new ScriptLimitException("Reset control traversal limit exceeded."); }
            if (node is not DomElement element) { continue; }
            elements.Add(element);
            if (element.GetAttribute("id") is { } id) { firstIds.TryAdd(id, element); }
        }
        var nearest = new Dictionary<DomElement, DomElement?>();
        var result = new List<int>();
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ancestorForm = element.ParentNode is DomElement parent
                ? parent.LocalName == "form" ? parent : nearest.GetValueOrDefault(parent) : null;
            nearest.Add(element, ancestorForm);
            if (element.LocalName is not ("input" or "textarea" or "select")) { continue; }
            if (element.LocalName == "input"
                && DomFormControls.InputType(element) is "button" or "submit" or "reset" or "image") { continue; }
            var owner = element.GetAttribute("form") is { } formId
                ? firstIds.GetValueOrDefault(formId) : ancestorForm;
            if (!ReferenceEquals(owner, form)) { continue; }
            if (result.Count >= RendererProtocol.MaxFormControls)
            { throw new ScriptLimitException("Reset control count limit exceeded."); }
            result.Add(state.ControlIds.Get(element));
        }
        return result;
    }

    private static IReadOnlyList<ScriptFormControlState> PrepareFormStates(DocumentState state,
        IReadOnlyList<PageFormControlState> states)
    {
        try { RendererProtocol.ValidateFormControlStates(states); }
        catch (IpcProtocolException exception) { throw new PageNavigationException(exception.Message); }
        var expected = state.FormControls.Where(control => control.Kind is "text" or "search" or "tel" or "url"
            or "password" or "textarea" or "checkbox" or "radio" or "select").ToArray();
        if (states.Count != expected.Length)
        { throw new PageNavigationException("Form-state snapshot does not match the latest rendered control set."); }
        var byId = states.ToDictionary(entry => entry.ControlId);
        var result = new List<ScriptFormControlState>(states.Count);
        foreach (var control in expected)
        {
            if (!byId.TryGetValue(control.ControlId, out var entry)
                || entry.Kind != control.Kind
                || entry.RadioGroup != (control.Kind == "radio" ? FormControlStateGroups.RadioGroup(control) : null)
                || entry.Multiple != (control.Kind == "select" && control.Multiple)
                || (control.Kind == "select"
                    ? entry.SelectedOptions?.Length != control.Options.Length
                        || !entry.OptionValues!.SequenceEqual(control.Options.Select(option => option.Value))
                    : entry.SelectedOptions is not null || entry.OptionValues is not null)
                || !state.ControlIds.TryGetElement(control.ControlId, out var element) || element is null)
            { throw new PageNavigationException("Form-state snapshot contains a stale or incompatible control identity."); }
            if (control.Kind is "text" or "search" or "tel" or "url" or "password" or "textarea")
            {
                if (entry.Value is null) { throw new PageNavigationException("Form-state value is missing."); }
            }
            else if (entry.Value is not null) { throw new PageNavigationException("Unexpected form-state value."); }
            var optionElements = control.Kind == "select"
                ? element.Descendants().OfType<DomElement>().Where(option => option.LocalName == "option").ToArray()
                : null;
            result.Add(new(control.ControlId, element, control.Kind, entry.Value, entry.Checked,
                entry.SelectedOptions, entry.OptionValues, control.Multiple, entry.RadioGroup, optionElements));
        }
        return result;
    }
    private static bool DispatchLinkTargetEvent(DocumentState state, V8ScriptHost host, DomElement target,
        PageLinkEventType eventType, CancellationToken cancellationToken)
    {
        if (state.PageEvents >= MaxPageEventsPerDocument)
        {
            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
            state.Fail(limit);
            throw new ScriptLimitException(limit);
        }
        state.PageEvents++;
        try
        {
            return eventType switch
            {
                PageLinkEventType.Click => host.DispatchTrustedClick(target, cancellationToken),
                PageLinkEventType.AuxClick => host.DispatchTrustedAuxClick(target, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(eventType))
            };
        }
        catch (Exception exception)
        {
            state.Fail("Page script host invalidated by a failed link event; reload explicitly. " + exception.Message);
            throw;
        }
    }
    /// <summary>Dispatch one trusted focus/blur event by stable identity in the committed retained document.</summary>
    /// <remarks>Spec: dom; <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">event dispatch</see>.
    /// Focus events are plain Events with focus/blur flags, not FocusEvent instances.</remarks>
    public void DispatchPageFocusEvent(Guid documentId, int focusTargetId, PageFocusEventType eventType,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (eventType is not (PageFocusEventType.Focus or PageFocusEventType.Blur))
        { throw new ArgumentOutOfRangeException(nameof(eventType)); }
        if (!executeInlineScripts) { throw new PageNavigationException("Page focus events require the inline-script opt-in."); }
        var state = committed?.Source.DocumentId == documentId ? committed
            : throw new PageNavigationException("Focused document is not the committed retained document; reload explicitly.");
        if (state.Failure is { } failure) { throw new PageNavigationException(failure); }
        var host = state.Host ?? throw new PageNavigationException("Retained page script host is unavailable; reload explicitly.");
        if (focusTargetId is < 1 or > RendererProtocol.MaxFocusTargetIdsPerDocument
            || !state.FocusTargets.TryGetValue(focusTargetId, out var target))
        { throw new PageNavigationException("Focus target no longer belongs to the retained document."); }
        if (!target.IsConnected || target.OwnerDocument != state.Parsed.Document) { return; }
        if (state.PageEvents >= MaxPageEventsPerDocument)
        {
            const string limit = "Per-document trusted page event limit exceeded; page script host invalidated. Reload explicitly.";
            state.Fail(limit);
            throw new ScriptLimitException(limit);
        }
        state.PageEvents++;
        try
        {
            host.DispatchTrustedFocusEvent(target, eventType == PageFocusEventType.Focus ? "focus" : "blur",
                cancellationToken);
        }
        catch (Exception exception)
        {
            state.Fail("Page script host invalidated by a failed focus event; reload explicitly. " + exception.Message);
            throw;
        }
    }
    private BrowserPage Publish(DocumentState state, LoadedPage page, PageViewport viewport, CancellationToken cancellationToken,
        bool reuseDocument)
    {
        var parsed = state.Parsed;
        var effectiveBaseUrl = EffectiveDocumentBaseUrl(parsed.Document,
            page.AboutBaseUrl ?? page.Url, page.BaseUrl, cancellationToken);
        var sources = CollectStyles(parsed.Document, options.Css, cancellationToken, state.Source.Url,
            state.Source.Stylesheets, effectiveBaseUrl);
        var styles = CssStyleEngine.Compute(parsed.Document, sources, options.IncludeUserAgentStyle, options.Css, cancellationToken);
        if (styles.Diagnostics.Count > 0)
        {
            throw new UnsupportedLayoutException("Resolve CSS diagnostics before rendering: "
                + string.Join(" ", styles.Diagnostics.Take(5).Select(diagnostic => diagnostic.Code + ": " + diagnostic.Message)));
        }
        var layout = StaticLayout.Layout(parsed.Document, styles, text, viewport.Width, viewport.Height, options.Layout, cancellationToken);
        var bottom = layout.Root is { } root ? root.BorderBox.Y + root.BorderBox.Height : 0;
        var scrollHeight = Math.Max(viewport.Height, bottom);
        if (!double.IsFinite(bottom) || bottom < 0 || scrollHeight > PaintOptions.MaxDocumentHeight)
        { throw new PaintLimitException("Document scroll height exceeds the CSS-pixel bound."); }
        var scrollWidth = Math.Max(viewport.Width, MeasureScrollWidth(layout.Root, viewport.Width, cancellationToken));
        if (!double.IsFinite(scrollWidth) || scrollWidth > PaintOptions.MaxDocumentWidth)
        { throw new PaintLimitException("Document scroll width exceeds the CSS-pixel bound."); }
        var clampedRootScrollX = Math.Min(viewport.ScrollX, scrollWidth - viewport.Width);
        var clampedRootScroll = Math.Min(viewport.ScrollY, scrollHeight - viewport.Height);
        var scrollContainers = ResolveScrollContainers(layout, styles, viewport, cancellationToken);
        var scrollClipMap = new Dictionary<LayoutBox, DisplayListBuilder.ScrollClipState>(
            scrollContainers.Count,
            (IEqualityComparer<LayoutBox>)ReferenceEqualityComparer.Instance);
        foreach (var container in scrollContainers)
        {
            scrollClipMap.Add(
                container.Box,
                new DisplayListBuilder.ScrollClipState(container.Box.PaddingBox, container.Offset));
        }
        var display = DisplayListBuilder.Build(layout, styles, options.Paint, cancellationToken, scrollClipMap, scrollWidth);
        var frame = CpuRasterizer.Render(display, paint, viewport.Scale, options: options.Paint,
            cancellationToken: cancellationToken, scrollY: clampedRootScroll, scrollX: clampedRootScrollX);
        var (links, anchors, controlGeometry, labelGeometry, textTargets) = CollectLinks(parsed.Document, layout, page.Url,
            clampedRootScrollX, clampedRootScroll, cancellationToken, effectiveBaseUrl, scrollContainers, state.FocusTargetId);
        var nestedScrollContainers = CollectScrollContainers(layout.Root, scrollContainers, viewport.Width, viewport.Height,
            clampedRootScrollX, clampedRootScroll);
        var (forms, controls) = PageForms.Collect(parsed.Document, styles, page.Url, controlGeometry, labelGeometry, links.Count,
            layout.ViewportWidth, layout.ViewportHeight, cancellationToken, state.FocusTargetId, state.ControlIds.Get, effectiveBaseUrl);
        state.FormControls = controls;
        var title = executeInlineScripts ? parsed.Document.Title
            : parsed.Document.Descendants().OfType<DomElement>().FirstOrDefault(e => e.LocalName == "title")?.TextContent;
        var status = $"Response {page.StatusCode}; HTML diagnostics: {parsed.Errors.Count}. " + string.Join(" ", page.Diagnostics);
        if (executeInlineScripts)
        {
            status += $" Parser-blocking classic scripts: {state.Scripts}; link-click listeners retained; no persistent HTML event loop.";
        }
        // One visit budget covers both layout passes; completed ancestor chains are memoized per pass.
        var maxFragmentAncestorVisits = 2L * ((long)options.Layout.MaxNodes + options.Layout.MaxShapingCalls
            + options.Layout.MaxShapedGlyphs + options.Layout.MaxLines + options.Css.MaxElements + 1);
        var result = new BrowserPage(frame, string.IsNullOrWhiteSpace(title) ? page.Url.Href : title, status)
        {
            DocumentBaseUrl = effectiveBaseUrl,
            ScrollWidth = scrollWidth,
            ScrollHeight = scrollHeight,
            LinkTargets = links,
            FragmentTargets = CollectFragmentTargets(parsed.Document, layout, scrollHeight,
                (long)options.Html.MaxNodes + options.Css.MaxElements, options.Css.MaxElements,
                3L * ((long)options.Html.MaxInputCharacters + options.Layout.MaxTextCharacters),
                maxFragmentAncestorVisits, cancellationToken),
            Forms = forms,
            FormControls = controls,
            TextTargets = textTargets,
            ScrollContainers = nestedScrollContainers
        };
        cancellationToken.ThrowIfCancellationRequested();
        // Publication is the final non-throwing step: link identities and candidate ownership change together.
        state.Links = anchors.Zip(links, (anchor, link) => (anchor, link.Url)).ToArray();
        state.Buttons = controls.Where(control => control.Kind == "inert" && control.FocusTargetId > 0)
            .Select(control => control.FocusTargetId).ToHashSet();
        if (!reuseDocument)
        {
            var replaced = candidate;
            candidate = state;
            replaced?.Release();
        }
        return result;
    }
    private static (IReadOnlyList<PageLinkTarget> Links, IReadOnlyList<DomElement> Anchors,
        IReadOnlyDictionary<DomElement, (PageLinkRect, int)> Controls,
        IReadOnlyDictionary<DomElement, IReadOnlyList<PageLinkRect>> Labels,
        IReadOnlyList<PageTextTarget> TextTargets)
        CollectLinks(DomDocument document, LayoutResult layout, BrowserUrl url, double scrollX, double scrollY,
            CancellationToken cancellationToken, BrowserUrl? baseUrlOverride,
            IReadOnlyList<ScrollContainerState> scrollContainers, Func<DomElement, int> focusTargetId)
    {
        var baseTarget = FindBaseTarget(document, cancellationToken);
        var baseUrl = baseUrlOverride ?? FindBaseUrl(document, url, cancellationToken);
        var scrollByBox = new Dictionary<LayoutBox, ScrollContainerState>(
            scrollContainers.Count,
            (IEqualityComparer<LayoutBox>)ReferenceEqualityComparer.Instance);
        foreach (var container in scrollContainers)
        {
            scrollByBox.Add(container.Box, container);
        }
        var linkData = new List<LinkTargetData>();
        var controls = new Dictionary<DomElement, (PageLinkRect, int)>();
        var labelRectangles = new Dictionary<DomElement, List<PageLinkRect>>();
        var labelRectCount = 0;
        var anchors = new Dictionary<DomElement, LinkTargetData>();
        var anchorOrder = new List<DomElement>();
        var textTargets = new List<PageTextTarget>();
        long urlBytes = 0;
        long textBytes = 0;
        List<PageLinkTarget> links = [];
        if (layout.Root is { } root) { Visit(root, 0, []); }
        links = linkData.Select(target => new PageLinkTarget(target.Rects.AsReadOnly(), target.Url,
            target.OpenInNewTab, target.TargetName, target.DocumentY)
        { DocumentX = target.DocumentX, TabIndex = target.TabIndex, FocusTargetId = target.FocusTargetId }).ToList();
        try
        {
            RendererProtocol.ValidateLinks(links, layout.ViewportWidth, layout.ViewportHeight);
            RendererProtocol.ValidateTextTargets(textTargets, layout.ViewportWidth, layout.ViewportHeight);
        }
        catch (IpcProtocolException exception) { throw new PageNavigationException(exception.Message); }
        return (links.AsReadOnly(), anchorOrder.AsReadOnly(), controls,
            labelRectangles.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<PageLinkRect>)pair.Value.ToArray()),
            textTargets.AsReadOnly());

        LinkTargetData GetLinkTarget(DomElement anchor, string href, double documentX, double documentY)
        {
            if (anchors.TryGetValue(anchor, out var existing))
            {
                existing.DocumentX = Math.Min(existing.DocumentX, documentX);
                existing.DocumentY = Math.Min(existing.DocumentY, documentY);
                return existing;
            }
            if (linkData.Count >= RendererProtocol.MaxLinkTargets)
            { throw new PageNavigationException("Renderer link count limit exceeded."); }
            if (href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer link URL limit exceeded."); }
            var parsed = BrowserUrl.ParseResult(href, baseUrl);
            var destination = parsed.Url?.Href ?? throw new PageNavigationException("Invalid link URL: " + parsed.Error);
            if (destination.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer link URL limit exceeded."); }
            urlBytes += System.Text.Encoding.UTF8.GetByteCount(destination);
            if (urlBytes > RendererProtocol.MaxLinkMetadataBytes)
            { throw new PageNavigationException("Renderer link metadata byte limit exceeded."); }
            var (openInNewTab, targetName) = ResolveTarget(anchor.GetAttribute("target"), baseTarget);
            var target = new LinkTargetData(destination, openInNewTab, targetName, documentX, documentY,
                PageTabIndex.Parse(anchor.GetAttribute("tabindex")), focusTargetId(anchor));
            anchors.Add(anchor, target);
            anchorOrder.Add(anchor);
            linkData.Add(target);
            return target;
        }

        void AddLinkRectangle(LinkTargetData target, PageLinkRect rect)
        {
            if (target.Rects.Count >= RendererProtocol.MaxLinkRects)
            { throw new PageNavigationException("Renderer per-anchor rectangle limit exceeded."); }
            target.Rects.Add(rect);
        }

        void AddLabelRectangle(DomElement label, PageLinkRect rect)
        {
            if (!labelRectangles.TryGetValue(label, out var rects))
            {
                if (labelRectangles.Count >= RendererProtocol.MaxFormLabelTargets)
                { throw new PageNavigationException("Renderer associated-label target count limit exceeded."); }
                rects = [];
                labelRectangles.Add(label, rects);
            }
            if (rects.Count > 0)
            {
                var previous = rects[^1];
                if (Math.Abs(previous.Y - rect.Y) <= 0.5 && Math.Abs(previous.Height - rect.Height) <= 0.5
                    && rect.X <= previous.X + previous.Width + 0.5 && rect.X + rect.Width >= previous.X - 0.5)
                {
                    var left = Math.Min(previous.X, rect.X);
                    var right = Math.Max(previous.X + previous.Width, rect.X + rect.Width);
                    rects[^1] = new(left, previous.Y, right - left, previous.Height);
                    return;
                }
            }
            if (rects.Count >= RendererProtocol.MaxFormLabelRectsPerControl
                || ++labelRectCount > RendererProtocol.MaxFormLabelRects)
            { throw new PageNavigationException("Renderer associated-label rectangle count limit exceeded."); }
            rects.Add(rect);
        }

        void SetBlockRectangle(LinkTargetData target, PageLinkRect rect, double documentX, double documentY)
        {
            target.DocumentX = Math.Min(target.DocumentX, documentX);
            target.DocumentY = Math.Min(target.DocumentY, documentY);
            target.IsBlockBoxAnchor = true;
            if (target.BlockRectangle is null)
            {
                AddLinkRectangle(target, rect);
                target.BlockRectangle = rect;
                return;
            }

            var mergedLeft = Math.Min(target.BlockRectangle.X, rect.X);
            var mergedTop = Math.Min(target.BlockRectangle.Y, rect.Y);
            var mergedRight = Math.Max(target.BlockRectangle.X + target.BlockRectangle.Width, rect.X + rect.Width);
            var mergedBottom = Math.Max(target.BlockRectangle.Y + target.BlockRectangle.Height, rect.Y + rect.Height);
            var merged = new PageLinkRect(mergedLeft, mergedTop, mergedRight - mergedLeft, mergedBottom - mergedTop);
            var index = target.Rects.IndexOf(target.BlockRectangle);
            if (index >= 0) { target.Rects[index] = merged; }
            else { AddLinkRectangle(target, merged); }
            target.BlockRectangle = merged;
        }

        static DomElement? FindAnchor(DomNode? node)
        {
            for (; node is not null; node = node.ParentNode)
            {
                if (node is DomElement { LocalName: "a", NamespaceUri: DomElement.HtmlNamespace } anchor) { return anchor; }
            }

            return null;
        }

        static DomElement? FindLabel(DomNode? node)
        {
            for (; node is not null; node = node.ParentNode)
            {
                if (node is not DomElement { NamespaceUri: DomElement.HtmlNamespace } element) { continue; }
                if (element.LocalName == "label") { return element; }
                if (element.LocalName is "a" or "button" or "input" or "select" or "textarea") { return null; }
            }
            return null;
        }

        bool TryProjectRect(LayoutRect rect, double nestedShift, IReadOnlyList<PageLinkRect> clips, out PageLinkRect projected)
        {
            var left = rect.X - scrollX;
            var right = rect.X + rect.Width - scrollX;
            var top = rect.Y - scrollY - nestedShift;
            var bottom = rect.Y + rect.Height - scrollY - nestedShift;
            left = Math.Clamp(left, 0, layout.ViewportWidth);
            right = Math.Clamp(right, 0, layout.ViewportWidth);
            top = Math.Clamp(top, 0, layout.ViewportHeight);
            bottom = Math.Clamp(bottom, 0, layout.ViewportHeight);
            foreach (var clip in clips)
            {
                left = Math.Max(left, clip.X);
                right = Math.Min(right, clip.X + clip.Width);
                top = Math.Max(top, clip.Y);
                bottom = Math.Min(bottom, clip.Y + clip.Height);
                if (right <= left || bottom <= top)
                {
                    projected = new PageLinkRect(0, 0, 0, 0);
                    return false;
                }
            }

            if (right <= left || bottom <= top)
            {
                projected = new PageLinkRect(0, 0, 0, 0);
                return false;
            }

            projected = new(left, top, right - left, bottom - top);
            return true;
        }

        PageLinkRect ToViewportClip(LayoutRect rect, double nestedShift)
        {
            var left = Math.Clamp(rect.X - scrollX, 0, layout.ViewportWidth);
            var right = Math.Clamp(rect.X + rect.Width - scrollX, 0, layout.ViewportWidth);
            var top = Math.Clamp(rect.Y - scrollY - nestedShift, 0, layout.ViewportHeight);
            var bottom = Math.Clamp(rect.Y + rect.Height - scrollY - nestedShift, 0, layout.ViewportHeight);
            return new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        void Visit(LayoutBox box, double nestedShift, IReadOnlyList<PageLinkRect> inheritedClips)
        {
            var clips = inheritedClips;
            if (scrollByBox.TryGetValue(box, out var scrollState))
            {
                var clip = ToViewportClip(scrollState.Box.PaddingBox, nestedShift);
                if (clip.Width == 0 || clip.Height == 0) { return; }
                clips = inheritedClips.Concat([clip]).ToArray();
                nestedShift += scrollState.Offset;
            }

            foreach (var item in box.Flow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item is LayoutBlockItem block)
                {
                    if (block.Box.BorderBox.Width > 0 && block.Box.BorderBox.Height > 0
                        && FindAnchor(block.Box.Element) is { } anchor
                        && anchor.GetAttribute("href") is { } href)
                    {
                        var border = block.Box.BorderBox;
                        var target = GetLinkTarget(anchor, href, border.X, border.Y);
                        if (TryProjectRect(border, nestedShift, clips, out var rect)
                            && !target.Rects.Except(target.BlockRectangle is null ? [] : [target.BlockRectangle]).Any())
                        { SetBlockRectangle(target, rect, border.X, border.Y); }
                    }
                    if (block.Box.Element.LocalName is "input" or "button" or "select")
                    {
                        if (TryProjectRect(block.Box.BorderBox, nestedShift, clips, out var rect))
                        { controls[block.Box.Element] = (rect, linkData.Count); }
                    }
                    Visit(block.Box, nestedShift, clips);
                }
                else if (item is LayoutLineItem line)
                {
                    var linksBeforeLine = linkData.Count;
                    var lineAnchors = new Dictionary<DomElement, double>();
                    var lineNewAnchors = new HashSet<DomElement>();
                    foreach (var fragment in line.Line.Fragments)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var anchor = FindAnchor(fragment.Source.ParentNode);
                        LinkTargetData? target = null;
                        if (anchor?.GetAttribute("href") is { } href)
                        {
                            if (!anchors.TryGetValue(anchor, out target))
                            {
                                target = GetLinkTarget(anchor, href, fragment.X, line.Line.Bounds.Y);
                                lineNewAnchors.Add(anchor);
                            }
                            if (target.IsBlockBoxAnchor)
                            {
                                if (target.BlockRectangle is { } blockRectangle)
                                { target.Rects.Remove(blockRectangle); }
                                target.BlockRectangle = null;
                                target.IsBlockBoxAnchor = false;
                                target.DocumentX = fragment.X;
                                target.DocumentY = line.Line.Bounds.Y;
                            }
                        }
                        if (!TryProjectRect(new(fragment.X, line.Line.Bounds.Y, fragment.Run.Width, line.Line.Bounds.Height),
                            nestedShift, clips, out var rect))
                        {
                            continue;
                        }

                        AddTextTargets(fragment.Run, fragment.X, line.Line.Bounds.Y, line.Line.Bounds.Height, nestedShift, clips);
                        if (FindLabel(fragment.Source.ParentNode) is { } label) { AddLabelRectangle(label, rect); }
                        if (target is null) { continue; }
                        AddLinkRectangle(target, rect);
                        lineAnchors[anchor!] = lineAnchors.TryGetValue(anchor!, out var firstX) ? Math.Min(firstX, fragment.X) : fragment.X;
                    }
                    foreach (var widget in line.Line.Widgets)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (TryProjectRect(widget.Bounds, nestedShift, clips, out var rect))
                        {
                            var beforeLink = linksBeforeLine + lineNewAnchors.Count(anchor =>
                                lineAnchors.TryGetValue(anchor, out var anchorX) && anchorX < widget.Bounds.X);
                            controls[widget.Element] = (rect, beforeLink);
                        }
                    }
                }
            }
        }

        void AddTextTargets(ShapedRun run, double fragmentX, double lineY, double lineHeight, double nestedShift,
            IReadOnlyList<PageLinkRect> clips)
        {
            var clusters = run.Glyphs.GroupBy(glyph => glyph.Cluster).OrderBy(group => group.Key).ToArray();
            if (clusters.Length == 0)
            {
                if (run.Text.Length > 0 && run.Width > 0)
                { throw new PageNavigationException("Shaped text has no selection clusters."); }
                return;
            }
            if (clusters[0].Key != 0)
            { throw new PageNavigationException("Shaped text selection clusters do not start at the beginning of the run."); }

            var expectedStart = 0;
            var clusterX = fragmentX;
            for (var index = 0; index < clusters.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cluster = clusters[index];
                var start = cluster.Key;
                var end = index + 1 < clusters.Length ? clusters[index + 1].Key : run.Text.Length;
                if (start != expectedStart || end <= start || end > run.Text.Length)
                { throw new PageNavigationException("Shaped text selection clusters are not a contiguous UTF-16 partition."); }

                var clusterWidth = cluster.Sum(glyph => glyph.Advance);
                if (!double.IsFinite(clusterWidth) || clusterWidth < 0)
                { throw new PageNavigationException("Shaped text selection cluster has invalid width."); }
                if (clusterWidth > 0
                    && TryProjectRect(new(clusterX, lineY, clusterWidth, lineHeight), nestedShift, clips, out var rect))
                {
                    var text = run.Text[start..end];
                    if (textTargets.Count >= RendererProtocol.MaxTextTargets)
                    { throw new PageNavigationException("Renderer text target count limit exceeded."); }
                    textBytes += System.Text.Encoding.UTF8.GetByteCount(text);
                    if (textBytes > RendererProtocol.MaxTextMetadataBytes)
                    { throw new PageNavigationException("Renderer text target byte limit exceeded."); }
                    textTargets.Add(new(text, rect));
                }
                clusterX += clusterWidth;
                expectedStart = end;
            }
            if (expectedStart != run.Text.Length)
            { throw new PageNavigationException("Shaped text selection clusters do not cover the run."); }
        }
    }
    private static string? FindBaseTarget(DomDocument document, CancellationToken cancellationToken)
    {
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName == "base" && element.GetAttribute("target") is { } target) { return target; }
        }
        return null;
    }

    private static BrowserUrl FindBaseUrl(DomDocument document, BrowserUrl fallback, CancellationToken cancellationToken)
    {
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName != "base" || element.GetAttribute("href") is not { } href) { continue; }
            if (href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer base URL limit exceeded."); }
            var parsed = BrowserUrl.ParseResult(href, fallback).Url;
            if (parsed is null || parsed.Protocol is "data:" or "javascript:") { return fallback; }
            if (parsed.Href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer base URL limit exceeded."); }
            return parsed;
        }

        return fallback;
    }

    private static BrowserUrl EffectiveDocumentBaseUrl(DomDocument document, BrowserUrl fallbackBaseUrl,
        BrowserUrl? approvedBaseUrl, CancellationToken cancellationToken)
    {
        var hasBaseHref = false;
        BrowserUrl? parsedBaseUrl = null;
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element is not { LocalName: "base", NamespaceUri: DomElement.HtmlNamespace }
                || element.GetAttribute("href") is not { } href) { continue; }
            if (href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("HTML base URL limit exceeded."); }
            hasBaseHref = true;
            parsedBaseUrl = LinkedStylesheets.ParseBaseHrefUrl(href, fallbackBaseUrl);
            break;
        }
        var effective = approvedBaseUrl is null
            ? parsedBaseUrl ?? fallbackBaseUrl
            : !hasBaseHref || parsedBaseUrl?.Href == approvedBaseUrl.Href
                ? approvedBaseUrl : fallbackBaseUrl;
        if (effective.Href.Length > RendererProtocol.MaxTextCharacters)
        { throw new PageNavigationException("Effective document base URL limit exceeded."); }
        return effective;
    }

    private static IReadOnlyList<ScrollContainerState> ResolveScrollContainers(LayoutResult layout, CssStyleResult styles,
        PageViewport viewport, CancellationToken cancellationToken)
    {
        if (layout.Root is null) { return []; }
        var requested = viewport.ScrollOffsets.ToDictionary(offset => offset.Index, offset => offset.Offset);
        var states = new List<ScrollContainerState>();
        Visit(layout.Root, -1);
        return states;

        void Visit(LayoutBox box, int parentIndex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var currentParent = parentIndex;
            if (styles.Styles.TryGetValue(box.Element, out var style)
                && style["overflow-x"] is CssKeyword { Value: "hidden" }
                && style["overflow-y"] is CssKeyword { Value: "auto" }
                && style["height"] is CssLength
                && box.Content.Height > 0)
            {
                var overflowBottom = ContentBottom(box);
                var maxOffset = Math.Max(0, overflowBottom - (box.Content.Y + box.Content.Height));
                var index = states.Count;
                var offset = Math.Clamp(requested.GetValueOrDefault(index), 0, maxOffset);
                states.Add(new(index, parentIndex, box, offset, maxOffset));
                currentParent = index;
            }

            foreach (var child in box.Flow.OfType<LayoutBlockItem>())
            {
                Visit(child.Box, currentParent);
            }
        }

        static double ContentBottom(LayoutBox box)
        {
            var max = box.Content.Y + box.Content.Height;
            foreach (var item in box.Flow)
            {
                if (item is LayoutBlockItem block)
                {
                    max = Math.Max(max, ContentBottom(block.Box));
                    max = Math.Max(max, block.Box.BorderBox.Y + block.Box.BorderBox.Height);
                }
                else if (item is LayoutLineItem line)
                {
                    max = Math.Max(max, line.Line.Bounds.Y + line.Line.Bounds.Height);
                }
            }
            return max;
        }
    }

    private static IReadOnlyList<PageScrollContainer> CollectScrollContainers(LayoutBox? root,
        IReadOnlyList<ScrollContainerState> states, double viewportWidth, double viewportHeight, double scrollX, double scrollY)
    {
        if (root is null || states.Count == 0) { return Array.Empty<PageScrollContainer>(); }
        var byBox = new Dictionary<LayoutBox, ScrollContainerState>(
            states.Count,
            (IEqualityComparer<LayoutBox>)ReferenceEqualityComparer.Instance);
        foreach (var state in states)
        {
            byBox.Add(state.Box, state);
        }
        var result = new List<PageScrollContainer>(states.Count);
        Visit(root, 0);
        RendererProtocol.ValidateScrollContainers(result, viewportWidth, viewportHeight);
        return result.AsReadOnly();

        void Visit(LayoutBox box, double nestedShift)
        {
            if (byBox.TryGetValue(box, out var state))
            {
                var left = Math.Clamp(box.PaddingBox.X - scrollX, 0, viewportWidth);
                var right = Math.Clamp(box.PaddingBox.X + box.PaddingBox.Width - scrollX, 0, viewportWidth);
                var top = Math.Clamp(box.PaddingBox.Y - scrollY - nestedShift, 0, viewportHeight);
                var bottom = Math.Clamp(box.PaddingBox.Y + box.PaddingBox.Height - scrollY - nestedShift, 0, viewportHeight);
                result.Add(new(state.Index, state.ParentIndex, new(left, top,
                    Math.Max(0, right - left), Math.Max(0, bottom - top)), state.Offset, state.MaxOffset));
                nestedShift += state.Offset;
            }

            foreach (var child in box.Flow.OfType<LayoutBlockItem>())
            {
                Visit(child.Box, nestedShift);
            }
        }
    }

    private static double MeasureScrollWidth(LayoutBox? root, double viewportWidth, CancellationToken cancellationToken)
    {
        if (root is null) { return viewportWidth; }
        var right = viewportWidth;
        var stack = new Stack<LayoutBox>();
        stack.Push(root);
        while (stack.TryPop(out var box))
        {
            cancellationToken.ThrowIfCancellationRequested();
            right = Math.Max(right, box.BorderBox.X + box.BorderBox.Width);
            foreach (var line in box.Lines)
            {
                right = Math.Max(right, line.Bounds.X + line.Bounds.Width);
                foreach (var fragment in line.Fragments)
                { right = Math.Max(right, fragment.X + fragment.Run.Width); }
                foreach (var widget in line.Widgets)
                { right = Math.Max(right, widget.Bounds.X + widget.Bounds.Width); }
            }
            foreach (var child in box.Children) { stack.Push(child); }
        }
        return right;
    }

    /// <summary>Returns the valid URL selected by the first parsed base element with an href.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/semantics.html#the-base-element">base element</see>.
    /// Returns null for an absent, invalid, data, or javascript href, matching the response-URL fallback.</remarks>
    public static BrowserUrl? DiscoverBaseHrefUrl(string html, BrowserUrl documentUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(documentUrl);
        var document = HtmlParser.Parse(html, DocumentHtmlOptions, cancellationToken).Document;
        return LinkedStylesheets.BaseHrefUrl(document, documentUrl, cancellationToken);
    }

    private static (bool OpenInNewTab, string? TargetName) ResolveTarget(string? target, string? baseTarget)
    {
        var name = (target ?? baseTarget)?.Trim(AsciiWhitespace);
        if (string.IsNullOrEmpty(name)) { return (false, null); }
        if (name.All(character => character <= 0x7f))
        {
            if (name.Equals("_blank", StringComparison.OrdinalIgnoreCase)) { return (true, null); }
            if (name.Equals("_self", StringComparison.OrdinalIgnoreCase)
                || name.Equals("_parent", StringComparison.OrdinalIgnoreCase)
                || name.Equals("_top", StringComparison.OrdinalIgnoreCase)) { return (false, null); }
            if (name.IndexOfAny(AsciiWhitespace) < 0) { return (false, name); }
        }
        throw new PageNavigationException("Unsupported hyperlink target.");
    }

    private static IReadOnlyList<PageFragmentTarget> CollectFragmentTargets(DomDocument document, LayoutResult layout,
        double scrollHeight, long maxIdentityNodes, int maxIdentityElements, long maxIdentityCharacters,
        long maxAncestorVisits, CancellationToken cancellationToken)
    {
        var targets = new List<PageFragmentTarget>();
        var namedTargets = new List<PageFragmentTarget>();
        var elements = new HashSet<DomElement>();
        // Candidate keys retain DOM string references and may exceed wire limits:
        // an earlier hidden ID or name can suppress all of their output.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var firstIds = new Dictionary<string, DomElement>(StringComparer.Ordinal);
        var firstNames = new Dictionary<string, DomElement>(StringComparer.Ordinal);
        var completedAncestors = new HashSet<DomElement>();
        var ancestorPath = new Stack<DomElement>();
        var collecting = true;
        long identityCharacters = 0;
        long ancestorVisits = 0;
        long bytes = 0;
        if (layout.Root is { } root) { Visit(root); }
        // Only reserve identities for keys that could otherwise receive rendered geometry.
        // The DOM-order scan still includes hidden elements and IDs that block legacy names.
        if (ids.Count != 0 || names.Count != 0)
        {
            long visited = 0;
            var pending = new Stack<(DomNode Parent, int Next)>();
            pending.Push((document, 0));
            while (pending.TryPop(out var entry))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Next == entry.Parent.ChildNodes.Count) { continue; }
                pending.Push((entry.Parent, entry.Next + 1));
                if (++visited > maxIdentityNodes)
                { throw new PageNavigationException("Renderer fragment identity node scan limit exceeded."); }
                var node = entry.Parent.ChildNodes[entry.Next];
                if (node is DomElement element)
                {
                    if (element.GetAttribute("id") is { } id)
                    {
                        ChargeIdentity(id);
                        if (ids.Contains(id) || names.Contains(id)) { firstIds.TryAdd(id, element); }
                    }
                    if (element.LocalName == "a" && element.GetAttribute("name") is { Length: > 0 } name)
                    {
                        ChargeIdentity(name);
                        if (names.Contains(name)) { firstNames.TryAdd(name, element); }
                    }
                }
                if (node.ChildNodes.Count > 0) { pending.Push((node, 0)); }
            }
            collecting = false;
            elements.Clear();
            completedAncestors.Clear();
            if (layout.Root is { } renderedRoot) { Visit(renderedRoot); }
        }
        targets.AddRange(namedTargets);
        try { RendererProtocol.ValidateFragmentTargets(targets, scrollHeight); }
        catch (IpcProtocolException exception) { throw new PageNavigationException(exception.Message); }
        return targets.AsReadOnly();

        void Register(DomElement element, double y)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!elements.Add(element)) { return; }
            if (elements.Count > maxIdentityElements)
            { throw new PageNavigationException("Renderer fragment identity element limit exceeded."); }
            var id = element.GetAttribute("id");
            var name = element.LocalName == "a" ? element.GetAttribute("name") : null;
            if (collecting)
            {
                Reserve(id, ids, allowEmpty: true);
                Reserve(name, names, allowEmpty: false);
                return;
            }
            if (id is not null)
            {
                ChargeIdentity(id);
                if (firstIds.TryGetValue(id, out var firstId) && ReferenceEquals(firstId, element))
                { Emit(targets, id, y); }
            }
            if (name is { Length: > 0 })
            {
                ChargeIdentity(name);
                if (!firstIds.ContainsKey(name) && firstNames.TryGetValue(name, out var firstName)
                    && ReferenceEquals(firstName, element))
                { Emit(namedTargets, name, y); }
            }
        }

        void Reserve(string? id, HashSet<string> seen, bool allowEmpty)
        {
            if (id is null || !allowEmpty && id.Length == 0) { return; }
            ChargeIdentity(id);
            seen.Add(id);
        }

        void ChargeIdentity(string value)
        {
            // These are references to DOM attribute strings, not protocol entries. Bound the
            // cumulative hashing work across both layout passes and the DOM-order scan.
            if (value.Length > maxIdentityCharacters - identityCharacters)
            { throw new PageNavigationException("Renderer fragment identity text scan limit exceeded."); }
            identityCharacters += value.Length;
        }

        void Emit(List<PageFragmentTarget> destination, string id, double y)
        {
            if (targets.Count + namedTargets.Count >= RendererProtocol.MaxFragmentTargets)
            { throw new PageNavigationException("Renderer fragment target count limit exceeded."); }
            if (id.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer fragment target ID limit exceeded."); }
            bytes += System.Text.Encoding.UTF8.GetByteCount(id);
            if (bytes > RendererProtocol.MaxFragmentMetadataBytes)
            { throw new PageNavigationException("Renderer fragment target metadata byte limit exceeded. UTF-8 bytes."); }
            destination.Add(new(id, Math.Clamp(y, 0, scrollHeight)));
        }

        void RegisterAncestors(DomNode? node, double y)
        {
            for (; node is not null; node = node.ParentNode)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++ancestorVisits > maxAncestorVisits)
                { throw new PageNavigationException("Renderer fragment ancestor visit limit exceeded."); }
                if (node is DomElement element)
                {
                    if (completedAncestors.Contains(element)) { break; }
                    ancestorPath.Push(element);
                }
            }
            while (ancestorPath.TryPop(out var element))
            {
                Register(element, y);
                // A direct box registration alone does not establish that its ancestors were visited.
                completedAncestors.Add(element);
            }
        }

        void Visit(LayoutBox box)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Register(box.Element, box.BorderBox.Y);
            foreach (var item in box.Flow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item is LayoutBlockItem block) { Visit(block.Box); }
                else if (item is LayoutLineItem line)
                {
                    foreach (var fragment in line.Line.Fragments)
                    { RegisterAncestors(fragment.Source.ParentNode, line.Line.Bounds.Y); }
                    foreach (var widget in line.Line.Widgets)
                    { RegisterAncestors(widget.Element, widget.Bounds.Y); }
                }
            }
        }
    }

    /// <summary>Unique resolved request URLs of supported linked stylesheets in document order, before scripts run.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/links.html#link-type-stylesheet">link type
    /// "stylesheet"</see>. Used by the browser to broker fetches with the renderer's exact parser options;
    /// unsupported link semantics throw.</remarks>
    public static IReadOnlyList<string> DiscoverStylesheets(string html, BrowserUrl documentUrl,
        CancellationToken cancellationToken = default, BrowserUrl? baseUrlOverride = null) =>
        DiscoverStylesheets(HtmlParser.Parse(html, DocumentHtmlOptions, cancellationToken).Document, documentUrl,
            cancellationToken, baseUrlOverride);
    /// <inheritdoc cref="DiscoverStylesheets(string, BrowserUrl, CancellationToken, BrowserUrl)"/>
    public static IReadOnlyList<string> DiscoverStylesheets(DomDocument document, BrowserUrl documentUrl,
        CancellationToken cancellationToken = default, BrowserUrl? baseUrlOverride = null) =>
        LinkedStylesheets.Discover(document, documentUrl, cancellationToken, baseUrlOverride);
    /// <summary>Import URLs referenced by supported embedded stylesheets, resolved against the document base URL.</summary>
    /// <remarks>Spec: css-cascade; <see href="https://www.w3.org/TR/css-cascade-5/#at-import">import rules</see>.
    /// Leading imports are supported with optional media lists containing exact all/screen/print media types; imports
    /// whose list excludes all and screen are ignored in the screen-only renderer. Other conditions and cascade layers
    /// fail visibly.</remarks>
    public static IReadOnlyList<string> DiscoverInlineStylesheetImports(string html, BrowserUrl documentUrl,
        CancellationToken cancellationToken = default, BrowserUrl? baseUrlOverride = null)
    {
        var document = HtmlParser.Parse(html, DocumentHtmlOptions, cancellationToken).Document;
        var baseUrl = baseUrlOverride ?? LinkedStylesheets.BaseUrl(document, documentUrl, cancellationToken);
        var imports = new List<string>();
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName != "style") { continue; }
            var css = InlineCss(element);
            if (!LinkedStylesheets.AppliesToScreen(element.GetAttribute("media"))) { continue; }
            imports.AddRange(CssImports.Parse(css, baseUrl, cancellationToken).Imports.Select(url => url.Href));
        }
        return imports.AsReadOnly();
    }
    /// <summary>Applies fixed inline-content decisions to a document before publication.</summary>
    /// <remarks>Spec: csp3;
    /// <see href="https://www.w3.org/TR/CSP3/#should-block-inline">should element's inline type behavior be blocked</see>.</remarks>
    public static void EnforceInlineContentPolicy(string html, bool allowInlineScripts, bool allowInlineStyles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (allowInlineScripts && allowInlineStyles) { return; }
        EnforceInlineContentPolicy(html, (_, _) => allowInlineScripts, (_, _) => allowInlineStyles,
            _ => allowInlineStyles, cancellationToken);
    }

    /// <summary>Rejects inline script or style markup disabled by browser-selected response policy.</summary>
    /// <remarks>Spec: csp3;
    /// <see href="https://www.w3.org/TR/CSP3/#should-block-inline">should element's inline type behavior be blocked</see>.
    /// Nonces apply only to script/style elements; hashes also apply to style attributes with 'unsafe-hashes'.</remarks>
    public static void EnforceInlineContentPolicy(string html, Func<string?, bool> allowsInlineScripts,
        Func<string?, bool> allowsInlineStyles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(allowsInlineScripts);
        ArgumentNullException.ThrowIfNull(allowsInlineStyles);
        EnforceInlineContentPolicy(html, (nonce, _) => allowsInlineScripts(nonce),
            (nonce, _) => allowsInlineStyles(nonce), _ => allowsInlineStyles(null), cancellationToken);
    }

    /// <summary>Applies nonce/hash decisions to inline elements and blocks disallowed style attributes.</summary>
    /// <remarks>Spec: csp3; <see href="https://www.w3.org/TR/CSP3/#should-block-inline">inline type checks</see>.</remarks>
    public static void EnforceInlineContentPolicy(string html, Func<string?, string, bool> allowsInlineScripts,
        Func<string?, string, bool> allowsInlineStyles, bool allowInlineStyleAttributes,
        CancellationToken cancellationToken = default) => EnforceInlineContentPolicy(html, allowsInlineScripts,
            allowsInlineStyles, _ => allowInlineStyleAttributes, cancellationToken);

    /// <summary>Applies inline-element checks and source-sensitive style-attribute authorization.</summary>
    /// <remarks>Spec: csp3; <see href="https://www.w3.org/TR/CSP3/#match-element-to-source-list">match an element to a source list</see>.</remarks>
    public static void EnforceInlineContentPolicy(string html, Func<string?, string, bool> allowsInlineScripts,
        Func<string?, string, bool> allowsInlineStyles, Func<string, bool> allowsInlineStyleAttributes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(allowsInlineScripts);
        ArgumentNullException.ThrowIfNull(allowsInlineStyles);
        ArgumentNullException.ThrowIfNull(allowsInlineStyleAttributes);
        var document = HtmlParser.Parse(html, DocumentHtmlOptions, cancellationToken).Document;
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName == "script" && element.GetAttribute("src") is null
                && !allowsInlineScripts(element.GetAttribute("nonce"), element.TextContent ?? string.Empty))
            {
                throw new PageNavigationException("Content-Security-Policy blocked an inline script element.");
            }
            var styleAttribute = element.GetAttribute("style");
            if ((element.LocalName == "style"
                    && !allowsInlineStyles(element.GetAttribute("nonce"), element.TextContent ?? string.Empty))
                || (styleAttribute is not null && !allowsInlineStyleAttributes(styleAttribute)))
            {
                throw new PageNavigationException("Content-Security-Policy blocked inline style content.");
            }
        }
    }
    /// <summary>Import URLs in one stylesheet, resolved against its final response URL.</summary>
    /// <remarks>Spec: css-cascade; <see href="https://www.w3.org/TR/css-cascade-5/#at-import">import rules</see>.
    /// Leading imports are supported with optional media lists containing exact all/screen/print media types; imports
    /// whose list excludes all and screen are ignored in the screen-only renderer. Other conditions and cascade layers
    /// fail visibly.</remarks>
    public static IReadOnlyList<string> DiscoverStylesheetImports(string css, BrowserUrl stylesheetUrl,
        CancellationToken cancellationToken = default) =>
        CssImports.Parse(LinkedStylesheets.StripCharsetRule(css), stylesheetUrl, cancellationToken)
            .Imports.Select(url => url.Href).ToArray();
    /// <summary>Embedded and browser-provided linked author sources in document (cascade) order.</summary>
    /// <remarks>Spec: css-cascade; <see href="https://www.w3.org/TR/css-cascade-5/#cascade-order">order of appearance</see>.
    /// Links whose resolved URL is absent from <paramref name="stylesheets"/> (for example, added or changed by scripts)
    /// throw; nothing is fetched here.</remarks>
    public static IReadOnlyList<CssStyleSource> CollectStyles(DomDocument document, CssOptions? options = null,
        CancellationToken cancellationToken = default, BrowserUrl? documentUrl = null,
        IReadOnlyList<PageStylesheet>? stylesheets = null, BrowserUrl? baseUrlOverride = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var limits = options ?? new();
        if (limits.MaxStyleSources <= 0 || limits.MaxInputCharacters <= 0) { throw new ArgumentOutOfRangeException(nameof(options)); }
        var provided = (stylesheets ?? []).ToDictionary(sheet => sheet.Url, sheet => sheet, StringComparer.Ordinal);
        var sources = new List<CssStyleSource>();
        long characters = 0;
        var baseUrl = baseUrlOverride ?? (documentUrl is null
            ? null
            : LinkedStylesheets.BaseUrl(document, documentUrl, cancellationToken));
        foreach (var element in document.Descendants().OfType<DomElement>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (LinkedStylesheets.Resolve(element, documentUrl, baseUrl) is { } url)
            {
                if (!provided.TryGetValue(url, out var linked))
                {
                    throw new PageNavigationException($"Linked stylesheet {url} was not provided by the browser; "
                        + "renderers never fetch and links added or changed by scripts are unsupported.");
                }
                Expand(LinkedStylesheets.StripCharsetRule(linked.Css), BrowserUrl.Parse(linked.BaseUrl),
                    "Linked", [linked.Url, linked.BaseUrl]);
                continue;
            }
            if (element.LocalName != "style") { continue; }
            var inlineCss = InlineCss(element);
            if (!LinkedStylesheets.AppliesToScreen(element.GetAttribute("media"))) { continue; }
            Expand(inlineCss, baseUrl, "Embedded", []);
        }
        return sources.AsReadOnly();

        void Expand(string css, BrowserUrl? sourceBaseUrl, string kind, HashSet<string> ancestors)
        {
            characters += css.Length;
            if (characters > limits.MaxInputCharacters) { throw new CssLimitException(kind + " stylesheet character limit exceeded."); }
            var parsed = CssImports.Parse(css, sourceBaseUrl, cancellationToken);
            foreach (var import in parsed.Imports)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ancestors.Contains(import.Href)) { continue; }
                if (!provided.TryGetValue(import.Href, out var imported))
                {
                    throw new PageNavigationException($"Imported stylesheet {import.Href} was not provided by the browser; "
                        + "renderers never fetch.");
                }
                var nextAncestors = new HashSet<string>(ancestors, StringComparer.Ordinal)
                {
                    import.Href,
                    imported.BaseUrl
                };
                Expand(LinkedStylesheets.StripCharsetRule(imported.Css), BrowserUrl.Parse(imported.BaseUrl), kind, nextAncestors);
            }
            if (sources.Count >= limits.MaxStyleSources) { throw new CssLimitException(kind + " stylesheet source limit exceeded."); }
            sources.Add(new(parsed.Css));
        }
    }

    private static string InlineCss(DomElement element)
    {
        var type = element.GetAttribute("type");
        if (type is { Length: > 0 } && !type.Equals("text/css", StringComparison.OrdinalIgnoreCase))
        {
            throw new PageNavigationException("Non-CSS style elements are unsupported.");
        }
        if (!LinkedStylesheets.SupportsMedia(element.GetAttribute("media")))
        {
            throw new PageNavigationException("Embedded stylesheet media must be absent or a comma-separated list containing only exact 'all', 'screen', or 'print' media types.");
        }
        if (element.GetAttribute("title") is { Length: > 0 })
        {
            throw new PageNavigationException("Named/alternate stylesheet sets are deferred.");
        }
        return string.Concat(element.ChildNodes.OfType<DomText>().Select(node => node.Data));
    }
    public static bool IsRenderFailure(Exception exception) => exception is PageNavigationException or HtmlLimitException
        or UnsupportedHtmlException or CssLimitException or UnsupportedCssException or LayoutLimitException or UnsupportedLayoutException
        or TextLimitException or UnsupportedTextException or FontLoadException or PaintLimitException or UnsupportedPaintException
        or ScriptExecutionException or ScriptLimitException;
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        var retained = committed;
        var pending = candidate;
        committed = null; candidate = null;
        try
        {
            try { pending?.Release(); }
            finally { retained?.Release(); }
        }
        finally { paint.Dispose(); foreach (var font in fonts) { font.Dispose(); } }
    }
}
