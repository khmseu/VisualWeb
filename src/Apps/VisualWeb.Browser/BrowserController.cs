using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VisualWeb.Core.Encoding;
using VisualWeb.Core.Url;
using VisualWeb.Ipc.Contracts;

namespace VisualWeb.Browser;

public readonly record struct TextareaVisualLine(int Start, int End);

/// <summary>UI-thread transactional navigation over local or asynchronous process renderers.</summary>
/// <remarks>Process results are published only by the UI pump; process separation is not OS confinement.
/// <see cref="BrowserTab.Origin"/> is taken from the browser-side <see cref="LoadedPage"/> and changes only when that
/// document is rendered, accepted by <see cref="IPageRenderer.CommitDocument"/> and published.
/// With <see cref="IsolatesOrigins"/>, top-level navigation keeps each tab renderer strictly per origin
/// (<see href="https://html.spec.whatwg.org/multipage/browsers.html#same-origin">same origin</see>, spec ID html):
/// the final <see cref="LoadedPage.Origin"/> is compared with the committed document origin; same-origin documents
/// reuse the committed renderer, while cross-origin and every new opaque document render in a fresh factory
/// candidate that replaces (and disposes) the committed renderer only after render, commit and history succeed.
/// This is navigation renderer rotation, not site isolation, frame isolation or same-origin policy enforcement.</remarks>
public sealed class BrowserController : IDisposable
{
    private sealed class Content(IPageSource source, IPageRenderer renderer)
    {
        internal IPageSource Source { get; } = source;
        internal IPageRenderer Renderer { get; set; } = renderer;
        /// <summary>Whether any document content has been sent to <see cref="Renderer"/>.</summary>
        internal bool Used { get; set; }
        internal LoadedPage? Document { get; set; }
        internal BrowserPage? Page { get; set; }
        internal PageViewport? Viewport { get; set; }
        internal double ScrollY { get; set; }
        internal double ScrollX { get; set; }
        internal bool ResizeFailed { get; set; }
        internal bool PageFocused { get; set; }
        internal int FocusedLink { get; set; } = -1;
        /// <summary>Tree-order index into the page's form controls; mutually exclusive with <see cref="FocusedLink"/>.</summary>
        internal int FocusedControl { get; set; } = -1;
        /// <summary>Stable renderer-local identity for the selected in-page focus target.</summary>
        internal int FocusedTargetId { get; set; }
        /// <summary>Browser-owned edited values of the committed document's fields, keyed by control index.</summary>
        internal Dictionary<int, AddressEditor> Fields { get; } = [];
        internal Dictionary<int, int> TextareaFirstLines { get; } = [];
        internal Dictionary<int, IReadOnlyList<TextareaVisualLine>> TextareaLines { get; } = [];
        internal Dictionary<int, double> NestedScrollOffsets { get; } = [];
        internal HashSet<int> Dirty { get; } = [];
        internal Dictionary<int, bool> CheckedStates { get; } = [];
        internal Dictionary<int, int> SelectedOptions { get; } = [];
        internal Dictionary<int, int> ActiveSelectOptions { get; } = [];
        internal Dictionary<int, HashSet<int>> MultipleSelectedOptions { get; } = [];
        internal Dictionary<int, int> MultipleSelectRangeAnchors { get; } = [];
        /// <summary>First visible option row of single- and multiple-select listboxes, keyed by control index.</summary>
        internal Dictionary<int, int> ListboxFirstOptions { get; } = [];
        internal Dictionary<int, string> LastChangeValues { get; } = [];
        internal int TextSelectionStart { get; set; } = -1;
        internal int TextSelectionEnd { get; set; } = -1;
        internal bool SelectingText { get; set; }
    }
    private sealed class Operation(TabId tab, long generation, Task<LoadedPage> load, CancellationTokenSource cancellation,
        int? traversal, bool replace, bool resize = false, bool scroll = false,
        double restoreScrollY = 0, double restoreScrollX = 0)
    {
        internal TabId Tab { get; } = tab;
        internal long Generation { get; } = generation;
        internal Task<LoadedPage> Load { get; } = load;
        internal CancellationTokenSource Cancellation { get; } = cancellation;
        internal int? Traversal { get; } = traversal;
        internal bool Replace { get; } = replace;
        internal bool Resize { get; } = resize;
        internal bool Scroll { get; } = scroll;
        internal double RestoreScrollY { get; } = restoreScrollY;
        internal double RestoreScrollX { get; } = restoreScrollX;
        /// <summary>Trusted page click that must complete before the retained repaint and any link activation.</summary>
        internal Task<bool>? Click { get; set; }
        internal Task<PageFormControlEventResult>? ClickWithState { get; set; }
        internal Task<PageFormControlEventResult>? FormControlEvent { get; set; }
        internal IReadOnlyList<PageFormControlEventType>? FormControlEvents { get; init; }
        internal int FormControlId { get; init; }
        internal PageFormControlState[]? FormControlStates { get; set; }
        internal IReadOnlyList<PageFormControlState>? UserEditedControlStates { get; init; }
        internal bool ClickDispatchStarted { get; set; }
        internal bool FormControlEventDispatchStarted { get; set; }
        internal PageLinkTarget? ClickLink { get; set; }
        internal int ClickFocusTargetId { get; init; }
        internal bool ClickButton { get; init; }
        internal bool ClickReset { get; init; }
        internal bool ClickSubmit { get; init; }
        internal int SubmitterControlId { get; init; }
        internal Guid SubmitActivationId { get; init; }
        internal Task<PageFormControlEventResult>? SubmitEvent { get; set; }
        internal Task? SubmitActivationCancel { get; set; }
        internal bool SubmitActivationCleanupOnly { get; set; }
        internal string? SubmitActivationFailure { get; set; }
        internal PageFormControlEventResult? SubmitClickResult { get; set; }
        internal BrowserPage? SubmitClickPage { get; set; }
        internal Content? SubmitStagedContent { get; set; }
        internal int ClickLinkIndex { get; init; }
        internal bool ClickActivatesNewTab { get; init; }
        internal bool ClickForceNewTab { get; init; }
        internal PageLinkEventType ClickEventType { get; init; } = PageLinkEventType.Click;
        internal IReadOnlyList<(int TargetId, PageFocusEventType EventType)>? FocusEvents { get; init; }
        internal int FocusEventIndex { get; set; }
        internal Task? FocusEvent { get; set; }
        internal LoadedPage? Document { get; set; }
        internal Task<BrowserPage>? Render { get; set; }
        internal PageViewport? Viewport { get; set; }
        internal BrowserUrl? FragmentDestination { get; init; }
        /// <summary>The renderer that actually received this operation's document.</summary>
        internal IPageRenderer? Renderer { get; set; }
        /// <summary>An unpromoted origin-isolation candidate owned (and disposed) by this operation.</summary>
        internal IPageRenderer? Candidate { get; set; }
        internal void ReleaseCandidate()
        {
            var candidate = Candidate;
            Candidate = null;
            candidate?.Dispose();
        }
    }
    private sealed record FormStateDeltaApplication(
        int Index, PageFormControlState Delta, AddressEditor? Editor, HashSet<int>? Selected);
    private sealed record FormStateDeltaPlan(IReadOnlyList<FormStateDeltaApplication> Applicable);
    private readonly Dictionary<TabId, Content> content = [];
    private readonly List<Operation> operations = [];
    private readonly Func<IPageSource> sourceFactory;
    private readonly Func<IPageRenderer> rendererFactory;
    private readonly Func<TabId, BrowserUrl, CancellationToken, ValueTask<bool>>? pageNavigationAuthorizer;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private bool disposed;
    public BrowserSession Session { get; }
    /// <summary>Whether top-level navigations rotate to a fresh renderer for each new cross-origin or opaque document.</summary>
    public bool IsolatesOrigins { get; }
    public event Action<TabId>? Changed;
    public event Action<TabId, string>? Failed;

    public BrowserController(Func<IPageSource> sourceFactory, Func<IPageRenderer> rendererFactory, BrowserOptions? options = null,
        bool isolateOrigins = false,
        Func<TabId, BrowserUrl, CancellationToken, ValueTask<bool>>? pageNavigationAuthorizer = null)
    {
        IsolatesOrigins = isolateOrigins;
        ArgumentNullException.ThrowIfNull(sourceFactory);
        ArgumentNullException.ThrowIfNull(rendererFactory);
        this.sourceFactory = sourceFactory; this.rendererFactory = rendererFactory;
        this.pageNavigationAuthorizer = pageNavigationAuthorizer;
        Session = new(options);
    }
    public BrowserTab CreateTab(BrowserWindowId window, bool activate = true)
    {
        Check();
        var tab = Session.CreateTab(window, activate);
        IPageSource? source = null;
        try
        {
            source = sourceFactory();
            content.Add(tab.Id, new(source, rendererFactory()));
            return tab;
        }
        catch { source?.Dispose(); Session.CloseTab(tab.Id); throw; }
    }
    public BrowserPage? Page(TabId tab) { Check(); return content[tab].Page; }
    public double ScrollY(TabId tab) { Check(); return content[tab].ScrollY; }
    public double ScrollX(TabId tab) { Check(); return content[tab].ScrollX; }
    private static PageScrollOffset[] SnapshotScrollOffsets(Content owner) =>
        owner.NestedScrollOffsets.OrderBy(pair => pair.Key)
            .Select(pair => new PageScrollOffset(pair.Key, pair.Value)).ToArray();
    public bool PageHasFocus(TabId tab) { Check(); return content[tab].PageFocused; }
    public int FocusedLinkIndex(TabId tab) { Check(); return content[tab].FocusedLink; }
    public void FocusPage(TabId id, bool focused = true)
    {
        Check();
        var owner = content[id];
        var previousTarget = ActiveFocusTarget(owner);
        owner.PageFocused = focused && owner.Page is not null;
        SynchronizeFocusTargetId(owner);
        QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner));
        if (!owner.PageFocused) { owner.MultipleSelectRangeAnchors.Clear(); }
        Changed?.Invoke(id);
    }
    public void FocusLink(TabId id, int index)
    {
        Check();
        var owner = content[id];
        FocusLink(id, owner, index, queueTransition: true);
    }
    private void FocusLink(TabId id, Content owner, int index, bool queueTransition)
    {
        var previousTarget = ActiveFocusTarget(owner);
        var count = owner.Page?.LinkTargets.Count ?? 0;
        var nextIndex = count == 0 ? -1 : index < 0 ? -1 : Math.Clamp(index, 0, count - 1);
        var nextTarget = nextIndex >= 0 ? owner.Page!.LinkTargets[nextIndex].FocusTargetId : 0;
        if (previousTarget != nextTarget) { QueueTextChangeOnBlur(id, owner, previousTarget); }
        owner.PageFocused = owner.Page is not null;
        owner.FocusedLink = count == 0 ? -1 : Math.Clamp(index, -1, count - 1);
        owner.FocusedControl = -1;
        SynchronizeFocusTargetId(owner);
        if (queueTransition) { QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner)); }
        owner.MultipleSelectRangeAnchors.Clear();
        Changed?.Invoke(id);
    }
    /// <summary>Moves page focus through the merged tree order of focusable form controls and links, wrapping.</summary>
    /// <returns>The focused link index, or -1 when a form control (or nothing) is focused.</returns>
    public int MoveLinkFocus(TabId id, bool backwards = false)
    {
        Check();
        var owner = content[id];
        var previousTarget = ActiveFocusTarget(owner);
        var targets = Targets(owner.Page);
        var position = Position(owner, targets);
        var count = targets.Count;
        SetPosition(owner, targets, count == 0 ? -1
            : position < 0 ? backwards ? count - 1 : 0
            : (position + (backwards ? count - 1 : 1)) % count);
        SynchronizeFocusTargetId(owner);
        ScrollFocusedLinkIntoView(id, owner);
        QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner));
        Changed?.Invoke(id);
        return owner.FocusedLink;
    }
    public int FocusedControlIndex(TabId tab) { Check(); return content[tab].FocusedControl; }
    /// <summary>Number of keyboard focus targets on the page: visible enabled controls plus rendered text links.</summary>
    public int PageFocusCount(TabId tab) { Check(); return Targets(content[tab].Page).Count; }
    public int PageFocusPosition(TabId tab) { Check(); var owner = content[tab]; return Position(owner, Targets(owner.Page)); }
    public void FocusPagePosition(TabId id, int position)
    {
        Check();
        var owner = content[id];
        var previousTarget = ActiveFocusTarget(owner);
        var targets = Targets(owner.Page);
        SetPosition(owner, targets, targets.Count == 0 ? -1 : Math.Clamp(position, -1, targets.Count - 1));
        SynchronizeFocusTargetId(owner);
        ScrollFocusedLinkIntoView(id, owner);
        QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner));
        Changed?.Invoke(id);
    }
    private void ScrollFocusedLinkIntoView(TabId id, Content owner)
    {
        if (owner.FocusedLink < 0 || owner.Page is not { } page
            || owner.FocusedLink >= page.LinkTargets.Count) { return; }
        var target = page.LinkTargets[owner.FocusedLink];
        if (target.Rects.Count != 0) { return; }
        ScrollBy(id, target.DocumentX - owner.ScrollX, target.DocumentY - owner.ScrollY);
    }
    /// <summary>Begins a browser-owned selection on the visible shaped text cluster under the pointer.</summary>
    public bool StartTextSelection(TabId id, double x, double y, PageViewport? displayedViewport = null)
    {
        Check();
        var owner = content[id];
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Text selection coordinates must be finite."); }
        if (owner.Page is null || owner.Viewport is not { } viewport || !MatchesViewport(owner, displayedViewport)
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height)
        {
            var changed = owner.TextSelectionStart >= 0;
            ClearTextSelection(owner);
            if (changed) { Changed?.Invoke(id); }
            return false;
        }
        var index = HitText(owner.Page, x, y);
        if (index < 0)
        {
            var changed = owner.TextSelectionStart >= 0;
            ClearTextSelection(owner);
            if (changed) { Changed?.Invoke(id); }
            return false;
        }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.TextSelectionStart = index;
        owner.TextSelectionEnd = index;
        owner.SelectingText = true;
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Selects the visible same-line word containing the shaped cluster under the pointer.</summary>
    public bool SelectTextWord(TabId id, double x, double y, PageViewport? displayedViewport = null)
    {
        Check();
        var owner = content[id];
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Text selection coordinates must be finite."); }
        if (owner.Page is not { } page || owner.Viewport is not { } viewport || !MatchesViewport(owner, displayedViewport)
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height) { return false; }
        var index = HitText(page, x, y);
        if (index < 0) { return false; }

        var first = index;
        var last = index;
        var lineY = page.TextTargets[index].Rect.Y;
        if (IsWordCluster(page.TextTargets[index].Text))
        {
            while (first > 0 && Math.Abs(page.TextTargets[first - 1].Rect.Y - lineY) <= 0.5
                && IsWordCluster(page.TextTargets[first - 1].Text)) { first--; }
            while (last + 1 < page.TextTargets.Count && Math.Abs(page.TextTargets[last + 1].Rect.Y - lineY) <= 0.5
                && IsWordCluster(page.TextTargets[last + 1].Text)) { last++; }
        }

        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.TextSelectionStart = first;
        owner.TextSelectionEnd = last;
        owner.SelectingText = false;
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Selects the visible shaped clusters on the visual line containing the pointer.</summary>
    public bool SelectTextVisualLine(TabId id, double x, double y, PageViewport? displayedViewport = null)
    {
        Check();
        var owner = content[id];
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Text selection coordinates must be finite."); }
        if (owner.Page is not { } page || owner.Viewport is not { } viewport || !MatchesViewport(owner, displayedViewport)
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height) { return false; }
        var index = HitText(page, x, y);
        if (index < 0) { return false; }

        var first = index;
        var last = index;
        var lineY = page.TextTargets[index].Rect.Y;
        while (first > 0 && Math.Abs(page.TextTargets[first - 1].Rect.Y - lineY) <= 0.5) { first--; }
        while (last + 1 < page.TextTargets.Count && Math.Abs(page.TextTargets[last + 1].Rect.Y - lineY) <= 0.5)
        { last++; }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.TextSelectionStart = first;
        owner.TextSelectionEnd = last;
        owner.SelectingText = false;
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Extends a pointer selection to a visible shaped text cluster.</summary>
    public bool ExtendTextSelection(TabId id, double x, double y, PageViewport? displayedViewport = null)
    {
        Check();
        var owner = content[id];
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Text selection coordinates must be finite."); }
        if (!owner.SelectingText || owner.Page is null || owner.Viewport is not { } viewport
            || !MatchesViewport(owner, displayedViewport) || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height)
        { return false; }
        var index = HitText(owner.Page, x, y);
        if (index < 0 || index == owner.TextSelectionEnd) { return false; }
        owner.TextSelectionEnd = index;
        Changed?.Invoke(id);
        return true;
    }
    public void EndTextSelection(TabId id)
    {
        Check();
        content[id].SelectingText = false;
    }
    public bool ClearSelectedText(TabId id)
    {
        Check();
        var owner = content[id];
        if (owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return false; }
        ClearTextSelection(owner);
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Extends the existing selection to the visible text cluster under a Shift-click.</summary>
    public bool ExtendSelectedText(TabId id, double x, double y, PageViewport? displayedViewport = null)
    {
        Check();
        var owner = content[id];
        if (owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return false; }
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Text selection coordinates must be finite."); }
        if (owner.Page is null || owner.Viewport is not { } viewport || !MatchesViewport(owner, displayedViewport)
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height) { return false; }
        var index = HitText(owner.Page, x, y);
        if (index < 0) { return false; }
        if (index == owner.TextSelectionEnd) { return true; }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.TextSelectionEnd = index;
        owner.SelectingText = false;
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Moves the active endpoint of an existing selection by one paint-order text cluster.</summary>
    public bool ExtendSelectedTextByKey(TabId id, bool forward)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return false; }
        var end = Math.Clamp(owner.TextSelectionEnd + (forward ? 1 : -1), 0, page.TextTargets.Count - 1);
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.SelectingText = false;
        if (end != owner.TextSelectionEnd)
        {
            owner.TextSelectionEnd = end;
            Changed?.Invoke(id);
        }
        return true;
    }
    /// <summary>Moves the active endpoint to the first or last fragment on its visual line.</summary>
    public bool ExtendSelectedTextToLineBoundary(TabId id, bool endOfLine)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return false; }
        var lineY = page.TextTargets[owner.TextSelectionEnd].Rect.Y;
        var end = owner.TextSelectionEnd;
        for (var index = 0; index < page.TextTargets.Count; index++)
        {
            if (Math.Abs(page.TextTargets[index].Rect.Y - lineY) <= 0.5
                && (endOfLine ? index > end : index < end)) { end = index; }
        }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.SelectingText = false;
        if (end != owner.TextSelectionEnd)
        {
            owner.TextSelectionEnd = end;
            Changed?.Invoke(id);
        }
        return true;
    }
    /// <summary>Moves the active endpoint to the nearest fragment on the adjacent visual line.</summary>
    public bool ExtendSelectedTextVertically(TabId id, bool down)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return false; }
        var current = page.TextTargets[owner.TextSelectionEnd].Rect;
        var centerX = current.X + current.Width / 2;
        var nearestLineDistance = double.PositiveInfinity;
        var targetY = 0.0;
        foreach (var target in page.TextTargets)
        {
            var delta = target.Rect.Y - current.Y;
            var distance = Math.Abs(delta);
            if ((down ? delta > 0.5 : delta < -0.5) && distance < nearestLineDistance)
            {
                nearestLineDistance = distance;
                targetY = target.Rect.Y;
            }
        }
        var end = owner.TextSelectionEnd;
        if (double.IsFinite(nearestLineDistance))
        {
            var nearestXDistance = double.PositiveInfinity;
            for (var index = 0; index < page.TextTargets.Count; index++)
            {
                var rect = page.TextTargets[index].Rect;
                var horizontalDistance = Math.Abs(rect.X + rect.Width / 2 - centerX);
                if (Math.Abs(rect.Y - targetY) <= 0.5 && horizontalDistance < nearestXDistance)
                {
                    nearestXDistance = horizontalDistance;
                    end = index;
                }
            }
        }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.SelectingText = false;
        if (end != owner.TextSelectionEnd)
        {
            owner.TextSelectionEnd = end;
            Changed?.Invoke(id);
        }
        return true;
    }
    public bool SelectAllVisibleText(TabId id)
    {
        Check();
        var owner = content[id];
        var count = owner.Page?.TextTargets.Count ?? 0;
        if (count == 0) { return false; }
        owner.PageFocused = true;
        ClearFocusedPageTarget(id, owner);
        owner.TextSelectionStart = 0;
        owner.TextSelectionEnd = count - 1;
        owner.SelectingText = false;
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Selected shaped-cluster text in paint order, with line breaks between visibly distinct lines.</summary>
    public string SelectedText(TabId id)
    {
        Check();
        var owner = content[id];
        if (owner.Page is null || owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0) { return ""; }
        var first = Math.Min(owner.TextSelectionStart, owner.TextSelectionEnd);
        var last = Math.Max(owner.TextSelectionStart, owner.TextSelectionEnd);
        var output = new System.Text.StringBuilder();
        var previousY = owner.Page.TextTargets[first].Rect.Y;
        for (var index = first; index <= last; index++)
        {
            var target = owner.Page.TextTargets[index];
            if (index > first && target.Rect.Y > previousY + 0.5) { output.Append('\n'); }
            output.Append(target.Text);
            previousY = target.Rect.Y;
        }
        return output.ToString();
    }
    public IReadOnlyList<PageLinkRect> SelectedTextRects(TabId id)
    {
        Check();
        var owner = content[id];
        if (owner.Page is null || owner.TextSelectionStart < 0 || owner.TextSelectionEnd < 0)
        { return Array.Empty<PageLinkRect>(); }
        var first = Math.Min(owner.TextSelectionStart, owner.TextSelectionEnd);
        var last = Math.Max(owner.TextSelectionStart, owner.TextSelectionEnd);
        return owner.Page.TextTargets.Skip(first).Take(last - first + 1).Select(target => target.Rect).ToArray();
    }
    private static int HitText(BrowserPage page, double x, double y)
    {
        for (var index = page.TextTargets.Count - 1; index >= 0; index--)
        {
            if (page.TextTargets[index].Rect.Contains(x, y)) { return index; }
        }
        return -1;
    }
    private static bool IsWordCluster(string text)
    {
        if (text.Length == 0) { return false; }
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (!Rune.IsLetterOrDigit(rune)
                && category is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                    or UnicodeCategory.EnclosingMark or UnicodeCategory.ConnectorPunctuation)) { return false; }
        }
        return true;
    }
    private static void ClearTextSelection(Content owner)
    {
        owner.TextSelectionStart = -1;
        owner.TextSelectionEnd = -1;
        owner.SelectingText = false;
    }
    /// <summary>Focuses a visible, enabled, non-hidden control; returns false (leaving focus unchanged) otherwise.</summary>
    public bool FocusControl(TabId id, int index)
        => FocusControl(id, index, queueTransition: true);
    private bool FocusControl(TabId id, int index, bool queueTransition)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count || !Focusable(page.FormControls[index]))
        { return false; }
        var previousTarget = ActiveFocusTarget(owner);
        var nextTarget = page.FormControls[index].FocusTargetId;
        if (previousTarget != nextTarget) { QueueTextChangeOnBlur(id, owner, previousTarget); }
        owner.PageFocused = true;
        owner.FocusedLink = -1;
        owner.MultipleSelectRangeAnchors.Clear();
        owner.FocusedControl = index;
        SynchronizeFocusTargetId(owner);
        var control = page.FormControls[index];
        if (control.Kind is "text" or "search" or "tel" or "url" or "password" or "textarea")
        { owner.LastChangeValues.TryAdd(control.ControlId, Value(owner, index)); }
        if (queueTransition) { QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner)); }
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Whether committed text should be routed to the focused editable form field.</summary>
    public bool EditingFormControl(TabId id)
    {
        Check();
        var owner = content[id];
        return owner.PageFocused && owner.Page is { } page && owner.FocusedControl >= 0
            && page.FormControls[owner.FocusedControl] is { Kind: "text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "color" or "textarea", ReadOnly: false, Disabled: false };
    }
    public bool IsMultilineFormControl(TabId id)
    {
        Check();
        var owner = content[id];
        return EditingFormControl(id) && owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea";
    }
    /// <summary>Current value: the browser-owned edit when present, otherwise the renderer-reported initial value.</summary>
    public bool FormControlChecked(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index].Kind is not ("checkbox" or "radio"))
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        return owner.CheckedStates.GetValueOrDefault(index, page.FormControls[index].Checked);
    }
    /// <summary>Toggles the focused enabled checkbox, returning false for other focus targets.</summary>
    public bool ToggleFocusedCheckable(TabId id)
    {
        Check();
        var owner = content[id];
        return owner.PageFocused && owner.FocusedControl >= 0 && owner.Page is { } page
            && ToggleCheckable(id, owner, owner.FocusedControl, page.FormControls[owner.FocusedControl]);
    }
    /// <summary>Activates the focused button, including script clicks for type=button.</summary>
    public bool ActivateFocusedButton(TabId id)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.FocusedControl < 0 || owner.Page is not { } page) { return false; }
        var control = page.FormControls[owner.FocusedControl];
        if (control.Kind is not ("submit" or "button" or "reset" or "inert")) { return false; }
        _ = ActivateControl(id, owner, owner.FocusedControl);
        return true;
    }
    public string FormControlValue(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count)
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        return Value(owner, index);
    }
    public int SelectedOptionIndex(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index].Kind != "select")
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        return SelectedOption(owner, index);
    }

    /// <summary>Gets the browser-owned navigation cursor, independent of multiple selection.</summary>
    public int ActiveSelectOptionIndex(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index].Kind != "select") { throw new ArgumentOutOfRangeException(nameof(index)); }
        return ActiveSelectOption(owner, index);
    }

    /// <summary>Toggles the enabled multiple-select cursor option without dismissing browser chrome.</summary>
    public bool ToggleFocusedMultipleSelectOption(TabId id)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false, Multiple: true })
        { return false; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var option = ActiveSelectOption(owner, owner.FocusedControl);
        if (option >= 0) { _ = SelectOptionFromPointer(id, owner.FocusedControl, option); }
        return true;
    }

    /// <summary>Extends the focused multiple-select range from its Shift-gesture anchor.</summary>
    public bool ExtendFocusedMultipleSelectRange(TabId id, int direction)
    {
        Check();
        if (direction is not (-1 or 1)) { throw new ArgumentOutOfRangeException(nameof(direction)); }
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false, Multiple: true } control)
        { return false; }
        var controlIndex = owner.FocusedControl;
        var cursor = ActiveSelectOption(owner, controlIndex);
        if (cursor < 0) { return true; }
        var anchor = owner.MultipleSelectRangeAnchors.GetValueOrDefault(controlIndex, cursor);
        var candidate = cursor + direction;
        while (candidate >= 0 && candidate < control.Options.Length && control.Options[candidate].Disabled)
        { candidate += direction; }
        return UpdateFocusedMultipleSelectRange(id, owner, control, controlIndex, cursor, anchor, candidate);
    }

    /// <summary>Extends the focused multiple-select range to its first or last enabled option.</summary>
    public bool ExtendFocusedMultipleSelectRangeToEndpoint(TabId id, bool last)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false, Multiple: true } control)
        { return false; }
        var controlIndex = owner.FocusedControl;
        var cursor = ActiveSelectOption(owner, controlIndex);
        if (cursor < 0) { return true; }
        var candidate = last ? control.Options.Length - 1 : 0;
        var direction = last ? -1 : 1;
        while (candidate >= 0 && candidate < control.Options.Length && control.Options[candidate].Disabled)
        { candidate += direction; }
        var anchor = owner.MultipleSelectRangeAnchors.GetValueOrDefault(controlIndex, cursor);
        return UpdateFocusedMultipleSelectRange(id, owner, control, controlIndex, cursor, anchor, candidate);
    }

    private bool UpdateFocusedMultipleSelectRange(TabId id, Content owner, PageFormControl control,
        int controlIndex, int cursor, int anchor, int candidate)
    {
        owner.MultipleSelectRangeAnchors[controlIndex] = anchor;
        if (candidate < 0 || candidate >= control.Options.Length) { return true; }
        var range = new HashSet<int>();
        for (var option = Math.Min(anchor, candidate); option <= Math.Max(anchor, candidate); option++)
        {
            if (!control.Options[option].Disabled) { range.Add(option); }
        }
        var selected = MultipleSelectedOptions(owner, controlIndex);
        var selectionChanged = !selected.SetEquals(range);
        var cursorChanged = cursor != candidate;
        var firstVisible = ListboxFirstOption(owner, controlIndex);
        owner.ActiveSelectOptions[controlIndex] = candidate;
        var scrolled = KeepListboxOptionVisible(owner, controlIndex, candidate)
            && firstVisible != ListboxFirstOption(owner, controlIndex);
        if (selectionChanged)
        {
            owner.MultipleSelectedOptions[controlIndex] = range;
            QueueFormControlEvents(id, owner, controlIndex,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
        }
        if (selectionChanged || cursorChanged || scrolled) { Changed?.Invoke(id); }
        return true;
    }

    /// <summary>Ends any active multiple-select range gesture.</summary>
    public void ClearMultipleSelectRangeAnchors(TabId id)
    {
        Check();
        content[id].MultipleSelectRangeAnchors.Clear();
    }

    /// <summary>Selects every enabled option in the focused multiple-select control.</summary>
    public bool SelectAllFocusedMultipleOptions(TabId id)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false, Multiple: true } control)
        { return false; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var selected = MultipleSelectedOptions(owner, owner.FocusedControl);
        var changed = false;
        for (var index = 0; index < control.Options.Length; index++)
        {
            if (!control.Options[index].Disabled) { changed |= selected.Add(index); }
        }
        if (changed)
        {
            QueueFormControlEvents(id, owner, owner.FocusedControl,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            Changed?.Invoke(id);
        }
        return true;
    }

    /// <summary>Gets browser-owned enabled select options in document order.</summary>
    public IReadOnlyList<int> SelectedOptionIndices(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index] is not { Kind: "select" } control)
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        if (control.Multiple) { return SelectedOptions(owner, index).Order().ToArray(); }
        var selected = SelectedOption(owner, index);
        return selected >= 0 && !control.Options[selected].Disabled ? [selected] : [];
    }

    /// <summary>Sets a single-select option from browser-owned popup interaction.</summary>
    public bool SelectOptionFromPointer(TabId id, int controlIndex, int optionIndex)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.FocusedControl != controlIndex || owner.Page is not { } page
            || controlIndex < 0 || controlIndex >= page.FormControls.Count
            || page.FormControls[controlIndex] is not { Kind: "select", Disabled: false } control
            || optionIndex < 0 || optionIndex >= control.Options.Length)
        { return false; }
        if (control.Options[optionIndex].Disabled) { return false; }
        if (control.Multiple)
        {
            owner.MultipleSelectRangeAnchors.Remove(controlIndex);
            owner.ActiveSelectOptions[controlIndex] = optionIndex;
            KeepListboxOptionVisible(owner, controlIndex, optionIndex);
            var selected = MultipleSelectedOptions(owner, controlIndex);
            if (!selected.Add(optionIndex)) { selected.Remove(optionIndex); }
            QueueFormControlEvents(id, owner, controlIndex,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            Changed?.Invoke(id);
            return true;
        }
        if (SelectedOption(owner, controlIndex) != optionIndex)
        {
            owner.SelectedOptions[controlIndex] = optionIndex;
            KeepListboxOptionVisible(owner, controlIndex, optionIndex);
            QueueFormControlEvents(id, owner, controlIndex,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            Changed?.Invoke(id);
        }
        return true;
    }

    /// <summary>Selects a single-select option or moves a multiple-select cursor to a bounded text prefix.</summary>
    public bool SelectFocusedOptionByPrefix(TabId id, string prefix, bool cycleFromCurrent = false)
    {
        Check();
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.Length is 0 or > 64 || prefix.EnumerateRunes().Count() > 32)
        { throw new ArgumentOutOfRangeException(nameof(prefix)); }
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false } control)
        { return false; }
        if (control.Options.Length == 0) { return true; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var selected = ActiveSelectOption(owner, owner.FocusedControl);
        if (!cycleFromCurrent && selected >= 0 && !control.Options[selected].Disabled
            && control.Options[selected].Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            if (KeepListboxOptionVisible(owner, owner.FocusedControl, selected)) { Changed?.Invoke(id); }
            return true;
        }
        var start = selected < 0 ? 0 : (selected + 1) % control.Options.Length;
        for (var offset = 0; offset < control.Options.Length; offset++)
        {
            var candidate = (start + offset) % control.Options.Length;
            if (control.Options[candidate].Disabled
                || !control.Options[candidate].Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
            var firstVisible = ListboxFirstOption(owner, owner.FocusedControl);
            SetActiveSelectOption(owner, owner.FocusedControl, candidate);
            var scrolled = firstVisible != ListboxFirstOption(owner, owner.FocusedControl);
            if (candidate != selected)
            {
                if (!control.Multiple)
                {
                    QueueFormControlEvents(id, owner, owner.FocusedControl,
                        [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
                }
                Changed?.Invoke(id);
            }
            else if (scrolled) { Changed?.Invoke(id); }
            return true;
        }
        return true;
    }

    public bool MoveFocusedSelect(TabId id, int direction)
    {
        Check();
        if (direction is not (-1 or 1)) { throw new ArgumentOutOfRangeException(nameof(direction)); }
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false } control)
        { return false; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var selected = ActiveSelectOption(owner, owner.FocusedControl);
        var candidate = selected < 0 ? (direction > 0 ? 0 : control.Options.Length - 1) : selected + direction;
        while (candidate >= 0 && candidate < control.Options.Length && control.Options[candidate].Disabled)
        { candidate += direction; }
        if (candidate >= 0 && candidate < control.Options.Length && candidate != selected)
        {
            SetActiveSelectOption(owner, owner.FocusedControl, candidate);
            if (!control.Multiple)
            {
                QueueFormControlEvents(id, owner, owner.FocusedControl,
                    [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            }
            Changed?.Invoke(id);
        }
        return true;
    }

    public bool MoveFocusedSelectPage(TabId id, int direction, int optionCount)
    {
        Check();
        if (direction is not (-1 or 1)) { throw new ArgumentOutOfRangeException(nameof(direction)); }
        if (optionCount is < 1 or > 12) { throw new ArgumentOutOfRangeException(nameof(optionCount)); }
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false } control)
        { return false; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var selected = ActiveSelectOption(owner, owner.FocusedControl);
        var candidate = selected < 0 ? (direction > 0 ? 0 : control.Options.Length - 1) : selected + direction;
        var moved = 0;
        while (candidate >= 0 && candidate < control.Options.Length && moved < optionCount)
        {
            if (!control.Options[candidate].Disabled) { moved++; }
            if (moved < optionCount) { candidate += direction; }
        }
        while (candidate >= 0 && candidate < control.Options.Length && control.Options[candidate].Disabled)
        { candidate += direction; }
        if (candidate >= 0 && candidate < control.Options.Length && candidate != selected)
        {
            SetActiveSelectOption(owner, owner.FocusedControl, candidate);
            if (!control.Multiple)
            {
                QueueFormControlEvents(id, owner, owner.FocusedControl,
                    [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            }
            Changed?.Invoke(id);
        }
        return true;
    }

    public bool SetFocusedSelectEndpoint(TabId id, bool last)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "select", Disabled: false } control) { return false; }
        owner.MultipleSelectRangeAnchors.Remove(owner.FocusedControl);
        var candidate = last ? control.Options.Length - 1 : 0;
        var direction = last ? -1 : 1;
        while (candidate >= 0 && candidate < control.Options.Length && control.Options[candidate].Disabled)
        { candidate += direction; }
        if (candidate >= 0 && candidate < control.Options.Length && candidate != ActiveSelectOption(owner, owner.FocusedControl))
        {
            SetActiveSelectOption(owner, owner.FocusedControl, candidate);
            if (!control.Multiple)
            {
                QueueFormControlEvents(id, owner, owner.FocusedControl,
                    [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
            }
            Changed?.Invoke(id);
        }
        return true;
    }

    public bool AdjustFocusedRange(TabId id, int direction)
    {
        Check();
        if (direction is not (-1 or 1)) { throw new ArgumentOutOfRangeException(nameof(direction)); }
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "range", Disabled: false } control) { return false; }
        var value = FormNumber.TryParse(Value(owner, owner.FocusedControl), out var parsed) ? parsed : control.Minimum!.Value;
        var step = control.StepAny ? (control.Maximum!.Value - control.Minimum!.Value) / 100 : control.Step!.Value;
        if (!double.IsFinite(step) || step <= 0) { step = 1; }
        SetRangeValue(owner, owner.FocusedControl, Math.Clamp(value + direction * step, control.Minimum!.Value, control.Maximum!.Value));
        Changed?.Invoke(id);
        return true;
    }
    public bool SetFocusedRangeEndpoint(TabId id, bool maximum)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is not { } page || owner.FocusedControl < 0
            || page.FormControls[owner.FocusedControl] is not { Kind: "range", Disabled: false } control) { return false; }
        SetRangeValue(owner, owner.FocusedControl, maximum ? control.Maximum!.Value : control.Minimum!.Value);
        Changed?.Invoke(id);
        return true;
    }
    public bool SetRangeFromPointer(TabId id, int index, double x)
    {
        Check();
        if (!double.IsFinite(x)) { throw new PageNavigationException("Range pointer coordinate must be finite."); }
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index] is not { Kind: "range", Disabled: false, Rect: { } rect } control) { return false; }
        var inset = Math.Min(7, rect.Width / 2);
        var usable = Math.Max(0, rect.Width - inset * 2);
        var fraction = usable == 0 ? 0.5 : Math.Clamp((x - rect.X - inset) / usable, 0, 1);
        var value = control.Minimum!.Value * (1 - fraction) + control.Maximum!.Value * fraction;
        SetRangeValue(owner, index, value);
        Changed?.Invoke(id);
        return true;
    }
    private static void SetRangeValue(Content owner, int index, double value)
    {
        var control = owner.Page!.FormControls[index];
        var minimum = control.Minimum!.Value;
        var maximum = control.Maximum!.Value;
        value = Math.Clamp(value, minimum, maximum);
        if (!control.StepAny && control.Step is { } step)
        {
            var quotient = (value - minimum) / step;
            if (double.IsFinite(quotient) && Math.Abs(quotient) <= 1_000_000_000_000d)
            {
                var snapped = minimum + Math.Floor(quotient + 0.5) * step;
                if (snapped > maximum) { snapped = minimum + Math.Floor(quotient) * step; }
                value = Math.Clamp(snapped, minimum, maximum);
            }
        }
        var editor = Field(owner, index);
        editor.Reset(value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        owner.Dirty.Add(index);
    }
    /// <summary>UTF-16 caret of the focused editable field, or -1.</summary>
    public int FormControlCaret(TabId id)
    {
        Check();
        var owner = content[id];
        return owner.FocusedControl >= 0 && owner.Page?.FormControls[owner.FocusedControl].Kind is "text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "color" or "textarea"
            ? Field(owner, owner.FocusedControl).Caret : -1;
    }
    public void SetFormControlCaret(TabId id, int controlIndex, int caret)
    {
        Check();
        var owner = content[id];
        if (!EditingFormControl(id) || owner.FocusedControl != controlIndex)
        { throw new PageNavigationException("A focused editable form control is required."); }
        var value = Value(owner, controlIndex);
        if ((uint)caret > (uint)value.Length) { throw new ArgumentOutOfRangeException(nameof(caret)); }
        Field(owner, controlIndex).SetCaret(caret);
        if (owner.Page!.FormControls[controlIndex].Kind == "textarea")
        { EnsureTextareaCaretVisible(owner, controlIndex, Field(owner, controlIndex)); }
        Changed?.Invoke(id);
    }
    public int TextareaFirstLine(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index].Kind != "textarea")
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        return owner.TextareaFirstLines.GetValueOrDefault(index);
    }
    internal void UpdateTextareaVisualLines(TabId id, int index, IReadOnlyList<TextareaVisualLine> lines)
    {
        Check();
        ArgumentNullException.ThrowIfNull(lines);
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index].Kind != "textarea")
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        var value = Value(owner, index);
        if (lines.Count == 0 || lines[0].Start != 0 || lines[^1].End != value.Length
            || lines.Any(line => line.Start < 0 || line.End < line.Start || line.End > value.Length)
            || lines.Zip(lines.Skip(1)).Any(pair => pair.First.End > pair.Second.Start
                || pair.Second.Start - pair.First.End > 1
                || pair.Second.Start > pair.First.End && value[pair.First.End] != '\n'))
        { throw new ArgumentException("Textarea visual lines must cover the value in order.", nameof(lines)); }
        owner.TextareaLines[index] = lines.ToArray();
        owner.TextareaFirstLines[index] = Math.Clamp(owner.TextareaFirstLines.GetValueOrDefault(index),
            0, Math.Max(0, lines.Count - TextareaVisibleRows(page.FormControls[index])));
        if (owner.Fields.TryGetValue(index, out var editor)) { EnsureTextareaCaretVisible(owner, index, editor); }
    }
    public bool ScrollTextareaAt(TabId id, double x, double y, int lines)
    {
        Check();
        if (!double.IsFinite(x) || !double.IsFinite(y)) { throw new PageNavigationException("Textarea scroll coordinates must be finite."); }
        var owner = content[id];
        if (owner.Page is not { } page || owner.Viewport is not { } viewport || x < 0 || y < 0
            || x >= viewport.Width || y >= viewport.Height) { return false; }
        for (var index = page.FormControls.Count - 1; index >= 0; index--)
        {
            var control = page.FormControls[index];
            if (control is not { Kind: "textarea", Disabled: false, Rect: { } rect } || !rect.Contains(x, y)) { continue; }
            var rows = TextareaVisibleRows(control);
            var lineCount = CurrentTextareaLines(owner, index, Value(owner, index)).Count;
            var maximum = Math.Max(0, lineCount - rows);
            var current = owner.TextareaFirstLines.GetValueOrDefault(index);
            var next = (int)Math.Clamp((long)current + lines, 0, maximum);
            if (next != current)
            {
                owner.TextareaFirstLines[index] = next;
                Changed?.Invoke(id);
            }
            return true;
        }
        return false;
    }
    /// <summary>Gets the first visible option row of a browser-owned single- or multiple-select listbox.</summary>
    public int ListboxFirstOption(TabId id, int index)
    {
        Check();
        var owner = content[id];
        if (owner.Page is not { } page || index < 0 || index >= page.FormControls.Count
            || page.FormControls[index] is not { Kind: "select", SelectRows: > 1 })
        { throw new ArgumentOutOfRangeException(nameof(index)); }
        return ListboxFirstOption(owner, index);
    }
    /// <summary>Scrolls the enabled single- or multiple-select listbox under a viewport point by whole option rows.</summary>
    /// <returns>Whether a listbox consumed the wheel input, including at its scroll bounds.</returns>
    public bool ScrollListboxAt(TabId id, double x, double y, int rows)
    {
        Check();
        if (!double.IsFinite(x) || !double.IsFinite(y)) { throw new PageNavigationException("Listbox scroll coordinates must be finite."); }
        var owner = content[id];
        if (owner.Page is not { } page || owner.Viewport is not { } viewport || x < 0 || y < 0
            || x >= viewport.Width || y >= viewport.Height) { return false; }
        for (var index = page.FormControls.Count - 1; index >= 0; index--)
        {
            var control = page.FormControls[index];
            if (control is not { Kind: "select", SelectRows: > 1, Disabled: false, Rect: { } rect }
                || !rect.Contains(x, y)) { continue; }
            var maximum = Math.Max(0, control.Options.Length - ListboxRows(control));
            var current = ListboxFirstOption(owner, index);
            var next = (int)Math.Clamp((long)current + rows, 0, maximum);
            if (next != current)
            {
                owner.ListboxFirstOptions[index] = next;
                Changed?.Invoke(id);
            }
            return true;
        }
        return false;
    }
    /// <summary>Whether the focused editable text field has its full value selected.</summary>
    public bool FormControlSelectAll(TabId tab)
    {
        Check();
        var owner = content[tab];
        return EditingFormControl(tab) && Field(owner, owner.FocusedControl).SelectAll;
    }
    /// <summary>UTF-16 selection range of the focused editable field, or an empty range at its caret.</summary>
    public (int Start, int End) FormControlSelectionRange(TabId tab)
    {
        Check();
        var owner = content[tab];
        if (!EditingFormControl(tab)) { throw new PageNavigationException("No editable form field is focused."); }
        var editor = Field(owner, owner.FocusedControl);
        return (editor.SelectionStart, editor.SelectionEnd);
    }
    /// <summary>Selected text in the focused editable field.</summary>
    public string FormControlSelectedText(TabId tab)
    {
        Check();
        var owner = content[tab];
        return EditingFormControl(tab) ? Field(owner, owner.FocusedControl).SelectedText : "";
    }
    /// <summary>Selects all text in the focused editable text field.</summary>
    public void SelectAllFormControl(TabId tab)
    {
        Check();
        if (!EditingFormControl(tab)) { throw new PageNavigationException("No editable form field is focused."); }
        var owner = content[tab];
        var index = owner.FocusedControl;
        var editor = Field(owner, index);
        editor.SelectAll = true;
        if (owner.Page!.FormControls[index].Kind == "textarea")
        { EnsureTextareaCaretVisible(owner, index, editor); }
        Changed?.Invoke(tab);
    }
    /// <summary>Inserts committed text at the caret, truncating to maxlength like user input and bounding total length.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#attr-fe-maxlength">maxlength</see>
    /// (UTF-16 code units). Inserted CR/LF and other control characters are rejected rather than stripped.</remarks>
    public string InsertFormText(TabId id, string text)
    {
        Check();
        ArgumentNullException.ThrowIfNull(text);
        if (!EditingFormControl(id)) { throw new PageNavigationException("No editable form field is focused."); }
        var owner = content[id];
        var index = owner.FocusedControl;
        var control = owner.Page!.FormControls[index];
        if (control.Kind == "textarea")
        {
            text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            if (text.Any(c => char.IsControl(c) && c != '\n'))
            { throw new PageNavigationException("Only line feeds are accepted as control characters in textareas."); }
        }
        else if (text.Any(char.IsControl)) { throw new PageNavigationException("Control characters are not accepted in form fields."); }
        var editor = Field(owner, index);
        var existingLength = editor.Text.Length - editor.SelectionLength;
        if (control.MaxLength >= 0)
        {
            var room = Math.Max(0, control.MaxLength - existingLength);
            if (text.Length > room) { text = text[..room]; }
            if (text.Length > 0 && char.IsHighSurrogate(text[^1])) { text = text[..^1]; }
        }
        if ((long)existingLength + text.Length > RendererProtocol.MaxTextCharacters)
        { throw new BrowserLimitException("Form field length limit exceeded."); }
        var previousValue = editor.Text;
        editor.Insert(text, RendererProtocol.MaxTextCharacters, allowLineFeed: control.Kind == "textarea");
        if (control.Kind == "color" && FormColor.IsValid(editor.Text)) { editor.Reset(FormColor.Normalize(editor.Text)); }
        if (control.Kind == "textarea") { owner.TextareaLines.Remove(index); }
        owner.Dirty.Add(index);
        if (control.Kind == "textarea") { EnsureTextareaCaretVisible(owner, index, editor); }
        if (!string.Equals(previousValue, editor.Text, StringComparison.Ordinal))
        { QueueFormControlEvents(id, owner, index, [PageFormControlEventType.Input], userEdited: true); }
        Changed?.Invoke(id);
        return editor.Text;
    }
    public string EditFormControl(TabId id, FormEdit edit, bool extendSelection = false)
    {
        Check();
        if (!EditingFormControl(id)) { throw new PageNavigationException("No editable form field is focused."); }
        var owner = content[id];
        var index = owner.FocusedControl;
        var editor = Field(owner, index);
        var previousValue = editor.Text;
        switch (edit)
        {
            case FormEdit.Backspace:
                editor.Backspace(); owner.TextareaLines.Remove(index); owner.Dirty.Add(index); break;
            case FormEdit.Delete:
                editor.Delete(); owner.TextareaLines.Remove(index); owner.Dirty.Add(index); break;
            case FormEdit.Left: editor.Left(extendSelection); break;
            case FormEdit.Right: editor.Right(extendSelection); break;
            case FormEdit.Up when owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea":
                editor.Up(CurrentTextareaLines(owner, owner.FocusedControl, editor.Text), extendSelection); break;
            case FormEdit.Down when owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea":
                var visualLines = CurrentTextareaLines(owner, owner.FocusedControl, editor.Text);
                editor.Down(visualLines, extendSelection); break;
            case FormEdit.Home when owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea":
                editor.HomeLine(CurrentTextareaLines(owner, owner.FocusedControl, editor.Text), extendSelection); break;
            case FormEdit.End when owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea":
                editor.EndLine(CurrentTextareaLines(owner, owner.FocusedControl, editor.Text), extendSelection); break;
            case FormEdit.Home: editor.Home(extendSelection); break;
            case FormEdit.End: editor.End(extendSelection); break;
            default: throw new ArgumentOutOfRangeException(nameof(edit));
        }
        if (owner.Page!.FormControls[owner.FocusedControl].Kind == "textarea")
        { EnsureTextareaCaretVisible(owner, owner.FocusedControl, editor); }
        if (!string.Equals(previousValue, editor.Text, StringComparison.Ordinal))
        { QueueFormControlEvents(id, owner, index, [PageFormControlEventType.Input], userEdited: true); }
        Changed?.Invoke(id);
        return editor.Text;
    }
    private static void EnsureTextareaCaretVisible(Content owner, int index, AddressEditor editor)
    {
        var control = owner.Page!.FormControls[index];
        if (control.Rect is not { } rect) { return; }
        var rows = TextareaVisibleRows(control);
        var lines = CurrentTextareaLines(owner, index, editor.Text);
        var caret = Math.Clamp(editor.Caret, 0, editor.Text.Length);
        var caretLine = AddressEditor.FindVisualLine(lines, caret);
        var first = owner.TextareaFirstLines.GetValueOrDefault(index);
        if (caretLine < first) { first = caretLine; }
        else if (caretLine >= first + rows) { first = caretLine - rows + 1; }
        owner.TextareaFirstLines[index] = Math.Clamp(first, 0, Math.Max(0, lines.Count - rows));
    }
    private static int TextareaVisibleRows(PageFormControl control) =>
        Math.Max(1, (int)((control.Rect?.Height ?? 23) - 8) / 15);
    private static IReadOnlyList<TextareaVisualLine> CurrentTextareaLines(Content owner, int index, string value)
    {
        if (owner.TextareaLines.TryGetValue(index, out var lines) && lines.Count > 0 && lines[^1].End == value.Length)
        { return lines; }
        var result = new List<TextareaVisualLine>();
        var start = 0;
        for (var offset = 0; offset < value.Length; offset++)
        {
            if (value[offset] != '\n') { continue; }
            result.Add(new(start, offset));
            start = offset + 1;
        }
        result.Add(new(start, value.Length));
        return result;
    }
    private static bool Focusable(PageFormControl control) => control.Kind != "hidden" && !control.Disabled && control.Rect is not null;
    private static int ActiveFocusTarget(Content owner) => owner.PageFocused ? owner.FocusedTargetId : 0;
    private static void SynchronizeFocusTargetId(Content owner)
    {
        owner.FocusedTargetId = owner.Page is not { } page ? 0
            : owner.FocusedControl >= 0 && owner.FocusedControl < page.FormControls.Count
                ? page.FormControls[owner.FocusedControl].FocusTargetId
                : owner.FocusedLink >= 0 && owner.FocusedLink < page.LinkTargets.Count
                    ? page.LinkTargets[owner.FocusedLink].FocusTargetId : 0;
    }
    private void QueueFocusTransition(TabId id, Content owner, int previousTarget, int nextTarget)
    {
        if (previousTarget != nextTarget) { QueueTextChangeOnBlur(id, owner, previousTarget); }
        if (owner.Document is not { } document) { return; }
        var events = FocusTransitionEvents(owner, previousTarget, nextTarget);
        if (events.Count == 0) { return; }
        Limit();
        operations.Add(new(id, Session.Tab(id).Generation, Task.FromResult(document), new(), null, false, resize: true)
        {
            FocusEvents = events,
            Viewport = owner.Viewport
        });
    }
    private void QueueFormControlEvents(TabId id, Content owner, int index,
        IReadOnlyList<PageFormControlEventType> eventTypes, bool userEdited)
    {
        if (!owner.Renderer.DispatchesFormControlEvents || owner.Document is not { } document
            || owner.Page is not { } page || (uint)index >= (uint)page.FormControls.Count) { return; }
        var control = page.FormControls[index];
        if (control.ControlId is < 1 or > RendererProtocol.MaxFormControlIdsPerDocument
            || control.Kind is not ("text" or "search" or "tel" or "url" or "password" or "textarea"
                or "checkbox" or "radio" or "select")) { return; }
        var states = SnapshotScriptFormState(owner);
        var userEditedStates = userEdited
            ? states.Where(candidate => candidate.ControlId == control.ControlId
                || control.Kind == "radio" && candidate.Kind == "radio"
                    && page.FormControls.Any(member => member.ControlId == candidate.ControlId
                        && RadioGroupMember(member, control))).ToArray()
            : null;
        if (userEdited && userEditedStates!.Length == 0) { return; }
        Limit();
        var operation = new Operation(id, Session.Tab(id).Generation, Task.FromResult(document),
            new(), null, false, resize: true)
        {
            Viewport = owner.Viewport,
            FormControlId = control.ControlId,
            FormControlEvents = eventTypes.ToArray(),
            FormControlStates = states,
            UserEditedControlStates = userEditedStates
        };
        operations.Add(operation);
    }
    private void QueueTextChangeOnBlur(TabId id, Content owner, int previousTarget)
    {
        if (previousTarget <= 0 || owner.Page is not { } page) { return; }
        var index = page.FormControls.ToList().FindIndex(control => control.FocusTargetId == previousTarget
            && control.Kind is "text" or "search" or "tel" or "url" or "password" or "textarea");
        if (index < 0) { return; }
        var control = page.FormControls[index];
        var value = Value(owner, index);
        var previous = owner.LastChangeValues.GetValueOrDefault(control.ControlId, control.Value);
        if (!string.Equals(value, previous, StringComparison.Ordinal))
        { QueueFormControlEvents(id, owner, index, [PageFormControlEventType.Change], userEdited: false); }
        owner.LastChangeValues[control.ControlId] = value;
    }
    private static void ApplyControlState(Content owner, PageFormControlState state)
    {
        var page = owner.Page ?? throw new PageNavigationException("Form-control state has no committed page.");
        var index = page.FormControls.ToList().FindIndex(control => control.ControlId == state.ControlId
            && control.Kind == state.Kind);
        if (index < 0) { return; }
        if (state.Value is { } value)
        {
            var editor = new AddressEditor();
            editor.Reset(value);
            owner.Fields[index] = editor;
            owner.Dirty.Add(index);
        }
        if (state.Checked is { } isChecked) { owner.CheckedStates[index] = isChecked; }
        if (state.SelectedOptions is { } selectedOptions)
        {
            var selected = Enumerable.Range(0, selectedOptions.Length)
                .Where(optionIndex => selectedOptions[optionIndex]).ToHashSet();
            if (state.Multiple) { owner.MultipleSelectedOptions[index] = selected; }
            else { owner.SelectedOptions[index] = selected.Count == 0 ? -1 : selected.Min(); }
        }
    }
    private void ReapplyPendingUserEdits(TabId id, Content owner, Operation completed)
    {
        var start = operations.IndexOf(completed);
        if (start < 0) { return; }
        foreach (var operation in operations.Skip(start + 1))
        {
            if (operation.Tab == id && operation.UserEditedControlStates is { } states)
            {
                foreach (var state in states) { ApplyControlState(owner, state); }
            }
        }
    }
    private void RefreshPendingFormEventSnapshots(Operation completed,
        IReadOnlyList<PageFormControlState> currentStates)
    {
        var start = operations.IndexOf(completed);
        if (start < 0) { return; }
        var current = currentStates.ToArray();
        foreach (var operation in operations.Skip(start + 1))
        {
            if (operation.FormControlEvents is null || operation.Tab != completed.Tab) { continue; }
            var snapshot = current.ToArray();
            if (operation.UserEditedControlStates is { } editedStates)
            {
                foreach (var edited in editedStates)
                {
                    var stateIndex = Array.FindIndex(snapshot, state => state.ControlId == edited.ControlId);
                    if (stateIndex >= 0) { snapshot[stateIndex] = edited; }
                }
            }
            operation.FormControlStates = snapshot;
            current = snapshot;
        }
    }
    private static IReadOnlyList<(int TargetId, PageFocusEventType EventType)> FocusTransitionEvents(
        Content owner, int previousTarget, int nextTarget)
    {
        if (previousTarget == nextTarget || owner.Document is null || owner.Page is null
            || !owner.Renderer.DispatchesPageFocusEvents) { return []; }
        List<(int TargetId, PageFocusEventType EventType)> events = [];
        if (previousTarget > 0) { events.Add((previousTarget, PageFocusEventType.Blur)); }
        if (nextTarget > 0) { events.Add((nextTarget, PageFocusEventType.Focus)); }
        return events;
    }
    private void ClearFocusedPageTarget(TabId id, Content owner)
    {
        var previousTarget = ActiveFocusTarget(owner);
        QueueTextChangeOnBlur(id, owner, previousTarget);
        owner.FocusedLink = -1;
        owner.FocusedControl = -1;
        owner.FocusedTargetId = 0;
        QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner));
    }
    private static void RestoreFocusedTarget(Content owner, BrowserPage page)
    {
        if (owner.FocusedTargetId <= 0) { return; }
        var control = page.FormControls.ToList().FindIndex(item => item.FocusTargetId == owner.FocusedTargetId
            && Focusable(item));
        if (control >= 0)
        {
            owner.FocusedControl = control;
            owner.FocusedLink = -1;
            return;
        }
        var link = page.LinkTargets.ToList().FindIndex(item => item.FocusTargetId == owner.FocusedTargetId);
        if (link >= 0)
        {
            owner.FocusedLink = link;
            owner.FocusedControl = -1;
            return;
        }
        owner.FocusedTargetId = 0;
        owner.FocusedControl = -1;
        owner.FocusedLink = -1;
    }
    private static List<(bool Control, int Index)> Targets(BrowserPage? page)
    {
        var ordered = new List<(bool Control, int Index, int TabIndex, int TreeOrder)>();
        if (page is null) { return []; }
        var control = 0;
        var treeOrder = 0;
        for (var link = 0; link <= page.LinkTargets.Count; link++)
        {
            for (; control < page.FormControls.Count && page.FormControls[control].BeforeLink <= link; control++)
            {
                var formControl = page.FormControls[control];
                var tabIndex = formControl.TabIndex ?? 0;
                if (Focusable(formControl) && tabIndex >= 0)
                { ordered.Add((true, control, tabIndex, treeOrder)); }
                treeOrder++;
            }
            if (link < page.LinkTargets.Count)
            {
                var tabIndex = page.LinkTargets[link].TabIndex ?? 0;
                if (tabIndex >= 0) { ordered.Add((false, link, tabIndex, treeOrder)); }
                treeOrder++;
            }
        }
        return ordered.OrderBy(target => target.TabIndex > 0 ? 0 : 1)
            .ThenBy(target => target.TabIndex > 0 ? target.TabIndex : 0)
            .ThenBy(target => target.TreeOrder)
            .Select(target => (target.Control, target.Index)).ToList();
    }
    private static int Position(Content owner, List<(bool Control, int Index)> targets) =>
        owner.FocusedControl >= 0 ? targets.IndexOf((true, owner.FocusedControl))
        : owner.FocusedLink >= 0 ? targets.IndexOf((false, owner.FocusedLink)) : -1;
    private static void SetPosition(Content owner, List<(bool Control, int Index)> targets, int position)
    {
        owner.MultipleSelectRangeAnchors.Clear();
        owner.PageFocused = owner.Page is not null;
        var target = position < 0 ? ((bool, int)?)null : targets[position];
        owner.FocusedLink = target is (false, var link) ? link : -1;
        owner.FocusedControl = target is (true, var control) ? control : -1;
    }
    private static AddressEditor Field(Content owner, int index)
    {
        if (!owner.Fields.TryGetValue(index, out var editor))
        {
            editor = new AddressEditor();
            editor.Reset(owner.Page!.FormControls[index].Value);
            owner.Fields.Add(index, editor);
        }
        return editor;
    }
    private static string Value(Content owner, int index)
    {
        var control = owner.Page!.FormControls[index];
        if (control.Kind == "select")
        {
            if (control.Multiple)
            {
                var selectedIndices = SelectedOptions(owner, index);
                return selectedIndices.Count == 0 ? "" : control.Options[selectedIndices.Min()].Value;
            }
            var selected = SelectedOption(owner, index);
            return selected >= 0 && !control.Options[selected].Disabled ? control.Options[selected].Value : "";
        }
        return owner.Fields.TryGetValue(index, out var editor) ? editor.Text : control.Value;
    }

    private static PageFormControlState[] SnapshotScriptFormState(Content owner)
    {
        var controls = owner.Page?.FormControls ?? throw new InvalidOperationException("No committed form controls.");
        var result = new List<PageFormControlState>();
        for (var index = 0; index < controls.Count; index++)
        {
            var control = controls[index];
            switch (control.Kind)
            {
                case "text":
                case "search":
                case "tel":
                case "url":
                case "password":
                case "textarea":
                    result.Add(new(control.ControlId, control.Kind, Value(owner, index), null, null, null, false, null));
                    break;
                case "checkbox":
                    result.Add(new(control.ControlId, control.Kind, null,
                        owner.CheckedStates.GetValueOrDefault(index, control.Checked), null, null, false, null));
                    break;
                case "radio":
                    result.Add(new(control.ControlId, control.Kind, null,
                        owner.CheckedStates.GetValueOrDefault(index, control.Checked), null, null, false,
                        FormControlStateGroups.RadioGroup(control)));
                    break;
                case "select":
                    var selected = control.Multiple
                        ? owner.MultipleSelectedOptions.TryGetValue(index, out var multiple)
                            ? multiple : control.Options.Select((option, optionIndex) => (option, optionIndex))
                                .Where(pair => pair.option.Selected).Select(pair => pair.optionIndex).ToHashSet()
                        : new HashSet<int>
                        {
                            owner.SelectedOptions.GetValueOrDefault(index,
                                Array.FindIndex(control.Options, option => option.Selected))
                        };
                    result.Add(new(control.ControlId, control.Kind, null, null,
                        Enumerable.Range(0, control.Options.Length).Select(selected.Contains).ToArray(),
                        control.Options.Select(option => option.Value).ToArray(),
                        control.Multiple, null));
                    break;
            }
        }
        return result.ToArray();
    }

    private static int SelectedOption(Content owner, int index)
    {
        var control = owner.Page!.FormControls[index];
        if (owner.SelectedOptions.TryGetValue(index, out var selected)) { return selected; }
        return Array.FindIndex(control.Options, option => option.Selected);
    }
    private static int ActiveSelectOption(Content owner, int index)
    {
        var control = owner.Page!.FormControls[index];
        if (!control.Multiple) { return SelectedOption(owner, index); }
        if (owner.ActiveSelectOptions.TryGetValue(index, out var active)) { return active; }
        var selected = SelectedOptions(owner, index);
        return selected.Count > 0 ? selected.Min() : Array.FindIndex(control.Options, option => !option.Disabled);
    }
    private static void SetActiveSelectOption(Content owner, int index, int option)
    {
        if (owner.Page!.FormControls[index].Multiple) { owner.ActiveSelectOptions[index] = option; }
        else { owner.SelectedOptions[index] = option; }
        KeepListboxOptionVisible(owner, index, option);
    }
    /// <summary>Number of option rows a single- or multiple-select listbox draws, or zero for other controls.</summary>
    private static int ListboxRows(PageFormControl control) =>
        control is { Kind: "select", SelectRows: > 1 } ? Math.Min(control.SelectRows, control.Options.Length) : 0;
    private static int ListboxFirstOption(Content owner, int index)
    {
        var control = owner.Page!.FormControls[index];
        return Math.Clamp(owner.ListboxFirstOptions.GetValueOrDefault(index), 0,
            Math.Max(0, control.Options.Length - ListboxRows(control)));
    }
    /// <summary>Scrolls a listbox by whole rows so <paramref name="option"/> is visible.</summary>
    private static bool KeepListboxOptionVisible(Content owner, int index, int option)
    {
        var rows = ListboxRows(owner.Page!.FormControls[index]);
        if (rows == 0 || option < 0) { return false; }
        var first = ListboxFirstOption(owner, index);
        var next = option < first ? option : option >= first + rows ? option - rows + 1 : first;
        if (next == owner.ListboxFirstOptions.GetValueOrDefault(index)) { return false; }
        owner.ListboxFirstOptions[index] = next;
        return true;
    }
    private static IReadOnlySet<int> SelectedOptions(Content owner, int index)
    {
        if (owner.MultipleSelectedOptions.TryGetValue(index, out var selected)) { return selected; }
        var initial = owner.Page!.FormControls[index].Options
            .Select((option, optionIndex) => (option, optionIndex))
            .Where(pair => pair.option.Selected && !pair.option.Disabled)
            .Select(pair => pair.optionIndex).ToHashSet();
        owner.MultipleSelectedOptions[index] = initial;
        return initial;
    }
    private static HashSet<int> MultipleSelectedOptions(Content owner, int index) =>
        SelectedOptions(owner, index) as HashSet<int> ?? throw new InvalidOperationException();
    public bool ActivateFocusedLink(TabId id, PageViewport? displayedViewport = null,
        bool forceNewTab = false, bool activateNewTab = true)
    {
        Check();
        var owner = content[id];
        if (!owner.PageFocused || owner.Page is null || !MatchesViewport(owner, displayedViewport)) { return false; }
        if (owner.FocusedControl >= 0) { return ActivateControl(id, owner, owner.FocusedControl); }
        if (owner.FocusedLink < 0 || owner.FocusedLink >= owner.Page.LinkTargets.Count) { return false; }
        var link = owner.Page.LinkTargets[owner.FocusedLink];
        if (owner.Renderer.DispatchesLinkClicks && owner.Document is { } document && owner.Viewport is { } viewport)
        {
            var target = ActiveFocusTarget(owner);
            return StartLinkClick(id, document, viewport, owner.FocusedLink, link, activateNewTab,
                forceNewTab, PageLinkEventType.Click, target, target);
        }
        return NavigateLink(id, link.Url, openInNewTab: forceNewTab || link.OpenInNewTab,
            activateNewTab: activateNewTab, authorizeRedirects: true, targetName: forceNewTab ? null : link.TargetName);
    }
    /// <summary>Enter activates submit/reset controls; text fields perform implicit submission. Checkable controls use Space or pointer activation.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#implicit-submission">implicit
    /// submission</see>. The default button is the first submit button of the form in tree order.</remarks>
    private bool ToggleCheckable(TabId id, Content owner, int index, PageFormControl control)
    {
        if (control.Kind is not ("checkbox" or "radio") || control.Disabled) { return false; }
        var changed = false;
        if (control.Kind == "checkbox")
        {
            owner.CheckedStates[index] = !owner.CheckedStates.GetValueOrDefault(index, control.Checked);
            changed = true;
        }
        else if (!owner.CheckedStates.GetValueOrDefault(index, control.Checked))
        {
            SelectRadio(owner, index);
            changed = true;
        }
        if (changed)
        {
            QueueFormControlEvents(id, owner, index,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
        }
        Changed?.Invoke(id);
        return true;
    }
    /// <summary>Applies wheel delta to nested page scroll containers under a viewport point and returns unconsumed delta.</summary>
    public double ScrollOverflowAt(TabId id, double x, double y, double delta)
    {
        Check();
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(delta))
        { throw new PageNavigationException("Overflow scroll coordinates and delta must be finite."); }
        var owner = content[id];
        if (delta == 0 || owner.Page is not { } page || owner.Viewport is not { } viewport
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height)
        {
            return delta;
        }
        var chain = page.ScrollContainers
            .Where(container => container.Rect.Width > 0 && container.Rect.Height > 0 && container.Rect.Contains(x, y))
            .OrderByDescending(container => container.Index)
            .ToArray();
        if (chain.Length == 0) { return delta; }
        var remaining = delta;
        var changed = false;
        foreach (var container in chain)
        {
            var current = owner.NestedScrollOffsets.GetValueOrDefault(container.Index, container.Offset);
            var next = current;
            if (remaining > 0)
            {
                var room = Math.Max(0, container.MaxOffset - current);
                var consumed = Math.Min(remaining, room);
                if (consumed <= 0) { continue; }
                next = current + consumed;
                remaining -= consumed;
            }
            else
            {
                var room = Math.Max(0, current);
                var consumed = Math.Min(-remaining, room);
                if (consumed <= 0) { continue; }
                next = current - consumed;
                remaining += consumed;
            }

            if (next == current) { continue; }
            owner.NestedScrollOffsets[container.Index] = next;
            changed = true;
            if (remaining == 0) { break; }
        }
        if (!changed || owner.Document is null) { return remaining; }
        Limit();
        Cancel(id, preserveFocusEvents: true, preserveFormControlEvents: true);
        var operation = new Operation(id, checked(++Session.Tab(id).Generation), Task.FromResult(owner.Document),
            new(), null, false, resize: true, scroll: true)
        {
            Viewport = viewport with
            {
                ScrollX = owner.ScrollX,
                ScrollY = owner.ScrollY,
                ScrollOffsets = SnapshotScrollOffsets(owner)
            }
        };
        operations.Add(operation);
        Advance(operation, () => viewport with
        {
            ScrollX = owner.ScrollX,
            ScrollY = owner.ScrollY,
            ScrollOffsets = SnapshotScrollOffsets(owner)
        });
        return remaining;
    }
    private static void SelectRadio(Content owner, int selected)
    {
        var controls = owner.Page!.FormControls;
        var control = controls[selected];
        for (var index = 0; index < controls.Count; index++)
        {
            if (index != selected && RadioGroupMember(controls[index], control)) { owner.CheckedStates[index] = false; }
        }
        owner.CheckedStates[selected] = true;
    }
    private static bool RadioGroupMember(PageFormControl candidate, PageFormControl selected) =>
        candidate.Kind == "radio" && candidate.Form == selected.Form && selected.Name.Length > 0
        && candidate.Name == selected.Name;
    public bool MoveFocusedRadio(TabId id, int direction)
    {
        Check();
        var owner = content[id];
        if (direction is not (-1 or 1) || !owner.PageFocused || owner.Page is not { } page
            || owner.FocusedControl < 0 || page.FormControls[owner.FocusedControl].Kind != "radio") { return false; }
        var current = owner.FocusedControl;
        var selected = page.FormControls[current];
        if (selected.Name.Length == 0) { return false; }
        var group = Enumerable.Range(0, page.FormControls.Count)
            .Where(index => RadioGroupMember(page.FormControls[index], selected)
                && !page.FormControls[index].Disabled).ToArray();
        if (group.Length < 2) { return false; }
        var position = Array.IndexOf(group, current);
        var next = group[(position + direction + group.Length) % group.Length];
        var previousTarget = ActiveFocusTarget(owner);
        var wasChecked = owner.CheckedStates.GetValueOrDefault(next, page.FormControls[next].Checked);
        SelectRadio(owner, next);
        owner.FocusedControl = next;
        SynchronizeFocusTargetId(owner);
        QueueFocusTransition(id, owner, previousTarget, ActiveFocusTarget(owner));
        if (!wasChecked)
        {
            QueueFormControlEvents(id, owner, next,
                [PageFormControlEventType.Input, PageFormControlEventType.Change], userEdited: true);
        }
        Changed?.Invoke(id);
        return true;
    }
    private static bool RadioGroupChecked(Content owner, int selectedIndex)
    {
        var controls = owner.Page!.FormControls;
        var selected = controls[selectedIndex];
        for (var index = 0; index < controls.Count; index++)
        {
            if ((index == selectedIndex || RadioGroupMember(controls[index], selected))
                && owner.CheckedStates.GetValueOrDefault(index, controls[index].Checked)) { return true; }
        }
        return false;
    }
    private bool ActivateControl(TabId id, Content owner, int index, int previousFocusTarget = -1)
    {
        var controls = owner.Page!.FormControls;
        var control = controls[index];
        if (control.Disabled) { return false; }
        if (control.Kind == "inert")
        {
            if (owner.Renderer.DispatchesLinkClicks && owner.Document is { } document
                && owner.Viewport is { } viewport && control.FocusTargetId > 0)
            { return StartButtonClick(id, document, viewport, control.FocusTargetId, previousFocusTarget); }
            return false;
        }
        if (control.Kind == "reset")
        {
            if (owner.Renderer.DispatchesLinkClicks && owner.Document is { } document
                && owner.Viewport is { } viewport && control.FocusTargetId > 0)
            { return StartButtonClick(id, document, viewport, control.FocusTargetId, previousFocusTarget, reset: true); }
            if (control.Form < 0) { return false; }
            ResetForm(id, owner, control.Form);
            return true;
        }
        if ((control.Kind is "submit" or "button") && owner.Renderer.DispatchesLinkClicks
            && owner.Document is { } submitDocument && owner.Viewport is { } submitViewport
            && control.FocusTargetId > 0)
        {
            return StartButtonClick(id, submitDocument, submitViewport, control.FocusTargetId,
                previousFocusTarget, submitterControlId: control.ControlId);
        }
        if (control.Form < 0) { return false; }
        if (control.Kind is "submit" or "button") { return Submit(id, owner, control.Form, index); }
        if (control.Kind == "select") { return true; }
        if (control.Kind is not ("text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "color")) { return false; }
        for (var candidate = 0; candidate < controls.Count; candidate++)
        {
            if (controls[candidate].Form == control.Form && controls[candidate].Kind is "submit" or "button")
            {
                if (controls[candidate].Disabled) { return false; }
                if (owner.Renderer.DispatchesLinkClicks && owner.Document is { } document
                    && owner.Viewport is { } viewport && controls[candidate].FocusTargetId > 0)
                {
                    return StartButtonClick(id, document, viewport, controls[candidate].FocusTargetId,
                        previousFocusTarget, submitterControlId: controls[candidate].ControlId);
                }
                return Submit(id, owner, control.Form, candidate);
            }
        }
        if (controls.Count(c => c.Form == control.Form && c.Kind is "text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "color") > 1) { return false; }
        return Submit(id, owner, control.Form, -1);
    }
    private void ResetForm(TabId id, Content owner, int formIndex)
    {
        var controls = owner.Page!.FormControls;
        for (var index = 0; index < controls.Count; index++)
        {
            if (controls[index].Form != formIndex) { continue; }
            ResetControlState(owner, index);
        }
        Changed?.Invoke(id);
    }
    private static void ResetControlState(Content owner, int index)
    {
        owner.Fields.Remove(index);
        owner.Dirty.Remove(index);
        owner.CheckedStates.Remove(index);
        owner.SelectedOptions.Remove(index);
        owner.ActiveSelectOptions.Remove(index);
        owner.MultipleSelectedOptions.Remove(index);
        owner.MultipleSelectRangeAnchors.Remove(index);
        owner.TextareaFirstLines.Remove(index);
        owner.TextareaLines.Remove(index);
        owner.ListboxFirstOptions.Remove(index);
    }
    /// <summary>Validates and submits one form as a bounded GET through <see cref="Navigate"/> (HSTS, redirects, origin commit).</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#form-submission-algorithm">form
    /// submission algorithm</see> and <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#interactively-validate-the-constraints">interactive
    /// validation</see> (required, URL, pattern, minlength, and maxlength checks). Failures throw before any request.</remarks>
    private bool Submit(TabId id, Content owner, int formIndex, int submitter,
        bool validationAlreadySucceeded = false)
    {
        var page = owner.Page!;
        var form = page.Forms[formIndex];
        if (form.Error is { } error) { throw new PageNavigationException(error); }
        var document = owner.Document!;
        var submitterControl = submitter >= 0 ? page.FormControls[submitter] : null;
        if (submitterControl?.FormTargetError is { } submitterTargetError)
        { throw new PageNavigationException(submitterTargetError); }
        if (submitterControl?.FormTargetOpenInNewTab is null && submitterControl?.FormTargetName is null
            && form.TargetError is { } targetError)
        { throw new PageNavigationException(targetError); }
        var openInNewTab = submitterControl?.FormTargetName is not null
            ? false
            : submitterControl?.FormTargetOpenInNewTab ?? form.OpenInNewTab;
        var targetName = submitterControl?.FormTargetName ?? form.TargetName;
        if (submitterControl?.FormActionError is { } actionError) { throw new PageNavigationException(actionError); }
        var action = BrowserUrl.Parse(submitterControl?.FormAction ?? form.Action);
        var policy = document.ContentSecurityPolicyFields.Count > 0
            ? ContentSecurityPolicy.Parse(document.ContentSecurityPolicyFields, [])
            : null;
        Func<BrowserUrl, BrowserUrl>? rewriteDestination = pageNavigationAuthorizer is not null
            && policy?.UpgradesInsecureRequests == true ? policy.UpgradeFormSubmissionUrl : null;
        if (rewriteDestination is not null) { action = rewriteDestination(action); }
        if (policy is not null && !policy.AllowsFormAction(action, document.Origin))
        {
            throw new PageNavigationException(
                $"Content-Security-Policy form-action blocked form submission to {action.Href}.");
        }
        var preventHttpsDowngrade = document.Url.Protocol is "https:" or "data:";
        SecurityOrigin? sameOriginRedirectOrigin = null;
        if (action.Protocol is "http:" or "https:")
        {
            if (document.Url.Protocol == "data:")
            { throw new PageNavigationException("Network form submissions from opaque documents are blocked."); }
            if (document.Url.Protocol is "http:" or "https:")
            { sameOriginRedirectOrigin = owner.Source.AuthorizeNavigationTarget(action, preventHttpsDowngrade); }
        }
        var encoding = document.CharacterEncoding;
        if (encoding is not ("UTF-8" or "UTF-16BE" or "UTF-16LE" or "replacement"))
        { throw new PageNavigationException($"Form submission encoding {encoding} is unsupported; only UTF-8 is implemented."); }
        var normalizedEmailValues = validationAlreadySucceeded
            ? NormalizeSubmissionEmails(owner, formIndex)
            : ValidateSubmission(owner, formIndex, submitter);
        var limit = Session.Options.MaxAddressCharacters;
        var query = SerializeForm(page, owner, formIndex, submitter, normalizedEmailValues, limit);
        return NavigateLink(id, FormSubmission.ApplyQuery(action, query, limit).Href, preventHttpsDowngrade,
            sameOriginRedirectOrigin: pageNavigationAuthorizer is null ? sameOriginRedirectOrigin : null,
            openInNewTab: openInNewTab, authorizeRedirects: pageNavigationAuthorizer is not null,
            targetName: targetName, preserveAddressWhileLoading: pageNavigationAuthorizer is not null,
            rewriteDestination: rewriteDestination);
    }

    private static Dictionary<int, string> ValidateSubmission(Content owner, int formIndex, int submitter)
    {
        var page = owner.Page!;
        var form = page.Forms[formIndex];
        var normalizedEmailValues = new Dictionary<int, string>();
        var skipValidation = form.NoValidate || submitter >= 0 && page.FormControls[submitter].FormNoValidate;
        for (var index = 0; index < page.FormControls.Count; index++)
        {
            var control = page.FormControls[index];
            if (control.Form != formIndex || control.Kind is not ("text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "range" or "color" or "textarea" or "checkbox" or "radio" or "select") || control.Disabled || control.ReadOnly) { continue; }
            var value = Value(owner, index);
            if (control.Kind == "email")
            {
                value = FormEmail.Sanitize(value, control.Multiple);
                normalizedEmailValues[index] = value;
            }
            if (skipValidation) { continue; }
            ValidateFormControl(owner, index, control, value);
        }
        return normalizedEmailValues;
    }
    private static Dictionary<int, string> NormalizeSubmissionEmails(Content owner, int formIndex)
    {
        var normalized = new Dictionary<int, string>();
        var controls = owner.Page!.FormControls;
        for (var index = 0; index < controls.Count; index++)
        {
            var control = controls[index];
            if (control.Form == formIndex && control.Kind == "email" && !control.Disabled && !control.ReadOnly)
            { normalized[index] = FormEmail.Sanitize(Value(owner, index), control.Multiple); }
        }
        return normalized;
    }
    private static string SerializeForm(BrowserPage page, Content owner, int formIndex, int submitter,
        IReadOnlyDictionary<int, string> normalizedEmailValues, int limit) =>
        FormSubmission.Serialize(FormSubmission.Entries(page.FormControls, formIndex, submitter,
            i => normalizedEmailValues.TryGetValue(i, out var email) ? email
                : page.FormControls[i] is { Kind: "textarea", TextareaWrapHard: true } textarea
                    ? FormSubmission.HardWrapTextarea(Value(owner, i), textarea.TextareaWrapColumns)
                    : page.FormControls[i].Kind == "datetime-local"
                        ? FormDateTimeLocal.Normalize(Value(owner, i))
                    : Value(owner, i),
            i => owner.CheckedStates.GetValueOrDefault(i, page.FormControls[i].Checked), i =>
            {
                var control = page.FormControls[i];
                if (control.Kind != "select") { return true; }
                if (control.Multiple) { return SelectedOptions(owner, i).Count > 0; }
                var selected = SelectedOption(owner, i);
                return selected >= 0 && !control.Options[selected].Disabled;
            }, i => SelectedOptions(owner, i).Order().Select(option => page.FormControls[i].Options[option].Value)), limit);

    [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit control-kind literals keep each supported form constraint adjacent to its browser-owned validation behavior.")]
    private static void ValidateFormControl(Content owner, int index, PageFormControl control, string value)
    {
        var isChecked = owner.CheckedStates.GetValueOrDefault(index, control.Checked);
        if (control.Required && (control.Kind == "checkbox" ? !isChecked
            : control.Kind == "radio" ? !RadioGroupChecked(owner, index) : value.Length == 0))
        { throw new PageNavigationException($"Form field '{control.Name}' is required; submission blocked."); }
        if (control.Kind == "date" && value.Length > 0 && !FormDate.IsValid(value))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid date; submission blocked."); }
        if (control.Kind == "date" && value.Length > 0 && FormDate.TryGetDayNumber(value, out var dateDayNumber))
        { ValidateDateBounds(control, dateDayNumber); }
        if (control.Kind == "time" && value.Length > 0 && !FormTime.IsValid(value))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid time; submission blocked."); }
        if (control.Kind == "time" && value.Length > 0 && FormTime.TryGetMilliseconds(value, out var timeMilliseconds))
        { ValidateTimeBounds(control, timeMilliseconds); }
        if (control.Kind == "datetime-local" && value.Length > 0)
        {
            if (!FormDateTimeLocal.TryGetMilliseconds(value, out var localMilliseconds))
            { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid datetime-local; submission blocked."); }
            ValidateTemporalBounds(control, localMilliseconds, FormDateTimeLocal.TryGetMilliseconds);
        }
        if (control.Kind == "month" && value.Length > 0 && !FormMonth.IsValid(value))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid month; submission blocked."); }
        if (control.Kind == "month" && value.Length > 0 && FormMonth.TryGetMonthNumber(value, out var monthNumber))
        { ValidateMonthBounds(control, monthNumber); }
        if (control.Kind == "week" && value.Length > 0 && !FormWeek.IsValid(value))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid week; submission blocked."); }
        if (control.Kind == "week" && value.Length > 0 && FormWeek.TryGetWeekNumber(value, out var weekNumber))
        { ValidateWeekBounds(control, weekNumber); }
        if (control.Kind == "url" && value.Length > 0 && (value != value.Trim() || !BrowserUrl.ParseResult(value).Success))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid absolute URL; submission blocked."); }
        if (control.Kind == "email" && value.Length > 0 && !FormEmail.IsValid(value, control.Multiple))
        {
            var requiredFormat = control.Multiple ? "valid email address list" : "valid email address";
            throw new PageNavigationException($"Form field '{control.Name}' must contain a {requiredFormat}; submission blocked.");
        }
        if (control.Kind == "color" && !FormColor.IsValid(value))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid color; submission blocked."); }
        if ((control.Kind is "number" or "range") && value.Length > 0)
        { ValidateNumberBounds(control, value); }
        ValidatePattern(control, value);
        if (control.MinLength > 0 && owner.Dirty.Contains(index) && value.Length > 0 && value.Length < control.MinLength)
        { throw new PageNavigationException($"Form field '{control.Name}' is shorter than minlength {control.MinLength}; submission blocked."); }
        if (control.MaxLength >= 0 && owner.Dirty.Contains(index) && value.Length > control.MaxLength)
        { throw new PageNavigationException($"Form field '{control.Name}' exceeds maxlength {control.MaxLength}; submission blocked."); }
    }

    private static void ValidateDateBounds(PageFormControl control, double value)
    {
        ValidateBounds(control, value);
        if (!control.StepAny && control.Step is { } step
            && !FormNumber.IsStepAligned(value, control.Minimum
                ?? (FormDate.TryGetDayNumber(control.Value, out var initialValue) ? initialValue : 0), step))
        { throw new PageNavigationException($"Form field '{control.Name}' does not match its step; submission blocked."); }
    }

    private static void ValidateTimeBounds(PageFormControl control, double value) =>
        ValidateTemporalBounds(control, value,
            (string input, out double number) => TryParseTemporal(input, FormTime.TryGetMilliseconds, out number));

    private static void ValidateMonthBounds(PageFormControl control, double value) =>
        ValidateTemporalBounds(control, value,
            (string input, out double number) => TryParseTemporal(input, FormMonth.TryGetMonthNumber, out number));

    private static void ValidateWeekBounds(PageFormControl control, double value) =>
        ValidateTemporalBounds(control, value,
            (string input, out double number) => TryParseTemporal(input, FormWeek.TryGetWeekNumber, out number));

    private static void ValidateTemporalBounds(PageFormControl control, double value, TryParseFormValue tryParse)
    {
        ValidateBounds(control, value);
        if (!control.StepAny)
        {
            var stepBase = control.Minimum ?? (tryParse(control.Value, out var initialValue) ? initialValue : 0);
            if (!FormNumber.IsStepAligned(value, stepBase, control.Step!.Value))
            { throw new PageNavigationException($"Form field '{control.Name}' does not match its step; submission blocked."); }
        }
    }

    private static bool TryParseTemporal(string value, TryParseFormInteger tryParse, out double number)
    {
        if (tryParse(value, out var parsed))
        {
            number = parsed;
            return true;
        }
        number = 0;
        return false;
    }

    private static bool TryParseTemporal(string value, TryParseFormInt tryParse, out double number)
    {
        if (tryParse(value, out var parsed))
        {
            number = parsed;
            return true;
        }
        number = 0;
        return false;
    }

    private static void ValidateNumberBounds(PageFormControl control, string value)
    {
        if (!FormNumber.TryParse(value, out var number))
        { throw new PageNavigationException($"Form field '{control.Name}' must contain a valid number; submission blocked."); }
        ValidateBounds(control, number);
        if (!control.StepAny)
        {
            var stepBase = control.Minimum ?? (FormNumber.TryParse(control.Value, out var initialValue) ? initialValue : 0);
            if (!FormNumber.IsStepAligned(number, stepBase, control.Step!.Value))
            { throw new PageNavigationException($"Form field '{control.Name}' does not match its step; submission blocked."); }
        }
    }

    private static void ValidateBounds(PageFormControl control, double value)
    {
        if (control.Minimum is { } minimum && value < minimum)
        { throw new PageNavigationException($"Form field '{control.Name}' is below its minimum; submission blocked."); }
        if (control.Maximum is { } maximum && value > maximum)
        { throw new PageNavigationException($"Form field '{control.Name}' exceeds its maximum; submission blocked."); }
    }

    private static void ValidatePattern(PageFormControl control, string value)
    {
        if (control.Pattern is not { } pattern || value.Length == 0) { return; }
        try
        {
            if (!FormPattern.Matches(pattern, value))
            { throw new PageNavigationException($"Form field '{control.Name}' does not match its pattern; submission blocked."); }
        }
        catch (RegexMatchTimeoutException)
        { throw new PageNavigationException($"Form field '{control.Name}' pattern matching exceeded the time limit; submission blocked."); }
        catch (ArgumentException)
        { throw new PageNavigationException($"Form field '{control.Name}' has an unsupported pattern; submission blocked."); }
        catch (NotSupportedException)
        { throw new PageNavigationException($"Form field '{control.Name}' has an unsupported pattern; submission blocked."); }
    }

    private delegate bool TryParseFormValue(string value, out double number);
    private delegate bool TryParseFormInt(string value, out int number);
    private delegate bool TryParseFormInteger(string value, out long number);
    private static bool MatchesViewport(Content owner, PageViewport? displayedViewport) =>
        owner.Viewport is { } viewport && (displayedViewport is not { } visible
            || (viewport.Width == visible.Width && viewport.Height == visible.Height && viewport.Scale == visible.Scale));
    private bool NavigateLink(TabId id, string destination, bool preventHttpsDowngrade = false,
        SecurityOrigin? sameOriginRedirectOrigin = null, bool openInNewTab = false, bool activateNewTab = true,
        bool authorizeRedirects = false, string? targetName = null, bool preserveAddressWhileLoading = false,
        Func<BrowserUrl, BrowserUrl>? rewriteDestination = null, SecurityOrigin? aboutBlankOrigin = null)
    {
        var sourceDocument = content[id].Document;
        preventHttpsDowngrade = preventHttpsDowngrade
            || (sourceDocument?.Url.Protocol is "https:" or "data:");
        var url = BrowserUrl.Parse(destination);
        if (url.Protocol is not ("http:" or "https:" or "file:" or "data:") && !url.IsAboutBlank)
        { throw new PageNavigationException("Unsupported link URL scheme: " + url.Protocol); }
        if (!openInNewTab && targetName is null && sameOriginRedirectOrigin is null && TryNavigateFragment(id, url))
        {
            return true;
        }
        BrowserUrl? inheritedAboutBaseUrl = null;
        if (url.IsAboutBlank)
        {
            if (sourceDocument is null)
            { throw new PageNavigationException("Page-initiated about:blank navigation requires a committed source document."); }
            inheritedAboutBaseUrl = content[id].Page?.DocumentBaseUrl
                ?? throw new PageNavigationException("The source renderer did not provide an effective document base URL.");
        }
        if (url.Protocol == "file:")
        { throw new PageNavigationException("Page-initiated file navigation is blocked; enter local file URLs in the address bar."); }
        if (url.Protocol == "data:")
        { throw new PageNavigationException("Page-initiated data URL navigation is blocked; enter data URLs in the address bar."); }
        if (sourceDocument?.Url.Protocol == "file:" && url.Protocol is "http:" or "https:")
        {
            throw new PageNavigationException("Page-initiated network navigation is blocked from local file documents; use the address bar.");
        }
        if (rewriteDestination is null && pageNavigationAuthorizer is not null
            && sourceDocument is { ContentSecurityPolicyFields.Count: > 0 })
        {
            var policy = ContentSecurityPolicy.Parse(sourceDocument.ContentSecurityPolicyFields, []);
            if (policy.UpgradesInsecureRequests)
            {
                rewriteDestination = destination =>
                    policy.UpgradeLinkNavigationUrl(destination, sourceDocument.Origin);
            }
        }
        if (rewriteDestination is not null) { url = rewriteDestination(url); }
        if (authorizeRedirects)
        {
            _ = content[id].Source.AuthorizeNavigationTarget(url, preventHttpsDowngrade);
        }
        else if (sameOriginRedirectOrigin is null && url.Protocol is "http:" or "https:")
        {
            sameOriginRedirectOrigin = content[id].Source.AuthorizeNavigationTarget(url, preventHttpsDowngrade);
        }
        var target = id;
        var createdTarget = false;
        var sourceWindow = Session.Windows.Single(candidate => candidate.Tabs.Any(tab => tab.Id == id));
        if (openInNewTab)
        {
            target = CreateTab(sourceWindow.Id, activateNewTab).Id;
            createdTarget = true;
        }
        else if (targetName is not null)
        {
            var existing = sourceWindow.Tabs.FirstOrDefault(candidate =>
                string.Equals(candidate.BrowsingContextName, targetName, StringComparison.Ordinal));
            if (existing is null)
            {
                var named = CreateTab(sourceWindow.Id, activateNewTab);
                named.BrowsingContextName = targetName;
                target = named.Id;
                createdTarget = true;
            }
            else
            {
                target = existing.Id;
                if (activateNewTab) { Session.Activate(sourceWindow.Id, target); }
            }
        }
        try
        {
            Start(Session.Tab(target), url, null, false, preventHttpsDowngrade, sameOriginRedirectOrigin,
                authorizeRedirects: authorizeRedirects,
                preserveAddressWhileLoading: preserveAddressWhileLoading
                    || authorizeRedirects && pageNavigationAuthorizer is not null,
                authorizationSourceOrigin: sourceDocument?.Origin,
                rewriteDestination: rewriteDestination,
                aboutBlankOrigin: aboutBlankOrigin,
                aboutBaseUrl: inheritedAboutBaseUrl);
        }
        catch
        {
            if (createdTarget)
            {
                CloseTab(target);
                Changed?.Invoke(id);
            }
            throw;
        }
        return true;
    }
    private bool TryNavigateFragment(TabId id, BrowserUrl destination)
    {
        var tab = Session.Tab(id);
        var owner = content[id];
        if (tab.IsLoading || owner.Document is not { } document || owner.Page is not { } page
            || FragmentBase(document.Url) != FragmentBase(destination)) { return false; }
        var previousScrollY = owner.ScrollY;
        if (FragmentIdentifier(destination) is { Length: > 0 } fragment
            && !page.FragmentTargets.Any(target => target.Id == fragment))
        {
            StartFragmentReveal(id, destination, traversal: null);
            return true;
        }
        ScrollToFragment(id, destination, page);
        if (tab.History.Current?.Href != destination.Href)
        {
            tab.History.SetCurrentScrollPosition(previousScrollY);
            tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
            tab.History.CommitSameDocument(destination);
        }
        tab.History.SetCurrentScrollPosition(owner.ScrollY);
        tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
        tab.AddressText = destination.ToDisplayString();
        tab.Error = null;
        Changed?.Invoke(id);
        return true;
    }

    private bool TryTraverseSameDocument(TabId id, int index)
    {
        var tab = Session.Tab(id);
        var owner = content[id];
        if (tab.IsLoading || owner.Page is not { } page || !tab.History.IsSameDocumentAsCurrent(index)) { return false; }

        var destination = tab.History.Entries[index];
        if (FragmentIdentifier(destination) is { Length: > 0 } fragment
            && !page.FragmentTargets.Any(target => target.Id == fragment))
        {
            StartFragmentReveal(id, destination, index);
            return true;
        }
        tab.History.Commit(destination, traversalIndex: index);
        tab.AddressText = destination.ToDisplayString();
        tab.Error = null;
        ScrollToFragment(id, destination, page);
        ScrollBy(id, tab.History.HorizontalScrollPositionAt(index) - owner.ScrollX, 0);
        Changed?.Invoke(id);
        return true;
    }

    private void ScrollToFragment(TabId id, BrowserUrl destination, BrowserPage page)
    {
        var fragment = FragmentIdentifier(destination);
        if (fragment.Length == 0) { Scroll(id, -content[id].ScrollY); }
        else if (page.FragmentTargets.FirstOrDefault(target => target.Id == fragment) is { } target)
        { Scroll(id, target.Y - content[id].ScrollY); }
    }

    private static string FragmentIdentifier(BrowserUrl destination)
    {
        var fragmentIndex = destination.Href.IndexOf('#');
        return fragmentIndex >= 0 ? Uri.UnescapeDataString(destination.Href[(fragmentIndex + 1)..]) : "";
    }

    private void StartFragmentReveal(TabId id, BrowserUrl destination, int? traversal)
    {
        Limit();
        var tab = Session.Tab(id);
        var owner = content[id];
        var document = owner.Document ?? throw new InvalidOperationException("Fragment reveal requires a committed document.");
        Cancel(id);
        var operation = new Operation(id, checked(++tab.Generation), Task.FromResult(document),
            new CancellationTokenSource(), traversal, replace: false)
        { FragmentDestination = destination };
        operations.Add(operation);
        tab.IsLoading = true;
        tab.Status = "Revealing fragment in the retained document.";
        tab.Error = null;
        Changed?.Invoke(id);
        Advance(operation, () => owner.Viewport);
    }

    private void AdvanceFragment(Operation operation, Func<PageViewport?> viewport)
    {
        var finished = true;
        try
        {
            if (!Session.Contains(operation.Tab)) { return; }
            var tab = Session.Tab(operation.Tab);
            var owner = content[operation.Tab];
            var document = owner.Document;
            if (document is null || owner.Page is null
                || tab.Generation != operation.Generation || document.DocumentId != operation.Load.Result.DocumentId)
            {
                if (operation.Render is { IsFaulted: true } stale) { _ = stale.Exception; }
                return;
            }
            var destination = operation.FragmentDestination!;
            if (operation.Render is null)
            {
                var size = viewport() ?? owner.Viewport;
                if (size is null) { finished = false; return; }
                var horizontal = operation.Traversal is { } index
                    ? tab.History.HorizontalScrollPositionAt(index) : owner.ScrollX;
                operation.Viewport = size.Value with
                {
                    ScrollX = horizontal,
                    ScrollY = owner.ScrollY,
                    ScrollOffsets = SnapshotScrollOffsets(owner)
                };
                operation.Renderer = owner.Renderer;
                operation.Render = owner.Renderer.RevealFragmentAsync(document,
                    FragmentIdentifier(destination), operation.Viewport.Value, operation.Cancellation.Token);
                if (!operation.Render.IsCompleted) { finished = false; return; }
            }

            var rendered = operation.Render.GetAwaiter().GetResult();
            var requested = operation.Viewport!.Value;
            var targetY = FragmentIdentifier(destination) is { Length: > 0 } fragment
                ? rendered.FragmentTargets.FirstOrDefault(target => target.Id == fragment)?.Y ?? owner.ScrollY
                : 0;
            targetY = Math.Clamp(targetY, 0, Math.Max(0, rendered.ScrollHeight - requested.Height));
            var targetX = Math.Clamp(requested.ScrollX, 0, Math.Max(0, rendered.ScrollWidth - requested.Width));
            if (targetY != requested.ScrollY || targetX != requested.ScrollX)
            {
                operation.Viewport = requested with { ScrollX = targetX, ScrollY = targetY };
                operation.Render = operation.Renderer!.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
                finished = false;
                return;
            }

            var latestViewport = viewport();
            if (latestViewport is null) { finished = false; return; }
            var geometry = latestViewport.Value with
            {
                ScrollX = targetX,
                ScrollY = targetY,
                ScrollOffsets = requested.ScrollOffsets
            };
            if (geometry.Width != requested.Width || geometry.Height != requested.Height
                || geometry.Scale != requested.Scale)
            {
                operation.Viewport = geometry;
                operation.Render = operation.Renderer!.RenderRetainedAsync(document, geometry, operation.Cancellation.Token);
                finished = false;
                return;
            }

            operation.Renderer!.CommitDocument(document.DocumentId);
            if (operation.Traversal is { } traversal)
            { tab.History.Commit(destination, traversalIndex: traversal); }
            else if (tab.History.Current?.Href != destination.Href)
            {
                tab.History.SetCurrentScrollPosition(owner.ScrollY);
                tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
                tab.History.CommitSameDocument(destination);
            }
            var previousFocusTarget = ActiveFocusTarget(owner);
            ReconcileControls(owner, owner.Page, rendered);
            owner.Page = rendered;
            RefreshPendingFormEventSnapshots(operation, SnapshotScriptFormState(owner));
            owner.ScrollX = targetX;
            owner.ScrollY = targetY;
            owner.NestedScrollOffsets.Clear();
            foreach (var container in rendered.ScrollContainers)
            { owner.NestedScrollOffsets[container.Index] = container.Offset; }
            owner.Viewport = geometry with
            {
                ScrollX = targetX,
                ScrollY = targetY,
                ScrollOffsets = SnapshotScrollOffsets(owner)
            };
            RestoreFocusedTarget(owner, rendered);
            tab.History.SetCurrentScrollPosition(targetY);
            tab.History.SetCurrentHorizontalScrollPosition(targetX);
            tab.AddressText = destination.ToDisplayString();
            tab.Title = rendered.Title;
            tab.Status = rendered.Status;
            tab.Error = null;
            tab.IsLoading = false;
            QueueFocusTransition(operation.Tab, owner, previousFocusTarget, ActiveFocusTarget(owner));
            Changed?.Invoke(operation.Tab);
        }
        catch (OperationCanceledException)
        {
            if (Session.Contains(operation.Tab) && Session.Tab(operation.Tab).Generation == operation.Generation)
            { Report(operation.Tab, "Fragment reveal canceled."); }
        }
        catch (Exception exception) when (IsPageFailure(exception))
        {
            if (Session.Contains(operation.Tab) && Session.Tab(operation.Tab).Generation == operation.Generation)
            { Report(operation.Tab, "Fragment reveal failed: " + exception.Message); }
        }
        finally
        {
            if (finished)
            {
                operations.Remove(operation);
                operation.Cancellation.Dispose();
                operation.ReleaseCandidate();
            }
        }
    }

    private static string FragmentBase(BrowserUrl url)
    {
        var fragment = url.Href.IndexOf('#');
        return fragment < 0 ? url.Href : url.Href[..fragment];
    }

    /// <param name="dispatchClickEvent">When true, opted-in script renderers first dispatch a trusted link event whose
    /// cancellation suppresses browser-owned activation.</param>
    /// <param name="linkEventType">The trusted event type to dispatch when <paramref name="dispatchClickEvent"/> is true.</param>
    public bool ActivateLink(TabId id, double x, double y, PageViewport? displayedViewport = null,
        bool forceNewTab = false, bool activateNewTab = true, bool dispatchClickEvent = false,
        PageLinkEventType linkEventType = PageLinkEventType.Click)
    {
        Check();
        if (linkEventType is not (PageLinkEventType.Click or PageLinkEventType.AuxClick))
        { throw new ArgumentOutOfRangeException(nameof(linkEventType)); }
        var owner = content[id];
        if (!double.IsFinite(x) || !double.IsFinite(y))
        { throw new PageNavigationException("Link coordinates must be finite."); }
        if (owner.Page is null || owner.Viewport is not { } viewport
            || x < 0 || y < 0 || x >= viewport.Width || y >= viewport.Height) { return false; }
        if (!MatchesViewport(owner, displayedViewport))
        { return false; }
        for (var index = owner.Page.FormControls.Count - 1; index >= 0; index--)
        {
            var control = owner.Page.FormControls[index];
            if (control.Kind == "hidden" || control.Rect?.Contains(x, y) != true && !control.LabelRects.Any(rect => rect.Contains(x, y))) { continue; }
            if (forceNewTab || control.Disabled) { return false; }
            var dispatchButton = (control.Kind is "reset" or "submit" or "button"
                    || control.Kind == "inert" && dispatchClickEvent && linkEventType == PageLinkEventType.Click)
                && owner.Renderer.DispatchesLinkClicks && owner.Document is not null;
            var previousFocusTarget = ActiveFocusTarget(owner);
            FocusControl(id, index, queueTransition: !dispatchButton);
            if (control.Kind is "submit" or "button" or "reset"
                || control.Kind == "inert" && dispatchClickEvent && linkEventType == PageLinkEventType.Click)
            { return ActivateControl(id, owner, index, dispatchButton ? previousFocusTarget : -1); }
            if (control.Kind is "checkbox" or "radio") { return ToggleCheckable(id, owner, index, control); }
            if (control.Kind == "range")
            {
                if (control.Rect?.Contains(x, y) == true) { SetRangeFromPointer(id, index, x); }
                return true;
            }
            return control.Kind is "text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "textarea" or "select";
        }
        for (var index = owner.Page.LinkTargets.Count - 1; index >= 0; index--)
        {
            var link = owner.Page.LinkTargets[index];
            if (!link.Contains(x, y)) { continue; }
            var dispatchClick = dispatchClickEvent && owner.Renderer.DispatchesLinkClicks
                && owner.Document is { } clicked;
            var previousFocusTarget = ActiveFocusTarget(owner);
            FocusLink(id, owner, index, queueTransition: !dispatchClick);
            if (dispatchClick)
            {
                return StartLinkClick(id, owner.Document!, viewport, index, link, activateNewTab, forceNewTab,
                    linkEventType, previousFocusTarget, ActiveFocusTarget(owner));
            }
            return NavigateLink(id, link.Url, openInNewTab: forceNewTab || link.OpenInNewTab,
                activateNewTab: activateNewTab, authorizeRedirects: true, targetName: forceNewTab ? null : link.TargetName);
        }
        return false;
    }
    /// <summary>Dispatch a trusted click into the committed document, then repaint it and activate the link unless canceled.</summary>
    /// <remarks>Specs: dom, html;
    /// <see href="https://dom.spec.whatwg.org/#concept-event-dispatch">dispatch</see> and
    /// <see href="https://html.spec.whatwg.org/multipage/links.html#links-created-by-a-and-area-elements">link activation</see>.
    /// The click supersedes pending work; its retained repaint publishes like a resize before navigation starts.</remarks>
    private bool StartLinkClick(TabId id, LoadedPage document, PageViewport viewport, int index,
        PageLinkTarget link, bool activateNewTab, bool forceNewTab, PageLinkEventType eventType,
        int previousFocusTarget, int nextFocusTarget)
    {
        Limit();
        Cancel(id, preserveFocusEvents: true, preserveFormControlEvents: true);
        var tab = Session.Tab(id);
        var cancellation = new CancellationTokenSource();
        operations.Add(new(id, checked(++tab.Generation), Task.FromResult(document), cancellation, null, false, resize: true)
        {
            Viewport = viewport,
            ClickLink = link,
            ClickFocusTargetId = link.FocusTargetId,
            ClickLinkIndex = index,
            ClickActivatesNewTab = activateNewTab,
            ClickForceNewTab = forceNewTab,
            ClickEventType = eventType,
            FocusEvents = FocusTransitionEvents(content[id], previousFocusTarget, nextFocusTarget)
        });
        tab.Status = $"Dispatching page {eventType.ToString().ToLowerInvariant()} event.";
        Changed?.Invoke(id);
        return true;
    }
    private bool StartButtonClick(TabId id, LoadedPage document, PageViewport viewport, int focusTargetId,
        int previousFocusTarget, bool reset = false, int submitterControlId = 0)
    {
        Limit();
        Cancel(id, preserveFocusEvents: true, preserveFormControlEvents: true);
        var tab = Session.Tab(id);
        var cancellation = new CancellationTokenSource();
        operations.Add(new(id, checked(++tab.Generation), Task.FromResult(document), cancellation, null, false, resize: true)
        {
            Viewport = viewport,
            ClickFocusTargetId = focusTargetId,
            ClickButton = true,
            ClickReset = reset,
            ClickSubmit = submitterControlId > 0,
            SubmitterControlId = submitterControlId,
            SubmitActivationId = submitterControlId > 0 ? Guid.NewGuid() : Guid.Empty,
            FocusEvents = previousFocusTarget >= 0
                ? FocusTransitionEvents(content[id], previousFocusTarget, focusTargetId) : null
        });
        tab.Status = "Dispatching page click event.";
        Changed?.Invoke(id);
        return true;
    }
    public void SetAddress(TabId id, string value)
    {
        Check();
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > Session.Options.MaxAddressCharacters) { throw new BrowserLimitException("Address length limit exceeded."); }
        Session.Tab(id).AddressText = value;
        Changed?.Invoke(id);
    }
    public void Navigate(TabId id, string address)
    {
        Check();
        ArgumentNullException.ThrowIfNull(address);
        var tab = Session.Tab(id);
        if (address.Length > Session.Options.MaxAddressCharacters) { throw new BrowserLimitException("Address length limit exceeded."); }
        Start(tab, BrowserUrl.Parse(address), null, false);
    }
    /// <summary>Routes shell navigation through its confirmation policy when the shell has configured an authorizer.</summary>
    public void NavigateWithShellConfirmation(TabId id, string address)
    {
        Check();
        ArgumentNullException.ThrowIfNull(address);
        var tab = Session.Tab(id);
        if (address.Length > Session.Options.MaxAddressCharacters) { throw new BrowserLimitException("Address length limit exceeded."); }
        var url = BrowserUrl.Parse(address);
        if (pageNavigationAuthorizer is not null
            && url.Protocol is "http:" or "https:" or "file:" or "data:")
        {
            var sourceOrigin = content[id].Document?.Origin;
            Start(tab, url, null, false, authorizeRedirects: true,
                preserveAddressWhileLoading: true, authorizationSourceOrigin: sourceOrigin);
            return;
        }
        Start(tab, url, null, false);
    }
    /// <summary>Compatibility alias for callers using the address-bar navigation entry point.</summary>
    public void NavigateFromAddressBar(TabId id, string address) => NavigateWithShellConfirmation(id, address);
    public void Back(TabId id) => Back(id, useShellConfirmation: false);
    public void BackWithShellConfirmation(TabId id) => Back(id, useShellConfirmation: true);
    private void Back(TabId id, bool useShellConfirmation)
    {
        Check();
        var tab = Session.Tab(id);
        if (!tab.History.CanGoBack) { throw new InvalidOperationException("No back history entry."); }
        var index = tab.History.Index - 1;
        if (TryTraverseSameDocument(id, index)) { return; }
        var destination = tab.History.Entries[index];
        StartHistoryNavigation(tab, destination, index, false, useShellConfirmation,
            restoreScrollY: tab.History.ScrollPositionAt(index),
            restoreScrollX: tab.History.HorizontalScrollPositionAt(index),
            aboutBlankOrigin: destination.IsAboutBlank ? tab.History.OriginAt(index) : null,
            aboutBaseUrl: destination.IsAboutBlank ? tab.History.AboutBaseUrlAt(index) : null);
    }
    public void Forward(TabId id) => Forward(id, useShellConfirmation: false);
    public void ForwardWithShellConfirmation(TabId id) => Forward(id, useShellConfirmation: true);
    private void Forward(TabId id, bool useShellConfirmation)
    {
        Check();
        var tab = Session.Tab(id);
        if (!tab.History.CanGoForward) { throw new InvalidOperationException("No forward history entry."); }
        var index = tab.History.Index + 1;
        if (TryTraverseSameDocument(id, index)) { return; }
        var destination = tab.History.Entries[index];
        StartHistoryNavigation(tab, destination, index, false, useShellConfirmation,
            restoreScrollY: tab.History.ScrollPositionAt(index),
            restoreScrollX: tab.History.HorizontalScrollPositionAt(index),
            aboutBlankOrigin: destination.IsAboutBlank ? tab.History.OriginAt(index) : null,
            aboutBaseUrl: destination.IsAboutBlank ? tab.History.AboutBaseUrlAt(index) : null);
    }
    public void Reload(TabId id) => Reload(id, useShellConfirmation: false);
    public void ReloadWithShellConfirmation(TabId id) => Reload(id, useShellConfirmation: true);
    private void Reload(TabId id, bool useShellConfirmation)
    {
        Check();
        var tab = Session.Tab(id);
        var current = tab.History.Current ?? throw new InvalidOperationException("No committed page to reload.");
        StartHistoryNavigation(tab, current, null, true, useShellConfirmation,
            aboutBlankOrigin: current.IsAboutBlank ? tab.History.OriginAt(tab.History.Index) : null,
            aboutBaseUrl: current.IsAboutBlank ? tab.History.AboutBaseUrlAt(tab.History.Index) : null);
    }
    private void StartHistoryNavigation(BrowserTab tab, BrowserUrl url, int? traversal, bool replace,
        bool useShellConfirmation, double restoreScrollY = 0, double restoreScrollX = 0,
        SecurityOrigin? aboutBlankOrigin = null, BrowserUrl? aboutBaseUrl = null)
    {
        var document = content[tab.Id].Document;
        if (useShellConfirmation && pageNavigationAuthorizer is not null
            && url.Protocol is "http:" or "https:" or "file:" or "data:")
        {
            Start(tab, url, traversal, replace,
                preventHttpsDowngrade: document?.Url.Protocol == "https:",
                restoreScrollY: restoreScrollY,
                restoreScrollX: restoreScrollX,
                authorizeRedirects: true,
                preserveAddressWhileLoading: true,
                authorizationSourceOrigin: document?.Origin,
                aboutBlankOrigin: aboutBlankOrigin,
                aboutBaseUrl: aboutBaseUrl);
            return;
        }
        Start(tab, url, traversal, replace, restoreScrollY: restoreScrollY,
            restoreScrollX: restoreScrollX, aboutBlankOrigin: aboutBlankOrigin,
            aboutBaseUrl: aboutBaseUrl);
    }
    private void Start(BrowserTab tab, BrowserUrl url, int? traversal, bool replace, bool preventHttpsDowngrade = false,
        SecurityOrigin? sameOriginRedirectOrigin = null, double restoreScrollY = 0, double restoreScrollX = 0,
        bool authorizeRedirects = false,
        bool preserveAddressWhileLoading = false, SecurityOrigin? authorizationSourceOrigin = null,
        Func<BrowserUrl, BrowserUrl>? rewriteDestination = null, SecurityOrigin? aboutBlankOrigin = null,
        BrowserUrl? aboutBaseUrl = null)
    {
        Limit();
        Cancel(tab.Id, preserveFocusEvents: true, preserveFormControlEvents: true);
        var owner = content[tab.Id];
        owner.ScrollY = owner.Viewport?.ScrollY ?? 0;
        owner.ScrollX = owner.Viewport?.ScrollX ?? 0;
        tab.History.SetCurrentScrollPosition(owner.ScrollY);
        tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
        var cancellation = new CancellationTokenSource();
        Task<LoadedPage> task;
        try
        {
            var selectedAboutBlankOrigin = aboutBlankOrigin ?? authorizationSourceOrigin;
            task = url.IsAboutBlank && selectedAboutBlankOrigin is not null
                ? Task.FromResult(LoadedPage.CreateAboutBlank(url, selectedAboutBlankOrigin, aboutBaseUrl))
                : authorizeRedirects && pageNavigationAuthorizer is not null
                ? LoadShellAuthorizedNavigationAsync(tab.Id, url, authorizationSourceOrigin,
                    cancellation.Token, preventHttpsDowngrade, rewriteDestination)
                : authorizeRedirects
                    ? content[tab.Id].Source.LoadAuthorizedNavigationAsync(url, cancellation.Token,
                        preventHttpsDowngrade)
                    : content[tab.Id].Source.LoadAsync(url, cancellation.Token, preventHttpsDowngrade,
                        sameOriginRedirectOrigin);
        }
        catch { cancellation.Dispose(); throw; }
        operations.Add(new(tab.Id, checked(++tab.Generation), task, cancellation, traversal, replace,
            restoreScrollY: restoreScrollY, restoreScrollX: restoreScrollX));
        if (!preserveAddressWhileLoading) { tab.AddressText = url.ToDisplayString(); }
        tab.Error = null; tab.IsLoading = true;
        tab.Status = preserveAddressWhileLoading ? "Checking navigation authorization."
            : "Loading " + url.ToDisplayString();
        Changed?.Invoke(tab.Id);
    }
    private async Task<LoadedPage> LoadShellAuthorizedNavigationAsync(TabId tabId, BrowserUrl url,
        SecurityOrigin? sourceOrigin,
        CancellationToken cancellationToken, bool preventHttpsDowngrade,
        Func<BrowserUrl, BrowserUrl>? rewriteDestination)
    {
        if (url.IsAboutBlank)
        {
            if (sourceOrigin is null)
            {
                throw new PageNavigationException("Page-initiated navigation requires a committed source origin.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            return LoadedPage.CreateAboutBlank(url, sourceOrigin);
        }
        var owner = content[tabId];
        if (url.Protocol == "file:")
        {
            if (!await pageNavigationAuthorizer!(tabId, url, cancellationToken).ConfigureAwait(false))
            {
                throw new PageNavigationException("Local file navigation was denied.");
            }
            return await owner.Source.LoadAsync(url, cancellationToken, preventHttpsDowngrade).ConfigureAwait(false);
        }
        if (url.Protocol == "data:")
        {
            if (!await pageNavigationAuthorizer!(tabId, url, cancellationToken).ConfigureAwait(false))
            {
                throw new PageNavigationException("Data URL navigation was denied.");
            }
            return await owner.Source.LoadAsync(url, cancellationToken, preventHttpsDowngrade).ConfigureAwait(false);
        }
        var previousOrigin = sourceOrigin;
        async ValueTask<bool> Authorize(BrowserUrl destination, int _, CancellationToken token)
        {
            if (previousOrigin?.IsSameOrigin(destination.Origin) is true) { return true; }
            if (!await pageNavigationAuthorizer!(tabId, destination, token).ConfigureAwait(false)) { return false; }
            previousOrigin = destination.Origin;
            return true;
        }

        return await owner.Source.LoadAuthorizedNavigationAsync(url, Authorize, cancellationToken,
            preventHttpsDowngrade, rewriteDestination).ConfigureAwait(false);
    }
    /// <summary>Observe completed loading/rendering without awaiting on the UI thread.</summary>
    public void Pump(Func<TabId, PageViewport?> viewport)
    {
        Check();
        ArgumentNullException.ThrowIfNull(viewport);
        foreach (var (id, owner) in content)
        {
            if (owner.Renderer.TakeFailure() is { } failure) { Report(id, failure, finishNavigation: false); }
        }
        var pending = operations.ToArray();
        for (var index = 0; index < pending.Length; index++)
        {
            var operation = pending[index];
            if (pending.Take(index).Any(previous => operations.Contains(previous) && previous.Tab == operation.Tab
                && !previous.Cancellation.IsCancellationRequested))
            { continue; }
            Advance(operation, () => viewport(operation.Tab));
        }
    }
    private void AdvanceFormControlEvent(Operation operation, Func<PageViewport?> viewport)
    {
        var finished = true;
        try
        {
            if (!Session.Contains(operation.Tab) || operation.Cancellation.IsCancellationRequested
                || content[operation.Tab].Document?.DocumentId != operation.Load.Result.DocumentId)
            {
                if (operation.FormControlEvent is { IsFaulted: true } stale) { _ = stale.Exception; }
                return;
            }
            var owner = content[operation.Tab];
            var document = operation.Load.Result;
            if (operation.FormControlEvent is null)
            {
                var states = operation.FormControlStates
                    ?? throw new PageNavigationException("Form-control event has no captured browser state.");
                if (!states.Any(state => state.ControlId == operation.FormControlId))
                { throw new PageNavigationException("Edited form control target is missing from the snapshot."); }
                operation.FormControlEventDispatchStarted = true;
                operation.FormControlEvent = owner.Renderer.DispatchFormControlEventsAsync(document.DocumentId,
                    operation.FormControlId, operation.FormControlEvents!, states, operation.Cancellation.Token);
            }
            if (!operation.FormControlEvent.IsCompleted) { finished = false; return; }
            var result = operation.FormControlEvent.GetAwaiter().GetResult();
            ValidateFormStateDeltas(owner, result.Deltas);
            if (operation.Render is null)
            {
                var size = operation.Viewport ?? viewport() ?? owner.Viewport;
                if (size is null) { finished = false; return; }
                operation.Viewport = size.Value with
                {
                    ScrollX = owner.ScrollX,
                    ScrollY = owner.ScrollY,
                    ScrollOffsets = SnapshotScrollOffsets(owner)
                };
                operation.Renderer = owner.Renderer;
                operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
            }
            if (!operation.Render.IsCompleted) { finished = false; return; }
            var rendered = operation.Render.GetAwaiter().GetResult();
            var geometry = operation.Viewport!.Value;
            var scrollX = Math.Clamp(geometry.ScrollX, 0, Math.Max(0, rendered.ScrollWidth - geometry.Width));
            var scrollY = Math.Clamp(geometry.ScrollY, 0, Math.Max(0, rendered.ScrollHeight - geometry.Height));
            if (scrollX != geometry.ScrollX || scrollY != geometry.ScrollY)
            {
                operation.Viewport = geometry with { ScrollX = scrollX, ScrollY = scrollY };
                operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
                finished = false;
                return;
            }
            var previousPage = owner.Page
                ?? throw new PageNavigationException("Form-control event has no committed rendered page.");
            var deltaPlan = PreflightFormStateDeltas(owner, previousPage, rendered, result.Deltas);
            owner.Renderer.CommitDocument(document.DocumentId);
            ReconcileControls(owner, previousPage, rendered);
            ApplyFormStateDeltas(owner, deltaPlan);
            owner.Document = document;
            owner.Page = rendered;
            RefreshPendingFormEventSnapshots(operation, SnapshotScriptFormState(owner));
            ReapplyPendingUserEdits(operation.Tab, owner, operation);
            owner.ScrollX = scrollX;
            owner.ScrollY = scrollY;
            owner.NestedScrollOffsets.Clear();
            foreach (var container in rendered.ScrollContainers)
            { owner.NestedScrollOffsets[container.Index] = container.Offset; }
            RestoreFocusedTarget(owner, rendered);
            owner.Viewport = geometry with
            {
                ScrollX = scrollX,
                ScrollY = scrollY,
                ScrollOffsets = SnapshotScrollOffsets(owner)
            };
            var tab = Session.Tab(operation.Tab);
            tab.History.SetCurrentHorizontalScrollPosition(scrollX);
            tab.History.SetCurrentScrollPosition(scrollY);
            tab.Title = rendered.Title;
            tab.Status = rendered.Status;
            tab.Error = null;
            owner.ResizeFailed = false;
            Changed?.Invoke(operation.Tab);
        }
        catch (OperationCanceledException)
        {
            if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested)
            { Report(operation.Tab, "Page form-control event canceled.", finishNavigation: false); }
        }
        catch (Exception exception) when (IsPageFailure(exception))
        {
            if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
            { Report(operation.Tab, "Page form-control event failed: " + exception.Message, finishNavigation: false); }
        }
        finally
        {
            if (finished)
            {
                operations.Remove(operation);
                operation.Cancellation.Dispose();
                operation.ReleaseCandidate();
            }
        }
    }

    private void AdvanceSubmitActivation(Operation operation, Func<PageViewport?> viewport)
    {
        var finished = true;
        var navigate = false;
        var submitterIndex = -1;
        var submitFormIndex = -1;
        string? validationError = null;
        try
        {
            var current = Session.Contains(operation.Tab)
                && Session.Tab(operation.Tab).Generation == operation.Generation;
            var document = operation.Load.GetAwaiter().GetResult();
            if (operation.SubmitActivationCleanupOnly)
            {
                if (operation.SubmitActivationCancel is { IsCompletedSuccessfully: false } priorCleanup)
                {
                    if (priorCleanup.IsFaulted) { _ = priorCleanup.Exception; }
                    operation.SubmitActivationCancel = null;
                }
                if (operation.ClickDispatchStarted && Session.Contains(operation.Tab)
                    && content[operation.Tab].Document?.DocumentId == document.DocumentId)
                {
                    ScheduleSubmitActivationCancellation(operation,
                        content[operation.Tab].Renderer, document.DocumentId);
                }
                if (operation.SubmitActivationCancel is { } cleanup)
                {
                    if (!cleanup.IsCompleted) { finished = false; return; }
                    cleanup.GetAwaiter().GetResult();
                }
                if (current && !operation.Cancellation.IsCancellationRequested
                    && content[operation.Tab].Document?.DocumentId == document.DocumentId
                    && operation.SubmitActivationFailure is { } failure)
                { Report(operation.Tab, "Page submit activation failed: " + failure, finishNavigation: false); }
                return;
            }
            if (!current || operation.Cancellation.IsCancellationRequested)
            {
                if (operation.ClickWithState is { IsFaulted: true } stale) { _ = stale.Exception; }
                if (operation.SubmitEvent is { IsFaulted: true } staleSubmit) { _ = staleSubmit.Exception; }
                if (StartSubmitActivationCleanup(operation, null))
                { finished = false; return; }
                return;
            }
            var owner = content[operation.Tab];
            if (owner.Document?.DocumentId != document.DocumentId || owner.Page is not { } previousPage)
            { throw new PageNavigationException("Submit activation document is no longer committed."); }
            var submitterControl = previousPage.FormControls.FirstOrDefault(control =>
                control.ControlId == operation.SubmitterControlId
                && control.FocusTargetId == operation.ClickFocusTargetId
                && (control.Kind is "submit" or "button") && !control.Disabled);
            if (submitterControl is null)
            { throw new PageNavigationException("Submitter no longer matches an enabled committed submit button."); }
            if (operation.ClickWithState is null)
            {
                operation.ClickDispatchStarted = true;
                operation.ClickWithState = owner.Renderer.DispatchSubmitButtonClickAsync(document.DocumentId,
                    operation.ClickFocusTargetId, operation.SubmitterControlId, operation.SubmitActivationId,
                    SnapshotScriptFormState(owner), operation.Cancellation.Token);
            }
            if (!operation.ClickWithState.IsCompleted) { finished = false; return; }
            var clickResult = operation.SubmitClickResult ?? operation.ClickWithState.GetAwaiter().GetResult();
            if (operation.SubmitClickResult is null)
            {
                ValidateFormStateDeltas(owner, clickResult.Deltas);
                operation.SubmitClickResult = clickResult;
            }
            if (operation.SubmitClickPage is null)
            {
                if (operation.Render is null)
                {
                    var size = viewport() ?? owner.Viewport;
                    if (size is null) { finished = false; return; }
                    operation.Viewport = size.Value with
                    {
                        ScrollX = owner.ScrollX,
                        ScrollY = owner.ScrollY,
                        ScrollOffsets = SnapshotScrollOffsets(owner)
                    };
                    operation.Renderer = owner.Renderer;
                    operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                        operation.Cancellation.Token);
                }
                if (!operation.Render.IsCompleted) { finished = false; return; }
                operation.SubmitClickPage = operation.Render.GetAwaiter().GetResult();
                operation.Render = null;
                operation.SubmitStagedContent = StageFormState(owner, previousPage,
                    operation.SubmitClickPage, clickResult.Deltas);
            }
            var staged = operation.SubmitStagedContent
                ?? throw new InvalidOperationException("Submit activation did not retain its click state.");
            var clickPage = operation.SubmitClickPage
                ?? throw new InvalidOperationException("Submit activation did not retain its click frame.");
            var stagedSubmitterIndex = staged.Page!.FormControls.ToList().FindIndex(control =>
                control.ControlId == operation.SubmitterControlId && (control.Kind is "submit" or "button"));
            if (!clickResult.DefaultAllowed)
            {
                PublishSubmitCandidate(operation, staged, clickPage);
                return;
            }
            if (stagedSubmitterIndex < 0 || staged.Page.FormControls[stagedSubmitterIndex].Disabled
                || staged.Page.FormControls[stagedSubmitterIndex].Form < 0)
            {
                if (!CancelSubmitActivation(owner, document.DocumentId, operation))
                { finished = false; return; }
                PublishSubmitCandidate(operation, staged, clickPage);
                return;
            }
            var stagedSubmitter = staged.Page.FormControls[stagedSubmitterIndex];
            submitFormIndex = stagedSubmitter.Form;
            try { _ = ValidateSubmission(staged, submitFormIndex, stagedSubmitterIndex); }
            catch (PageNavigationException exception) { validationError = exception.Message; }
            if (validationError is not null)
            {
                if (!CancelSubmitActivation(owner, document.DocumentId, operation))
                { finished = false; return; }
                PublishSubmitCandidate(operation, staged, clickPage);
                Report(operation.Tab, validationError, finishNavigation: false);
                return;
            }
            if (operation.SubmitEvent is null)
            {
                operation.SubmitEvent = owner.Renderer.DispatchFormControlEventsAsync(document.DocumentId,
                    operation.SubmitterControlId, [PageFormControlEventType.Submit],
                    SnapshotScriptFormState(staged), operation.Cancellation.Token, operation.SubmitActivationId);
            }
            if (!operation.SubmitEvent.IsCompleted) { finished = false; return; }
            var submitResult = operation.SubmitEvent.GetAwaiter().GetResult();
            ValidateFormStateDeltas(staged, submitResult.Deltas);
            if (operation.Render is null)
            {
                var size = viewport() ?? owner.Viewport;
                if (size is null) { finished = false; return; }
                operation.Viewport = size.Value with
                {
                    ScrollX = owner.ScrollX,
                    ScrollY = owner.ScrollY,
                    ScrollOffsets = SnapshotScrollOffsets(owner)
                };
                operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
            }
            if (!operation.Render.IsCompleted) { finished = false; return; }
            var finalPage = operation.Render.GetAwaiter().GetResult();
            var finalStaged = StageFormState(staged, clickPage, finalPage, submitResult.Deltas);
            var finalSubmitterIndex = finalPage.FormControls.ToList().FindIndex(control =>
                control.ControlId == operation.SubmitterControlId && (control.Kind is "submit" or "button"));
            if (submitResult.DefaultAllowed && finalSubmitterIndex >= 0
                && !finalPage.FormControls[finalSubmitterIndex].Disabled
                && finalPage.FormControls[finalSubmitterIndex].Form == submitFormIndex)
            {
                navigate = true;
                submitterIndex = finalSubmitterIndex;
            }
            PublishSubmitCandidate(operation, finalStaged, finalPage);
        }
        catch (OperationCanceledException)
        {
            var failure = Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                ? "Page submit activation canceled." : null;
            if (operation.SubmitActivationCleanupOnly)
            {
                if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                    && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
                { Report(operation.Tab, "Submit activation cleanup was canceled.", finishNavigation: false); }
            }
            else if (StartSubmitActivationCleanup(operation, failure))
            { finished = false; return; }
            else if (failure is not null)
            { Report(operation.Tab, failure, finishNavigation: false); }
        }
        catch (Exception exception) when (IsPageFailure(exception))
        {
            if (operation.SubmitActivationCleanupOnly)
            {
                if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                    && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
                { Report(operation.Tab, "Submit activation cleanup failed: " + exception.Message, finishNavigation: false); }
            }
            else if (StartSubmitActivationCleanup(operation, exception.Message))
            { finished = false; return; }
            else if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
            { Report(operation.Tab, "Page submit activation failed: " + exception.Message, finishNavigation: false); }
        }
        finally
        {
            if (finished)
            {
                operations.Remove(operation);
                operation.Cancellation.Dispose();
                operation.ReleaseCandidate();
            }
        }
        if (!navigate || !Session.Contains(operation.Tab)) { return; }
        try
        {
            var owner = content[operation.Tab];
            var control = owner.Page?.FormControls.ElementAtOrDefault(submitterIndex);
            if (control is null || control.Form < 0)
            { throw new PageNavigationException("Current submitter no longer has a form owner."); }
            _ = Submit(operation.Tab, owner, control.Form, submitterIndex, validationAlreadySucceeded: true);
        }
        catch (Exception exception) when (IsPageFailure(exception))
        { Report(operation.Tab, exception.Message); }
    }

    private bool StartSubmitActivationCleanup(Operation operation, string? failure)
    {
        if (!operation.ClickDispatchStarted || operation.SubmitActivationId == Guid.Empty) { return false; }
        operation.SubmitActivationCleanupOnly = true;
        operation.SubmitActivationFailure = failure;
        if (Session.Contains(operation.Tab)
            && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
        {
            ScheduleSubmitActivationCancellation(operation, content[operation.Tab].Renderer,
                operation.Load.Result.DocumentId);
        }
        return true;
    }

    private static void ScheduleSubmitActivationCancellation(Operation operation, IPageRenderer renderer,
        Guid documentId)
    {
        if (operation.SubmitActivationCancel is null)
        {
            operation.SubmitActivationCancel = renderer.CancelSubmitActivationAsync(
                documentId, operation.SubmitActivationId, CancellationToken.None);
        }
    }

    private bool CancelSubmitActivation(Content owner, Guid documentId, Operation operation)
    {
        operation.SubmitActivationCancel ??= owner.Renderer.CancelSubmitActivationAsync(documentId,
            operation.SubmitActivationId, operation.Cancellation.Token);
        if (!operation.SubmitActivationCancel.IsCompleted) { return false; }
        operation.SubmitActivationCancel.GetAwaiter().GetResult();
        return true;
    }

    private void PublishSubmitCandidate(Operation operation, Content staged, BrowserPage rendered)
    {
        var owner = content[operation.Tab];
        var document = operation.Load.GetAwaiter().GetResult();
        var tab = Session.Tab(operation.Tab);
        var previousFocusTarget = ActiveFocusTarget(owner);
        owner.Renderer.CommitDocument(document.DocumentId);
        PublishControlState(owner, staged);
        owner.Document = document;
        owner.Page = rendered;
        owner.ScrollX = Math.Min(operation.Viewport!.Value.ScrollX,
            Math.Max(0, rendered.ScrollWidth - operation.Viewport.Value.Width));
        owner.ScrollY = Math.Min(operation.Viewport.Value.ScrollY,
            Math.Max(0, rendered.ScrollHeight - operation.Viewport.Value.Height));
        owner.NestedScrollOffsets.Clear();
        foreach (var container in rendered.ScrollContainers)
        { owner.NestedScrollOffsets[container.Index] = container.Offset; }
        owner.Viewport = operation.Viewport.Value with
        {
            ScrollX = owner.ScrollX,
            ScrollY = owner.ScrollY,
            ScrollOffsets = SnapshotScrollOffsets(owner)
        };
        tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
        tab.History.SetCurrentScrollPosition(owner.ScrollY);
        tab.AddressText = document.Url.ToDisplayString();
        tab.Title = rendered.Title;
        tab.Status = rendered.Status;
        tab.Error = null;
        tab.IsLoading = false;
        owner.ResizeFailed = false;
        ClearTextSelection(owner);
        RestoreFocusedTarget(owner, rendered);
        if (previousFocusTarget != ActiveFocusTarget(owner))
        { QueueFocusTransition(operation.Tab, owner, previousFocusTarget, ActiveFocusTarget(owner)); }
        Changed?.Invoke(operation.Tab);
    }
    private static bool DispatchPendingFocusEvents(Operation operation, IPageRenderer renderer, LoadedPage document)
    {
        while (operation.FocusEventIndex < operation.FocusEvents!.Count)
        {
            if (operation.FocusEvent is { } pending)
            {
                if (!pending.IsCompleted) { return false; }
                pending.GetAwaiter().GetResult();
                operation.FocusEvent = null;
                operation.FocusEventIndex++;
                continue;
            }
            var (targetId, eventType) = operation.FocusEvents[operation.FocusEventIndex];
            operation.FocusEvent = renderer.DispatchPageFocusEventAsync(document.DocumentId, targetId,
                eventType, operation.Cancellation.Token);
            if (!operation.FocusEvent.IsCompleted) { return false; }
        }
        return true;
    }
    private void AdvanceFocus(Operation operation, Func<PageViewport?> viewport)
    {
        var finished = true;
        try
        {
            if (!Session.Contains(operation.Tab) || operation.Cancellation.IsCancellationRequested
                || content[operation.Tab].Document?.DocumentId != operation.Load.Result.DocumentId)
            { return; }
            var owner = content[operation.Tab];
            var document = operation.Load.Result;
            if (!DispatchPendingFocusEvents(operation, owner.Renderer, document))
            { finished = false; return; }
            if (operation.Render is null)
            {
                var size = viewport() ?? owner.Viewport;
                if (size is null) { finished = false; return; }
                operation.Viewport = size.Value with
                {
                    ScrollX = owner.ScrollX,
                    ScrollY = owner.ScrollY,
                    ScrollOffsets = SnapshotScrollOffsets(owner)
                };
                operation.Renderer = owner.Renderer;
                operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
                if (!operation.Render.IsCompleted) { finished = false; return; }
            }
            var rendered = operation.Render.GetAwaiter().GetResult();
            var geometry = operation.Viewport!.Value;
            var clampedX = Math.Clamp(geometry.ScrollX, 0, Math.Max(0, rendered.ScrollWidth - geometry.Width));
            var clampedY = Math.Clamp(geometry.ScrollY, 0, Math.Max(0, rendered.ScrollHeight - geometry.Height));
            if (clampedX != geometry.ScrollX || clampedY != geometry.ScrollY)
            {
                operation.Viewport = geometry with { ScrollX = clampedX, ScrollY = clampedY };
                operation.Render = owner.Renderer.RenderRetainedAsync(document, operation.Viewport.Value,
                    operation.Cancellation.Token);
                finished = false;
                return;
            }
            owner.Renderer.CommitDocument(document.DocumentId);
            ReconcileControls(owner, owner.Page, rendered);
            owner.Page = rendered;
            owner.ScrollX = clampedX;
            owner.ScrollY = clampedY;
            owner.NestedScrollOffsets.Clear();
            foreach (var container in rendered.ScrollContainers)
            { owner.NestedScrollOffsets[container.Index] = container.Offset; }
            RestoreFocusedTarget(owner, rendered);
            owner.Viewport = geometry with
            {
                ScrollX = owner.ScrollX,
                ScrollY = owner.ScrollY,
                ScrollOffsets = SnapshotScrollOffsets(owner)
            };
            var tab = Session.Tab(operation.Tab);
            tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
            tab.History.SetCurrentScrollPosition(owner.ScrollY);
            tab.Title = rendered.Title;
            tab.Status = rendered.Status;
            tab.Error = null;
            owner.ResizeFailed = false;
            Changed?.Invoke(operation.Tab);
        }
        catch (Exception exception) when (IsPageFailure(exception) || exception is OperationCanceledException)
        {
            if (Session.Contains(operation.Tab) && !operation.Cancellation.IsCancellationRequested
                && content[operation.Tab].Document?.DocumentId == operation.Load.Result.DocumentId)
            {
                Report(operation.Tab, "Page focus event failed: " + exception.Message, finishNavigation: false);
            }
        }
        finally
        {
            if (finished)
            {
                operations.Remove(operation);
                operation.Cancellation.Dispose();
                operation.ReleaseCandidate();
            }
        }
    }
    [SuppressMessage("Sonar", "S3776:Cognitive Complexity of methods should not be too high", Justification = "This bounded navigation state machine keeps cancellation, candidate renderer ownership, render publication, and history commit transactional in one audited sequence.")]
    private void Advance(Operation operation, Func<PageViewport?> viewport)
    {
        if (operation.ClickSubmit)
        {
            AdvanceSubmitActivation(operation, viewport);
            return;
        }
        if (operation.FormControlEvents is not null)
        {
            AdvanceFormControlEvent(operation, viewport);
            return;
        }
        if (operation.FragmentDestination is not null)
        {
            AdvanceFragment(operation, viewport);
            return;
        }
        if (operation.FocusEvents is not null && operation.ClickFocusTargetId == 0 && operation.ClickLink is null)
        {
            AdvanceFocus(operation, viewport);
            return;
        }
        var current = Session.Contains(operation.Tab) && Session.Tab(operation.Tab).Generation == operation.Generation;
        if (!operation.Load.IsCompleted || operation.Click is { IsCompleted: false }
            || operation.ClickWithState is { IsCompleted: false }
            || operation.Render is { IsCompleted: false }) { return; }
        var finished = true;
        PageLinkTarget? follow = null;
        try
        {
            var document = operation.Load.GetAwaiter().GetResult();
            if (!current)
            {
                // A superseded click already ran; a failed host is reported by the next retained repaint or click.
                if (operation.Click is { IsFaulted: true } staleClick) { _ = staleClick.Exception; }
                if (operation.ClickWithState is { IsFaulted: true } staleFormClick) { _ = staleFormClick.Exception; }
                if (operation.Render is { } stale) { _ = stale.GetAwaiter().GetResult(); }
                return;
            }
            if (operation.FocusEvents is not null
                && !DispatchPendingFocusEvents(operation, content[operation.Tab].Renderer, document))
            { finished = false; return; }
            if (operation.Click is null && operation.ClickWithState is null
                && (operation.ClickFocusTargetId > 0 || operation.ClickLink is not null))
            {
                var clickOwner = content[operation.Tab];
                operation.ClickDispatchStarted = true;
                if (operation.ClickButton)
                {
                    if (clickOwner.Page?.FormControls.Any(control => control.FocusTargetId == operation.ClickFocusTargetId
                        && control.Kind == (operation.ClickReset ? "reset" : "inert") && !control.Disabled) != true)
                    { throw new PageNavigationException("Clicked button no longer matches the committed rendered page."); }
                    var states = SnapshotScriptFormState(clickOwner);
                    operation.ClickWithState = operation.ClickReset
                        ? clickOwner.Renderer.DispatchResetClickAsync(document.DocumentId, operation.ClickFocusTargetId,
                            states, operation.Cancellation.Token)
                        : clickOwner.Renderer.DispatchButtonClickAsync(document.DocumentId, operation.ClickFocusTargetId,
                            states, operation.Cancellation.Token);
                }
                else
                {
                    var link = operation.ClickFocusTargetId > 0
                        ? clickOwner.Page?.LinkTargets.FirstOrDefault(target => target.FocusTargetId == operation.ClickFocusTargetId)
                        : operation.ClickLink;
                    if (link is null)
                    { throw new PageNavigationException("Focused link no longer matches the committed rendered page."); }
                    operation.ClickLink = link;
                    operation.Click = operation.ClickFocusTargetId > 0
                        ? clickOwner.Renderer.DispatchLinkTargetEventAsync(document.DocumentId, operation.ClickFocusTargetId,
                            operation.ClickEventType, operation.Cancellation.Token)
                        : clickOwner.Renderer.DispatchLinkEventAsync(document.DocumentId, operation.ClickLinkIndex,
                            link.Url, operation.ClickEventType, operation.Cancellation.Token);
                }
                if (operation.Click is { IsCompleted: false } || operation.ClickWithState is { IsCompleted: false })
                { finished = false; return; }
            }
            // Event errors/limits throw here, before any repaint can publish partially mutated DOM.
            var clickResult = operation.ClickWithState?.GetAwaiter().GetResult();
            if (operation.ClickButton && clickResult is not null)
            {
                ValidateFormStateDeltas(content[operation.Tab], clickResult.Deltas);
                if (clickResult.ResetControlIds is { } ids)
                {
                    if (!operation.ClickReset || !clickResult.DefaultAllowed)
                    { throw new PageNavigationException("Unexpected reset control identities."); }
                    try { RendererProtocol.ValidateResetControlIds(ids); }
                    catch (IpcProtocolException exception) { throw new PageNavigationException(exception.Message); }
                }
            }
            var clickAllowed = clickResult?.DefaultAllowed ?? operation.Click?.GetAwaiter().GetResult() ?? false;
            if (operation.Render is null)
            {
                var size = operation.Viewport ?? viewport();
                if (size is null) { finished = false; return; }
                operation.Document = document;
                var requested = operation.Resize ? size.Value : size.Value with
                {
                    ScrollX = operation.RestoreScrollX,
                    ScrollY = operation.RestoreScrollY
                };
                operation.Viewport = requested with { ScrollOffsets = SnapshotScrollOffsets(content[operation.Tab]) };
                var renderOwner = content[operation.Tab];
                var renderer = operation.Renderer = Select(renderOwner, operation, document);
                operation.Render = operation.Resize
                    ? renderer.RenderRetainedAsync(document, operation.Viewport.Value, operation.Cancellation.Token)
                    : renderer.RenderAsync(document, operation.Viewport.Value,
                        (url, token) => renderOwner.Source.LoadScriptAsync(document, url, token),
                        operation.Cancellation.Token);
                if (!operation.Render.IsCompleted) { finished = false; return; }
            }
            var rendered = operation.Render.GetAwaiter().GetResult();
            if (!operation.Resize)
            {
                var latest = viewport();
                if (latest is null) { finished = false; return; }
                var geometry = latest.Value with
                {
                    ScrollX = operation.RestoreScrollX,
                    ScrollY = operation.RestoreScrollY,
                    ScrollOffsets = operation.Viewport?.ScrollOffsets ?? Array.Empty<PageScrollOffset>()
                };
                if (geometry != operation.Viewport)
                {
                    operation.Viewport = geometry;
                    operation.Render = operation.Renderer!.RenderRetainedAsync(document, geometry, operation.Cancellation.Token);
                    finished = false;
                    return;
                }
                var maximumScrollX = Math.Max(0, rendered.ScrollWidth - geometry.Width);
                var restoredScrollX = Math.Clamp(geometry.ScrollX, 0, maximumScrollX);
                if (restoredScrollX != geometry.ScrollX)
                {
                    operation.Viewport = geometry with { ScrollX = restoredScrollX };
                    operation.Render = operation.Renderer!.RenderRetainedAsync(document, operation.Viewport.Value,
                        operation.Cancellation.Token);
                    finished = false;
                    return;
                }
                var maximumScrollY = Math.Max(0, rendered.ScrollHeight - geometry.Height);
                var restoredScrollY = Math.Clamp(geometry.ScrollY, 0, maximumScrollY);
                if (restoredScrollY != geometry.ScrollY)
                {
                    operation.Viewport = geometry with { ScrollY = restoredScrollY };
                    operation.Render = operation.Renderer!.RenderRetainedAsync(document, operation.Viewport.Value,
                        operation.Cancellation.Token);
                    finished = false;
                    return;
                }
            }
            var owner = content[operation.Tab];
            var tab = Session.Tab(operation.Tab);
            var sameDocument = owner.Document?.DocumentId == document.DocumentId;
            var previousPage = owner.Page;
            FormStateDeltaPlan? formStateDeltaPlan = null;
            int[] resetIndices = [];
            if (sameDocument && operation.ClickButton && clickResult is not null && previousPage is not null)
            {
                formStateDeltaPlan = PreflightFormStateDeltas(owner, previousPage, rendered, clickResult.Deltas);
                if (clickResult.ResetControlIds is { } resetIds)
                {
                    var oldControls = previousPage.FormControls.ToDictionary(control => control.ControlId);
                    var ids = resetIds.ToHashSet();
                    resetIndices = rendered.FormControls.Select((control, index) => (control, index))
                        .Where(item => ids.Contains(item.control.ControlId)
                            && oldControls.TryGetValue(item.control.ControlId, out var before)
                            && before.Kind == item.control.Kind
                            && item.control.Kind is not ("reset" or "submit" or "button" or "inert"))
                        .Select(item => item.index).ToArray();
                }
            }
            // Throwing steps precede publication so a rejected commit leaves renderer, document, origin and history intact.
            operation.Renderer!.CommitDocument(document.DocumentId);
            if (!operation.Resize)
            {
                tab.History.Commit(document.Url, document.Origin, operation.Traversal, operation.Replace,
                    document.AboutBaseUrl);
            }
            var previous = owner.Renderer;
            if (operation.Candidate is { } candidate)
            {
                operation.Candidate = null;
                owner.Renderer = candidate; owner.Used = true;
            }
            owner.ScrollX = Math.Min(operation.Viewport!.Value.ScrollX,
                Math.Max(0, rendered.ScrollWidth - operation.Viewport.Value.Width));
            owner.ScrollY = Math.Min(operation.Viewport!.Value.ScrollY,
                Math.Max(0, rendered.ScrollHeight - operation.Viewport.Value.Height));
            tab.History.SetCurrentHorizontalScrollPosition(owner.ScrollX);
            tab.History.SetCurrentScrollPosition(owner.ScrollY);
            var previousFocusTarget = ActiveFocusTarget(owner);
            ReconcileControls(owner, sameDocument && (operation.Resize || operation.ClickButton) ? previousPage : null, rendered);
            if (formStateDeltaPlan is not null) { ApplyFormStateDeltas(owner, formStateDeltaPlan); }
            foreach (var index in resetIndices)
            {
                ResetControlState(owner, index);
                owner.LastChangeValues.Remove(rendered.FormControls[index].ControlId);
            }
            if (!sameDocument) { owner.LastChangeValues.Clear(); }
            owner.Document = document; owner.Page = rendered;
            RefreshPendingFormEventSnapshots(operation, SnapshotScriptFormState(owner));
            owner.NestedScrollOffsets.Clear();
            foreach (var container in rendered.ScrollContainers)
            {
                owner.NestedScrollOffsets[container.Index] = container.Offset;
            }
            // Ordinary resize retains the existing shell behavior of clearing frame-local link focus.
            if (operation.Resize && !operation.Scroll && operation.Click is null
                && operation.ClickWithState is null && owner.FocusedLink >= 0)
            { owner.FocusedLink = -1; owner.FocusedTargetId = 0; }
            ClearTextSelection(owner);
            if (sameDocument) { RestoreFocusedTarget(owner, rendered); }
            else { owner.FocusedLink = -1; owner.FocusedControl = -1; owner.FocusedTargetId = 0; }
            owner.Viewport = operation.Viewport.Value with
            {
                ScrollX = owner.ScrollX,
                ScrollY = owner.ScrollY,
                ScrollOffsets = SnapshotScrollOffsets(owner)
            };
            tab.Origin = document.Origin;
            if (operation.Click is not null || operation.ClickWithState is not null)
            {
                // The click superseded any pending load; the committed document remains current.
                tab.AddressText = document.Url.ToDisplayString(); tab.Title = rendered.Title; tab.Status = rendered.Status;
                tab.Error = null; tab.IsLoading = false;
                if (clickAllowed) { follow = operation.ClickLink; }
            }
            else if (operation.Resize)
            {
                if (owner.ResizeFailed) { tab.Error = null; }
                if (tab.Error is null) { tab.Status = rendered.Status; }
            }
            else
            {
                tab.AddressText = document.Url.ToDisplayString(); tab.Title = rendered.Title; tab.Status = rendered.Status;
                tab.Error = null; tab.IsLoading = false;
            }
            owner.ResizeFailed = false;
            if (!ReferenceEquals(previous, owner.Renderer)) { previous.Dispose(); }
            if (sameDocument)
            { QueueFocusTransition(operation.Tab, owner, previousFocusTarget, ActiveFocusTarget(owner)); }
            Changed?.Invoke(operation.Tab);
        }
        catch (OperationCanceledException)
        {
            if (current)
            {
                if (operation.Resize)
                {
                    content[operation.Tab].ScrollX = content[operation.Tab].Viewport?.ScrollX ?? 0;
                    content[operation.Tab].ScrollY = content[operation.Tab].Viewport?.ScrollY ?? 0;
                }
                Report(operation.Tab, "Navigation/rendering canceled.");
            }
        }
        catch (Exception exception) when (IsPageFailure(exception))
        {
            if (current)
            {
                if (operation.Resize)
                {
                    var owner = content[operation.Tab];
                    owner.ScrollX = owner.Viewport?.ScrollX ?? 0;
                    owner.ScrollY = owner.Viewport?.ScrollY ?? 0;
                    // A failed click keeps the last published frame; its host is invalidated and repaints fail explicitly.
                    var clickDispatchStarted = operation.ClickDispatchStarted || operation.Click is not null
                        || operation.ClickWithState is not null;
                    if (!operation.Scroll && !clickDispatchStarted && operation.FocusEvents is null)
                    { owner.Page = null; owner.Viewport = operation.Viewport; owner.ResizeFailed = true; }
                }
                var isClickFailure = operation.ClickDispatchStarted || operation.Click is not null
                    || operation.ClickWithState is not null;
                Report(operation.Tab, (isClickFailure
                    ? $"Page {operation.ClickEventType.ToString().ToLowerInvariant()} event failed: "
                    : operation.FocusEvents is not null ? "Page focus event failed: "
                    : operation.Scroll ? "Scroll rendering failed: " : operation.Resize ? "Resize rendering failed: " : "") + exception.Message);
            }
        }
        finally
        {
            if (finished)
            {
                operations.Remove(operation); operation.Cancellation.Dispose();
                operation.ReleaseCandidate();
            }
        }
        if (follow is null) { return; }
        try
        {
            NavigateLink(operation.Tab, follow.Url, openInNewTab: operation.ClickForceNewTab || follow.OpenInNewTab,
                activateNewTab: operation.ClickActivatesNewTab, authorizeRedirects: true,
                targetName: operation.ClickForceNewTab ? null : follow.TargetName);
        }
        catch (Exception exception) when (IsPageFailure(exception)) { Report(operation.Tab, exception.Message); }
    }
    private static bool SameControls(BrowserPage old, BrowserPage rendered) =>
        old.Forms.SequenceEqual(rendered.Forms) && old.FormControls.Count == rendered.FormControls.Count
        && old.FormControls.Zip(rendered.FormControls).All(pair =>
            pair.First with { Rect = null, BeforeLink = 0, Options = Array.Empty<PageFormOption>() }
                == pair.Second with { Rect = null, BeforeLink = 0, Options = Array.Empty<PageFormOption>() }
                && pair.First.Options.SequenceEqual(pair.Second.Options));

    private static void ReconcileControls(Content owner, BrowserPage? old, BrowserPage rendered)
    {
        // Preserve the existing all-control fast path. On changes, reconcile only
        // compatible editors and checkables; other overrides still reset.
        var same = old is not null && SameControls(old, rendered);
        if (same)
        {
            for (var i = 0; i < rendered.FormControls.Count; i++)
            {
                if (!SameTextareaGeometry(old!.FormControls[i], rendered.FormControls[i]))
                { owner.TextareaFirstLines.Remove(i); owner.TextareaLines.Remove(i); }
            }
            return;
        }

        Dictionary<int, AddressEditor> fields = [];
        HashSet<int> dirty = [];
        Dictionary<int, int> firstLines = [];
        Dictionary<int, IReadOnlyList<TextareaVisualLine>> lines = [];
        Dictionary<int, bool> checkedStates = [];
        Dictionary<int, int> selectedOptions = [];
        Dictionary<int, int> activeSelectOptions = [];
        Dictionary<int, HashSet<int>> multipleSelectedOptions = [];
        Dictionary<int, int> multipleSelectRangeAnchors = [];
        Dictionary<int, int> listboxFirstOptions = [];
        if (old is not null)
        {
            var oldIndices = old.FormControls.Select((control, index) => (control.ControlId, index))
                .ToDictionary(item => item.ControlId, item => item.index);
            var newControls = rendered.FormControls.ToDictionary(control => control.ControlId);
            var sameForms = old.Forms.SequenceEqual(rendered.Forms);
            var oldRadioGroups = RadioGroups(old.FormControls);
            var newRadioGroups = RadioGroups(rendered.FormControls);
            var compatibleRadioGroups = newRadioGroups.Where(group =>
                oldRadioGroups.TryGetValue(group.Key, out var previousMembers)
                && previousMembers.SetEquals(group.Value)
                && group.Value.All(id =>
                {
                    var previous = old.FormControls[oldIndices[id]];
                    var next = newControls[id];
                    return (next.Form < 0 || sameForms) && CompatibleEditor(previous, next);
                })).Select(group => group.Key).ToHashSet();
            for (var index = 0; index < rendered.FormControls.Count; index++)
            {
                var next = rendered.FormControls[index];
                if (!oldIndices.TryGetValue(next.ControlId, out var previousIndex)) { continue; }
                var previous = old.FormControls[previousIndex];
                if ((next.Form >= 0 && !sameForms) || !CompatibleEditor(previous, next)) { continue; }
                if (next.Kind == "select")
                {
                    if (!previous.Options.SequenceEqual(next.Options)) { continue; }
                    if (owner.SelectedOptions.TryGetValue(previousIndex, out var selected))
                    { selectedOptions.Add(index, selected); }
                    if (owner.ActiveSelectOptions.TryGetValue(previousIndex, out var active))
                    { activeSelectOptions.Add(index, active); }
                    if (owner.MultipleSelectedOptions.TryGetValue(previousIndex, out var multiple))
                    { multipleSelectedOptions.Add(index, multiple); }
                    if (owner.MultipleSelectRangeAnchors.TryGetValue(previousIndex, out var anchor))
                    { multipleSelectRangeAnchors.Add(index, anchor); }
                    if (owner.ListboxFirstOptions.TryGetValue(previousIndex, out var first))
                    { listboxFirstOptions.Add(index, first); }
                    continue;
                }
                if (next.Kind == "checkbox" || (next.Kind == "radio" && compatibleRadioGroups.Contains(RadioGroupKey(next))))
                {
                    if (owner.CheckedStates.TryGetValue(previousIndex, out var value)) { checkedStates.Add(index, value); }
                    continue;
                }
                if (next.Kind is not ("text" or "search" or "email" or "tel" or "url" or "password" or "textarea"))
                { continue; }
                if (owner.Fields.TryGetValue(previousIndex, out var field)) { fields.Add(index, field); }
                if (owner.Dirty.Contains(previousIndex)) { dirty.Add(index); }
                if (next.Kind == "textarea" && SameTextareaGeometry(previous, next))
                {
                    if (owner.TextareaFirstLines.TryGetValue(previousIndex, out var first)) { firstLines.Add(index, first); }
                    if (owner.TextareaLines.TryGetValue(previousIndex, out var visualLines)) { lines.Add(index, visualLines); }
                }
            }
        }
        owner.Fields.Clear(); owner.Dirty.Clear(); owner.TextareaFirstLines.Clear(); owner.TextareaLines.Clear();
        owner.CheckedStates.Clear(); owner.SelectedOptions.Clear(); owner.ActiveSelectOptions.Clear();
        owner.MultipleSelectedOptions.Clear(); owner.MultipleSelectRangeAnchors.Clear(); owner.ListboxFirstOptions.Clear();
        foreach (var (index, value) in checkedStates) { owner.CheckedStates.Add(index, value); }
        foreach (var (index, value) in selectedOptions) { owner.SelectedOptions.Add(index, value); }
        foreach (var (index, value) in activeSelectOptions) { owner.ActiveSelectOptions.Add(index, value); }
        foreach (var (index, value) in multipleSelectedOptions) { owner.MultipleSelectedOptions.Add(index, value); }
        foreach (var (index, value) in multipleSelectRangeAnchors) { owner.MultipleSelectRangeAnchors.Add(index, value); }
        foreach (var (index, value) in listboxFirstOptions) { owner.ListboxFirstOptions.Add(index, value); }
        foreach (var (index, field) in fields) { owner.Fields.Add(index, field); }
        foreach (var index in dirty) { owner.Dirty.Add(index); }
        foreach (var (index, first) in firstLines) { owner.TextareaFirstLines.Add(index, first); }
        foreach (var (index, visualLines) in lines) { owner.TextareaLines.Add(index, visualLines); }
    }

    private static void ValidateFormStateDeltas(Content owner, IReadOnlyList<PageFormControlState> deltas)
    {
        try { RendererProtocol.ValidateFormControlStates(deltas); }
        catch (IpcProtocolException exception) { throw new PageNavigationException("Invalid renderer form-state delta: " + exception.Message); }
        var page = owner.Page ?? throw new PageNavigationException("Form-state delta has no committed source snapshot.");
        var controls = page.FormControls.ToDictionary(control => control.ControlId);
        foreach (var delta in deltas)
        {
            if (!controls.TryGetValue(delta.ControlId, out var control) || control.Kind != delta.Kind
                || delta.RadioGroup != (control.Kind == "radio" ? FormControlStateGroups.RadioGroup(control) : null)
                || delta.Multiple != (control.Kind == "select" && control.Multiple)
                || (control.Kind == "select"
                    ? !control.Multiple && delta.SelectedOptions!.Count(value => value) > 1
                    : delta.SelectedOptions is not null || delta.OptionValues is not null))
            { throw new PageNavigationException("Renderer returned a stale or malformed form-state delta."); }
        }
    }

    private static FormStateDeltaPlan PreflightFormStateDeltas(Content owner, BrowserPage previous, BrowserPage rendered,
        IReadOnlyList<PageFormControlState> deltas)
    {
        ValidateFormStateDeltas(owner, deltas);
        var oldIndices = previous.FormControls.Select((control, index) => (control.ControlId, index))
            .ToDictionary(item => item.ControlId, item => item.index);
        var newIndices = rendered.FormControls.Select((control, index) => (control.ControlId, index))
            .ToDictionary(item => item.ControlId, item => item.index);
        var newControls = rendered.FormControls.ToDictionary(control => control.ControlId);
        var sameForms = previous.Forms.SequenceEqual(rendered.Forms);
        var oldRadioGroups = RadioGroups(previous.FormControls);
        var newRadioGroups = RadioGroups(rendered.FormControls);
        var compatibleRadioGroups = newRadioGroups.Where(group =>
            oldRadioGroups.TryGetValue(group.Key, out var oldMembers) && oldMembers.SetEquals(group.Value)
            && group.Value.All(id =>
            {
                var before = previous.FormControls[oldIndices[id]];
                return (before.Form < 0 || sameForms) && CompatibleEditor(before, newControls[id]);
            })).Select(group => group.Key).ToHashSet();
        var applicable = new List<FormStateDeltaApplication>();
        foreach (var delta in deltas)
        {
            if (!oldIndices.TryGetValue(delta.ControlId, out var oldIndex)
                || !newIndices.TryGetValue(delta.ControlId, out var newIndex)
                || !newControls.TryGetValue(delta.ControlId, out var next)) { continue; }
            var before = previous.FormControls[oldIndex];
            if ((next.Form >= 0 && !sameForms) || !CompatibleEditor(before, next)) { continue; }
            if (delta.Kind == "radio" && !compatibleRadioGroups.Contains(RadioGroupKey(next))) { continue; }
            if (delta.Kind == "select"
                && (delta.OptionOrderChanged || !before.Options.SequenceEqual(next.Options)
                    || delta.SelectedOptions?.Length != next.Options.Length
                    || !delta.OptionValues!.SequenceEqual(next.Options.Select(option => option.Value))))
            { continue; }
            if (delta.Kind is not ("text" or "search" or "tel" or "url" or "password" or "textarea"
                or "checkbox" or "radio" or "select")) { continue; }
            AddressEditor? editor = null;
            HashSet<int>? selected = null;
            if (delta.Value is { } value)
            {
                editor = new AddressEditor();
                editor.Reset(value);
            }
            if (delta.SelectedOptions is { } selectedOptions)
            {
                selected = Enumerable.Range(0, selectedOptions.Length)
                    .Where(optionIndex => selectedOptions[optionIndex]).ToHashSet();
            }
            applicable.Add(new(newIndex, delta, editor, selected));
        }
        var applicableRadioStates = applicable.Where(item => item.Delta.Kind == "radio")
            .ToDictionary(item => item.Index, item => item.Delta.Checked!.Value);
        foreach (var group in compatibleRadioGroups)
        {
            var checkedCount = rendered.FormControls.Select((control, index) => (control, index))
                .Where(pair => pair.control.Kind == "radio" && RadioGroupKey(pair.control) == group)
                .Count(pair => applicableRadioStates.TryGetValue(pair.index, out var value)
                    ? value : owner.CheckedStates.GetValueOrDefault(
                        oldIndices[pair.control.ControlId], previous.FormControls[oldIndices[pair.control.ControlId]].Checked));
            if (checkedCount > 1)
            { throw new PageNavigationException("Renderer returned an invalid checked state for a compatible radio group."); }
        }
        return new(applicable);
    }

    private static void ApplyFormStateDeltas(Content owner, FormStateDeltaPlan plan)
    {
        // The entire compatible batch was preflighted before commit/reconciliation.
        foreach (var item in plan.Applicable)
        {
            if (item.Editor is { } editor)
            {
                owner.Fields[item.Index] = editor;
                owner.Dirty.Add(item.Index);
            }
            if (item.Delta.Checked is { } checkedState) { owner.CheckedStates[item.Index] = checkedState; }
            if (item.Selected is { } selected)
            {
                if (item.Delta.Multiple)
                { owner.MultipleSelectedOptions[item.Index] = selected; }
                else { owner.SelectedOptions[item.Index] = selected.Count == 0 ? -1 : selected.Min(); }
            }
        }
    }

    private static Content StageFormState(Content source, BrowserPage previous, BrowserPage rendered,
        IReadOnlyList<PageFormControlState> deltas)
    {
        var staged = new Content(source.Source, source.Renderer) { Page = previous };
        CopyControlState(source, staged);
        ReconcileControls(staged, previous, rendered);
        var plan = PreflightFormStateDeltas(staged, previous, rendered, deltas);
        staged.Page = rendered;
        ApplyFormStateDeltas(staged, plan);
        return staged;
    }

    private static void CopyControlState(Content source, Content target)
    {
        target.Fields.Clear();
        target.Dirty.Clear();
        target.TextareaFirstLines.Clear();
        target.TextareaLines.Clear();
        target.CheckedStates.Clear();
        target.SelectedOptions.Clear();
        target.ActiveSelectOptions.Clear();
        target.MultipleSelectedOptions.Clear();
        target.MultipleSelectRangeAnchors.Clear();
        target.ListboxFirstOptions.Clear();
        foreach (var item in source.Fields) { target.Fields.Add(item.Key, item.Value); }
        foreach (var index in source.Dirty) { target.Dirty.Add(index); }
        foreach (var item in source.TextareaFirstLines) { target.TextareaFirstLines.Add(item.Key, item.Value); }
        foreach (var item in source.TextareaLines) { target.TextareaLines.Add(item.Key, item.Value); }
        foreach (var item in source.CheckedStates) { target.CheckedStates.Add(item.Key, item.Value); }
        foreach (var item in source.SelectedOptions) { target.SelectedOptions.Add(item.Key, item.Value); }
        foreach (var item in source.ActiveSelectOptions) { target.ActiveSelectOptions.Add(item.Key, item.Value); }
        foreach (var item in source.MultipleSelectedOptions)
        { target.MultipleSelectedOptions.Add(item.Key, new(item.Value)); }
        foreach (var item in source.MultipleSelectRangeAnchors)
        { target.MultipleSelectRangeAnchors.Add(item.Key, item.Value); }
        foreach (var item in source.ListboxFirstOptions) { target.ListboxFirstOptions.Add(item.Key, item.Value); }
    }

    private static void PublishControlState(Content target, Content staged)
    {
        CopyControlState(staged, target);
        target.Page = staged.Page;
    }

    // Unnamed radios are independent, matching SelectRadio's group semantics.
    private static (int Form, string Name, int Singleton) RadioGroupKey(PageFormControl control) =>
        (control.Form, control.Name, control.Name.Length == 0 ? control.ControlId : 0);

    private static Dictionary<(int Form, string Name, int Singleton), HashSet<int>> RadioGroups(
        IReadOnlyList<PageFormControl> controls)
    {
        Dictionary<(int Form, string Name, int Singleton), HashSet<int>> groups = [];
        foreach (var control in controls)
        {
            if (control.Kind != "radio") { continue; }
            var key = RadioGroupKey(control);
            if (!groups.TryGetValue(key, out var members)) { groups.Add(key, members = []); }
            members.Add(control.ControlId);
        }
        return groups;
    }

    private static bool CompatibleEditor(PageFormControl previous, PageFormControl next) =>
        previous with { Rect = null, BeforeLink = 0, FocusTargetId = 0, LabelRects = Array.Empty<PageLinkRect>(), Options = Array.Empty<PageFormOption>() }
            == next with { Rect = null, BeforeLink = 0, FocusTargetId = 0, LabelRects = Array.Empty<PageLinkRect>(), Options = Array.Empty<PageFormOption>() }
            && previous.Options.SequenceEqual(next.Options);

    private static bool SameTextareaGeometry(PageFormControl previous, PageFormControl next) =>
        previous.Kind == "textarea" && next.Kind == "textarea"
        && previous.Rect is { } a && next.Rect is { } b && a.Width == b.Width && a.Height == b.Height;
    /// <summary>Choose the renderer for a loaded document: the committed one or a fresh origin-isolation candidate.</summary>
    private IPageRenderer Select(Content owner, Operation operation, LoadedPage document)
    {
        var reuse = !IsolatesOrigins || operation.Resize || (owner.Document is { } committed
            ? !document.Origin.IsOpaque && committed.Origin.IsSameOrigin(document.Origin)
            : !owner.Used);
        if (reuse)
        {
            owner.Used = true;
            return owner.Renderer;
        }
        IPageRenderer candidate;
        try { candidate = rendererFactory() ?? throw new InvalidOperationException("Renderer factory returned null."); }
        catch (Exception exception) when (IsPageFailure(exception)
            || exception is ArgumentException or PlatformNotSupportedException or InvalidOperationException)
        {
            throw new RendererProcessException("Origin-isolated renderer creation failed: " + exception.Message);
        }
        operation.Candidate = candidate;
        return candidate;
    }
    public void Resize(TabId id, PageViewport viewport)
    {
        Check();
        var owner = content[id];
        var tab = Session.Tab(id);
        if (tab.IsLoading || owner.Document is null) { return; }
        viewport = viewport with
        {
            ScrollX = owner.ScrollX,
            ScrollY = owner.ScrollY,
            ScrollOffsets = SnapshotScrollOffsets(owner)
        };
        var pending = operations.FirstOrDefault(op => op.Tab == id && op.Generation == tab.Generation);
        if (pending?.Viewport == viewport) { return; }
        if (owner.Viewport == viewport)
        {
            if (pending is not null)
            {
                Cancel(id, preserveFocusEvents: true, preserveFormControlEvents: true);
                tab.Generation = checked(tab.Generation + 1);
            }
            return;
        }
        Limit();
        Cancel(id, preserveFocusEvents: true, preserveFormControlEvents: true);
        var operation = new Operation(id, checked(++tab.Generation), Task.FromResult(owner.Document),
            new(), null, false, resize: true)
        { Viewport = viewport };
        operations.Add(operation);
        Advance(operation, () => viewport);
    }
    /// <summary>Scroll the active retained document in CSS pixels; finite deltas saturate at its extent.</summary>
    public void Scroll(TabId id, double delta)
        => ScrollBy(id, 0, delta);

    /// <summary>Scroll the active retained document in CSS pixels; finite deltas saturate at its root extents.</summary>
    public void ScrollBy(TabId id, double deltaX, double deltaY)
    {
        Check();
        if (!double.IsFinite(deltaX) || !double.IsFinite(deltaY))
        { throw new ArgumentOutOfRangeException(nameof(deltaX), "Scroll deltas must be finite."); }
        var owner = content[id];
        var tab = Session.Tab(id);
        if (tab.IsLoading || owner.Document is null || owner.Page is null || owner.Viewport is null
            || deltaX == 0 && deltaY == 0) { return; }
        var pending = operations.FirstOrDefault(op => op.Tab == id && op.Generation == tab.Generation);
        var viewport = pending?.Viewport ?? owner.Viewport.Value;
        var maximumX = Math.Max(0, owner.Page.ScrollWidth - viewport.Width);
        var maximumY = Math.Max(0, owner.Page.ScrollHeight - viewport.Height);
        var offsetX = Math.Clamp(owner.ScrollX + deltaX, 0, maximumX);
        var offsetY = Math.Clamp(owner.ScrollY + deltaY, 0, maximumY);
        if (offsetX == owner.ScrollX && offsetY == owner.ScrollY) { return; }
        Limit();
        Cancel(id, preserveFormControlEvents: true);
        owner.ScrollX = offsetX;
        owner.ScrollY = offsetY;
        viewport = viewport with
        {
            ScrollX = offsetX,
            ScrollY = offsetY,
            ScrollOffsets = SnapshotScrollOffsets(owner)
        };
        var operation = new Operation(id, checked(++tab.Generation), Task.FromResult(owner.Document),
            new(), null, false, resize: true, scroll: true)
        { Viewport = viewport };
        operations.Add(operation);
        Advance(operation, () => viewport);
    }
    public void Report(TabId id, string error) => Report(id, error, finishNavigation: true);
    private void Report(TabId id, string error, bool finishNavigation)
    {
        Check();
        var tab = Session.Tab(id);
        if (finishNavigation) { tab.IsLoading = false; }
        tab.Error = error; tab.Status = error;
        Failed?.Invoke(id, error); Changed?.Invoke(id);
    }
    public void CloseTab(TabId id)
    {
        Check();
        Cancel(id);
        foreach (var operation in operations.Where(op => op.Tab == id)) { operation.ReleaseCandidate(); }
        var owner = content[id];
        content.Remove(id);
        owner.Source.Dispose(); owner.Renderer.Dispose(); Session.CloseTab(id);
    }
    public void CloseWindow(BrowserWindowId id)
    {
        Check();
        foreach (var tab in Session.Window(id).Tabs.ToArray()) { CloseTab(tab.Id); }
        if (Session.Windows.Any(w => w.Id == id)) { Session.CloseWindow(id); }
    }
    private void Limit()
    {
        if (operations.Count >= Session.Options.MaxPendingLoads) { throw new BrowserLimitException("Pending load/render limit exceeded; wait for canceled operations to finish."); }
    }
    private void Cancel(TabId id, bool preserveFocusEvents = false, bool preserveFormControlEvents = false)
    {
        foreach (var operation in operations.Where(op => op.Tab == id
            && !(preserveFocusEvents && op.FocusEvents is not null)
            && !(preserveFormControlEvents && op.FormControlEvents is not null)))
        { operation.Cancellation.Cancel(); }
    }
    internal static bool IsPageFailure(Exception exception) => StaticPageRenderer.IsRenderFailure(exception)
        || exception is IOException or UnauthorizedAccessException or UrlParseException or WebDecodingException or BrowserLimitException;
    private void Check()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (thread != Environment.CurrentManagedThreadId) { throw new InvalidOperationException("Browser controller must stay on its creating thread."); }
    }
    public void Dispose()
    {
        if (disposed) { return; }
        Check();
        foreach (var tab in content.Keys.ToArray()) { CloseTab(tab); }
        foreach (var operation in operations)
        {
            Task task = operation.Render is { } render ? render : operation.Load;
            _ = task.ContinueWith(done =>
            {
                if (done.IsFaulted) { _ = done.Exception; }
                operation.Cancellation.Dispose();
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        operations.Clear(); disposed = true;
    }
}
