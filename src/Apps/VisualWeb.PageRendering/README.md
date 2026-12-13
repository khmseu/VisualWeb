# VisualWeb.PageRendering

Shared app-layer static-page models and rendering policy for the browser's
local development mode and renderer executable. Owns explicit native font
configuration, embedded and linked stylesheet discovery and offline Engine.Content calls.
`LoadedPage.Stylesheets` is a bounded immutable data collection (request URL,
final response base URL and decoded CSS) validated by the shared IPC contract.
`DiscoverStylesheets` gives the
browser the supported classic `link rel=stylesheet` URLs (resolved against the
first `<base href>` and the final response URL fallback) from the same parser options;
leading `@import` rules are discovered for embedded and linked sources and
`CollectStyles` expands them at their cascade positions in document order.
Optional media lists containing exact `all`, `screen`, and `print` media types are
supported for imports and stylesheet/link media attributes; lists that omit `all`
and `screen` are ignored in this screen-only renderer. Other
unsupported media queries, conditions, layers and late imports fail explicitly.
Nested CSS `@media` groups use the same screen media types and preserve cascade
order; an empty group prelude also matches. Inactive print contents are not
evaluated, and nested `@import` rules are never fetched; active nested imports
produce a CSS diagnostic.
The renderer throws for
unsupported link semantics or sources (for example, script-changed ones) whose text
was not provided.
Phase 11d adds explicit `executeInlineScripts: true` parser-blocking classic
execution with live DOM bindings. Phase 11w also queues import-free inline
modules during parsing and evaluates them after the parser and interactive
readiness transition, before DOMContentLoaded; bounded top-level await shares
the initial page-script deadline. The module `defer` attribute is ignored;
module `async`, imports, external modules and module fetching remain
unsupported. Eligible inline classics ignore `async`/`defer` at parser
position; external classic async/defer scheduling remains unsupported. Both
features require explicit opt-in; default rendering remains
script-free. Publication pins every successful parsed DOM for scroll/resize; at most one
unpublished candidate is retained alongside it. Navigation/reload uses a fresh
host; lost DOM requires explicit reload rather than repeating execution.
Scripted parsing wraps native continuation intervals up to script completion/EOF
in the host's trusted mutation task boundary. Observer scheduler capacity is
reserved before matching writes; primitive dirty indices enqueue notifications
only after native publication returns and before the next classic/readiness stage.
The reservation is released before script execution, preserving full pending
capacity and shared total/deadline/DOM/text budgets. Direct DOM library writes
remain unscoped compatibility operations. Retained event-listener observer cycles
drain before repaint; callback failure invalidates the host without publishing a
new shell frame/history. Form state remains browser-owned, with no invented
attribute mutations. Trusted `input`/`change` dispatch is limited to actual
browser edits of supported text, checkable, and select controls; `beforeinput`
remains unsupported.
Opted-in documents keep their renderer-local host/listeners for bounded trusted
`click`, `auxclick`, `focus`, `blur`, `input` and `change` events (at most 1024
combined events per document). Browser focus events target existing rendered links and visible
enabled supported controls; they are plain Events with non-bubbling,
non-cancelable, composed flags, not `FocusEvent` instances. Stable opaque
per-document target IDs are data-only and are not DOM identifiers. Failures
invalidate the host, and replacement/disposal releases it. Enabled rendered
`type=button` controls also receive a trusted click after renderer-local
connection, current type and disabled-state validation. Link and button events remain
plain Events without PointerEvent metadata.
Before a button click, the browser hydrates renderer-local script-visible
`value`, `checked`, or ordered select selectedness by stable `ControlId`; after
successful dispatch, validated deltas are reconciled after repaint. Stale or
incompatible controls are discarded, with an affected radio group discarded as
a unit when membership changes; the remaining batch applies atomically. Supported
value setters are text/search/tel/url/password/textarea only (not email or other
input types). Select option identity/order is retained locally, including
duplicate values. Text edits dispatch `input` only after a real value change and
`change` when the edited control loses focus. Changed checkbox, radio, and
select selections dispatch `input` then `change` when committed. These are
trusted plain bubbling, non-cancelable, composed `Event` objects; only bounded
state snapshots/deltas cross IPC. No attributes or MutationRecords are
synthesized. Reset/submit event defaults and `requestSubmit` remain unsupported.
Fonts remain creating-thread-affine; asynchronous process orchestration belongs
to the browser client, not this synchronous native policy.
`StaticPageRenderer` accepts optional trusted bold/italic/bold-italic paths
alongside the required regular path. It registers 400 normal, 700 normal,
400 italic and 700 italic against the existing explicit generic aliases,
using the same exact bytes for native shaping and painting. Files are loaded
eagerly, owned and released on the creating thread; constructor failure releases
already loaded faces. Missing descriptors still fail; no metadata discovery,
font synthesis, fallback, downloads or broader weight matching is added.

`PageViewport.ScrollY` and `ScrollX` are optional init-only CSS-pixel offsets;
its three-value constructor/deconstruction are unchanged. `BrowserPage.ScrollHeight`
and `ScrollWidth` report bounded root extents (at least the corresponding viewport
dimension). Scroll changes raster translation only, not layout viewport geometry
or frame size. Horizontal width is measured from supported layout border boxes,
lines, text fragments and inline widgets; negative-left-origin overflow and nested
horizontal overflow are not represented.
`PageViewport.ScrollOffsets` carries bounded per-container vertical offsets for
the supported nested overflow subset. Rendering resolves definite-height block
containers with computed `overflow-x:hidden` and `overflow-y:auto`, applies
their clip/translation stacks during paint, and reports viewport-projected
`BrowserPage.ScrollContainers` metadata (`index`, `parentIndex`, `clip`,
`offset`, `maxOffset`) for browser-owned wheel consumption and edge chaining.
This is not general CSS overflow behavior or DOM scroll-event delivery.
`BrowserPage.LinkTargets` is a nonpositional read-only list, empty by default.
Rendering gathers nearest-anchor ancestry from shaped text fragments in paint
order, using run widths and line heights, and also reports non-empty measurable
rendered block geometry for anchors without shaped text, including geometry
contributed by rendered descendants. Text rectangles and block boxes are
translated/clipped to visible CSS viewport space. URLs resolve against the final
source URL before returning data-only IPC-contract targets. Each anchor is one
target containing its visible rectangles, bounded document-space X/Y offsets and
parsed `tabindex` value; groups follow renderer target order, without exposing element identity. Offscreen
anchors have an empty rectangle list until scrolled into view. Empty inline
anchors and non-text anchors without a non-empty rendered block box remain
unsupported. IPC v37 adds the vertical offset without exposing renderer DOM identity;
IPC v47 adds the horizontal offset and bounded root scroll width. IPC v48 adds
unique bounded focus-target IDs to rendered links and eligible controls and
strictly scoped focus/blur requests; IPC v50 carries inherited about-base input
and renderer-computed document-base output as bounded URL strings; no DOM
handles cross the channel. IPC v51 adds a type=button click discriminator;
v52 adds retained fragment-reveal requests carrying only document/fragment
identity and viewport data. IPC v53 adds a distinct stable, bounded per-document
identity for every emitted form control, including hidden, disabled and offscreen
controls. Identities survive retained reordering and removal/reinsertion, are not
recycled, and fail explicitly at 4,096 distinct controls per document. IPC v54
adds bounded form-state snapshots/deltas to trusted button clicks; data-only state
is limited by the existing per-frame control, option, string and aggregate JSON
bounds. IPC v55 adds reset-click dispatch and a bounded list of resettable
`ControlId` values after an uncanceled reset event; form owners remain local.
The browser ignores stale or incompatible identities and applies the remaining
reset defaults after a successful repaint. Weak keys do not retain otherwise unreachable detached controls or their
subtrees; garbage collection does not restore identity capacity. `hidden=until-found` reveal is limited to
same-document fragment navigation and shares the bounded `beforematch` event
budget with other trusted page events.
`_blank` opens a new tab; `_self`,
`_parent`, and `_top` use the current tab, including the first `<base target>`
fallback. Other ASCII names are preserved as current-window browsing-context
targets. `BrowserPage.TextTargets` is a separate bounded list of visible shaped
clusters with clipped rectangles for browser-owned selection; it exposes no
DOM identity. The shared IPC contract caps 4096 anchors, 64 rectangles per anchor,
8192 characters per URL and 1 MiB serialized metadata locally and in workers.

Fragment geometry comes from rendered boxes, text and inline widgets, including
widget-only ancestors, but identity is reserved by the first matching DOM `id`
in tree order, or by the first legacy `a[name]` only when no ID matches. A
hidden first match therefore blocks later rendered duplicates and ID-to-name
fallback without supplying scroll geometry. Only emitted identities consume
the 4,096-target, 8,192-character and 1 MiB UTF-8/serialized-JSON protocol
limits. Candidate storage is bounded by the CSS element limit, and cancellable
scans use the HTML node limit plus the CSS element limit and a cumulative
character-work cap of three times the sum of the HTML input and layout text
limits. Each layout pass memoizes fully processed ancestor chains; direct box
registration alone does not mark a chain complete. Both passes share an
ancestor-visit cap of twice the sum of the layout node, shaping-call, shaped
glyph and line limits, the CSS element limit, and one document node. Exceeding
that independent work cap fails explicitly. Same-document fragment reveal
uses the retained DOM and bounded `beforematch` dispatch; find-in-page and
scroll-to-text remain unsupported.

`BrowserPage.Forms`/`FormControls` are data-only snapshots of the simple forms
subset collected after optional script mutations: `form` action/error, and
`input` text/search/email/tel/url/password/date/time/month/week/number/range/color/checkbox/radio/hidden/submit/reset/button, `textarea`, single-select `select`, plus `button` submit/reset and inert `button type=button`
controls. Supported controls use finite inline-block layout: input/button fallback
dimensions are 160 by 20 CSS pixels; textarea defaults to 20 columns by 2 rows
with bounded cols/rows and exposes its text content as its initial value; select
controls carry bounded direct-option metadata and use 160 by 20 CSS-pixel fallback geometry. Controls
expose name, initial value, label, disabled/readonly/required/pattern/minlength/maxlength, email `multiple` state, bounded applicable placeholder text, finite number/range bounds and step metadata, parsed `tabindex`, merged
traversal position before a link group and clipped visible border box. IPC v47 carries link/control `tabindex` values and bounded root horizontal scroll
metadata as data-only fields; link targets include document-space X/Y anchor
offsets so browser focus scrolling can bring offscreen links into view. The browser
applies the bounded sequential-order subset documented in the shell guide. Bounded
data-only label-text rectangles associate explicit `for` labels or the first
supported labelable descendant with visible enabled controls; DOM identities do
not cross IPC.
Ordinary hidden controls and controls inside display-none subtrees remain in
form metadata and successful submissions, but have no rendered rectangle or
focus target. Atomic button labels omit display-none descendants according to
computed styles, including when offscreen; author overrides remain visible.
Rendered selects with display-none descendants fail explicitly because popup
visibility cannot yet be separated from their option selectedness and values.
[Selectedness](https://html.spec.whatwg.org/multipage/form-elements.html#selectedness-setting-algorithm)
and [entry-list construction](https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#constructing-form-data-set)
do not exclude an option merely because it is hidden. Hidden selects retain
all options and their normal selected/submission state.
Unsupported semantics (POST/dialog, multipart/text-plain,
non-UTF-8 `accept-charset`, unsupported `form=`
owners on object, submitter overrides other than `formaction`, `formtarget` and `formnovalidate`, other input types, textarea pattern,
select `size` above 12 (including `+`-prefixed sizes above 1) or a zero single-select size and unsupported select content, date/time/month/week constraints (`min`, `max`, `step`, `pattern`, length, `list`, `multiple`, `dirname`), object and datalist) become a per-form `Error`, rejected visibly only
when that form is submitted. Select metadata reports `SelectRows` as the leading non-negative integer of
`size` when it is 2..12 (single or `multiple`), matching static layout's 20px-per-row height; otherwise one row
(multiple selects without such a size stay compact popups). Supported controls resolve `form=` to the first
exact matching ID when it belongs to a form; unresolved/non-form IDs have no
owner and never fall back to an ancestor. Controls without `form=` use the
nearest ancestor form. `<output>` is form-associated but non-submittable and contributes no browser form snapshot. `<input type="button">` and `<button type="button">` are non-submittable and contribute no GET entry. Visible instances use bounded widget layout and are reported as inert `inert` controls, labelled by the input's `value` or the button's display-filtered text (empty when absent); activation never submits. A fieldset may itself carry `form=` without assigning its children to that form; script-visible fieldset ownership remains unavailable. Descendants of a disabled fieldset inherit disabled state
except descendants of its first `legend` element child; nested fieldsets apply
independently. Hyperlinks and form actions resolve against the first valid `<base href>`;
forms without an action attribute or with an empty value default to the final
document URL. Invalid/data/javascript base
URLs fall back to the document URL. Form targets `_self`, `_parent`, and `_top`
(including first `<base target>` fallback) use the current tab; `_blank` selects a
new active tab. Other ASCII names are preserved as current-window browsing
contexts. Selected button/input `formtarget` overrides the form target; an
empty override selects the current tab. Invalid non-ASCII or whitespace-bearing
targets become separate bounded target errors; an invalid submitter affects only
its own activation, and a valid override can replace an invalid form/base target.
IPC v39 carries form-level `novalidate` state alongside bounded target metadata and diagnostics.
Text/search/email/tel/url/password inputs and textarea may carry a nonempty
`Dirname` companion name, bounded to 8192 UTF-16 code units and the combined
1 MiB form metadata budget. The shell emits `ltr` immediately after a successful
control's value. Other kinds, empty names, RTL/auto directionality anywhere in
the control's ancestor chain, and bdi/bdo ancestry fail visibly rather than infer
directionality, including controls omitted from layout. No bidi or events are added.
Browser-discovered linked stylesheets also resolve against the
first `<base href>`; invalid, `data:`, or `javascript:` values fall back to the
document URL, and cross-origin requests remain blocked by the browser broker.
Forms may carry a `novalidate` flag, and selected submit buttons may carry a resolved `formaction` override or `formnovalidate` flag. Invalid override URLs become submitter-specific errors. These metadata let the browser select the action or skip supported constraint validation for that submission; they do not bypass navigation or origin policy. The renderer never submits or navigates.

`LoadedPage` owns an immutable final response URL and document `SecurityOrigin`.
Each new construction gets a fresh opaque origin (including reused data/file URL
instances); tuple origins use the URL's scheme/host/effective port. Metadata
record copies and retained repaint keep the same origin and document ID. The
optional `LoadedPage.BaseUrl` pins a browser-approved base URL across local and
process rendering when response `base-uri` policy is present; null preserves
renderer-side base discovery. Script changes to `<base href>` do not update this
bounded snapshot.
`LoadedPage.AboutBaseUrl` is a separate optional fallback snapshot for
page-created `about:blank`: it carries the initiator's effective document base
URL without treating it as a base-URL override, so the blank document's own
first usable `<base href>` can still override it. A renderer reports its
effective `BrowserPage.DocumentBaseUrl` after parsing and the bounded
parser-script mutations; local and process rendering use the same value.
Renderer-side base resolution, including embedded stylesheet imports, uses this
fallback. Browser stylesheet discovery remains a pre-script response-loading
step and does not fetch resources for page-created blank documents.
four-argument constructor and deconstruction remain supported, but `Url` and
`Origin` are get-only: replace a URL by constructing a new document, not by `with`.
The browser publishes this origin as `BrowserTab.Origin` only with a committed
document. The browser may construct a page-initiated `about:blank` with its
creator's committed origin and effective base-URL snapshot; browser-UI blank
pages remain fresh opaque origins with no inherited base snapshot.
Sandbox selection and other inherited-origin contexts remain unsupported. This
identity is not same-origin enforcement, CORS or CSP. The bounded IPC v50
request carries inherited about-base metadata, and frame replies carry the
renderer-discovered effective base URL; neither exposes DOM or policy
capabilities. Worker reconstruction has a local identity, not a transmitted
browser opaque principal.

No networking (linked stylesheet text is supplied by the browser), window backend or browser chrome dependencies. Unsupported page
features fail explicitly. See the [shell guide](../../../docs/browser-shell.md)
and [process guide](../../../docs/renderer-processes.md), plus the
[scripting guide](../../../docs/scripting.md) for exact policy and budgets.
