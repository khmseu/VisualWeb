using System.Diagnostics.CodeAnalysis;
using System.Text;
using VisualWeb.Engine.Css;
using VisualWeb.Engine.Dom;
using VisualWeb.Engine.Text;

namespace VisualWeb.Engine.Layout;

[SuppressMessage("Sonar", "S2166", Justification = "These public exception types intentionally expose only the failure-category constructor used by the bounded layout API.")]
public sealed class UnsupportedLayoutException(string message) : Exception(message);
[SuppressMessage("Sonar", "S2166", Justification = "These public exception types intentionally expose only the failure-category constructor used by the bounded layout API.")]
public sealed class LayoutLimitException(string message) : Exception(message);

/// <summary>CSS-pixel geometry; no device-pixel snapping or rasterization.</summary>
/// <remarks>Spec: css-box; <see href="https://www.w3.org/TR/css-box-3/#box-model">box model</see>.</remarks>
public readonly record struct LayoutRect(double X, double Y, double Width, double Height);
public readonly record struct LayoutEdges(double Top, double Right, double Bottom, double Left);
public sealed record LayoutTextFragment(DomText Source, ShapedRun Run, double X, double Baseline, CssComputedStyle Style);
/// <summary>Solid-color background geometry for one inline element's fragment on a line.</summary>
/// <remarks>Specs: css2-visual and css-backgrounds;
/// <see href="https://www.w3.org/TR/CSS22/visuren.html#inline-boxes">inline boxes</see> and
/// <see href="https://drafts.csswg.org/css-backgrounds-3/#background-color">background-color</see>.
/// The bounded layout subset emits rectangular text-backed fragments only.</remarks>
public sealed record LayoutInlineBackground(LayoutRect Bounds, CssColor Color);
/// <summary>Shaped outside list marker, not selectable document text.</summary>
/// <remarks>Specs: css2-lists and css-counter-styles;
/// <see href="https://www.w3.org/TR/CSS22/generate.html#lists">lists</see> and
/// <see href="https://www.w3.org/TR/css-counter-styles-3/#simple-alphabetic">alphabetic styles</see> and
/// <see href="https://www.w3.org/TR/css-counter-styles-3/#simple-numeric">Roman styles</see>.</remarks>
public sealed record LayoutTextMarker(ShapedRun Run, double X, double Baseline);
public sealed record LayoutInlineWidget(DomElement Element, LayoutRect Bounds);
public sealed record LayoutLine(LayoutRect Bounds, double Baseline, IReadOnlyList<LayoutTextFragment> Fragments)
{
    public IReadOnlyList<LayoutInlineWidget> Widgets { get; init; } = Array.Empty<LayoutInlineWidget>();
    /// <summary>Inline backgrounds in ancestor-before-descendant paint order.</summary>
    public IReadOnlyList<LayoutInlineBackground> InlineBackgrounds { get; init; } = Array.Empty<LayoutInlineBackground>();
    internal double IntrinsicWidth { get; init; }
}
[SuppressMessage("Sonar", "S2094", Justification = "This intentional marker record is the closed layout-flow contract that distinguishes block and line items without mutable state.")]
public abstract record LayoutFlowItem;
public sealed record LayoutBlockItem(LayoutBox Box) : LayoutFlowItem;
public sealed record LayoutLineItem(LayoutLine Line) : LayoutFlowItem;
/// <summary>Table-box geometry when a table's layout box also represents its caption wrapper.</summary>
/// <remarks>Spec: css2-tables; <see href="https://www.w3.org/TR/CSS22/tables.html#model">table wrapper and table box</see>.</remarks>
public sealed record LayoutTableBoxGeometry(LayoutRect Content, LayoutRect PaddingBox, LayoutRect BorderBox);
/// <summary>Solid table-layer background over the complete area of a cell originating in a column or column group.</summary>
/// <remarks>Spec: css2-tables; <see href="https://www.w3.org/TR/CSS22/tables.html#table-layers">table layers and transparency</see>.
/// A spanning cell's complete bounds are covered by the layer where its origin belongs.</remarks>
public sealed record LayoutTableBackground(LayoutRect Bounds, CssColor Color);
public sealed record LayoutBox(DomElement Element, LayoutRect Content, LayoutRect PaddingBox,
    LayoutRect BorderBox, LayoutEdges Margin, IReadOnlyList<LayoutBox> Children, IReadOnlyList<LayoutLine> Lines)
{
    public IReadOnlyList<LayoutFlowItem> Flow { get; init; } = Array.Empty<LayoutFlowItem>();
    public LayoutTableBoxGeometry? TableBoxGeometry { get; init; }
    /// <summary>Column-group backgrounds in table cell-origin order.</summary>
    public IReadOnlyList<LayoutTableBackground> TableColumnGroupBackgrounds { get; init; } = Array.Empty<LayoutTableBackground>();
    /// <summary>Column backgrounds in table cell-origin order.</summary>
    public IReadOnlyList<LayoutTableBackground> TableColumnBackgrounds { get; init; } = Array.Empty<LayoutTableBackground>();
    /// <summary>Outside disc-marker bounds, separate from selectable document text.</summary>
    /// <remarks>Spec: css2-lists; <see href="https://www.w3.org/TR/CSS22/generate.html#lists">lists</see>.
    /// The finite LTR subset uses a 0.3em disc and a 0.5em gap before the content edge.</remarks>
    public LayoutRect? DiscMarker { get; init; }
    /// <summary>Outside hollow circle-marker bounds, separate from selectable document text.</summary>
    /// <remarks>Spec: css2-lists; <see href="https://www.w3.org/TR/CSS22/generate.html#list-style">list style</see>.
    /// The finite LTR subset uses a 0.3em diameter and a 0.5em gap before the content edge.</remarks>
    public LayoutRect? CircleMarker { get; init; }
    /// <summary>Outside square-marker bounds, separate from selectable document text.</summary>
    /// <remarks>Spec: css2-lists; <see href="https://www.w3.org/TR/CSS22/generate.html#list-style">list style</see>.
    /// The finite LTR subset uses a 0.3em square and a 0.5em gap before the content edge.</remarks>
    public LayoutRect? SquareMarker { get; init; }
    public LayoutTextMarker? TextMarker { get; init; }
}
public sealed record LayoutResult(LayoutBox? Root, double ViewportWidth, double ViewportHeight);

public sealed record LayoutOptions
{
    public int MaxDepth { get; init; } = 128;
    public int MaxBoxes { get; init; } = 100_000;
    /// <summary>Maximum columns materialized in a canonical HTML table grid.</summary>
    /// <remarks>Specs: css2-tables; <see href="https://www.w3.org/TR/CSS22/tables.html#auto-table-layout">automatic table layout</see>;
    /// html; <see href="https://html.spec.whatwg.org/multipage/tabular-data.html#forming-a-table">table grid</see>.</remarks>
    public int MaxTableColumns { get; init; } = 100_000;
    /// <summary>Maximum table-grid track operations across intrinsic sizing and arrangement.</summary>
    public long MaxTableColumnOperations { get; init; } = 10_000_000;
    /// <summary>Maximum row-span grid and height-distribution operations.</summary>
    /// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/tabular-data.html#forming-a-table">table grid</see>.</remarks>
    public long MaxTableRowSpanOperations { get; init; } = 1_000_000;
    public int MaxNodes { get; init; } = 1_000_000;
    public int MaxLines { get; init; } = 100_000;
    public int MaxTextCharacters { get; init; } = 1_000_000;
    public int MaxShapedGlyphs { get; init; } = 1_000_000;
    public int MaxShapingCalls { get; init; } = 100_000;
    public long MaxLineBreakOperations { get; init; } = 10_000_000;
    /// <summary>Maximum inline background owner visits across all line fragments.</summary>
    public long MaxInlineBackgroundOperations { get; init; } = 1_000_000;
    internal void Validate()
    {
        if (MaxDepth <= 0 || MaxBoxes <= 0 || MaxTableColumns <= 0 || MaxTableColumnOperations <= 0
            || MaxTableRowSpanOperations <= 0
            || MaxNodes <= 0 || MaxLines <= 0 || MaxTextCharacters <= 0 || MaxShapedGlyphs <= 0
            || MaxShapingCalls <= 0 || MaxLineBreakOperations <= 0 || MaxInlineBackgroundOperations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(LayoutOptions), "All layout limits must be positive.");
        }
    }
}

/// <summary>Finite horizontal LTR block/inline layout returning renderer-local geometry snapshots.</summary>
/// <remarks>Specs: css2-visual/css2-sizing;
/// <see href="https://www.w3.org/TR/CSS22/visuren.html#block-formatting">block formatting</see>,
/// <see href="https://www.w3.org/TR/CSS22/visuren.html#inline-formatting">inline formatting</see>.
/// Basic automatic tables follow local ID css2-tables,
/// <see href="https://www.w3.org/TR/CSS22/tables.html#auto-table-layout">automatic table layout</see>,
/// with canonical HTML boxes, separate borders and top-aligned cells only.
/// Bounded ASCII hyphen and U+2010 opportunities use css-text
/// <see href="https://drafts.csswg.org/css-text-3/#line-breaking">line breaking</see> and unicode-linebreak
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#HH">HH</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB20a">LB20a</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB21">LB21</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB23">LB23</see> and
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB25">LB25</see>.
/// Internal ASCII-letter or ASCII-digit solidus uses the css-text
/// <see href="https://drafts.csswg.org/css-text-3/#line-break-property">interoperable no-break guidance</see>
/// and unicode-linebreak <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB13">LB13</see>
/// and <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB25">LB25</see>.
/// ASCII infix separators between ASCII letters/digits follow unicode-linebreak
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB15d">LB15d</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB25">LB25</see> and
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB29">LB29</see>.
/// Internal ASCII @, _ and + between ASCII letters/digits follow unicode-linebreak
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB23">LB23</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB24">LB24</see>,
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB25">LB25</see> and
/// <see href="https://www.unicode.org/reports/tr14/tr14-55.html#LB28">LB28</see>.
/// These finite cases do not imply general email, URL or Unicode line breaking.
/// Atomic form-control wrapping follows css-text
/// <see href="https://drafts.csswg.org/css-text-3/#atomic-compat-wrap">atomic inline wrap opportunities</see>,
/// subject to the containing inline's supported white-space mode. Wrapping-mode GL
/// (U+035C..U+0362 and following combining marks inheriting GL) beside a widget
/// is rejected until line-break backtracking is supported; U+00A0 remains exempt.
/// HTML wbr opportunities follow html
/// <see href="https://html.spec.whatwg.org/multipage/text-level-semantics.html#the-wbr-element">the wbr element</see>;
/// same-style text stays one shaped run unless wrapping takes that opportunity.
/// Bounded inter-word justification uses css-text
/// <see href="https://drafts.csswg.org/css-text-3/#text-align-property">text alignment</see> and
/// <see href="https://drafts.csswg.org/css-text-3/#text-justify-property">justification methods</see>.
/// Bounded pre-wrap preserves ASCII spaces/newlines, wraps after space sequences and hangs line-ending spaces;
/// it follows css-text <see href="https://drafts.csswg.org/css-text-3/#white-space-property">white-space processing</see>
/// (local ID css-text).
/// Supported legacy list type hints follow html
/// <see href="https://html.spec.whatwg.org/multipage/rendering.html#lists">list rendering</see>.
/// Hidden-until-found and hidden embed rendering are explicitly unsupported; see html
/// <see href="https://html.spec.whatwg.org/multipage/rendering.html#hiddenCSS">hidden elements</see>.
/// Menu lists follow html <see href="https://html.spec.whatwg.org/multipage/grouping-content.html#the-menu-element">menu</see>.
/// Margin collapse, bidi, floats, non-form replaced elements and complex line breaking fail explicitly.</remarks>
public static partial class StaticLayout
{
    public static LayoutResult Layout(DomDocument document, CssStyleResult styles, ITextShaper shaper,
        double viewportWidth, double viewportHeight, LayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(shaper);
        if (!double.IsFinite(viewportWidth) || viewportWidth <= 0) { throw new ArgumentOutOfRangeException(nameof(viewportWidth)); }
        if (!double.IsFinite(viewportHeight) || viewportHeight <= 0) { throw new ArgumentOutOfRangeException(nameof(viewportHeight)); }
        var builder = new Builder(styles, shaper, options ?? new(), cancellationToken);
        return new(document.DocumentElement is { } root ? builder.Root(root, viewportWidth, viewportHeight) : null,
            viewportWidth, viewportHeight);
    }

    private sealed partial class Builder
    {
        private static readonly (int Value, string Symbol)[] RomanSymbols =
        [
            (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"),
            (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"),
            (5, "V"), (4, "IV"), (1, "I")
        ];
        private readonly CssStyleResult styles;
        private readonly ITextShaper shaper;
        private readonly LayoutOptions options;
        private readonly CancellationToken cancellation;
        private int nodes, boxes, lines, characters, glyphs, calls;
        private long lineBreakOperations, tableColumnOperations, tableRowSpanOperations, inlineBackgroundOperations;
        private readonly Dictionary<DomElement, long> ordinals = new(ReferenceEqualityComparer.Instance);

        internal Builder(CssStyleResult styles, ITextShaper shaper, LayoutOptions options, CancellationToken cancellation)
        {
            options.Validate();
            cancellation.ThrowIfCancellationRequested();
            if (styles.Diagnostics.Count > 0)
            {
                throw new UnsupportedLayoutException("Resolve CSS diagnostics before layout; unsupported declarations cannot be rendered approximately.");
            }
            this.styles = styles;
            this.shaper = shaper;
            this.options = options;
            this.cancellation = cancellation;
        }

        internal LayoutBox? Root(DomElement root, double width, double height)
        {
            if (root.NamespaceUri != DomElement.HtmlNamespace)
            {
                throw new UnsupportedLayoutException($"Layout does not support the {root.NamespaceUri} element namespace.");
            }
            if (Display(root) == "none") { return null; }
            if (Display(root) != "block") { throw new UnsupportedLayoutException("The initial root element must use display:block."); }
            return Block(root, 0, 0, width, height, 1, isRoot: true);
        }

        private CssComputedStyle Style(DomElement element) => styles.Styles.TryGetValue(element, out var style) ? style
            : throw new InvalidOperationException("Styles are incomplete or stale; recompute for the current DOM.");
        private string Display(DomElement element)
        {
            if (element.NamespaceUri != DomElement.HtmlNamespace)
            {
                throw new UnsupportedLayoutException($"Layout does not support the {element.NamespaceUri} element namespace.");
            }
            return ((CssKeyword)Style(element)["display"]).Value;
        }
        private bool IsBlock(DomElement element) => Display(element) is "block" or "list-item" or "table";
        [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The repeated explicit element and input-kind literals define the finite supported layout grammar at its rejection boundary.")]
        private void Check(DomElement element, int depth, bool block = false, bool tableContext = false)
        {
            cancellation.ThrowIfCancellationRequested();
            if (element.NamespaceUri != DomElement.HtmlNamespace)
            {
                throw new UnsupportedLayoutException($"Layout does not support the {element.NamespaceUri} element namespace.");
            }
            if (depth > options.MaxDepth) { throw new LayoutLimitException("Layout nesting limit exceeded."); }
            CheckContentVisibility(element);
            if (Display(element).StartsWith("table-", StringComparison.Ordinal) && !tableContext)
            { throw new UnsupportedLayoutException("Internal table boxes require the canonical table layout context."); }
            if (Style(element)["vertical-align"] is CssKeyword { Value: not "baseline" }
                && !(tableContext && (Display(element) == "table-cell"
                    || CssStyleEngine.HasSupportedTableRowValignHint(element))))
            { throw new UnsupportedLayoutException("Non-baseline vertical alignment requires a table cell or supported table row/group hint."); }
            if (element.GetAttribute("dir") is { } dir && !dir.Equals("ltr", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnsupportedLayoutException("dir=rtl/auto requires bidi layout.");
            }
            if (element.GetAttribute("lang") is { Length: > 0 } language && !language.Equals("en", StringComparison.OrdinalIgnoreCase)
                && !language.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnsupportedLayoutException("Language-dependent shaping/segment-break handling beyond English is deferred.");
            }
            if (element.LocalName is "input" or "button" or "textarea" or "select")
            {
                if (!block && Display(element) != "inline-block")
                { throw new UnsupportedLayoutException("Form controls require block or supported inline-block layout."); }
                if (element.LocalName == "input" && DomFormControls.InputType(element) is not ("text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "range" or "color" or "checkbox" or "radio" or "submit" or "reset" or "button"))
                {
                    throw new UnsupportedLayoutException($"<input type={DomFormControls.InputType(element)}> requires unsupported widget layout.");
                }

                if (element.LocalName == "select" || element.LocalName == "button" && !block)
                { CheckAtomicDescendants(element, depth); }
                return;
            }
            if (Display(element) == "list-item"
                && (element.LocalName != "li" || element.ParentNode is not DomElement { LocalName: "ul" or "ol" or "menu" or "dir" }))
            {
                throw new UnsupportedLayoutException("List-item markers require a direct ul, ol, menu or dir parent.");
            }
            if (element.LocalName is "ul" or "ol" or "menu" or "dir" or "li"
                && (!block || element.LocalName is not ("menu" or "dir") && element.GetAttribute("type") is not null
                    && !CssStyleEngine.TryGetListTypeHint(element, out _)))
            {
                throw new UnsupportedLayoutException("List elements require block layout and, where applicable, a supported legacy type attribute.");
            }
            if (element.LocalName is "bdi" or "bdo" or "img" or "select"
                or "video" or "audio" or "canvas" or "iframe" or "object" or "embed"
                or "ruby" || element.LocalName == "table" && (!block || Display(element) != "table")
                || Display(element) == "table" && element.LocalName != "table")
            {
                throw new UnsupportedLayoutException($"<{element.LocalName}> requires unsupported specialized layout.");
            }
        }

        private void CheckContentVisibility(DomElement element)
        {
            var value = ((CssKeyword)Style(element)["content-visibility"]).Value;
            if (value == "auto")
            {
                throw new UnsupportedLayoutException("content-visibility:auto requires unsupported relevance and rendering-state behavior.");
            }
            if (value == "hidden" && Display(element) != "block")
            {
                throw new UnsupportedLayoutException("content-visibility:hidden is supported only for block boxes in the finite layout subset.");
            }
        }

        private void CheckAtomicDescendants(DomElement widget, int depth)
        {
            var pending = new Stack<(DomNode Parent, int Next, int Depth)>();
            pending.Push((widget, 0, depth + 1));
            while (pending.TryPop(out var entry))
            {
                cancellation.ThrowIfCancellationRequested();
                if (entry.Next == entry.Parent.ChildNodes.Count) { continue; }
                pending.Push((entry.Parent, entry.Next + 1, entry.Depth));
                Visit();
                if (entry.Parent.ChildNodes[entry.Next] is DomElement element)
                {
                    if (Display(element) == "none")
                    {
                        if (widget.LocalName == "select")
                        {
                            throw new UnsupportedLayoutException(
                                "Select controls with display:none descendants require unsupported option visibility layout.");
                        }
                        continue;
                    }
                    if (entry.Depth > options.MaxDepth) { throw new LayoutLimitException("Layout nesting limit exceeded."); }
                    if (element.LocalName == "embed")
                    { throw new UnsupportedLayoutException("<embed> requires unsupported specialized layout."); }
                    CheckContentVisibility(element);
                    if (((CssKeyword)Style(element)["content-visibility"]).Value == "hidden")
                    { throw new UnsupportedLayoutException("content-visibility:hidden inside an atomic widget requires unsupported nested layout."); }
                    if (element.ChildNodes.Count > 0) { pending.Push((element, 0, entry.Depth + 1)); }
                }
                else if (entry.Depth > options.MaxDepth) { throw new LayoutLimitException("Layout nesting limit exceeded."); }
            }
        }

        [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The repeated CSS box-model vocabulary is intentionally local to the bounded block-formatting calculation.")]
        private LayoutBox Block(DomElement element, double containingX, double top, double containingWidth,
            double? containingHeight, int depth, bool isRoot = false, bool suppressTopMargin = false,
            bool suppressBottomMargin = false, double? cellWidth = null, bool tableContext = false)
        {
            Check(element, depth, block: true, tableContext: cellWidth is not null || tableContext);
            Visit();
            if (++boxes > options.MaxBoxes) { throw new LayoutLimitException("Layout box limit exceeded."); }
            var style = Style(element);
            var skipsContents = ((CssKeyword)style["content-visibility"]).Value == "hidden";
            if (!skipsContents && element.LocalName is ("ul" or "ol" or "menu" or "dir")) { PrepareList(element); }
            var table = !skipsContents && Display(element) == "table" ? PlanTable(element, containingWidth, depth) : null;
            var padding = Edges(style, "padding", containingWidth);
            var border = Edges(style, "border", containingWidth, "-width");
            var margin = Edges(style, "margin", containingWidth);
            var horizontal = padding.Left + padding.Right + border.Left + border.Right;
            var sizing = ((CssKeyword)style["box-sizing"]).Value;
            var width = cellWidth ?? table?.Width ?? ContentWidth(style, containingWidth);
            var leftAuto = style["margin-left"] is CssKeyword { Value: "auto" };
            var rightAuto = style["margin-right"] is CssKeyword { Value: "auto" };
            var extra = containingWidth - width - horizontal - margin.Left - margin.Right;
            if (extra >= 0)
            {
                if (leftAuto && rightAuto) { margin = margin with { Left = extra / 2, Right = extra / 2 }; }
                else if (leftAuto) { margin = margin with { Left = extra }; }
                else { margin = margin with { Right = margin.Right + extra }; }
            }
            else { margin = margin with { Right = margin.Right + extra }; }
            var borderX = containingX + margin.Left;
            var contentX = borderX + border.Left + padding.Left;
            var vertical = padding.Top + padding.Bottom + border.Top + border.Bottom;
            var specifiedHeight = Dimension(style["height"], containingHeight);
            var definiteHeight = specifiedHeight is { } h ? Math.Max(0, h - (sizing == "border-box" ? vertical : 0)) : (double?)null;
            if (element.LocalName == "textarea" && definiteHeight is null)
            { definiteHeight = TextareaDimension(element, "rows", 2, 64) * 20; }
            var minHeight = Dimension(style["min-height"], containingHeight) ?? 0;
            var maxHeight = Dimension(style["max-height"], containingHeight) ?? double.PositiveInfinity;
            if (sizing == "border-box")
            {
                minHeight = Math.Max(0, minHeight - vertical);
                maxHeight = double.IsPositiveInfinity(maxHeight) ? maxHeight : Math.Max(0, maxHeight - vertical);
            }
            if (definiteHeight is { } definite) { definiteHeight = Math.Max(minHeight, Math.Min(definite, maxHeight)); }
            var collapseTopChild = !skipsContents && !isRoot && cellWidth is null && padding.Top == 0 && border.Top == 0
                ? EdgeBlockChild(element, first: true) : null;
            var collapseBottomChild = !skipsContents && cellWidth is null && padding.Bottom == 0 && border.Bottom == 0
                && definiteHeight is null && minHeight == 0 ? EdgeBlockChild(element, first: false) : null;
            if (suppressTopMargin) { margin = margin with { Top = 0 }; }
            else if (collapseTopChild is not null)
            {
                margin = margin with { Top = CollapseMargins(margin.Top, TopMarginChain(collapseTopChild, width)) };
            }
            if (suppressBottomMargin) { margin = margin with { Bottom = 0 }; }
            else if (collapseBottomChild is not null)
            {
                margin = margin with { Bottom = CollapseMargins(margin.Bottom, BottomMarginChain(collapseBottomChild, width)) };
            }
            var borderY = top + margin.Top;
            var contentY = borderY + border.Top + padding.Top;
            var childBoxes = new List<LayoutBox>();
            var blockLines = new List<LayoutLine>();
            var flow = new List<LayoutFlowItem>();
            var inline = new List<InlineUnit>();
            LayoutTableBoxGeometry? tableBoxGeometry = null;
            LayoutRect? tableWrapperBounds = null;
            IReadOnlyList<LayoutTableBackground> tableColumnGroupBackgrounds = Array.Empty<LayoutTableBackground>();
            IReadOnlyList<LayoutTableBackground> tableColumnBackgrounds = Array.Empty<LayoutTableBackground>();
            var cursor = contentY;
            double? previousBlockBottomMargin = null;
            if (!skipsContents && element.LocalName == "input")
            {
                var (ascent, descent) = Extents(Shape("", style), style);
                cursor += ascent + descent;
            }
            if (table is not null)
            {
                var arranged = ArrangeTable(table, contentX, contentY, depth,
                    borderX, borderY, width + horizontal, padding, border);
                childBoxes.AddRange(arranged.Children);
                flow.AddRange(arranged.Children.Select(child => new LayoutBlockItem(child)));
                tableColumnGroupBackgrounds = arranged.TableColumnGroupBackgrounds;
                tableColumnBackgrounds = arranged.TableColumnBackgrounds;
                if (arranged.WrapperBounds is { } wrapperBounds)
                {
                    tableBoxGeometry = arranged.TableBoxGeometry;
                    tableWrapperBounds = wrapperBounds;
                    cursor = wrapperBounds.Y + wrapperBounds.Height;
                }
                else { cursor += arranged.Height; }
            }
            foreach (var child in skipsContents || table is not null || element.LocalName is "input" or "textarea" or "select" ? [] : element.ChildNodes)
            {
                cancellation.ThrowIfCancellationRequested();
                if (child is DomElement e && Display(e) == "none") { continue; }
                if (child is DomElement block && IsBlock(block))
                {
                    Flush();
                    var childTopMargin = Edges(Style(block), "margin", width).Top;
                    var childTop = previousBlockBottomMargin is { } previousBottomMargin
                        ? cursor + CollapseMargins(previousBottomMargin, childTopMargin) - previousBottomMargin - childTopMargin
                        : cursor;
                    var childBox = Block(block, contentX, childTop, width, definiteHeight, depth + 1,
                        suppressTopMargin: block == collapseTopChild, suppressBottomMargin: block == collapseBottomChild);
                    childBoxes.Add(childBox);
                    flow.Add(new LayoutBlockItem(childBox));
                    cursor = childBox.BorderBox.Y + childBox.BorderBox.Height + childBox.Margin.Bottom;
                    previousBlockBottomMargin = childBox.Margin.Bottom;
                }
                else { Gather(child, style, inline, depth + 1); }
            }
            Flush();
            LayoutRect? discMarker = null;
            LayoutRect? circleMarker = null;
            LayoutRect? squareMarker = null;
            LayoutTextMarker? textMarker = null;
            if (!skipsContents && Display(element) == "list-item" && style["list-style-type"] is CssKeyword { Value: not "none" } markerType)
            {
                var size = ((CssLength)style["font-size"]).Value;
                var isTextMarker = markerType.Value is "decimal" or "decimal-leading-zero" or "lower-alpha" or "upper-alpha"
                    or "lower-latin" or "upper-latin" or "lower-roman" or "upper-roman";
                var text = isTextMarker ? FormatListMarker(ordinals[element], markerType.Value) : "";
                ChargeCharacters(text.Length);
                var run = Shape(text, style);
                var (ascent, descent) = Extents(run, style);
                var baseline = FirstBaseline(flow) ?? contentY + ascent;
                if (flow.Count == 0) { cursor += ascent + descent; }
                if (markerType.Value is "disc" or "circle" or "square")
                {
                    var bounds = Rect(contentX - 0.8 * size, baseline - 0.5 * size, 0.3 * size, 0.3 * size);
                    if (markerType.Value == "disc") { discMarker = bounds; }
                    else if (markerType.Value == "circle") { circleMarker = bounds; }
                    else { squareMarker = bounds; }
                }
                else if (isTextMarker)
                {
                    textMarker = new(run, Finite(contentX - 0.5 * size - run.Width), baseline);
                }
                else { throw new UnsupportedLayoutException($"Unsupported list marker '{markerType.Value}'."); }
            }
            var autoHeight = cursor - contentY;
            var contentHeight = cellWidth is not null ? Math.Max(definiteHeight ?? 0, autoHeight) : definiteHeight ?? autoHeight;
            contentHeight = Math.Max(minHeight, Math.Min(contentHeight, maxHeight));
            var content = Rect(contentX, contentY, width, contentHeight);
            var paddingBox = Rect(contentX - padding.Left, contentY - padding.Top,
                width + padding.Left + padding.Right, contentHeight + padding.Top + padding.Bottom);
            var borderBox = Rect(borderX, borderY, width + horizontal, contentHeight + vertical);
            if (tableWrapperBounds is { } wrapper)
            {
                content = wrapper;
                paddingBox = wrapper;
                borderBox = wrapper;
            }
            return new(element, content, paddingBox, borderBox, margin, childBoxes.AsReadOnly(), blockLines.AsReadOnly())
            {
                Flow = flow.AsReadOnly(),
                TableBoxGeometry = tableBoxGeometry,
                TableColumnGroupBackgrounds = tableColumnGroupBackgrounds,
                TableColumnBackgrounds = tableColumnBackgrounds,
                DiscMarker = discMarker,
                CircleMarker = circleMarker,
                SquareMarker = squareMarker,
                TextMarker = textMarker
            };

            void Flush()
            {
                if (inline.Count == 0) { return; }
                var formatted = Inline(inline, style, contentX, cursor, width,
                    Dimension(style["text-indent"], width) ?? 0);
                blockLines.AddRange(formatted);
                flow.AddRange(formatted.Select(line => new LayoutLineItem(line)));
                if (formatted.Count > 0)
                {
                    cursor = formatted[^1].Bounds.Y + formatted[^1].Bounds.Height;
                    previousBlockBottomMargin = null;
                }

                inline.Clear();
            }
        }

        private static string FormatListMarker(long ordinal, string markerType)
        {
            var roman = markerType is "lower-roman" or "upper-roman";
            if (markerType is "decimal" or "decimal-leading-zero" || ordinal <= 0 || roman && ordinal > 3999)
            {
                var number = ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return markerType == "decimal-leading-zero" && ordinal is >= 0 and <= 9
                    ? "0" + number + "." : number + ".";
            }

            if (roman)
            {
                // The longest value in the supported Roman range is 15 letters, plus the period.
                Span<char> result = stackalloc char[16];
                var length = 0;
                var lower = markerType == "lower-roman";
                foreach (var (value, symbol) in RomanSymbols)
                {
                    while (ordinal >= value)
                    {
                        foreach (var character in symbol)
                        {
                            result[length++] = lower ? char.ToLowerInvariant(character) : character;
                        }
                        ordinal -= value;
                    }
                }
                result[length++] = '.';
                return new string(result[..length]);
            }

            // An Int64 needs at most 14 bijective base-26 letters plus the period.
            Span<char> buffer = stackalloc char[15];
            var index = buffer.Length;
            buffer[--index] = '.';
            var first = markerType is "lower-alpha" or "lower-latin" ? 'a' : 'A';
            while (ordinal > 0)
            {
                ordinal--;
                buffer[--index] = (char)(first + ordinal % 26);
                ordinal /= 26;
            }
            return new string(buffer[index..]);
        }

        private void PrepareList(DomElement list)
        {
            var items = new List<DomElement>();
            foreach (var child in list.ChildNodes)
            {
                Visit();
                if (child is DomElement { LocalName: "li" } item && Display(item) == "list-item")
                { items.Add(item); }
            }
            var reversed = list.LocalName == "ol" && list.GetAttribute("reversed") is not null;
            var numbering = list.LocalName == "ol" && ParseListInteger(list.GetAttribute("start")) is { } start
                ? start : reversed ? items.Count : 1L;
            foreach (var item in items)
            {
                cancellation.ThrowIfCancellationRequested();
                if (ParseListInteger(item.GetAttribute("value")) is { } value) { numbering = value; }
                ordinals.Add(item, numbering);
                numbering += reversed ? -1 : 1;
            }
        }

        // HTML integer parsing accepts a sign and a leading digit run, not BCL whole-string parsing.
        private long? ParseListInteger(string? raw)
        {
            if (raw is null) { return null; }
            ChargeCharacters(raw.Length);
            var index = 0;
            while (index < raw.Length && raw[index] is ' ' or '\t' or '\n' or '\f' or '\r')
            { cancellation.ThrowIfCancellationRequested(); index++; }
            var negative = index < raw.Length && raw[index] == '-';
            if (index < raw.Length && raw[index] is '+' or '-') { index++; }
            if (index == raw.Length || !char.IsAsciiDigit(raw[index])) { return null; }
            var maximum = negative ? 2147483648L : int.MaxValue;
            var value = 0L;
            while (index < raw.Length && char.IsAsciiDigit(raw[index]))
            {
                cancellation.ThrowIfCancellationRequested();
                value = value * 10 + raw[index++] - '0';
                if (value > maximum) { throw new LayoutLimitException("List numbering attributes exceed the supported signed 32-bit range."); }
            }
            return negative ? -value : value;
        }

        private void ChargeCharacters(int count)
        {
            if (count > options.MaxTextCharacters - characters) { throw new LayoutLimitException("Layout text limit exceeded."); }
            characters += count;
        }

        private double? FirstBaseline(IReadOnlyList<LayoutFlowItem> flow)
        {
            var pending = new Stack<LayoutFlowItem>(flow.Reverse());
            while (pending.TryPop(out var item))
            {
                cancellation.ThrowIfCancellationRequested();
                if (item is LayoutLineItem line) { return line.Line.Baseline; }
                if (item is LayoutBlockItem block)
                {
                    foreach (var child in block.Box.Flow.Reverse()) { pending.Push(child); }
                }
            }
            return null;
        }

        private DomElement? EdgeBlockChild(DomElement parent, bool first)
        {
            var children = first ? parent.ChildNodes : parent.ChildNodes.Reverse();
            foreach (var node in children)
            {
                cancellation.ThrowIfCancellationRequested();
                if (node is DomComment || node is DomText text && IsCollapsibleWhitespace(text.Data)) { continue; }
                if (node is not DomElement element) { return null; }
                if (Display(element) == "none") { continue; }
                if (((CssKeyword)Style(element)["content-visibility"]).Value == "hidden") { return null; }
                return IsBlock(element) ? element : null;
            }
            return null;
        }

        private double TopMarginChain(DomElement element, double containingWidth)
        {
            var margins = new List<double>();
            var current = element;
            var currentWidth = containingWidth;
            for (var depth = 0; ; depth++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (depth >= options.MaxDepth) { throw new LayoutLimitException("Top margin collapse depth limit exceeded."); }
                var style = Style(current);
                margins.Add(Edges(style, "margin", currentWidth).Top);
                if (((CssKeyword)style["content-visibility"]).Value == "hidden") { break; }
                var padding = Edges(style, "padding", currentWidth);
                var border = Edges(style, "border", currentWidth, "-width");
                if (padding.Top != 0 || border.Top != 0 || EdgeBlockChild(current, first: true) is not { } child) { break; }
                currentWidth = ContentWidth(style, currentWidth);
                current = child;
            }
            return CollapseMargins(margins);
        }

        private double BottomMarginChain(DomElement element, double containingWidth)
        {
            var margins = new List<double>();
            var current = element;
            var currentWidth = containingWidth;
            for (var depth = 0; ; depth++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (depth >= options.MaxDepth) { throw new LayoutLimitException("Bottom margin collapse depth limit exceeded."); }
                var style = Style(current);
                margins.Add(Edges(style, "margin", currentWidth).Bottom);
                if (((CssKeyword)style["content-visibility"]).Value == "hidden") { break; }
                if (style["height"] is not CssKeyword { Value: "auto" }
                    || style["min-height"] is not CssLength { Value: 0, Unit: "px" }) { break; }
                var padding = Edges(style, "padding", currentWidth);
                var border = Edges(style, "border", currentWidth, "-width");
                if (padding.Bottom != 0 || border.Bottom != 0 || EdgeBlockChild(current, first: false) is not { } child) { break; }
                currentWidth = ContentWidth(style, currentWidth);
                current = child;
            }
            return CollapseMargins(margins);
        }

        private static bool IsCollapsibleWhitespace(string value) => value.All(character =>
            character is ' ' or '\t' or '\n' or '\r' or '\f');

        private static double CollapseMargins(double first, double second)
            => Math.Max(0, Math.Max(first, second)) + Math.Min(0, Math.Min(first, second));

        private static double CollapseMargins(IReadOnlyList<double> margins)
            => Math.Max(0, margins.Max()) + Math.Min(0, margins.Min());

        private static bool CanSoftWrap(string whitespace) => whitespace switch
        {
            "normal" or "pre-line" or "pre-wrap" or "break-spaces" => true,
            "nowrap" or "pre" => false,
            _ => throw new UnsupportedLayoutException($"white-space:{whitespace} is outside the initial layout subset.")
        };

        private static string ApplyTextTransform(string text, string transform, CancellationToken cancellationToken)
        {
            if (transform == "none") { return text; }
            if (transform is not ("uppercase" or "lowercase"))
            {
                throw new UnsupportedLayoutException($"text-transform:{transform} is outside the initial layout subset.");
            }

            var characters = text.ToCharArray();
            for (var index = 0; index < characters.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var character = characters[index];
                if (character > 0x7f && char.IsLetter(character))
                {
                    throw new UnsupportedLayoutException("Non-ASCII text-transform case mapping is outside the ASCII-only subset.");
                }
                characters[index] = transform == "uppercase" && character is >= 'a' and <= 'z'
                    ? (char)(character - ('a' - 'A'))
                    : transform == "lowercase" && character is >= 'A' and <= 'Z'
                        ? (char)(character + ('a' - 'A'))
                        : character;
            }
            return new string(characters);
        }

        // Other GL/WJ/ZWJ characters are rejected by the existing wrapping-text grammar;
        // U+00A0 is explicitly exempted by the atomic-inline compatibility rule.
        private static bool IsAtomicWrapGlue(char character) => character is >= '\u035c' and <= '\u0362';

        [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit inline-layout element and whitespace vocabulary keeps the finite supported grammar visible at this traversal boundary.")]
        private void Gather(DomNode node, CssComputedStyle inheritedStyle, List<InlineUnit> output, int depth,
            InlineBackgroundOwner? backgroundOwners = null)
        {
            cancellation.ThrowIfCancellationRequested();
            Visit();
            if (depth > options.MaxDepth) { throw new LayoutLimitException("Inline nesting limit exceeded."); }
            if (node is DomText text)
            {
                ChargeCharacters(text.Data.Length);
                var whitespace = ((CssKeyword)inheritedStyle["white-space"]).Value;
                var canWrap = CanSoftWrap(whitespace);
                var word = new StringBuilder();
                var normalizedText = text.Data.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                for (var index = 0; index < normalizedText.Length; index++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var c = normalizedText[index];
                    if (c == '\u00AD')
                    {
                        if (index == 0 || index == normalizedText.Length - 1
                            || !char.IsAsciiLetterOrDigit(normalizedText[index - 1])
                            || !char.IsAsciiLetterOrDigit(normalizedText[index + 1]))
                        {
                            throw new UnsupportedLayoutException("Soft hyphens are supported only between ASCII letters or digits.");
                        }
                        EmitWord();
                        ChargeLineBreakWork(1);
                        output.Add(new(text, inheritedStyle, "", UnitKind.SoftBreak, canWrap)
                        {
                            Backgrounds = backgroundOwners,
                            IsConditionalHyphen = true
                        });
                        continue;
                    }
                    if (c is ' ' or '\n' or '\t' or '\f')
                    {
                        EmitWord();
                        if (c == '\n' && whitespace is "pre" or "pre-line" or "pre-wrap" or "break-spaces")
                        {
                            output.Add(new(text, inheritedStyle, "", UnitKind.Break, false)
                            { Backgrounds = backgroundOwners });
                        }
                        else if (whitespace is "pre" or "pre-wrap" or "break-spaces")
                        {
                            if (c != ' ') { throw new UnsupportedLayoutException("Preserved tabs/form feeds require deferred tab-stop handling."); }
                            output.Add(new(text, inheritedStyle, " ", UnitKind.PreservedSpace,
                                whitespace is "pre-wrap" or "break-spaces")
                            {
                                Backgrounds = backgroundOwners,
                                HangAtLineEnd = whitespace == "pre-wrap",
                                BreakBetweenPreservedSpaces = whitespace == "break-spaces"
                            });
                        }
                        else
                        {
                            output.Add(new(text, inheritedStyle, " ", UnitKind.Space, whitespace != "nowrap")
                            { Backgrounds = backgroundOwners });
                        }
                    }
                    else
                    {
                        if (whitespace == "break-spaces" && char.IsWhiteSpace(c))
                        {
                            throw new UnsupportedLayoutException("Non-ASCII space separators in break-spaces require deferred Unicode line breaking.");
                        }
                        word.Append(c);
                    }
                }
                EmitWord();
                void EmitWord()
                {
                    if (word.Length == 0) { return; }
                    var value = word.ToString();
                    TextFont.ValidateLatin(value, cancellation);
                    value = ApplyTextTransform(value, ((CssKeyword)inheritedStyle["text-transform"]).Value, cancellation);
                    var hasHyphenBreaks = false;
                    var endsWithAtomicGlue = false;
                    if (canWrap)
                    {
                        for (var index = 0; index < value.Length; index++)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var c = value[index];
                            if (IsAtomicWrapGlue(c)) { endsWithAtomicGlue = true; }
                            else if (endsWithAtomicGlue
                                && char.GetUnicodeCategory(c) is not System.Globalization.UnicodeCategory.NonSpacingMark)
                            { endsWithAtomicGlue = false; }
                            if (c == '/')
                            {
                                if (index == 0 || index == value.Length - 1
                                    || !(char.IsAsciiLetter(value[index - 1]) && char.IsAsciiLetter(value[index + 1])
                                        || char.IsAsciiDigit(value[index - 1]) && char.IsAsciiDigit(value[index + 1])))
                                {
                                    throw new UnsupportedLayoutException("Only internal solidus between ASCII letters or ASCII digits is supported in wrapping text.");
                                }
                                continue;
                            }
                            if (c is '\\' or >= '\u2011' and <= '\u2015')
                            {
                                throw new UnsupportedLayoutException("Punctuation line-break opportunities are deferred.");
                            }
                            if (c == '\u2010')
                            {
                                if (index == 0 || index == value.Length - 1
                                    || !char.IsAsciiLetterOrDigit(value[index - 1])
                                    || !char.IsAsciiLetterOrDigit(value[index + 1]))
                                {
                                    throw new UnsupportedLayoutException("Only internal U+2010 hyphens between ASCII letters or digits are supported in wrapping text.");
                                }
                                hasHyphenBreaks |= char.IsAsciiLetter(value[index + 1]);
                                continue;
                            }
                            if (c == '-')
                            {
                                if (index == value.Length - 1
                                    || (index == 0 ? !char.IsAsciiDigit(value[index + 1])
                                        : !char.IsAsciiLetterOrDigit(value[index - 1])
                                            || !char.IsAsciiLetterOrDigit(value[index + 1])))
                                {
                                    throw new UnsupportedLayoutException("Only a leading hyphen before an ASCII digit or an internal hyphen between ASCII letters or digits is supported in wrapping text.");
                                }
                                hasHyphenBreaks |= char.IsAsciiLetter(value[index + 1]);
                                continue;
                            }
                            if (index > 0 && index < value.Length - 1 && !char.IsLetterOrDigit(c)
                                && char.GetUnicodeCategory(c) is not System.Globalization.UnicodeCategory.NonSpacingMark
                                && c is not ('\'' or '\u2019' or '\u00A0')
                                && !(c is '.' or ',' or ':' or ';' or '@' or '_' or '+'
                                    && char.IsAsciiLetterOrDigit(value[index - 1]) && char.IsAsciiLetterOrDigit(value[index + 1])))
                            {
                                throw new UnsupportedLayoutException("Internal punctuation needs deferred Unicode line-break analysis.");
                            }
                        }
                    }
                    output.Add(new(text, inheritedStyle, value, UnitKind.Word, canWrap)
                    {
                        Backgrounds = backgroundOwners,
                        HasHyphenBreaks = hasHyphenBreaks,
                        EndsWithAtomicGlue = endsWithAtomicGlue
                    });
                    word.Clear();
                }
            }
            else if (node is DomElement element)
            {
                if (Display(element) == "none") { return; }
                Check(element, depth);
                if (element.LocalName is "input" or "button" or "textarea" or "select" && Display(element) == "inline-block")
                {
                    var widgetStyle = Style(element);
                    if (backgroundOwners is not null || widgetStyle["background-color"] is not CssColor { Alpha: 0 })
                    {
                        throw new UnsupportedLayoutException("Backgrounds on or around atomic inline widgets require deferred widget paint geometry.");
                    }
                    // The surrounding inline's whitespace governs the atomic boundary, not the widget's contents.
                    var whitespace = ((CssKeyword)inheritedStyle["white-space"]).Value;
                    output.Add(new(null, widgetStyle, "", UnitKind.Widget, CanSoftWrap(whitespace)) { Widget = element });
                    return;
                }
                if (Display(element) != "inline")
                {
                    throw new UnsupportedLayoutException("Inline-block or block descendants inside inline elements are unsupported.");
                }
                var style = Style(element);
                if (style["white-space"] != inheritedStyle["white-space"])
                {
                    throw new UnsupportedLayoutException("Mixed inline whitespace modes require deferred no-break group analysis.");
                }
                foreach (var side in new[] { "top", "right", "bottom", "left" })
                {
                    if (Dimension(style["margin-" + side], 1) is not (null or 0)
                        || Dimension(style["padding-" + side], 1) is not (null or 0)
                        || Dimension(style["border-" + side + "-width"], 1) is not (null or 0))
                    {
                        throw new UnsupportedLayoutException("Decorated inline boxes require deferred inline-fragment box geometry.");
                    }
                }
                if (element.LocalName == "br")
                {
                    if (style["background-color"] is CssColor { Alpha: > 0 })
                    {
                        throw new UnsupportedLayoutException("Backgrounds on line-break elements require deferred break-fragment geometry.");
                    }
                    output.Add(new(null, style, "", UnitKind.Break, false));
                    return;
                }
                if (element.LocalName == "wbr")
                {
                    if (style["background-color"] is CssColor { Alpha: > 0 })
                    {
                        throw new UnsupportedLayoutException("Backgrounds on word-break elements require deferred break-fragment geometry.");
                    }
                    var whitespace = ((CssKeyword)style["white-space"]).Value;
                    output.Add(new(null, style, "", UnitKind.SoftBreak, CanSoftWrap(whitespace)));
                    return;
                }
                var currentBackgrounds = backgroundOwners;
                if (style["background-color"] is CssColor { Alpha: > 0 } background)
                {
                    currentBackgrounds = new(element, background, backgroundOwners);
                }
                output.Add(new(null, style, "", UnitKind.Strut, false) { InlineElement = element });
                foreach (var child in element.ChildNodes) { Gather(child, style, output, depth + 1, currentBackgrounds); }
                output.Add(new(null, style, "", UnitKind.EndStrut, false) { InlineElement = element });
            }
        }

        private List<InlineUnit> CoalesceWbrWords(List<InlineUnit> input)
        {
            var output = new List<InlineUnit>(input.Count);
            for (var index = 0; index < input.Count;)
            {
                cancellation.ThrowIfCancellationRequested();
                var first = input[index];
                if (first.Kind != UnitKind.Word || index + 2 >= input.Count
                    || input[index + 1].Kind != UnitKind.SoftBreak || input[index + 2].Kind != UnitKind.Word)
                {
                    output.Add(first);
                    index++;
                    continue;
                }

                var segments = new List<InlineWordSegment>();
                var breakOffsets = new List<int>();
                var conditionalHyphens = new List<InlineSoftHyphen>();
                var text = new StringBuilder();
                var nextIndex = index;
                while (nextIndex + 2 < input.Count
                    && input[nextIndex].Kind == UnitKind.Word
                    && input[nextIndex + 1].Kind == UnitKind.SoftBreak
                    && input[nextIndex + 2].Kind == UnitKind.Word)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var word = input[nextIndex];
                    var softBreak = input[nextIndex + 1];
                    if (!ReferenceEquals(first.Style, word.Style))
                    {
                        throw new UnsupportedLayoutException("Text-node/style boundaries inside an unbroken word require cross-boundary shaping.");
                    }
                    AppendWord(word);
                    AddBreak(softBreak, text.Length);
                    nextIndex += 2;
                }
                var lastWord = input[nextIndex];
                if (!ReferenceEquals(first.Style, lastWord.Style))
                {
                    throw new UnsupportedLayoutException("Text-node/style boundaries inside an unbroken word require cross-boundary shaping.");
                }
                AddBreak(input[nextIndex - 1], text.Length);
                AppendWord(lastWord);
                nextIndex++;
                void AppendWord(InlineUnit word)
                {
                    if (word.Source is null)
                    {
                        throw new InvalidOperationException("Inline word is missing its source text.");
                    }
                    ChargeLineBreakWork(word.Text.Length);
                    text.Append(word.Text);
                    var segment = new InlineWordSegment(word.Source, word.Text, word.Style, word.Backgrounds);
                    if (segments.Count > 0 && ReferenceEquals(segments[^1].Source, segment.Source)
                        && ReferenceEquals(segments[^1].Style, segment.Style)
                        && ReferenceEquals(segments[^1].Backgrounds, segment.Backgrounds))
                    {
                        segments[^1] = segments[^1] with { Text = segments[^1].Text + segment.Text };
                    }
                    else { segments.Add(segment); }
                }

                void AddBreak(InlineUnit softBreak, int offset)
                {
                    if (!softBreak.Wrap) { return; }
                    breakOffsets.Add(offset);
                    if (softBreak.IsConditionalHyphen)
                    {
                        if (softBreak.Source is null)
                        {
                            throw new InvalidOperationException("Conditional hyphen is missing its source text.");
                        }
                        conditionalHyphens.Add(new(offset,
                            new(softBreak.Source, "\u00AD", softBreak.Style, softBreak.Backgrounds)));
                    }
                }

                output.Add(first with
                {
                    Source = null,
                    Text = text.ToString(),
                    WordSegments = Array.AsReadOnly(segments.ToArray()),
                    SoftBreakOffsets = Array.AsReadOnly(breakOffsets.ToArray()),
                    ConditionalHyphens = Array.AsReadOnly(conditionalHyphens.ToArray()),
                    HasHyphenBreaks = segments.Any(segment =>
                        segment.Text.Contains('-') || segment.Text.Contains('\u2010')),
                    EndsWithAtomicGlue = lastWord.EndsWithAtomicGlue
                });
                index = nextIndex;
            }
            return output;
        }

        private (List<InlineWordSegment> Prefix, List<InlineWordSegment> Suffix) SplitWordSegments(
            IReadOnlyList<InlineWordSegment> segments, int splitAt)
        {
            var prefix = new List<InlineWordSegment>();
            var suffix = new List<InlineWordSegment>();
            var remaining = splitAt;
            foreach (var segment in segments)
            {
                cancellation.ThrowIfCancellationRequested();
                if (remaining == 0)
                {
                    suffix.Add(segment);
                }
                else if (remaining >= segment.Text.Length)
                {
                    prefix.Add(segment);
                    remaining -= segment.Text.Length;
                }
                else
                {
                    prefix.Add(segment with { Text = segment.Text[..remaining] });
                    suffix.Add(segment with { Text = segment.Text[remaining..] });
                    remaining = 0;
                }
            }
            if (remaining != 0 || prefix.Count == 0 || suffix.Count == 0)
            {
                throw new InvalidOperationException("Soft-wrap split does not match the gathered word segments.");
            }
            return (prefix, suffix);
        }

        private IReadOnlyList<ShapedRun> SplitShapedRun(ShapedRun run, IReadOnlyList<InlineWordSegment> segments)
        {
            if (segments.Count == 1) { return [run]; }
            ChargeLineBreakWork(run.Text.Length);
            if (!string.Equals(run.Text, string.Concat(segments.Select(segment => segment.Text)), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Shaped run does not match its gathered word segments.");
            }
            if (run.Glyphs.Count == 0)
            {
                if (run.Width != 0)
                {
                    throw new UnsupportedLayoutException("Word-break source mapping requires shaped glyph clusters.");
                }
                return segments.Select(segment => new ShapedRun(segment.Text, run.FontIdentity, run.FontSize,
                    Array.Empty<ShapedGlyph>(), 0, run.Metrics)).ToArray();
            }

            var starts = new int[segments.Count + 1];
            for (var index = 0; index < segments.Count; index++)
            {
                starts[index + 1] = checked(starts[index] + segments[index].Text.Length);
            }
            var clusterStarts = new List<int>();
            var previousCluster = -1;
            foreach (var glyph in run.Glyphs)
            {
                cancellation.ThrowIfCancellationRequested();
                if (glyph.Cluster < 0 || glyph.Cluster >= run.Text.Length || glyph.Cluster < previousCluster)
                {
                    throw new UnsupportedLayoutException("Word-break source mapping requires ordered in-range LTR glyph clusters.");
                }
                if (glyph.Cluster != previousCluster) { clusterStarts.Add(glyph.Cluster); }
                previousCluster = glyph.Cluster;
            }
            var clusterIndex = 0;
            for (var boundaryIndex = 1; boundaryIndex < starts.Length - 1; boundaryIndex++)
            {
                var boundary = starts[boundaryIndex];
                while (clusterIndex < clusterStarts.Count && clusterStarts[clusterIndex] < boundary) { clusterIndex++; }
                if (clusterIndex > 0 && (clusterIndex == clusterStarts.Count || clusterStarts[clusterIndex] > boundary))
                {
                    throw new UnsupportedLayoutException("A shaped glyph cluster crosses a word-break source boundary.");
                }
            }

            var glyphGroups = Enumerable.Range(0, segments.Count).Select(_ => new List<ShapedGlyph>()).ToArray();
            var segmentIndex = 0;
            foreach (var glyph in run.Glyphs)
            {
                cancellation.ThrowIfCancellationRequested();
                while (segmentIndex < segments.Count - 1 && glyph.Cluster >= starts[segmentIndex + 1]) { segmentIndex++; }
                glyphGroups[segmentIndex].Add(glyph with { Cluster = glyph.Cluster - starts[segmentIndex] });
            }
            return glyphGroups.Select((glyphs, index) => new ShapedRun(segments[index].Text, run.FontIdentity,
                run.FontSize, Array.AsReadOnly(glyphs.ToArray()), glyphs.Sum(glyph => glyph.Advance), run.Metrics)).ToArray();
        }

        private List<LayoutLine> Inline(List<InlineUnit> input, CssComputedStyle blockStyle, double x, double y, double width,
            double firstLineIndent = 0, bool intrinsicSizing = false)
        {
            input = CoalesceWbrWords(input);
            var output = new List<LayoutLine>();
            var pending = new List<Placed>();
            var activeInline = new List<(DomElement Element, CssComputedStyle Style)>();
            var advance = 0.0;
            var hangingWidth = 0.0;
            var hasPreservedSpaceWrapOpportunity = false;
            var hasSoftWrapOpportunity = false;
            var wordBeforeUnmergedSoftBreak = false;
            var hasContent = false;
            var firstLine = true;
            InlineUnit? space = null;
            InlineUnit? previousWord = null;
            var previousWidgetAllowsWrap = false;
            foreach (var unit in input)
            {
                cancellation.ThrowIfCancellationRequested();
                if (unit.Kind == UnitKind.Strut)
                {
                    var element = unit.InlineElement ?? throw new InvalidOperationException("Inline strut is missing its element.");
                    activeInline.Add((element, unit.Style));
                    pending.Add(new(null, Shape("", unit.Style), unit.Style, advance) { InlineElement = element });
                    continue;
                }
                if (unit.Kind == UnitKind.EndStrut)
                {
                    activeInline.RemoveAt(activeInline.Count - 1);
                    continue;
                }
                if (unit.Kind == UnitKind.SoftBreak)
                {
                    hasSoftWrapOpportunity |= unit.Wrap && hasContent;
                    wordBeforeUnmergedSoftBreak |= previousWord is not null;
                    previousWord = null;
                    continue;
                }
                if (unit.Kind == UnitKind.Space)
                {
                    space ??= unit;
                    previousWord = null;
                    wordBeforeUnmergedSoftBreak = false;
                    continue;
                }
                if (unit.Kind == UnitKind.Break)
                {
                    space = null;
                    Emit(true, lastLine: true);
                    previousWord = null;
                    previousWidgetAllowsWrap = false;
                    hasSoftWrapOpportunity = false;
                    wordBeforeUnmergedSoftBreak = false;
                    continue;
                }
                // Struts do not separate inline content, but spaces and forced breaks do.
                // A GL/widget group can require reconsidering an earlier soft-wrap choice.
                if (space is null
                    && (unit.Kind == UnitKind.Widget && unit.Wrap && previousWord?.EndsWithAtomicGlue == true
                        || unit.Kind == UnitKind.Word && previousWidgetAllowsWrap && IsAtomicWrapGlue(unit.Text[0])))
                {
                    throw new UnsupportedLayoutException("Unicode GL adjacent to an inline widget requires deferred line-break backtracking.");
                }
                if (unit.Kind == UnitKind.Widget)
                {
                    var widget = unit.Widget ?? throw new InvalidOperationException("Inline widget is missing its element.");
                    var (widgetWidth, widgetHeight) = WidgetSize(unit.Style, width, widget);
                    var widgetGap = space is not null && hasContent ? ShapeWordSpace(space.Style) : null;
                    if (hasContent && (space?.Wrap == true || hasPreservedSpaceWrapOpportunity || hasSoftWrapOpportunity
                        || unit.Wrap && previousWord?.EndsWithAtomicGlue != true)
                        && advance + (widgetGap?.Width ?? 0) + widgetWidth > AvailableWidth())
                    {
                        Emit(false, softWrap: true);
                        widgetGap = null;
                    }
                    if (widgetGap is not null)
                    {
                        pending.Add(new(space!.Source!, widgetGap, space.Style, advance)
                        { Backgrounds = space.Backgrounds, JustificationSpace = true });
                        advance += widgetGap.Width;
                    }
                    space = null;
                    pending.Add(new(null, Shape("", unit.Style), unit.Style, advance, widget, widgetWidth, widgetHeight));
                    advance += widgetWidth;
                    hangingWidth = 0;
                    hasPreservedSpaceWrapOpportunity = false;
                    hasContent = true;
                    previousWord = null;
                    previousWidgetAllowsWrap = unit.Wrap;
                    hasSoftWrapOpportunity = false;
                    wordBeforeUnmergedSoftBreak = false;
                    continue;
                }
                if (unit.Kind == UnitKind.Word && wordBeforeUnmergedSoftBreak)
                {
                    throw new UnsupportedLayoutException("Text-node/style boundaries inside an unbroken word require cross-boundary shaping.");
                }
                wordBeforeUnmergedSoftBreak = false;
                if (previousWord is not null && unit.Kind == UnitKind.Word)
                {
                    throw new UnsupportedLayoutException("Text-node/style boundaries inside an unbroken word require cross-boundary shaping.");
                }
                if (hasPreservedSpaceWrapOpportunity && unit.Kind == UnitKind.Word
                    && (unit.Text[0] == '\u00a0' || IsAtomicWrapGlue(unit.Text[0])))
                {
                    throw new UnsupportedLayoutException("Preserved spaces adjacent to Unicode glue require deferred line-break backtracking.");
                }
                if (unit.WordSegments is { } wordSegments)
                {
                    PlaceWbrWord(unit, wordSegments, hasSoftWrapOpportunity);
                    hasSoftWrapOpportunity = false;
                    previousWord = unit;
                    previousWidgetAllowsWrap = false;
                    continue;
                }
                if (unit.HasHyphenBreaks)
                {
                    PlaceHyphenatedWord(unit, hasSoftWrapOpportunity);
                    hasSoftWrapOpportunity = false;
                    previousWord = unit;
                    previousWidgetAllowsWrap = false;
                    continue;
                }
                var run = unit.Kind == UnitKind.PreservedSpace
                    ? ShapeWordSpace(unit.Style) : Shape(unit.Text, unit.Style);
                var gap = space is not null && hasContent ? ShapeWordSpace(space.Style) : null;
                var breakable = hasSoftWrapOpportunity || space?.Wrap == true
                    || unit.Kind != UnitKind.PreservedSpace && previousWidgetAllowsWrap && !IsAtomicWrapGlue(unit.Text[0])
                    || hasPreservedSpaceWrapOpportunity
                        && (unit.Kind != UnitKind.PreservedSpace || unit.BreakBetweenPreservedSpaces);
                if (hasContent && breakable && advance + (gap?.Width ?? 0) + run.Width > AvailableWidth())
                {
                    Emit(false, softWrap: true);
                    gap = null;
                }
                if (gap is not null)
                {
                    pending.Add(new(space!.Source!, gap, space.Style, advance)
                    { Backgrounds = space.Backgrounds, JustificationSpace = true });
                    advance += gap.Width;
                }
                space = null;
                hasSoftWrapOpportunity = false;
                pending.Add(new(unit.Source!, run, unit.Style, advance) { Backgrounds = unit.Backgrounds });
                advance += run.Width;
                if (unit.Kind == UnitKind.PreservedSpace && unit.Wrap)
                {
                    if (unit.HangAtLineEnd) { hangingWidth = Finite(hangingWidth + run.Width); }
                    hasPreservedSpaceWrapOpportunity = true;
                }
                else
                {
                    hangingWidth = 0;
                    hasPreservedSpaceWrapOpportunity = false;
                }
                hasContent = true;
                previousWord = unit.Kind == UnitKind.Word ? unit : null;
                previousWidgetAllowsWrap = false;
            }
            if (hasContent) { Emit(false, lastLine: true); }
            return output;

            double CurrentIndent() => firstLine ? firstLineIndent : 0;
            double AvailableWidth() => Finite(width - CurrentIndent());

            void PlaceWbrWord(InlineUnit unit, IReadOnlyList<InlineWordSegment> segments, bool softBreakBefore)
            {
                var remaining = unit.Text;
                var remainingSegments = segments;
                var breakOffsets = unit.SoftBreakOffsets!.ToList();
                var conditionalHyphens = unit.ConditionalHyphens!.ToList();
                var gap = space is not null && hasContent ? ShapeWordSpace(space.Style) : null;
                while (true)
                {
                    ChargeLineBreakWork(remaining.Length);
                    var whole = Shape(remaining, unit.Style);
                    var available = AvailableWidth() - advance - (gap?.Width ?? 0);
                    if (whole.Width <= available)
                    {
                        Place(whole, remainingSegments);
                        return;
                    }

                    ChargeLineBreakWork(remaining.Length);
                    var candidates = new SortedSet<int>(breakOffsets.Where(offset => offset > 0 && offset < remaining.Length));
                    if (unit.Wrap)
                    {
                        for (var index = 1; index < remaining.Length - 1; index++)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if ((remaining[index] is '-' or '\u2010') && char.IsAsciiLetter(remaining[index + 1])
                                && char.IsAsciiLetterOrDigit(remaining[index - 1]))
                            {
                                candidates.Add(index + 1);
                            }
                        }
                    }

                    ShapedRun? best = null;
                    var bestEnd = 0;
                    InlineSoftHyphen? bestConditionalHyphen = null;
                    foreach (var end in candidates)
                    {
                        var candidate = ShapeCandidate(end, out var conditionalHyphen);
                        if (candidate.Width <= available)
                        {
                            best = candidate;
                            bestEnd = end;
                            bestConditionalHyphen = conditionalHyphen;
                        }
                    }
                    if (best is null && hasContent && (softBreakBefore || space?.Wrap == true
                        || hasPreservedSpaceWrapOpportunity
                        || previousWidgetAllowsWrap && !IsAtomicWrapGlue(remaining[0])))
                    {
                        Emit(false, softWrap: true);
                        space = null;
                        gap = null;
                        previousWidgetAllowsWrap = false;
                        softBreakBefore = false;
                        continue;
                    }
                    if (best is null && candidates.Count > 0)
                    {
                        bestEnd = candidates.Min;
                        best = ShapeCandidate(bestEnd, out bestConditionalHyphen);
                    }
                    if (best is null)
                    {
                        Place(whole, remainingSegments);
                        return;
                    }

                    var (prefixSegments, suffixSegments) = SplitWordSegments(remainingSegments, bestEnd);
                    if (bestConditionalHyphen is not null)
                    {
                        prefixSegments.Add(bestConditionalHyphen.HyphenSegment);
                    }
                    Place(best, prefixSegments);
                    Emit(false, softWrap: true);
                    ChargeLineBreakWork(remaining.Length - bestEnd);
                    remaining = remaining[bestEnd..];
                    remainingSegments = suffixSegments;
                    breakOffsets = breakOffsets.Where(offset => offset > bestEnd)
                        .Select(offset => offset - bestEnd).ToList();
                    conditionalHyphens = conditionalHyphens.Where(item => item.Offset > bestEnd)
                        .Select(item => item with { Offset = item.Offset - bestEnd }).ToList();
                    gap = null;
                    softBreakBefore = false;
                    previousWidgetAllowsWrap = false;
                }

                void Place(ShapedRun run, IReadOnlyList<InlineWordSegment> sourceSegments)
                {
                    if (gap is not null)
                    {
                        pending.Add(new(space!.Source!, gap, space.Style, advance)
                        { Backgrounds = space.Backgrounds, JustificationSpace = true });
                        advance += gap.Width;
                    }
                    space = null;
                    var sourceRuns = SplitShapedRun(run, sourceSegments);
                    for (var index = 0; index < sourceSegments.Count; index++)
                    {
                        var sourceSegment = sourceSegments[index];
                        var sourceRun = sourceRuns[index];
                        pending.Add(new(sourceSegment.Source, sourceRun, sourceSegment.Style, advance)
                        { Backgrounds = sourceSegment.Backgrounds });
                        advance += sourceRun.Width;
                    }
                    hangingWidth = 0;
                    hasPreservedSpaceWrapOpportunity = false;
                    hasContent = true;
                }

                ShapedRun ShapeCandidate(int end, out InlineSoftHyphen? conditionalHyphen)
                {
                    conditionalHyphen = conditionalHyphens.FirstOrDefault(item => item.Offset == end);
                    var candidateText = conditionalHyphen is null
                        ? remaining[..end] : string.Concat(remaining[..end], "\u00AD");
                    ChargeLineBreakWork(candidateText.Length);
                    return Shape(candidateText, unit.Style);
                }
            }

            void PlaceHyphenatedWord(InlineUnit unit, bool softBreakBefore)
            {
                var remaining = unit.Text;
                var gap = space is not null && hasContent ? ShapeWordSpace(space.Style) : null;
                while (true)
                {
                    ChargeLineBreakWork(remaining.Length);
                    var whole = Shape(remaining, unit.Style);
                    var available = AvailableWidth() - advance - (gap?.Width ?? 0);
                    if (whole.Width <= available)
                    {
                        Place(whole);
                        return;
                    }

                    ChargeLineBreakWork(remaining.Length);
                    ShapedRun? first = null;
                    ShapedRun? best = null;
                    var firstEnd = 0;
                    var bestEnd = 0;
                    for (var index = 0; index < remaining.Length; index++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if ((remaining[index] != '-' && remaining[index] != '\u2010') || index == remaining.Length - 1
                            || !char.IsAsciiLetter(remaining[index + 1])) { continue; }
                        var end = index + 1;
                        ChargeLineBreakWork(end);
                        var candidate = Shape(remaining[..end], unit.Style);
                        if (first is null) { first = candidate; firstEnd = end; }
                        if (candidate.Width <= available) { best = candidate; bestEnd = end; }
                    }
                    if (best is null && hasContent && (softBreakBefore || space?.Wrap == true || hasPreservedSpaceWrapOpportunity
                        || previousWidgetAllowsWrap && !IsAtomicWrapGlue(unit.Text[0])))
                    {
                        Emit(false, softWrap: true);
                        space = null;
                        gap = null;
                        previousWidgetAllowsWrap = false;
                        softBreakBefore = false;
                        continue;
                    }
                    if (best is null)
                    {
                        best = first;
                        bestEnd = firstEnd;
                    }
                    if (best is null)
                    {
                        Place(whole);
                        return;
                    }
                    Place(best);
                    Emit(false, softWrap: true);
                    ChargeLineBreakWork(remaining.Length - bestEnd);
                    remaining = remaining[bestEnd..];
                    gap = null;
                    previousWidgetAllowsWrap = false;
                }

                void Place(ShapedRun run)
                {
                    if (gap is not null)
                    {
                        pending.Add(new(space!.Source!, gap, space.Style, advance)
                        { Backgrounds = space.Backgrounds, JustificationSpace = true });
                        advance += gap.Width;
                    }
                    space = null;
                    pending.Add(new(unit.Source!, run, unit.Style, advance) { Backgrounds = unit.Backgrounds });
                    advance += run.Width;
                    hangingWidth = 0;
                    hasPreservedSpaceWrapOpportunity = false;
                    hasContent = true;
                }
            }

            void Emit(bool force, bool softWrap = false, bool lastLine = false)
            {
                if (!force && !hasContent) { return; }
                if (++lines > options.MaxLines) { throw new LayoutLimitException("Layout line limit exceeded."); }
                var lineAdvance = Finite(Math.Max(0, advance - hangingWidth));
                var strut = Shape("", blockStyle);
                var (ascent, descent) = Extents(strut, blockStyle);
                var inlineStruts = new Dictionary<DomElement, (double Ascent, double Descent)>(ReferenceEqualityComparer.Instance);
                foreach (var placed in pending)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (placed.Widget is not null)
                    {
                        ascent = Math.Max(ascent, placed.Height);
                        continue;
                    }
                    var extents = Extents(placed.Run, placed.Style);
                    if (placed.InlineElement is { } inlineElement && !inlineStruts.TryAdd(inlineElement, extents))
                    {
                        throw new InvalidOperationException("An inline element has duplicate line struts.");
                    }
                    ascent = Math.Max(ascent, extents.Ascent);
                    descent = Math.Max(descent, extents.Descent);
                }
                var lineIndent = CurrentIndent();
                var lineWidth = Finite(width - lineIndent);
                var align = ((CssKeyword)blockStyle["text-align"]).Value;
                var lastAlign = ((CssKeyword)blockStyle["text-align-last"]).Value;
                var justifyLastLine = lastLine && lastAlign == "justify";
                if (lastLine)
                {
                    if (lastAlign != "auto") { align = lastAlign; }
                    else if (align == "justify") { align = "start"; }
                }
                if (align == "justify" && (softWrap || justifyLastLine) && lineWidth > lineAdvance)
                {
                    var justified = !intrinsicSizing && Justify(lineWidth, lineAdvance);
                    if (justifyLastLine && !justified) { align = "center"; }
                }
                else if (justifyLastLine) { align = "center"; }
                var offset = Finite(lineIndent + (align is "right" or "end" ? lineWidth - lineAdvance
                    : align == "center" ? (lineWidth - lineAdvance) / 2 : 0));
                var baseline = y + ascent;
                var fragments = pending.Where(p => p.Source is not null).Select(p => new LayoutTextFragment(p.Source!, p.Run,
                    Finite(x + offset + p.Advance), baseline, p.Style)).ToList().AsReadOnly();
                var inlineBackgrounds = InlineBackgroundFragments(inlineStruts, x, offset, baseline);
                var widgets = pending.Where(placed => placed.Widget is not null).Select(placed =>
                    new LayoutInlineWidget(placed.Widget!, Rect(x + offset + placed.Advance, y + ascent - placed.Height,
                        placed.Width, placed.Height))).ToArray();
                output.Add(new LayoutLine(Rect(x, y, width, ascent + descent), Finite(baseline), fragments)
                {
                    Widgets = Array.AsReadOnly(widgets),
                    InlineBackgrounds = Array.AsReadOnly(inlineBackgrounds),
                    IntrinsicWidth = Finite(Math.Max(0, lineAdvance + lineIndent))
                });
                y += ascent + descent;
                pending.Clear();
                advance = 0;
                hangingWidth = 0;
                hasPreservedSpaceWrapOpportunity = false;
                hasContent = false;
                firstLine = false;
                foreach (var (element, style) in activeInline)
                {
                    pending.Add(new(null, Shape("", style), style, 0) { InlineElement = element });
                }
            }

            LayoutInlineBackground[] InlineBackgroundFragments(
                Dictionary<DomElement, (double Ascent, double Descent)> inlineStruts,
                double lineX, double lineOffset, double lineBaseline)
            {
                var boundsByOwner = new Dictionary<InlineBackgroundOwner, LayoutRect>(ReferenceEqualityComparer.Instance);
                var orderedOwners = new List<InlineBackgroundOwner>();
                var ownerChain = new List<InlineBackgroundOwner>();
                foreach (var placed in pending)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (placed.Source is null || placed.Backgrounds is null) { continue; }
                    if (placed.Run.Width <= 0)
                    {
                        if (placed.Run.Glyphs.Count != 0)
                        {
                            throw new UnsupportedLayoutException("Inline backgrounds on zero-advance text require deferred ink bounds.");
                        }
                        continue;
                    }
                    ownerChain.Clear();
                    for (var owner = placed.Backgrounds; owner is not null; owner = owner.Parent)
                    {
                        ChargeInlineBackgroundOperation();
                        ownerChain.Add(owner);
                    }
                    for (var index = ownerChain.Count - 1; index >= 0; index--)
                    {
                        var owner = ownerChain[index];
                        if (!inlineStruts.TryGetValue(owner.Element, out var extents))
                        {
                            throw new InvalidOperationException("Inline background is missing its line strut.");
                        }
                        var height = extents.Ascent + extents.Descent;
                        if (height <= 0)
                        {
                            throw new UnsupportedLayoutException("Inline backgrounds require positive inline line-box height.");
                        }
                        var bounds = Rect(lineX + lineOffset + placed.Advance,
                            lineBaseline - extents.Ascent, placed.Run.Width, height);
                        if (boundsByOwner.TryGetValue(owner, out var previous))
                        {
                            if (previous.Y != bounds.Y || previous.Height != bounds.Height)
                            {
                                throw new InvalidOperationException("Inline background fragments disagree on line geometry.");
                            }
                            var left = Math.Min(previous.X, bounds.X);
                            var right = Math.Max(previous.X + previous.Width, bounds.X + bounds.Width);
                            boundsByOwner[owner] = Rect(left, bounds.Y, right - left, bounds.Height);
                        }
                        else
                        {
                            boundsByOwner.Add(owner, bounds);
                            orderedOwners.Add(owner);
                        }
                    }
                }
                var result = new LayoutInlineBackground[orderedOwners.Count];
                for (var index = 0; index < orderedOwners.Count; index++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var owner = orderedOwners[index];
                    result[index] = new(boundsByOwner[owner], owner.Color);
                }
                return result;
            }

            bool Justify(double lineWidth, double lineAdvance)
            {
                ChargeLineBreakWork(pending.Count);
                var opportunities = 0;
                foreach (var placed in pending)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (placed.Run.Text.Contains('\u00a0'))
                    {
                        throw new UnsupportedLayoutException("Justification of no-break spaces is unsupported.");
                    }
                    if (placed.JustificationSpace) { opportunities++; }
                }
                if (opportunities == 0) { return false; }
                var slack = lineWidth - lineAdvance;
                var shift = 0.0;
                var seen = 0;
                for (var index = 0; index < pending.Count; index++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var placed = pending[index] with { Advance = Finite(pending[index].Advance + shift) };
                    if (placed.JustificationSpace)
                    {
                        if (placed.Run.Glyphs.Count == 0)
                        { throw new UnsupportedLayoutException("Justified spaces require a shaped glyph."); }
                        var nextShift = slack * (++seen / (double)opportunities);
                        var addition = nextShift - shift;
                        var glyphs = placed.Run.Glyphs.ToArray();
                        glyphs[^1] = glyphs[^1] with { Advance = Finite(glyphs[^1].Advance + addition) };
                        placed = placed with
                        {
                            Run = placed.Run with
                            {
                                Glyphs = Array.AsReadOnly(glyphs),
                                Width = Finite(placed.Run.Width + addition)
                            }
                        };
                        shift = nextShift;
                    }
                    pending[index] = placed;
                }
                return true;
            }
        }

        private static int TextareaDimension(DomElement element, string attribute, int fallback, int maximum)
        {
            if (element.GetAttribute(attribute) is not { } raw) { return fallback; }
            var value = raw.TrimStart(' ', '\t', '\n', '\f', '\r');
            var digits = value.TakeWhile(char.IsAsciiDigit).Count();
            if (digits == 0 || !int.TryParse(value.AsSpan(0, digits), out var parsed) || parsed == 0) { return fallback; }
            if (parsed > maximum) { throw new LayoutLimitException($"<textarea> {attribute} exceeds the supported limit ({maximum})."); }
            return parsed;
        }

        /// <summary>
        /// Rows drawn by the bounded select subset: the leading non-negative integer of <c>size</c>
        /// (https://html.spec.whatwg.org/multipage/common-microsyntaxes.html#rules-for-parsing-non-negative-integers,
        /// local spec ID <c>html</c>) when it is 1..12, otherwise one compact row. Multiple selects use the same
        /// explicit-size rule; an absent size stays compact rather than using the HTML default of four rows.
        /// </summary>
        private static int SelectRows(DomElement element)
        {
            if (element.GetAttribute("size") is not { } raw) { return 1; }
            var value = raw.TrimStart(' ', '\t', '\n', '\f', '\r');
            var rows = 0;
            var digits = 0;
            foreach (var character in value)
            {
                if (!char.IsAsciiDigit(character)) { break; }
                rows = rows * 10 + character - '0';
                digits++;
                if (rows > 12) { return 1; }
            }
            return digits > 0 && rows >= 1 ? rows : 1;
        }

        private static (double Width, double Height) WidgetSize(CssComputedStyle style, double containingWidth, DomElement element)
        {
            var margin = Edges(style, "margin", containingWidth);
            if (margin != default)
            { throw new UnsupportedLayoutException("Margins on inline form controls require deferred inline-block margin layout."); }
            var padding = Edges(style, "padding", containingWidth);
            var border = Edges(style, "border", containingWidth, "-width");
            var horizontal = padding.Left + padding.Right + border.Left + border.Right;
            var vertical = padding.Top + padding.Bottom + border.Top + border.Bottom;
            var sizing = ((CssKeyword)style["box-sizing"]).Value;
            var minWidth = Dimension(style["min-width"], containingWidth) ?? 0;
            var maxWidth = Dimension(style["max-width"], containingWidth) ?? double.PositiveInfinity;
            var minHeight = Dimension(style["min-height"], null) ?? 0;
            var maxHeight = Dimension(style["max-height"], null) ?? double.PositiveInfinity;
            var width = Dimension(style["width"], containingWidth) ?? (element.LocalName == "textarea"
                ? TextareaDimension(element, "cols", 20, 128) * 8 : 160);
            var defaultHeight = 20;
            if (element.LocalName == "textarea") { defaultHeight = TextareaDimension(element, "rows", 2, 64) * 20; }
            else if (element.LocalName == "select") { defaultHeight = SelectRows(element) * 20; }
            var height = Dimension(style["height"], null) ?? defaultHeight;
            if (sizing == "border-box")
            {
                minWidth = Math.Max(0, minWidth - horizontal);
                maxWidth = double.IsPositiveInfinity(maxWidth) ? maxWidth : Math.Max(0, maxWidth - horizontal);
                minHeight = Math.Max(0, minHeight - vertical);
                maxHeight = double.IsPositiveInfinity(maxHeight) ? maxHeight : Math.Max(0, maxHeight - vertical);
                width = Math.Max(0, width - horizontal);
                height = Math.Max(0, height - vertical);
            }
            width = Math.Max(minWidth, Math.Min(width, maxWidth));
            height = Math.Max(minHeight, Math.Min(height, maxHeight));
            return (Finite(width + horizontal), Finite(height + vertical));
        }

        private ShapedRun Shape(string text, CssComputedStyle style)
        {
            if (++calls > options.MaxShapingCalls) { throw new LayoutLimitException("Layout shaping-call limit exceeded."); }
            var request = new TextFontRequest(((CssFontFamilies)style["font-family"]).Names,
                ((CssLength)style["font-size"]).Value, ((CssNumber)style["font-weight"]).Value,
                ((CssKeyword)style["font-style"]).Value);
            var run = shaper.Shape(text, request, cancellation);
            glyphs = checked(glyphs + run.Glyphs.Count);
            if (glyphs > options.MaxShapedGlyphs) { throw new LayoutLimitException("Layout shaped glyph limit exceeded."); }
            if (!double.IsFinite(run.Width) || run.Width < 0 || !double.IsFinite(run.Metrics.Ascent)
                || !double.IsFinite(run.Metrics.Descent) || !double.IsFinite(run.Metrics.LineGap)
                || run.Metrics.Ascent < 0 || run.Metrics.Descent < 0)
            {
                throw new InvalidOperationException("Text shaper returned invalid horizontal metrics.");
            }
            return run;
        }

        private ShapedRun ShapeWordSpace(CssComputedStyle style)
        {
            var run = Shape(" ", style);
            if (style["word-spacing"] is CssLength { Unit: "px", Value: > 0 } spacing)
            {
                return run with { Width = Finite(run.Width + spacing.Value) };
            }
            return run;
        }

        private void ChargeLineBreakWork(int count)
        {
            cancellation.ThrowIfCancellationRequested();
            if (count > options.MaxLineBreakOperations - lineBreakOperations)
            { throw new LayoutLimitException("Layout line-break processing limit exceeded."); }
            lineBreakOperations += count;
        }

        private void ChargeTableColumnWork(int count)
        {
            cancellation.ThrowIfCancellationRequested();
            if (count > options.MaxTableColumnOperations - tableColumnOperations)
            { throw new LayoutLimitException("Table column processing limit exceeded."); }
            tableColumnOperations += count;
        }

        private void ChargeTableRowSpanOperation()
        {
            cancellation.ThrowIfCancellationRequested();
            if (tableRowSpanOperations >= options.MaxTableRowSpanOperations)
            { throw new LayoutLimitException("Table row-span processing limit exceeded."); }
            tableRowSpanOperations++;
        }

        private void ChargeInlineBackgroundOperation()
        {
            cancellation.ThrowIfCancellationRequested();
            if (inlineBackgroundOperations >= options.MaxInlineBackgroundOperations)
            { throw new LayoutLimitException("Inline background fragment processing limit exceeded."); }
            inlineBackgroundOperations++;
        }

        private void Visit()
        {
            cancellation.ThrowIfCancellationRequested();
            if (++nodes > options.MaxNodes) { throw new LayoutLimitException("Layout visited node limit exceeded."); }
        }

        private static (double Ascent, double Descent) Extents(ShapedRun run, CssComputedStyle style)
        {
            var height = style["line-height"] switch
            {
                CssNumber number => number.Value * run.FontSize,
                CssLength length => length.Value,
                _ => run.Metrics.Ascent + run.Metrics.Descent + run.Metrics.LineGap
            };
            var halfLeading = (height - run.Metrics.Ascent - run.Metrics.Descent) / 2;
            return (Finite(run.Metrics.Ascent + halfLeading), Finite(run.Metrics.Descent + halfLeading));
        }
        private static LayoutEdges Edges(CssComputedStyle style, string prefix, double width, string suffix = "")
            => new(Dimension(style[prefix + "-top" + suffix], width) ?? 0,
                Dimension(style[prefix + "-right" + suffix], width) ?? 0,
                Dimension(style[prefix + "-bottom" + suffix], width) ?? 0,
                Dimension(style[prefix + "-left" + suffix], width) ?? 0);
        private static double ContentWidth(CssComputedStyle style, double containingWidth)
        {
            var padding = Edges(style, "padding", containingWidth);
            var border = Edges(style, "border", containingWidth, "-width");
            var margin = Edges(style, "margin", containingWidth);
            var horizontal = padding.Left + padding.Right + border.Left + border.Right;
            var sizing = ((CssKeyword)style["box-sizing"]).Value;
            var width = Dimension(style["width"], containingWidth) is { } specified
                ? Math.Max(0, specified - (sizing == "border-box" ? horizontal : 0))
                : Math.Max(0, containingWidth - horizontal - margin.Left - margin.Right);
            var minWidth = Dimension(style["min-width"], containingWidth) ?? 0;
            var maxWidth = Dimension(style["max-width"], containingWidth) ?? double.PositiveInfinity;
            if (sizing == "border-box")
            {
                minWidth = Math.Max(0, minWidth - horizontal);
                maxWidth = double.IsPositiveInfinity(maxWidth) ? maxWidth : Math.Max(0, maxWidth - horizontal);
            }
            return Math.Max(minWidth, Math.Min(width, maxWidth));
        }

        private static double? Dimension(CssValue value, double? reference) => value switch
        {
            CssLength { Unit: "px" } length => Finite(length.Value),
            CssLength { Unit: "%" } length => reference is { } size ? Finite(length.Value / 100 * size) : null,
            CssKeyword => null,
            _ => throw new UnsupportedLayoutException("Layout expected a computed px/percentage/keyword dimension.")
        };
        private static double Finite(double value) => double.IsFinite(value) ? value
            : throw new LayoutLimitException("Layout geometry exceeds finite numeric range.");
        private static LayoutRect Rect(double x, double y, double width, double height)
            => new(Finite(x), Finite(y), Finite(width), Finite(height));
        private enum UnitKind { Word, Space, PreservedSpace, Break, SoftBreak, Strut, EndStrut, Widget }
        private sealed record InlineBackgroundOwner(DomElement Element, CssColor Color, InlineBackgroundOwner? Parent);
        private sealed record InlineWordSegment(DomText Source, string Text, CssComputedStyle Style,
            InlineBackgroundOwner? Backgrounds);
        private sealed record InlineSoftHyphen(int Offset, InlineWordSegment HyphenSegment);
        private sealed record InlineUnit(DomText? Source, CssComputedStyle Style, string Text, UnitKind Kind, bool Wrap)
        {
            public DomElement? Widget { get; init; }
            public DomElement? InlineElement { get; init; }
            public InlineBackgroundOwner? Backgrounds { get; init; }
            public IReadOnlyList<InlineWordSegment>? WordSegments { get; init; }
            public IReadOnlyList<int>? SoftBreakOffsets { get; init; }
            public IReadOnlyList<InlineSoftHyphen>? ConditionalHyphens { get; init; }
            public bool IsConditionalHyphen { get; init; }
            public bool HasHyphenBreaks { get; init; }
            public bool EndsWithAtomicGlue { get; init; }
            public bool HangAtLineEnd { get; init; }
            public bool BreakBetweenPreservedSpaces { get; init; }
        }
        private sealed record Placed(DomText? Source, ShapedRun Run, CssComputedStyle Style, double Advance,
            DomElement? Widget = null, double Width = 0, double Height = 0)
        {
            public DomElement? InlineElement { get; init; }
            public InlineBackgroundOwner? Backgrounds { get; init; }
            public bool JustificationSpace { get; init; }
        }
    }
}
