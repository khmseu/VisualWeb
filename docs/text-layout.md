# Phase-7 text shaping and static layout

The user approved HarfBuzzSharp with Linux/Windows native assets, a licensed
bundled test font and a finite horizontal LTR block/inline layout subset.
Advanced bidi, full Unicode line breaking, floats, general inline-block and
replaced-element layout remain deferred.

[Engine.Text](../src/Engine/Engine.Text/) references Platform.Abstractions,
not Linux/Windows/SDL backends. [Engine.Layout](../src/Engine/Engine.Layout/)
references DOM, CSS and Text. No rasterizer, window/display initialization,
browser chrome, scripting or loading dependency is added.

## Font setup and shaping

```csharp
using var font = new TextFont(pathToTrustedRegularFont);
var fonts = new FontSet();
fonts.Register("Example", font);
fonts.Register("serif", font); // Explicit generic-family mapping.
var run = fonts.Shape(
    "office",
    new TextFontRequest(["Example", "serif"], 16),
    cancellationToken);
```

TextFont owns its HarfBuzz blob/face and must be used/disposed on its creating
renderer thread. FontSet borrows registered fonts; owners dispose fonts after
all shaping users are finished. ShapedRun is a managed snapshot containing
glyph IDs, normalized screen-coordinate offsets, advances, UTF-16 clusters,
font identity/size and horizontal metrics. Native handles never escape.
Identity hashes exact loaded bytes plus face index; CopyFontData transfers an
independent bounded byte copy for explicit [painting registration](painting.md).
Positive y points down; glyph offsets are relative to the baseline. Clusters
index the run's text, not document byte offsets or original whitespace.

HarfBuzzSharp and its Linux/Win32 native assets are pinned together at
**14.2.1.301**. Linux x64 native execution is tested. Packages contain Linux and
Windows x64/arm64 assets, but asset presence is not native execution
certification on those targets. Missing native libraries are surfaced; no
fallback produces success-shaped approximate metrics.

Font bytes are bounded before loading. Native blobs use HarfBuzz
**MemoryMode.Duplicate** while the input is pinned, so the native lifetime
does not depend on managed arrays. The binding's FromStream helper uses
ReadOnly with a temporary managed pin; this implementation deliberately avoids
it. A compacting-GC regression verifies retained fonts remain usable.

FontSet.LoadFromCatalog validates a requested path against the supplied portable
IFontCatalog enumeration, then returns a caller-owned TextFont. This is not a
sandbox or font metadata discovery mechanism. Callers register actual
family/weight/style descriptors and explicit generic aliases. Selection
requires an exact configured weight/style in the requested family list; no
nearest-weight matching, synthetic bold/italic, system fallback, variation-axis
selection or font download is implied. The bundled font is for tests only.

The browser's shared page renderer can now explicitly register optional real
700 normal, 400 italic and 700 italic faces through trusted startup paths.
See [shell configuration](browser-shell.md#run-it). This uses the existing
exact matching and exact-byte paint registration, not a change to FontSet's
selection policy; missing faces, 900/other weights and oblique still fail.

This stage shapes Latin/common text, combining marks and a finite punctuation
subset with HarfBuzz's Latin script, English language and LTR direction.
Ligatures, kerning and combining clusters are real native shaping.
Unsupported scripts, bidi controls, ZWJ/variation handling, controls, lone
surrogates and missing glyphs throw UnsupportedTextException. Text shaping
accepts U+00AD only as the final character of a conditional-break candidate;
static layout passes it only when that break is selected.

## Layout entry point

```csharp
var styles = CssStyleEngine.Compute(
    document,
    [new CssStyleSource("""
        * { margin-top: 0; margin-bottom: 0 }
        p { font-family: Example; font-weight: 400; font-style: normal }
        """)],
    cancellationToken: cancellationToken);
var layout = StaticLayout.Layout(
    document, styles, fonts, 800, 600,
    cancellationToken: cancellationToken);
```

Read the [CSS guide](css.md) before supplying styles. Layout requires **zero CSS
diagnostics**, complete current-DOM style coverage, a finite positive viewport
and explicitly configured fonts for all participating styles. Unsupported CSS
declarations must not silently become approximate layout. Recompute styles and
layout after mutation; snapshots are not live and are not thread-safe DOM views.

The root must be block or none. Empty documents / display:none roots produce no
root box. Hidden subtrees produce no geometry and do not require text shaping.
LayoutResult returns nested block boxes with content/padding/border rectangles,
used physical margins, line rectangles/baselines and shaped text fragments
referencing renderer-local DOM text nodes and computed styles.
LayoutBox.Flow records block children and anonymous line groups in original
flow order for painting, alongside the separate Children and Lines collections.
Coordinates are absolute CSS pixels. These are geometry inputs for later paint,
not pixels, hit-testing, accessibility, IPC identities or an OS sandbox.

The normal UA `hidden` rule uses existing `display:none` suppression, including
for roots, lists, tables and controls. An author/user override may
make the element visible; descendants cannot escape an ancestor whose computed
display is none. Computed styles are still needed for the entire DOM. The exact
ASCII-case-insensitive `hidden=until-found` keyword uses the HTML UA rule's
`content-visibility:hidden` state. The bounded layout subset supports that
state only on `display:block`: the element's own padding/border box remains,
its descendants are skipped, and auto content height is zero. `content-visibility:auto`
and other display/layout combinations fail explicitly, including in atomic
button/select content; they are not approximated. Same-document fragment
navigation can reveal the target's connected hidden-until-found ancestors and
then rerender the retained document. Already `display:none` subtrees are
skipped before this check; a rendered `<embed hidden>` retains the separate
specialized layout failure. Non-ASCII lookalikes and whitespace-padded values
are not the `until-found` keyword. Find-in-page and scroll-to-text are outside
this increment.

Inline buttons and selects are atomic, so validation also scans their DOM
descendants with the existing node, depth and cancellation limits, independent
of viewport clipping. Browser button labels filter descendants whose computed
display is none and honor overrides. A rendered select with a `display:none`
descendant fails explicitly: the existing option model cannot hide popup rows
without changing default/selected values or form submission. A select already
suppressed by an ancestor or its own display remains available for successful
form submission, including selected hidden options.

## Supported geometry

### Default unordered lists

Visible block `ul`, `menu` and legacy `dir` containers and their direct `li` children support
outside markers. UA styles give lists 40px left padding and items
`display:list-item`; unordered lists default to discs at the outermost level,
circles with one list ancestor, and squares with two or more list ancestors.
`ol`, `ul`, `dir` and `menu` count as ancestors, but `dir` list layout
itself is presentation-only and does not create DOM list ownership or ordered
list behavior. A `menu` uses the same bounded unordered-list
rendering as `ul`; this does not add toolbar interaction or menu-specific APIs.
Definition-list descriptions (`dd`) receive the HTML 40px start indent, mapped
to the physical left margin in this horizontal LTR subset.
HTML UA vertical margins are 1em on outer lists and zero on lists nested within
`dir`, `dl`, `menu`, `ol` or `ul`; author styles may override those defaults.
Authors may instead select `list-style-type:circle` or `list-style-type:square`,
or the corresponding `list-style` shorthand, on supported unordered or ordered
items; inherited hollow circles and solid squares use the same outside bounds
as discs. Authors can override the nested UA defaults.
`list-style-type:none` suppresses a marker, and `display:block` on an item
removes its list-item semantics. Hidden items produce neither geometry nor
markers. `ul` and `li` support the legacy ASCII-case-insensitive `type` values
`disc`, `circle`, `square` and `none` as HTML presentational hints; unsupported
or malformed values still fail explicitly. A `menu` element's `type`, `start`
and `reversed` do not affect marker type or numbering. Other marker styles, inside
positioning and arbitrary non-`li` list-item boxes remain unsupported.

Marker geometry follows the user-agent-defined latitude in
[CSS 2.2 lists](https://www.w3.org/TR/CSS22/generate.html#lists)
(local ID `css2-lists`): a solid disc, hollow circle or solid square with a
0.3em diameter or side and a 0.5em gap before the item's content edge, its top
0.5em above the first in-flow descendant line baseline. Circle stroke width is
one quarter of its diameter (0.075em), entirely inside those bounds. Without
such a line it uses the item's font strut;
an empty marked item has that strut's height. Markers do not change wrapping
width or enter selectable DOM text. Their metric shaping shares the existing
shaping-call budgets; traversal and painting retain cancellation and limits.
The LTR-only scope and explicitly registered font policy remain unchanged.

### Decimal, alphabetic and Roman list markers

Visible block `ol` containers and their direct list-item `li` children support
outside decimal markers (`1.`, `2.`, etc.) and ASCII alphabetic markers through
`lower-alpha`/`lower-latin` (`a.`, `b.`, ... `z.`, `aa.`) or
`upper-alpha`/`upper-latin` (`A.`, `B.`, ... `Z.`, `AA.`). The
[predefined counter styles](https://www.w3.org/TR/css-counter-styles-3/#simple-alphabetic)
and [bijective algorithm](https://www.w3.org/TR/css-counter-styles-3/#alphabetic-system)
(local ID `css-counter-styles`) use decimal fallback for zero and negative
ordinals. The predefined `lower-roman` and `upper-roman` styles use additive
Roman numerals for ordinals 1 through 3999 and decimal fallback outside that
range; extended overlined forms illustrated in HTML for 4000 and above are
not implemented. See the [predefined numeric styles](https://www.w3.org/TR/css-counter-styles-3/#simple-numeric)
(local ID `css-counter-styles`). The `decimal-leading-zero` style pads
nonnegative single-digit ordinals to two characters (`00.` through `09.`);
negative signs count towards the width, so `-1.` is not padded. This follows
the [padding descriptor](https://www.w3.org/TR/css-counter-styles-3/#counter-style-pad)
(local ID `css-counter-styles`), not a new HTML `type` hint or general
custom-counter support. Each list has independent numbering;
`start`, boolean `reversed`, and `li value` use the HTML integer-parsing and
[ordinal-value algorithms](https://html.spec.whatwg.org/multipage/grouping-content.html#the-li-element)
(local ID `html`). Only rendered `display:list-item` children participate;
`list-style-type:none` hides a marker without removing its ordinal.
Without a valid `start`, reversed lists start at their rendered item count.
Invalid integer syntax falls back as specified; successfully parsed values
outside signed 32-bit range fail with `LayoutLimitException`. Automatic
increments/decrements can continue beyond that attribute range without wrapping.
`ol` and `li` accept the exact presentational hints `type=1`, `type=a`,
`type=A`, `type=i` and `type=I` for decimal, lowercase and uppercase
alphabetic, and lowercase and uppercase Roman markers respectively; other
`ol` types remain explicit failures.

The decimal, alphabetic and Roman styles also work on supported unordered items, including
`li value` resets. Nested `ol` defaults remain decimal; nested `ul` defaults
follow the list-ancestor rules above.
Text markers are shaped with the item's registered font and color, aligned
to its first in-flow baseline (or font strut when empty), and right-aligned
0.5em before the content edge. They do not consume line wrapping width, become
DOM text, or enter selection/hit-test metadata. Empty marked items retain a
font-strut height. Attribute scanning and marker output share text limits;
numbering scans share node/cancellation limits, while marker shaping/painting
share the existing call, glyph and command limits. No general CSS counters,
custom counter styles, inside markers, extended Roman forms or general list
ownership are implied.

### Basic automatic tables

Canonical HTML `table`/`caption`/`colgroup`/`col`/`thead`/`tbody`/`tfoot`/
`tr`/`td`/`th` boxes support content-sized automatic columns, separate borders
and one or two nonnegative `border-spacing` lengths. One length sets both axes;
two set horizontal then vertical spacing. See [CSS 2.2 automatic table layout](https://www.w3.org/TR/CSS22/tables.html#auto-table-layout)
(local ID `css2-tables`). Each column takes its cells' maximum minimum/maximum
intrinsic widths. A cell with a bounded positive `colspan` contributes minimum
and maximum intrinsic constraints across all covered columns; each deficit is
shared equally, processing spans from shortest to longest. HTML's bounded
`colspan` parsing maps absent, invalid and zero values to one and caps values
at 1000. The total materialized grid is separately bounded by
`LayoutOptions.MaxTableColumns` (default 100,000), checked before column
arrays are allocated. Repeated track visits during sizing and arrangement share
`LayoutOptions.MaxTableColumnOperations` (default 10,000,000). Span attribute
scans share the text-character and cancellation budgets. Positive `rowspan`
values are capped at 65,534; absent and invalid values mean one, while zero
spans the remainder of the current explicit row group. Spans are clipped at
that group's end. Placement skips occupied slots to the first free contiguous
column run and rejects any collision while reserving the resulting grid.
[`LayoutOptions.MaxTableRowSpanOperations`](../src/Engine/Engine.Layout/StaticLayout.cs)
(default 1,000,000) bounds row-span
grid visits and height allocation independently of the column-track budget.
Auto tables shrink
toward maximum content width without shrinking below minimum content; explicit
table width is a minimum. Available growth is proportional between intrinsic
bounds, then equal beyond them.
CSS 2.2 permits UA-defined automatic distribution; this is a finite policy,
not a claim of matching every browser.

HTML `colgroup`/`col` definitions add tracks before row groups. Absent, invalid
and zero `span` values become one; positive values are capped at 1000, and the
resulting track count is checked against `LayoutOptions.MaxTableColumns` before
allocation. A `col` width that computes to a nonnegative CSS-pixel value raises
that track's minimum and maximum; a `colgroup` width that computes to pixels
raises the minimum across its tracks, with any deficit shared evenly. Supported
absolute units convert to pixels, and supported `em`/`rem` lengths resolve
through CSS before sizing. Percentage widths on `col` and `colgroup` are
minimum-width constraints resolved against the final table width; a group
constraint's deficit is shared evenly across its tracks. Auto-width tables use
a bounded deterministic solve for the width-dependent constraints, sharing the
column-track operation and cancellation budgets. Constraints without a finite
solution fail explicitly instead of returning approximate geometry. This is a
local automatic-sizing policy, not a claim of matching every user agent.
Solid-color `background-color` on columns and groups is supported as a bounded
per-cell-origin layer: only a cell's starting column/group contributes, and the
full border box of a spanning cell is covered even when it extends beyond that
track/group. Separate-border gaps remain transparent. Background images and
other effects remain unsupported.

Header groups precede ordinary groups and footer groups follow them.
Cells default to top alignment and are equalized to the row's maximum
border-box height; specified cell height is a minimum. CSS
`vertical-align:baseline` aligns each cell's first in-flow line baseline (or
the empty cell's content bottom) with the row baseline. The row baseline is the
largest baseline offset among baseline-aligned cells originating in that row.
`middle` centers cell contents in the available cell height, and `bottom`
aligns them to its bottom. For row-spanning cells, baseline uses the first row's
baseline; middle/bottom use the complete spanned height, including internal row
spacing. Baseline row-spans use the existing even row-height deficit
distribution as a local policy; CSS 2.2 does not specify how baseline row-spans
affect row heights. HTML `td`/`th` `valign=baseline`, `top`, `middle` and
`bottom` map to the corresponding supported alignment; matching is
ASCII-case-insensitive and does not trim. A spanning cell's required height,
including internal row spacing, is distributed evenly across its covered rows.
Cell block margins do not collapse through cell edges. Table, row-group and
row backgrounds paint before cell backgrounds, so later rows cannot cover a
spanning cell; solid borders use the existing paint flow.
One first-element-child HTML `caption` is supported above or below the table
when it computes to `display: table-caption`, according to inherited
`caption-side:top/bottom` (initially `top`). Its wrapper uses the table
border-edge width, while the caption does not affect intrinsic column sizing;
caption and table backgrounds/borders retain separate geometry.
UA spacing is 2px on both axes; cells have 1px padding and top alignment. Header
font weight is not synthesized. HTML `table[cellspacing]` maps values that
parse as non-negative integers to equal horizontal and vertical pixel spacing;
values that fail parsing add no hint, and normal author CSS overrides the hint.
HTML `table[width]` maps a nonzero dimension value to a `width` hint: positive
lengths become pixels and percentages resolve against the containing block.
Zero and invalid values add no hint; values outside the finite numeric range
fail explicitly. Normal author CSS overrides the hint.
HTML `table[cellpadding]` maps a successfully parsed non-negative integer to
equal pixel `padding-top`, `padding-right`, `padding-bottom` and `padding-left`
hints on the table's corresponding `td`/`th` cells. The table attribute is
counted once toward its independent aggregate raw UTF-16 limit, including
invalid values; ordinary author CSS overrides the hint.
HTML `table[border]` maps a parsed non-negative integer as a presentational
hint to all four table border widths in pixels; parse errors default to 1px.
When the value is nonzero or parsing fails, the UA table rules add outset table
borders and 1px inset borders on corresponding cells; zero does not activate
those rules. Its aggregate raw UTF-16 scan has an independent limit, and
ordinary author CSS overrides the hint and UA rules.
The boolean `nowrap` attribute on `td`/`th` maps by presence to the existing
`white-space:nowrap` text flow; its value is ignored and ordinary author CSS
overrides the hint. `nowrap` on other table parts remains unsupported.
HTML `td[height]`/`th[height]` maps nonzero dimension values to the CSS
`height` presentational hint. Positive pixel heights contribute to the
existing minimum cell-height geometry; zero and invalid values add no hint,
and ordinary author CSS overrides it. Scanning has its own aggregate raw
UTF-16 limit, `MaxTableCellHeightAttributeCharacters`. Percentage cell heights
fail explicitly because CSS 2.2 does not define their row-sizing behavior;
HTML `tr[height]` maps dimension values, including zero, to the row's CSS
`height`. A nonnegative pixel row height acts as a minimum alongside cell
heights and content; ordinary author CSS overrides the hint. Percentage row
heights fail explicitly because CSS 2.2 does not define their behavior.
Scanning has a separate aggregate raw UTF-16 limit,
`MaxTableRowHeightAttributeCharacters`. Heights on tables and row groups remain
unsupported.
HTML `td[width]`/`th[width]` maps nonzero dimension values to the CSS `width`
presentational hint. Positive pixel widths contribute to the existing
intrinsic minimum/maximum cell constraints, including the bounded distribution
for spanning cells; zero and invalid values add no hint, and ordinary author
CSS overrides it. Scanning has its own aggregate raw UTF-16 limit,
`MaxTableCellWidthAttributeCharacters`. Percentage cell widths remain
unsupported by intrinsic table layout; width attributes on tables, row groups
and rows remain unsupported. HTML `col[width]` maps dimension values, including zero
and percentages, to a `width` hint under the separate aggregate raw UTF-16
limit `MaxTableColumnWidthAttributeCharacters`. Pixel widths constrain the
column's minimum and maximum track widths; percentage widths constrain the
track against the final table width, using the existing bounded solve. Normal
author CSS overrides the hint; `colgroup[width]` remains unsupported.
Measurement and arrangement share node, text, shaping, line, glyph, box, depth
and cancellation budgets.

Explicit failures remain for anonymous or arbitrary CSS tables, nested
tables/widgets,
percentage dimensions inside cells, collapsed borders, fixed layout, other
cell alignments, nonzero cell margins, cell maximum height,
nonautomatic table/row-group heights, row heights other than auto or
nonnegative pixels, row min/max heights, other row/group sizing and decorations,
and legacy presentation attributes other than the supported table
`width`/`cellspacing`/`cellpadding`/`border` hints and cell `nowrap`/pixel
`height`/`width` (`height` on other table parts, percentage cell/row heights,
percentage cell widths, `width` on other table parts, `border`/`nowrap` on
other table parts, plus `width` on non-table parts). The table's
ASCII-case-insensitive
`align=center` hint centers it using auto inline margins in the horizontal LTR
subset. Cell `td`/`th` `align` attributes support ASCII-case-insensitive
`left`, `right`, `center`, `middle` and `justify` text alignment; `middle`
maps to `center`, and `absmiddle` maps to `center` on these six table
elements only. The supported values on `tr`, `thead`, `tbody` and `tfoot`
inherit through cells. Legacy alignment of over-constrained descendant
margins, left/right table floats and other table alignment values remain
unsupported and fail explicitly at layout. Cell `valign`
supports ASCII-case-insensitive `baseline`, `top`, `middle` and `bottom`;
the same values on rows and row groups supply defaults to contained cells.
The nearest row hint wins over its group, and cell CSS or a cell `valign`
hint overrides it. This is a bounded HTML compatibility rule, not general CSS
inheritance. Invalid `valign` values remain unsupported and fail explicitly.
Table cells support
`vertical-align:baseline`, `top`, `middle` and `bottom`.
Hidden parts are omitted; missing cells leave empty grid slots. Empty grids
have zero intrinsic content size.

### Ordinary flow

- Horizontal LTR normal-flow block boxes and undecorated inline text elements.
- Auto/px/% widths and min/max constraints; content-box/border-box sizing.
- Horizontal auto margins, centering and LTR overconstraint resolution.
- Percentage padding and margins refer to containing-block width.
- Definite heights with min/max constraints; percentage child height uses the
  parent's definite clamped content height. Against an indefinite height,
  percentage height is auto, percentage min-height is zero and max-height none.
- Auto height from stacked block children and anonymous inline line groups.
- Inherited `text-indent` applies a supported length/percentage to the first
  formatted line only; negative values may move that line before the content
  edge. Percentages use the block's own content width. Automatic table
  intrinsic sizing includes pixel indents and rejects percentage indents.
  `hanging` and `each-line` modifiers are unsupported. See CSS Text
  [`text-indent`](https://drafts.csswg.org/css-text-3/#propdef-text-indent)
  (local ID `css-text`).
- Inherited `text-align-last` selects the alignment of the final line and lines
  before forced breaks. `auto` follows `text-align`, except justified final
  lines are start-aligned; explicit `justify` expands supported spaces and
  centers content that cannot be stretched. `match-parent` remains unsupported.
  Automatic table intrinsic sizing measures unexpanded text. See CSS Text
  [`text-align-last`](https://drafts.csswg.org/css-text-3/#propdef-text-align-last)
  (local ID `css-text`).
- Inherited `text-transform` supports ASCII `uppercase` and `lowercase` before
  shaping while preserving source DOM text and UTF-16 cluster positions.
  Non-ASCII letters fail explicitly; locale-sensitive mappings, `capitalize`,
  `full-width` and `full-size-kana` are unsupported.
  See CSS Text
  [`text-transform`](https://drafts.csswg.org/css-text-3/#propdef-text-transform)
  (local ID `css-text`).
- Inherited `word-spacing` adds a supported nonnegative absolute length to
  collapsed or preserved ASCII spaces before line fitting. Negative lengths,
  percentage values and non-ASCII word separators are unsupported. See CSS Text
  [`word-spacing`](https://drafts.csswg.org/css-text-3/#propdef-word-spacing)
  (local ID `css-text`).
- Vertical margins between adjacent block siblings collapse, including
  positive and negative margins. Parent margins also collapse through eligible
  first/last block-child edges without intervening content/borders/padding; bottom
  propagation requires auto height and zero min-height.
- Shaped unbroken words, collapsing spaces, wrapping at spaces and supported
  internal hyphens, and overflow of unbreakable text. Exact fits do not wrap.
  Line-edge collapsible spaces drop.
- HTML `<wbr>` supplies an optional line-break opportunity in wrapping
  `white-space` modes, but does not force a break; `pre` and `nowrap` suppress
  it. Adjacent same-style text nodes are shaped together when the opportunity
  is unused, then glyphs are mapped back to their source nodes at shaping-cluster
  boundaries. A cluster crossing a source boundary, a style change inside the
  word, or an inline wrapper around the break fails explicitly. WBR opportunities
  participate in automatic table minimum-content sizing and combine with the
  supported ASCII hyphen breaks. See HTML
  [the `wbr` element](https://html.spec.whatwg.org/multipage/text-level-semantics.html#the-wbr-element)
  (local ID `html`) and CSS Text
  [line breaking](https://drafts.csswg.org/css-text-3/#line-breaking)
  (local ID `css-text`).
- U+00AD SOFT HYPHEN between ASCII letters or digits in one text node supplies
  an optional break in `normal`, `pre-line`, `pre-wrap` and `break-spaces`.
  The character is omitted from shaping when unbroken; when selected, U+00AD
  itself is shaped as the visible conditional glyph. `pre` and `nowrap` hide
  it without wrapping. Source-node identity, automatic table minimum-content
  sizing, cancellation and the shared line-break work budget are retained.
  Leading, trailing, repeated and non-ASCII-adjacent soft hyphens fail
  explicitly; this does not add dictionary hyphenation or general Unicode line
  breaking. See CSS Text
  [hyphenation](https://drafts.csswg.org/css-text-3/#hyphenation)
  and Unicode 17
  [soft hyphen](https://www.unicode.org/reports/tr14/tr14-55.html#SoftHyphen)
  (local IDs `css-text` and `unicode-linebreak`).
- HTML `align` hints on `p` and `h1`–`h6` select the existing left, right,
  center and justify paths; they do not add layout behavior. See
  [HTML rendering hints](https://html.spec.whatwg.org/multipage/rendering.html#tables-2)
  (local ID `html`) and the [CSS guide](css.md).
- `text-align:justify` uses an English inter-word policy: positive remaining
  width on a soft-wrapped line is distributed equally across its collapsed
  ASCII space fragments. Lines without such opportunities remain start-aligned;
  final lines and lines ending at `br` or a preserved newline are also
  start-aligned. The original source nodes and clusters are retained, and
  expanded space advances feed paint, link hit-testing and selection geometry.
  When positive expansion would involve a no-break space (U+00A0), layout fails
  explicitly rather than ignoring that word separator. A shaper that produces
  no space glyph also fails if expansion is needed. Per-line scans share the
  line-break work budget and cancellation. See
  [text alignment](https://drafts.csswg.org/css-text-3/#text-align-property)
  and [justification methods](https://drafts.csswg.org/css-text-3/#text-justify-property)
  (local ID `css-text`).
- In `normal`/`pre-line`/`pre-wrap`/`break-spaces`, a leading ASCII hyphen
  before a digit and internal ASCII hyphens or U+2010 HYPHEN between ASCII
  letters/digits are supported within one text node. An internal hyphen is a
  soft break only before a letter, never before a digit. Negative numbers and
  dates such as `-1,000.25` and `2026-10-31` therefore remain unbroken. An
  internal U+2010 before a digit also stays unbroken. U+2010 stays visible at
  the end of the broken line; leading, trailing, repeated or non-ASCII-adjacent
  U+2010 and other dash characters remain unsupported. The whole word stays one shaped
  run if it fits; otherwise the last fitting eligible hyphen is used, or the
  first unbreakable segment overflows. Fragments retain their source text node,
  including during table intrinsic sizing and retained-document reflow.
  See [CSS Text line breaking](https://drafts.csswg.org/css-text-3/#line-breaking)
  (local ID `css-text`) and Unicode 17
  [LB20a](https://www.unicode.org/reports/tr14/tr14-55.html#LB20a),
  [LB21](https://www.unicode.org/reports/tr14/tr14-55.html#LB21) and
  [LB25](https://www.unicode.org/reports/tr14/tr14-55.html#LB25) (local ID
  `unicode-linebreak`, UAX 14 revision 55).
- In `normal`/`pre-line`/`pre-wrap`/`break-spaces`, a solidus between two ASCII
  letters or two ASCII digits in one text node is part of the unbroken shaped word, including
  `and/or`, `1/2` and `24/7` and mixtures with supported hyphen breaks. It can
  overflow and contributes its full unbreakable segment width to table sizing.
  This narrow behavior follows the
  [CSS Text interoperability guidance](https://drafts.csswg.org/css-text-3/#line-break-property)
  (local ID `css-text`) and Unicode 17
  [LB13](https://www.unicode.org/reports/tr14/tr14-55.html#LB13) and
  [LB25](https://www.unicode.org/reports/tr14/tr14-55.html#LB25)
  (local ID `unicode-linebreak`); it is not general URL or Unicode line breaking.
- In `normal`/`pre-line`/`pre-wrap`/`break-spaces`, `.`, `,`, `:` and `;`
  between ASCII letters or digits
  in one text node stay in the unbroken shaped word. This includes
  `example.com`, `1,000.25` and `12:30`; space and supported hyphen breaks
  remain available around the word. Intrinsic table sizing includes the full
  unbroken segment. See Unicode 17
  [LB15d](https://www.unicode.org/reports/tr14/tr14-55.html#LB15d),
  [LB25](https://www.unicode.org/reports/tr14/tr14-55.html#LB25) and
  [LB29](https://www.unicode.org/reports/tr14/tr14-55.html#LB29) (local ID
  `unicode-linebreak`). This is not general punctuation or URL line breaking.
- In `normal`/`pre-line`/`pre-wrap`/`break-spaces`, internal `@`, `_` and `+`
  with an ASCII letter or digit immediately on each side in the same text node
  stay in the unbroken shaped word. This allows examples such as
  `first.last+tag@example.com` and
  `user_name@example.com` without changing space or supported hyphen breaks.
  Table intrinsic sizing and retained reflow use the same unbroken segments.
  See Unicode 17 [LB23](https://www.unicode.org/reports/tr14/tr14-55.html#LB23),
  [LB24](https://www.unicode.org/reports/tr14/tr14-55.html#LB24),
  [LB25](https://www.unicode.org/reports/tr14/tr14-55.html#LB25) and
  [LB28](https://www.unicode.org/reports/tr14/tr14-55.html#LB28) (local ID
  `unicode-linebreak`). Adjacent symbols, non-ASCII neighbors and cross-node
  words remain unsupported; this is not general email or URL line breaking.
- white-space normal, nowrap, pre, pre-line, bounded pre-wrap and bounded
  break-spaces; preserved ASCII spaces/newlines and explicit br breaks.
  Pre-wrap wraps after a sequence of preserved spaces and hangs end-of-line
  spaces. Break-spaces wraps after each preserved ASCII space, including
  between adjacent spaces, and trailing spaces contribute to line and
  intrinsic width and alignment, including preserved spaces adjacent to
  supported atomic inline form controls. Preserved tabs/form feeds, non-ASCII
  space separators and preserved space runs adjacent to Unicode glue are
  unsupported.
  `pre`/`nowrap` accept the shaper's supported Latin/common punctuation,
  including URLs, hyphens and internal punctuation, without introducing soft
  breaks. Overflow remains measurable for document scrolling. `pre` still
  preserves spaces/forced newlines; `nowrap` still collapses whitespace.
  The UA defaults for `listing`, `xmp` and `plaintext` use this same `pre`
  path, with an explicitly registered monospace face.
  See [CSS Text white-space](https://drafts.csswg.org/css-text-3/#white-space-property)
  (local ID `css-text`). Script/bidi/control and missing-glyph failures remain.
- In `normal`/`pre-line`/`pre-wrap`, supported inline form controls provide soft-wrap
  opportunities on either side, including next to a no-break space (U+00A0).
  `pre`/`nowrap` do not soft-wrap at these boundaries. The surrounding
  inline's whitespace mode governs the boundary, independently of the
  control's own mode. Direct adjacency between a control and the supported
  Unicode GL combining marks U+035C..U+0362 in a wrapping mode fails
  explicitly because correct grouping can require unsupported backtracking;
  separating spaces and nonwrapping modes remain supported. See
  [atomic-inline wrapping](https://drafts.csswg.org/css-text-3/#atomic-compat-wrap)
  (local ID `css-text`). This does not add general inline-block layout.
- Left/start, right/end, center and bounded justification; baseline alignment across
  font sizes, line-height multipliers/px/normal, half-leading and inline struts.
  Negative leading is valid; an empty inline strut can affect an existing line
  but does not create a standalone visible line.
- Nontransparent solid `background-color` on text-backed, non-replaced inline
  elements produces one merged rectangular fragment per element per line,
  spanning its laid-out text and retained spaces. The rectangle uses that
  element's inline strut extents; wrapped elements therefore have independent
  per-line fragments. `LayoutOptions.MaxInlineBackgroundOperations` (default
  1,000,000) bounds owner visits and generated fragments. Inline margins,
  padding and borders remain unsupported; backgrounds on/around atomic widgets
  or line breaks, zero-advance ink, and nonpositive fragment heights fail
  explicitly. This does not implement image/gradient backgrounds, clipping,
  radii or general inline box decorations. See CSS 2.2
  [inline boxes](https://www.w3.org/TR/CSS22/visuren.html#inline-boxes) and
  [inline formatting](https://www.w3.org/TR/CSS22/visuren.html#inline-formatting)
  (local ID `css2-visual`), plus CSS Backgrounds
  [`background-color`](https://drafts.csswg.org/css-backgrounds-3/#background-color)
  (local ID `css-backgrounds`).

Default body and paragraph vertical margins participate in sibling and
eligible parent-edge collapse. Fonts with bold/italic styles must be configured
explicitly or those styles overridden.
In the horizontal LTR subset, HTML `figure` uses 40px left/right user-agent
margins, which reduce its available content width; captions use ordinary block
flow without specialized figure layout.

## Explicit deferred cases

- Bidi/RTL/auto direction, non-English language-specific layout, script
  itemization, advanced script/fallback/emoji shaping.
- Full Unicode line breaking, automatic/dictionary hyphenation and other
  punctuation-internal opportunities beyond the bounded ASCII/U+2010 hyphen
  cases above. The bounded manual U+00AD behavior above is the only soft-hyphen
  support. In wrapping modes, leading ASCII hyphens not followed by ASCII
  digits, leading/trailing/repeated/non-ASCII-adjacent U+2010 hyphens, trailing/repeated or non-ASCII-adjacent ASCII hyphens, leading/trailing,
  repeated, mixed letter/digit or non-ASCII-adjacent solidi, adjacent internal
  infix separators, non-ASCII-adjacent infix separators, unsupported neighbors
  of internal `@`, `_` or `+`, and other unsupported internal punctuation fail;
  nonwrapping pre/nowrap do not need this analysis.
  Ordinary Latin words, apostrophes, decimal points and trailing punctuation
  form unbroken runs; no dictionary breaking or grapheme emergency wrapping.
- Mixed whitespace modes inside inline elements, tab stops, other
  justification opportunities/methods, `text-justify` and
  general cross-node/style shaping inside an unbroken word. The same-style
  direct-text `<wbr>` subset above does not enable arbitrary inline-boundary
  shaping.
- Margin collapse, floats, positioning, general inline-block, inline margins/
  padding/borders, backgrounds on or around atomic widgets, tables beyond the
  subset above, ruby, broader list markers, replaced elements,
  general controls, images/media/iframes and specialized element layout.
  The bounded forms subset lays out `input` text/search/email/tel/url/password/date/time/month/week/number/range/checkbox/radio/submit/reset/button,
  `textarea`, `select`, and `button` controls through finite inline-block fallbacks;
  this is a layout accommodation, not complete replaced-element sizing. Inputs
  ignore children, and author styles may size supported controls within limits.
  Other input types still fail visibly.
- Vertical writing, fragmentation, scrolling/overflow clipping, device-pixel
  border snapping, text decoration and content generation.
  Initial normal-flow painting is now documented in the [painting guide](painting.md).

UnsupportedLayoutException / UnsupportedTextException do not return a partial
successful tree. Invalid/stale input and missing native capabilities surface
their own errors. No script, fetch, window creation or rasterization runs.

## Limits and cancellation

TextOptions defaults: font bytes 32 MiB, UTF-16 characters/run 65,536,
glyphs/run 65,536 and font size 4096px. Font sizes are quantized to HarfBuzz's
1/64px integer scale; negative/nonfinite sizes are invalid, zero is supported.
FontSet registration and caller-owned font counts remain caller resource policy.

LayoutOptions defaults:

| Limit                                               |    Default |
| --------------------------------------------------- | ---------: |
| Nesting, including gathered text nodes              |        128 |
| Generated block boxes                               |    100,000 |
| Visited nodes, including atomic-widget child checks |  1,000,000 |
| Generated lines                                     |    100,000 |
| Input text characters across gathered text nodes    |  1,000,000 |
| Glyphs returned across all shaping calls            |  1,000,000 |
| Shaping calls, including spaces/struts              |    100,000 |
| Hyphen line-break processing operations             | 10,000,000 |

All limits are positive/configurable, tested at boundaries and throw typed
limit exceptions. The shared line-break budget charges repeated whole-run
shaping, candidate scans/substring shaping and remainder copies, including
intrinsic table measurements. Nonfinite computed geometry also fails explicitly.
Cancellation is checked during managed scanning, gathering and shaping loops
and before/after native shaping. A native HarfBuzz call is not interruptible
mid-call; bounded run/font inputs are not a process-isolation guarantee.
The whole-string/tree strategy is not a total memory budget.

## Standards and evidence

See cached document IDs harfbuzz-shaping, harfbuzz-font, css2-visual, css2-sizing,
css-box, css-sizing, css-inline, css-text, unicode-linebreak, css-fonts and css-values in the
[standards registry](../specs/manifest.json). Official document refresh remains
independent of tests.

The [licensed pinned Noto Sans fixture](../tests/Engine.Text.Tests/Data/README.md)
provides native metric, ligature, clustering, kerning and ownership evidence.
Deterministic injected metrics give exact box/line geometry assertions;
native text-to-layout integration verifies actual shaped runs feed wrapping
and baseline geometry. Tests do not initialize displays or fetch fonts.
These finite tests do not claim full CSS layout or browser conformance.

```sh
dotnet test tests/Engine.Text.Tests/Engine.Text.Tests.csproj
dotnet test tests/Engine.Layout.Tests/Engine.Layout.Tests.csproj
dotnet build VisualWeb.slnx
dotnet test VisualWeb.slnx --no-build
dotnet format VisualWeb.slnx --verify-no-changes --no-restore --exclude third_party
```

### Phase-7 validation outcome

Validated on Linux x64: all **33 projects** build and all **11,545 tests** pass,
without failures or skipped cases. Totals: Text 17, Layout 39, CSS 203, HTML
7,202, DOM 17, Core 3,815, Networking 210, Platform 19 and SpecCache 23.
The text/layout suites exercise real native HarfBuzz without a display.
First-party formatting and editor diagnostics are clean; independently, all
**41 cached references** are fresh.

Windows/arm64 native execution remains a target check, not a certification
inferred from package asset presence or a Linux build.
