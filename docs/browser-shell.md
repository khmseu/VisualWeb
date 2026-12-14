# Development browser shell

The approved implementation uses existing SDL portable windows/input/pixels
instead of a second UI toolkit. It supplies drawn address/tab chrome, bounded
session history, GET navigation, tab create/close/move and multiple windows.
**It is development tooling for trusted content,
not a secure or standards-complete production browser.**
Opted-in scripted parsing delivers observer notifications for actual parser
continuation writes before subsequent classic/readiness stages. Existing retained
click/focus event tasks deliver listener-driven observer cycles before repaint;
callback failure preserves the published frame/history and invalidates the host.
Input field values, checked state and resets remain browser-owned snapshots, not
DOM attribute writes, and therefore produce no fabricated MutationRecords.
Trusted `input`/`change` events are limited to actual edits of supported text,
checkable and select controls; `beforeinput` remains unsupported.
Phase 9 supplies local rendering; phase 10a adds explicitly selected per-tab
worker processes. See the [process guide](renderer-processes.md) for launch,
wire limits, deadlines, crash/restart behavior and unfinished confinement.
Phase 10b adds [Linux confinement, now extended to ARM64](linux-confinement.md) and
[Windows confinement](windows-confinement.md). Recommended CLI `--multiprocess`
and legacy `--development-multiprocess` require confinement by default, before
display/content startup. `--require-sandbox` is a redundant explicit assertion.
Unsandboxed modes require trusted-content acknowledgement
`--allow-unsandboxed-development`, rejected with normal `--multiprocess` or
`--require-sandbox`. Unsupported OS versions/configurations fail closed, without fallback.
Low-level shell/renderer API defaults remain unchanged for library/test callers.
Required Linux confinement includes phase-10c hard per-worker cgroup resource
limits; unavailable user-manager/controller support also fails closed.

Each shell owns one bounded, thread-safe, memory-only
[HSTS policy store](networking.md#session-hsts), shared across tab-local
`GetPageSource` loaders in all modes and windows. HTTPS STS learning upgrades
future HTTP navigation and redirects before destination checks. Per-tab cookies
stay off; independent shells share no policies. Final upgraded URLs determine
committed document origins and transactional renderer rotation, without changing
an existing document on failed navigation. HSTS rejects valid policies from
public suffixes using the pinned list. Persistence, preload and general SOP/CSP
enforcement remain unavailable.

## Run it

For the recommended confined mode, see the [process launch command](renderer-processes.md#launch).
For local development with only the trusted offline welcome page, from the
repository root using an explicitly chosen trusted regular font:

```sh
dotnet run --project src/Apps/VisualWeb.Browser -- \
  --development-single-process --allow-unsandboxed-development \
  --font tests/Engine.Text.Tests/Data/NotoSans.ttf
```

The bundled [OFL font](../tests/Engine.Text.Tests/Data/README.md) is a pinned
development/test fixture, not automatic production font discovery. A supplied
font must contain the ASCII chrome glyphs and supported page text. There is no
fallback, synthetic bold/italic or nearest-weight matching.
The required `--font` supplies weight 400 normal for chrome and pages.
Optional `--font-bold`, `--font-italic` and `--font-bold-italic` trusted file
paths configure page faces at 700 normal, 400 italic and 700 italic respectively.
For example, append these to the recommended confined launch command:

```sh
--font-bold tests/Engine.Text.Tests/Data/NotoSans-Bold.ttf \
--font-italic tests/Engine.Text.Tests/Data/NotoSans-Italic.ttf \
--font-bold-italic tests/Engine.Text.Tests/Data/NotoSans-BoldItalic.ttf
```

This enables ordinary headings, bold/emphasis and combined bold italic using
real configured faces. Every supplied face is loaded at renderer startup, even
if unused; missing/invalid files fail visibly. Omitted faces still fail when
requested; there is no regular-face substitution. Other weights (including
nested `bolder` resolving to 900), oblique, variable axes and downloaded fonts
remain unsupported. Inline ancestors also need their exact faces for metrics.
Each face is explicitly mapped to serif/sans-serif/monospace/VisualWeb aliases;
this is operator configuration, not font metadata verification or a guarantee
that a face has all those family characteristics. Chrome keeps the regular face.

The explicit mode, development opt-out where applicable, and font path are mandatory. `--help`
describes options. `--url ABSOLUTE_URL` replaces the offline welcome page;
enter absolute `http:`, `https:`, local `file:` or HTML `data:` URLs. No search,
scheme guessing or implicit filesystem-path navigation is performed.

Linux auto-selects Wayland/X11 through the existing platform composition root.
`--backend x11`, `--backend wayland` or `--backend windows` requests an exact
backend; failures and fallback diagnostics are logged, never silently hidden.
The mode warning also remains drawn above the tab strip, identifying
NO SANDBOX, LINUX CONFINEMENT REQUIRED or WINDOWS APP CONTAINER REQUIRED.
The native window title retains the same warning alongside the active page title.

## Controls

| Control                                                                                                                                                   | Behavior                                                                                                                                                                                                                                                                                                 |
| --------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Address bar / Ctrl+L                                                                                                                                      | Focus address and select all                                                                                                                                                                                                                                                                             |
| Committed text / Ctrl+A                                                                                                                                   | Insert text / select whole address                                                                                                                                                                                                                                                                       |
| Left/Right, Home/End, Backspace/Delete                                                                                                                    | Move caret or edit Unicode scalar boundaries                                                                                                                                                                                                                                                             |
| Shift+Left/Right, Shift+Home/End while editing address                                                                                                    | Extend a scalar-safe address selection; ordinary arrows collapse a selection to its corresponding edge                                                                                                                                                                                                   |
| Ctrl+C / Ctrl+V while editing address                                                                                                                     | Copy the selected address text / replace the selection with clipboard text                                                                                                                                                                                                                               |
| Enter / Escape                                                                                                                                            | Navigate / restore committed URL and leave address editing                                                                                                                                                                                                                                               |
| B / Alt+Left                                                                                                                                              | Back                                                                                                                                                                                                                                                                                                     |
| F / Alt+Right                                                                                                                                             | Forward                                                                                                                                                                                                                                                                                                  |
| R / F5 / Ctrl+R                                                                                                                                           | Reload committed URL                                                                                                                                                                                                                                                                                     |
| +T / Ctrl+T                                                                                                                                               | New tab with offline welcome page                                                                                                                                                                                                                                                                        |
| Tab label                                                                                                                                                 | Activate that tab; middle-click closes it without activating it first                                                                                                                                                                                                                                    |
| Tab x / Ctrl+W                                                                                                                                            | Close tab; closing the active tab selects the next tab in its former position, or the previous tab when closing the last tab; the window closes when its only tab is closed                                                                                                                              |
| Tab arrows / Ctrl+Tab / Ctrl+Shift+Tab / Ctrl+PageUp/PageDown                                                                                             | Cycle next/previous tab                                                                                                                                                                                                                                                                                  |
| +W / Ctrl+N                                                                                                                                               | New window with welcome tab                                                                                                                                                                                                                                                                              |
| M / Ctrl+M                                                                                                                                                | Move active tab to the first other window, or create an empty destination                                                                                                                                                                                                                                |
| Native window close                                                                                                                                       | Close that window and only its tabs                                                                                                                                                                                                                                                                      |
| Pointer hover on visible anchor text or an empty anchor's rendered block box                                                                              | Draw a shell-owned outline around its visible link rectangles without modifying the page raster                                                                                                                                                                                                          |
| Primary click on visible anchor text or an empty anchor's rendered block box                                                                              | Navigate on release only if it remains on the same anchor; dragging at least four logical pixels from text instead selects shaped text clusters without navigating                                                                                                                                       |
| Middle click on visible anchor text or an empty anchor's rendered block box                                                                               | Open its resolved href in a new active tab, regardless of the link target                                                                                                                                                                                                                                |
| Ctrl+primary click on visible anchor text or an empty anchor's rendered block box                                                                         | Open its resolved href in a background tab, regardless of the link target                                                                                                                                                                                                                                |
| Tab / Shift+Tab                                                                                                                                           | Traverse drawn chrome controls, then supported links and visible enabled form controls; positive `tabindex` values precede zero/default values in ascending order, ties retain tree order, negative values are skipped, and focused offscreen anchors scroll into view                                   |
| Enter outside address editing                                                                                                                             | Activate the focused chrome control or rendered anchor; Shift+Enter opens a focused anchor in a new active tab; Ctrl+Enter opens it in a background tab                                                                                                                                                  |
| Arrow Up/Down, Page Up/Down, Home/End outside editable fields; Ctrl+Home/End outside address editing and form controls                                    | Scroll the active page vertically                                                                                                                                                                                                                                                                        |
| Arrow Left/Right outside editable fields; horizontal wheel delta; Shift+vertical wheel delta                                                              | Scroll the active page horizontally; wheel deltas use the same bounded 48-CSS-pixel step                                                                                                                                                                                                                 |
| Vertical page scrollbar                                                                                                                                   | Click or drag the browser-owned thumb to scroll the active page                                                                                                                                                                                                                                          |
| Horizontal page scrollbar                                                                                                                                 | Click or drag the browser-owned thumb to scroll the active page horizontally                                                                                                                                                                                                                             |
| Single-select control                                                                                                                                     | Click, Enter, or Space to open; arrows/Home/End, Page Up/Down, and committed-text prefix search select enabled options; optgroup labels prefix flattened options and disabled groups disable their options; hovered popup rows are highlighted; wheel scrolls long lists; Escape/outside click dismisses |
| Tab / Shift+Tab with simple forms                                                                                                                         | Visible enabled supported form controls join link traversal in tree order for zero/default `tabindex`; positive values use the shared ascending order and negative values are skipped                                                                                                                    |
| Committed text, Left/Right, Backspace/Delete in a focused text/search/email/tel/url/password/date/time/datetime-local/month/week/number field or textarea | Edit the shell-owned field value (no page scrolling); insertion and deletion replace any selected range                                                                                                                                                                                                  |
| Shift+Left/Right, Shift+Home/End in an editable text field or textarea                                                                                    | Extend a scalar-safe selection by caret stop or to the value/current visual-line boundary                                                                                                                                                                                                                |
| Shift+Up/Down in a focused textarea                                                                                                                       | Extend the selection to the adjacent measured visual line while preserving its preferred column                                                                                                                                                                                                          |
| Ctrl+C / Ctrl+V in an editable text field or textarea                                                                                                     | Copy the selected field text / replace the selection with clipboard text                                                                                                                                                                                                                                 |
| Home/End in a focused text/search/email/tel/url/password/date/time/datetime-local/month/week/number field                                                 | Move the caret to the start/end of the value                                                                                                                                                                                                                                                             |
| Home/End in a focused textarea                                                                                                                            | Move the caret to the start/end of the current line                                                                                                                                                                                                                                                      |
| Up/Down in a focused textarea                                                                                                                             | Move the caret between visible wrapped lines, preserving its preferred column                                                                                                                                                                                                                            |
| Space in a focused checkbox toggles it; Enter or Space on a focused submit control; primary click on a submit control                                     | Submit the [simple GET form](#simple-get-forms); Enter in a textarea inserts a line                                                                                                                                                                                                                      |
| Enter or Space, or primary click on a focused/visible reset control                                                                                       | Restore the owning form's initial values and checked states without navigation or submission validation                                                                                                                                                                                                  |
| Enter/Space on a focused type=button; primary press/release on the same button                                                                            | Opted-in scripts receive a trusted plain click with bounded renderer-local form-state hydration/deltas; no submission or navigation                                                                                                                                                                      |
| Primary left click on non-link page text                                                                                                                  | Select the shaped text cluster under the pointer and give the page keyboard focus                                                                                                                                                                                                                        |
| Double-click on visible non-link page text                                                                                                                | Select the same-line word containing the shaped cluster under the pointer                                                                                                                                                                                                                                |
| Triple-click on visible non-link page text                                                                                                                | Select all visible shaped text clusters on the visual line under the pointer                                                                                                                                                                                                                             |
| Drag across visible non-link text                                                                                                                         | Select shaped text clusters; selection is highlighted by browser-owned pixels                                                                                                                                                                                                                            |
| Shift+primary click with an existing selection; Shift+arrows and Shift+Home/End with page focus                                                           | Extend the cluster selection, including link text without activating it                                                                                                                                                                                                                                  |
| Ctrl+A with page focus outside editable controls                                                                                                          | Select all currently visible shaped text clusters                                                                                                                                                                                                                                                        |
| Ctrl+C with page text selected                                                                                                                            | Copy selected cluster text to the system clipboard                                                                                                                                                                                                                                                       |
| Ctrl+C while editing the address or a text field                                                                                                          | Copy the selected address or form-field range                                                                                                                                                                                                                                                            |

Committed address-bar text uses `BrowserUrl.ToDisplayString()`: credentials are
omitted, valid IDN hosts use the URL Standard's Unicode conversion, and URLs
with bidi/invisible characters are reduced to their host/origin prefix. Canonical URLs
remain in navigation/history state. The display helper is not a full spoofing
defense: confusable detection and scheme-security indicators are not
implemented.
| Escape with page text selected | Clear the browser-owned selection without changing the clipboard |
| Ctrl+V while editing the address or a text/search/email/tel/url/password/date/time/datetime-local/month/week/number/textarea field | Paste clipboard text at the caret or over the current field selection |

The visible tab strip follows the active tab when tabs exceed available slots.
Page text hit geometry is a bounded v9 data-only snapshot of visible shaped
clusters (up to 32,768 entries and 1 MiB of JSON); no DOM nodes cross the
renderer boundary. Ordinary supported LTR characters can be selected
individually. A multi-character HarfBuzz cluster, such as an `ffi` ligature or
a base character with combining marks, remains one selection unit so the shell
uses exact shaping geometry rather than estimating internal caret positions.
An SDL-reported double-click on visible non-link text selects contiguous
same-line shaping clusters made up of letters, numbers, combining marks and
supported connector punctuation. Whitespace and punctuation clusters select
only themselves; word selection does not cross visual lines. Anchor clicks
retain their existing navigation behavior and do not use word or visual-line
selection. An SDL-reported triple-click selects all visible clusters on the
hit cluster's visual line, including whitespace and punctuation, without
crossing to adjacent lines.
Line breaks are inserted on visible line changes when copied. Browser windows
and tab IDs are distinct; tab identity/history/content survives moving. Text
input activation uses SDL committed text. A primary click on a link navigates
on release only if the pointer remains over the same anchor; dragging at least
four logical pixels from link text selects clusters instead. Drags beginning
in ordinary text can also include anchor clusters. Shift+primary click extends
an existing selection to a visible text cluster, including text inside a link
without navigating; a Shift+click miss keeps the existing selection unchanged.
Shift+Left/Right moves the active selection endpoint by one paint-order cluster;
Shift+Up/Down chooses the nearest cluster on the adjacent visual line;
Shift+Home/End selects to the current visual line boundary. These shortcuts
are inactive while a form control owns focus. Selection is cleared on successful
document, scroll or resize publications and on other page clicks before a new
interaction begins.
Ctrl+C copies selected fragment text. Text/search fields support Ctrl+A
select-all and Ctrl+V paste; address editing supports Ctrl+V over its existing
Ctrl+L selection. IME preedit and richer accessibility remain deferred.
Keyboard traversal starts with enabled, drawn chrome targets in drawing order:
tab arrows, visible tab labels/close buttons, navigation/window controls, then
the address editor, followed by rendered anchors in target order. Ctrl+L still
selects the address; Tab leaves editing for the first rendered anchor, while Shift+Tab returns to the preceding chrome control. At the first
page anchor Shift+Tab returns to the address (or last drawn chrome control);
at the last anchor Tab wraps to the first chrome control. Disabled/undrawn controls
are skipped. Focusing an offscreen anchor scrolls it into view using its document
offset. Empty inline anchors and non-text anchors without a non-empty rendered
block box remain unsupported. With no rendered links, traversal wraps among
chrome controls. Ctrl+Tab/Ctrl+Shift+Tab and Ctrl+PageUp/PageDown retain tab switching,
and editing, navigation and scrolling shortcuts retain their existing meanings.

Page keyboard ownership and selected anchor are per-tab and survive switching
or moving tabs. Clicking chrome gives it keyboard ownership; a primary link click
navigates on pointer release, while visible link hover gets a separate browser-owned
outline. A subtle shell-owned blue-gray border outlines **all**
visible rectangles of the selected anchor, including wrapped/nested text or its
rendered block box; one anchor is one stop even if it has many fragments, while identical URLs on different
anchors remain separate stops. Without page focus or an active text selection,
page pixels are copied unchanged; the renderer raster is never modified by either
overlay. Successful document commits and resize repaints clear the selected anchor
because groups are frame-local; retained scroll repaints preserve target ordering
and focus. Failed navigation keeps the old
page and focus; closing a tab discards its focus. Enter performs only ordinary
current-tab link navigation, with existing unsupported-scheme errors; it does not
dispatch DOM keyboard/mouse events, run JavaScript URLs or synthesize native focus.
Chrome labels are bounded ASCII displays (unsupported characters become `?`);
the underlying URL and page title are not modified by that display conversion.
Long labels/statuses are clipped; full navigation errors are also written to
stderr. The native window title is bounded to 120 Unicode scalars.

## Bounded document scrolling

Document wheel input uses positive X for right and positive Y for down, at 48
CSS pixels per line capped at 100 lines per event. Shift+vertical-wheel moves
horizontally when the shift modifier is held. Wheel input targets only the
active tab, is suppressed while editing the address, and is ignored over chrome
when the last logical pointer position is known. Wheel events themselves carry
no pointer coordinates. Page Up/Down move one viewport; Home/End select the
document top/bottom outside address editing, and Ctrl+Home/End do the same
outside address editing and all focused form controls. Left/Right move the
document horizontally outside editable form controls. Browser-owned vertical
and horizontal scrollbars support click-to-position and drag scrolling. Bounded
nested vertical wheel scrolling is also supported for definite-height block
containers styled with
`overflow-x:hidden` and `overflow-y:auto`: wheel input first consumes that
container's remaining vertical range, then chains unconsumed delta to document
scroll. Root horizontal document scrolling is independent of nested overflow:
the renderer bounds the reported width from measurable layout right edges
(10,000,000 CSS-pixel maximum), retains the original layout viewport and frame
dimensions, and translates paint plus viewport metadata by the clamped X offset.
It does not add horizontal CSS overflow containers, negative-left-origin
scrolling, general CSS overflow semantics or DOM scroll events, and does not
dispatch general DOM input or default-action events.

Each tab's controller content owns its scroll position, including across tab
moves. Vertical positions clamp to the rendered root document border-box bottom
minus the current CSS viewport height; horizontal positions clamp to the reported
root scroll width minus viewport width. No-overflow pages stay at zero. Resize
retains the document and preserves/clamps both offsets; cross-document history
stores and restores both per-entry offsets. Only successful new-document
publication resets them. Failed navigation keeps the previous frame and position.
Scrolling is inactive before a document commits and while navigation is loading.
Failed scroll repaints report an error and retain the last published frame/offset.

Both local and process renderers repaint the retained parsed DOM (including
script mutations), with no fetch, parse or script reexecution. Scroll translation
is applied only during rasterization under the same viewport clip; CSS viewport
width/height, layout coordinates and opaque BGRA frame dimensions are unchanged.
Root width/height extents and paint coordinates are limited to 10,000,000 CSS
pixels; this remains bounded document scrolling, not general CSS overflow semantics.
Newer scroll/resize requests cancel older publications. In-flight retained
process exchanges drain under their existing deadline to keep the DOM/channel
alive; stale frames cannot publish. New-document candidates still commit
transactionally, and viewport changes during navigation repaint that candidate
before publication without rerunning scripts.

## Textual link activation

Both rendering modes collect visible rectangles from shaped text fragments,
using the nearest HTML `a` ancestor with `href`, after optional script mutations.
Anchors without shaped text are also targets when that anchor (or one of its
rendered descendant boxes) provides non-empty measurable block geometry; the
clipped border-box union supplies the hit area. Empty inline anchors, non-text
anchors without measurable block geometry, and non-link text have no targets.
Text rectangles use the run's width and line's height, clipped to the CSS viewport
after the clamped scroll translation. Retained resize/scroll recomputes targets
without rerunning scripts. Each anchor groups its visible rectangles in renderer
target order; the last matching group wins hit-testing.

The renderer resolves destinations with Core.Url against the final `LoadedPage.Url`
before returning data-only rectangles and absolute URLs; it never navigates or
fetches. Primary left-button presses in the page region subtract the 120-logical-
pixel chrome height and activate on release only when the pointer remains over
the same visible anchor. Releasing outside it or over another anchor cancels.
Middle-button presses open only visible anchor targets in a
new active tab; they do not activate form controls. Both actions use the same
browser-owned destination checks and navigation transaction. Ctrl+primary click
opens the link in a background tab without activating page controls or chrome.
SDL window-local logical coordinates already match CSS pixels: pixel density
scales the raster, not pointer coordinates. Chrome,
other buttons, releases and misses do not navigate. A frame whose viewport/scale
does not match the current window (for example, during asynchronous resize)
cannot activate links.
Primary clicks that miss links, controls, and selectable text keep page keyboard
ownership but clear focused link/control targets.

Activation uses the current tab's ordinary `Navigate` transaction and shared
session HSTS loader. Cross-document page-initiated destinations are limited
to HTTP(S): `file:` and `data:` links fail visibly before loading; enter those
URLs explicitly in the address bar. Same-document fragment links are handled
locally, including fragments in opaque `data:` documents. HTTPS and opaque `data:` documents also block HTTP link destinations
and HTTP redirect hops unless session HSTS upgrades them before transport. Other
schemes, including `javascript:`, fail visibly. URL/count/
metadata limits and malformed hrefs fail visibly during rendering. Failed
navigation keeps the old frame, link targets, scroll position, origin and history.
Relative and fragment URL components are preserved. Same-document fragment
links append a same-document history entry and scroll the retained document to a
rendered element with the matching decoded `id`, or to rendered geometry of an
`a[name]` legacy anchor when no ID matches; an empty fragment scrolls to the top.
Inline form widgets, and inline ancestors with only widget geometry, contribute
their widget offsets.
The first ID in DOM tree order takes precedence over every named anchor, even
when that ID is hidden or unrendered; likewise the first matching name wins.
If the winning element has no rendered geometry, later duplicates do not scroll.
If a same-document fragment target exists in the retained DOM but is not yet
rendered inside `hidden=until-found` ancestors, the browser dispatches bounded
trusted `beforematch` events from the target outward, removes each still-present
until-found state, and rerenders the retained document before scrolling. The
event path and attributes are rechecked after each synchronous event. This
works in local and process rendering, including opted-in page scripts; no
document is fetched, reparsed or script is rerun. Failure leaves the previous
published frame/history in place, though already completed event-handler DOM
mutations are not rolled back. Unknown targets and hidden ancestors that do not
match the exact ASCII keyword do not reveal. Find-in-page and scroll-to-text
remain unsupported.
Back/Forward between fragment entries for the
retained document updates the URL and restores fragment scrolling without a load;
cross-document traversal still reloads.
The hyperlink `target="_blank"` keyword opens a new active tab in the source
window for pointer or focused-Enter activation; source-document scheme and HTTPS
downgrade checks still apply to the navigation. `_self`, `_parent`, and `_top`
resolve to the current tab because nested browsing contexts are absent. The first
`<base target>` supplies the fallback for links without their own target, for
these same keywords. Other ASCII target names are scoped to the current window:
the browser reuses a matching named tab or creates one when absent. The first `<base href>` resolves hyperlink
URLs; an invalid, `data:`, or `javascript:` base URL falls back to the document
fallback base URL (normally the final response URL, or the inherited snapshot
for page-created `about:blank`). Form actions and browser-discovered linked
stylesheets use the same first-base resolution and fallback. Sequential focus ordering honors valid
signed-32-bit `tabindex` values on these links and the supported visible,
enabled form controls: positive values sort first in ascending order, ties and
zero/default values retain tree order, and negative values are skipped. Invalid
or omitted values use the existing tree-order position. Other elements do not
become focusable through `tabindex`; values outside the supported signed-32-bit
range fail page processing explicitly. DOM focus APIs, downloads, image/area
links, CSS link decoration and general page mouse/keyboard events remain deferred. This is a bounded subset of HTML
[following hyperlinks](https://html.spec.whatwg.org/multipage/links.html#following-hyperlinks)
(cached standard ID `html`), not a full DOM event/default-action implementation.

Supported form snapshots carry stable, bounded document-scoped control identities
independently of focusability, including hidden, disabled and offscreen controls.
On successful retained repaints, browser-owned text/search/email/tel/url/password
and textarea editors and dirty flags follow surviving control identities when
their non-geometric metadata and form-owner index are unchanged. Owned controls
also require unchanged form snapshots. Textarea selection follows its editor;
cached visual lines and scroll position survive only unchanged visible dimensions.
Checkbox checked and explicit unchecked overrides also follow identity only when
kind, all non-geometric metadata and defaults, owner index, and (for owned
controls) the full form snapshots remain unchanged. Radio overrides migrate
only as a whole group: its complete old and new identity sets must match and
every member must satisfy the same compatibility and owner-snapshot checks.
Changes to membership, name, owner, default, kind or other metadata reset the
affected group, rather than transferring a partial selection. Unnamed radios
are independent groups. Dropped, new or incompatible controls reset, as do all
controls on a new document; failed or canceled repaints publish no migration.
Form-owner identities are not exposed, so identical owner snapshots cannot
distinguish every form replacement or reorder. Other control types keep the
existing conservative reset behavior on changed snapshots. This does not add
live DOM values or additional form events.

Before the development shell sends a page-initiated link/form request or a
typed HTTP(S) address-bar request to an origin different from the committed
document, it displays a confirmation. If no document is committed, every typed
HTTP(S) address-bar request prompts because there is no source origin to compare.
Each redirect that changes origin relative to the preceding request requires a
separate confirmation, even when redirecting to an origin seen earlier in the
same navigation. Same-origin hops do not prompt after the initial destination
is approved. The chrome shows only the destination origin and accepts
Allow/Cancel, Enter, or Escape. For page-initiated requests, the address bar
retains its prior value and GET form query values are neither shown in chrome
nor sent while waiting; an address-bar submission retains the typed destination.
Automatically started shell HTTP(S) loads, including a launch URL supplied to
`OpenWindow`, use the same confirmation path before their first request when
there is no committed document. Origin-changing redirects continue to require
separate confirmation. The built-in new-tab welcome page is a `data:` URL and
does not prompt. Explicit top-level `data:` loads started from the address bar,
`OpenWindow(data:)`, or cross-document Back/Forward/Reload history also wait
for confirmation. The prompt identifies a data URL without displaying its
payload. Same-document fragment traversal does not reload or prompt.
Page-initiated `data:` links/forms remain blocked. Top-level `file:` loads
started from the address bar, `OpenWindow(file:)`, or file Back/Forward/Reload
history actions also wait for confirmation before file I/O. The prompt displays
the canonical `file:` URL path, omitting query and fragment, and allows the user
to cancel. Same-document fragment traversal does not reload the file or prompt.
Page-initiated file links/forms remain blocked. Other non-HTTP(S) shell
navigation and direct low-level `BrowserController.Navigate` calls remain
unchanged unless callers explicitly use the confirmation-aware shell navigation
method. The built-in welcome page is exempt even when revisited from history.
Confirmation does not provide filesystem isolation or production request
authorization.

HTTP(S) Back/Forward/Reload operations use the same confirmation path:
cross-origin history destinations prompt relative to the currently committed
document, and each origin-changing redirect prompts relative to the preceding
hop. Same-origin history destinations do not prompt. If the current document
is HTTPS, HTTP history targets and HTTPS-to-HTTP redirects are blocked before
transport. This shell policy does not change low-level controller callers
using `Back`, `Forward`, or `Reload` directly; the shell uses distinct
confirmation-aware entry points for its chrome actions.
File-document reloads and cross-document Back/Forward destinations use the
same shell confirmation and show the target path before the file is read.
Same-document fragment history remains an in-document operation.

## Simple GET forms

This is a deliberately narrow subset of HTML
[form submission](https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#form-submission-algorithm)
(cached standard ID `html`); general forms remain unsupported. The renderer
reports data-only form/control snapshots (IPC v39); the browser owns all values,
focus, carets and submission. Supported controls are `input` text/search/email/tel/url/password/date/time/datetime-local/month/week/number/range/color, checkbox, radio, textarea,
hidden, submit and reset, single-select `select`, plus `button` submit/reset and inert `button type=button`, plus visible `input type=button` as shell-owned inert buttons. Color controls accept and submit only strict ASCII `#RRGGBB` values, normalize complete entries to lowercase, and draw a shell-owned swatch; there is no picker or datalist integration.
Text/search/email/tel/url/password inputs and textarea support a nonempty
[`dirname`](https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#attr-fe-dirname)
of at most 8192 UTF-16 code units. Every successful named control appends its
companion name with value `ltr` immediately after its value, preserving tree order
and duplicates. Companion names use the same CRLF normalization and UTF-8 GET
serializer as other names; they count toward the 1 MiB metadata and query/URL budgets.
Disabled/unnamed/unsuccessful controls emit neither entry; read-only controls still
submit both. Editing/reset affects only the value, not the companion name.
This is LTR-only: empty names, other control kinds, any `dir=rtl`/`auto` on the
control or its ancestors, and `bdi`/`bdo` ancestry are rejected, even on controls
omitted from layout. Visible bidi configurations may fail earlier at the existing
layout boundary. No direction inference, bidi layout, direction-switching UI or
DOM/form events are added.
Text fields use generic editing and draw applicable placeholders in muted chrome only while the shell-owned value is empty; input placeholders strip line breaks and never become submitted values. Password values are shell-masked while editing and are never drawn as plaintext; tel has no telephone-specific keyboard or validation;
email supports one valid address or, with `multiple`, a comma-separated list of
valid addresses; list tokens are ASCII-whitespace-trimmed before validation and
GET submission. URL requires a valid absolute URL on submission; date values use
strict `YYYY-MM-DD` Gregorian syntax
for years 0001–9999 and are edited as text (there is no calendar picker); invalid
initial date values become empty, required dates must be nonempty, and nonempty
values are checked before submission. Valid date `min` and `max` bounds are enforced
before submission; valid numeric date `step` values enforce a bounded day grid, while `step=any`
disables it. Date `pattern`, length, `list`,
`multiple` and `dirname` attributes are unsupported and mark the form with a visible
error. Time values use strict HTML `HH:mm`, `HH:mm:ss`, or
`HH:mm:ss.fraction` syntax (one to three fractional digits, no leap seconds or
zone); invalid initial values become empty and nonempty values are validated
before submission. Valid time `min` and `max` bounds are enforced before submission;
invalid bounds are ignored. Valid numeric time `step` values enforce a bounded
millisecond grid; `step=any` disables it. Time `pattern`, length, `list`,
`multiple` and `dirname` are unsupported and mark the form with a visible error.
Time fields are edited as text, without a clock picker.
Datetime-local fields combine the bounded date grammar (years 0001–9999) with the
time grammar above, separated by `T` or a single space, without any timezone or
DST conversion. Invalid initial values become empty; valid initial and submitted
values normalize to `T` and the shortest time representation (omitting zero seconds
and trailing fractional zeros). Generic shell editing may retain incomplete/bad
input until submission; nonempty invalid input and required empty values block
validation. Valid `min`/`max` bounds use timezone-free milliseconds from 1970-01-01;
invalid bounds are ignored and reversed bounds visibly reject the form. Positive
`step` values are seconds converted to milliseconds, absent/invalid steps default
to 60 seconds, and `step=any` disables the grid. The bounded grid uses a valid
minimum, otherwise the valid initial value, otherwise the epoch as its base.
Readonly controls cannot be edited and skip validation; disabled controls cannot
be focused and are omitted. Reset restores the normalized initial value.
`novalidate`/`formnovalidate` skip constraint checks, not value sanitization:
invalid editor text then submits as empty. `pattern`, `minlength`, `maxlength`,
`list`, `multiple`, `dirname` and `placeholder` visibly reject the form.
There is no date/time picker, localization, timezone UI, DOM input/change event,
or scripted form-control API. Month values use a
positive year with at least four ASCII digits and a two-digit month from `01`
through `12`; invalid initial values become empty and nonempty values are
validated before submission. Valid month `min` and `max` bounds are enforced
before submission; invalid bounds are ignored. Valid numeric month `step` values
enforce a bounded month grid; `step=any` disables it. Month values are edited as text without a month
picker. Month `pattern`, length, `list`, `multiple` and
`dirname` are unsupported and mark the form with a visible error. Week values use
strict `YYYY-Www` ISO week syntax; positive years need at least four ASCII digits,
and week 53 is accepted only in 53-week week-years. Values are edited as text
without a week picker; invalid initial values become empty and nonempty values
are validated before submission. Valid week `min` and `max` bounds are enforced
before submission; invalid bounds are ignored. Valid numeric week `step` values
enforce a bounded continuous ISO-week grid; `step=any` disables it. Week `pattern`, length,
`list`, `multiple` and `dirname` are unsupported and mark the form with a visible
error. Number accepts finite HTML floating-point values with optional
min/max and step-grid validation. `step=any` disables step checks, while
absent or invalid step values use the default step of 1. The step base is a valid
`min`, otherwise the initial value when valid, otherwise zero. Step arithmetic uses
bounded binary64 precision and fails closed when the value-to-step ratio exceeds its
reliable range. Range controls default to 0–100 with step 1, sanitize initial values to their
range/grid, and use click/drag plus arrow-key adjustment with Home/End for endpoints. Checkboxes and radios are shell-drawn; checkboxes toggle
on click or Space, while radios select on click or Space. Unchecked checkboxes and radios are omitted from submission, checked controls submit
their value (default `on`), and required checkboxes must be checked while required
radio groups need one selected member. Required single-selects need a nonempty enabled selection.
Single-select controls carry bounded direct options, choose the selected or first enabled option by default,
skip disabled options during Up/Down and Home/End selection, and submit only an enabled selected option.
Committed text performs a case-insensitive, 32-scalar-bounded prefix search; repeated single-character input
cycles through matching options, and the search prefix expires after one second. A primary click, Enter or Space
opens a browser-owned popup with up to 12 visible rows; arrow/Home/End and Page Up/Down keys continue to select
enabled options (page keys move by the visible row count and skip disabled options), wheel input scrolls longer
option lists, clicking a disabled row leaves the popup open without changing selection, and Escape or an outside click dismisses the popup.
Optgroup labels are prefixed to their flattened options, and disabled groups disable their options.
Single-select controls with a bounded `size` from 2 through 12 render as browser-owned listboxes;
their visible rows support pointer selection and existing keyboard selection. Each listbox keeps a
shell-owned first visible option row: wheel input over an enabled listbox scrolls whole rows (three per notch),
clamped exactly to `0..options-rows` and consumed at the bounds without scrolling the page; pointer row targets map
through the offset; keyboard/type-ahead selection scrolls the minimum rows needed to keep the selected enabled option
visible; disabled options stay nonselectable. The offset survives retained repaints/scrolls and resets with the form
or a non-retained document. Bounded nested vertical wheel scrolling is supported for definite-height blocks with
`overflow-x:hidden` and `overflow-y:auto`; general CSS overflow semantics and DOM scroll events remain unsupported.
Multiple selects preserve bounded initially selected options and use the same browser-owned popup for
pointer toggles: selected rows are highlighted, an enabled toggle keeps the popup open, and the closed
control shows the selected count. Enabled selections submit in option order and reset restores their
initial state. Retained reconciliation preserves select state only for the same
stable control identity when non-geometric control metadata, safe form ownership,
and the complete ordered option snapshots are unchanged. Reordering controls and
rect-only changes (including resize) keep option-index state; changed, reordered
or replaced option entries that alter the ordered option snapshot reset that
control's selections, cursor, range anchor and listbox offset. A new document
or incompatible control/owner also resets the state. Multiple-select keyboard
interaction is browser-owned: an independent enabled-option cursor starts at
the first enabled selected option, or the first enabled option when none are
selected. Unmodified Up/Down, Home/End and Page Up/Down move that cursor
without changing selection, with no wrapping; page keys use the visible popup
row count (one option when closed), skip disabled options, and leave the cursor
unchanged if a full step would run beyond the list. Opening and keyboard
movement keep the cursor visible and highlighted. Space or Enter opens the
focused control's closed popup; while open, non-repeated Space toggles the
cursor option and retains the popup, while Enter dismisses without changing
selection. Escape, Tab and outside clicks dismiss without reverting toggles.
Pointer toggles also move the cursor. Reset restores both initial selections
and the initial cursor; retained repaints preserve them.
Committed text applies the same bounded, expiring prefix search as single selects to the independent cursor,
skipping disabled options and cycling repeated single-character matches without changing selections.
Ctrl+A selects every enabled option without moving the independent cursor; empty
or all-disabled option lists remain unchanged. Shift+Up/Down extends or contracts
a range of enabled options from the cursor where Shift selection began, replacing
selections outside that range; releasing Shift or moving the cursor unmodified
starts the next range at the current cursor. Shift+Home/End extends to the first
or last enabled option using the same range anchor. Other Shift/range selection and
platform-native select behavior remain unsupported. These interactions do not dispatch
DOM keyboard, input or change events. Multiple selects with an explicit `size` from 2 through 12 instead render
as browser-owned multiple-select listboxes and never open the popup; an absent, invalid, zero or one `size` keeps
the popup (the HTML default of four listbox rows for multiple selects is not implemented) and a `size` above 12 is a
visible form error. Listbox rows highlight every selected enabled option and outline the focused control's cursor
option; they share the single-select listbox's row-bounded, shell-owned first visible option for wheel scrolling
(consumed at bounds, no page scroll) and offset pointer targets. Clicking an enabled row toggles it and moves the
cursor; disabled rows are inert. The keyboard keeps the multiple-select semantics above without a popup: Up/Down,
Home/End and Page Up/Down (by the listbox row count) move the cursor without changing selection and scroll the minimum
rows to keep it visible; non-repeated Space toggles the cursor option, scrolling it into view; Enter is consumed without
changing selection; Shift-modified selection keys are inert. Reset restores selections, cursor and scroll offset, and
submission sends enabled selections in option order. Radios sharing a form and nonempty name are
mutually exclusive; Space selects the focused member and arrow keys move/select
within its enabled group. Input/button/select controls default to 160 by 20 CSS pixels. Textareas
default to 20 columns by 2 rows (160 by 40 pixels); `cols` and `rows` are bounded
to 128 and 64. Author CSS may size the controls within the layout limits; author
`display:none` still hides them. Textarea values are drawn by the shell overlay
with soft wrapping measured using the shell font and the available control width.
The visible line window follows the caret across explicit and wrapped lines;
pointer clicks place the caret on the clicked measured visual line. Up/Down and
Home/End operate on those visual lines, and wheel input over a textarea scrolls
its line window independently of the page. Form-control inline
boxes wrap atomically with text; nonzero control margins and general inline-block/
replaced-element layout remain unsupported.

Fields, select controls and submit/reset/input buttons are drawn by a shell-owned overlay (white field or
gray button, gray border, bounded ASCII text with `|` caret when focused),
including button text; the renderer raster is untouched outside control
rectangles. Button labels omit display-none descendants, including hidden ones,
while normal CSS overrides still apply. A rendered select with a display-none
descendant fails explicitly until option visibility can be represented without
changing selectedness or form data. Hidden controls retain successful values
but receive no focus or hit geometry. These defaults are bounded layout accommodations, not complete UA
widget sizing or styling. Tab/Shift+Tab visit visible, enabled controls merged in
tree order with anchor groups; primary-clicking a visible text/search/email/tel/url/password/date/time/datetime-local/month/week/number field or textarea
focuses it without starting page text selection; clicking within a supported
single-line text field places its caret at the nearest shell-font glyph boundary
(the shell font is used for the overlay, not the page font). Clicking a select
opens its bounded shell popup, with wheel scrolling and pointer selection of enabled
options. Single-select selection closes the popup; multiple-select toggles keep it open.
Escape or an outside click closes the popup. Range controls can be adjusted by
pointer click/drag. Focusing an editable
control enables SDL committed text input, disabled again when focus leaves.
Textareas store LF internally: Enter inserts a line break, and pasted CR/LF
sequences normalize to LF; other control characters are rejected. Ctrl+A selects
the entire value. Shift+Left/Right extends by Unicode scalar boundaries; Shift+Home/End
extends to the current visual-line boundary; Shift+Up/Down extends to the adjacent
measured visual line while preserving the preferred column. Selected ranges are
highlighted in the shell-owned overlay, Ctrl+C copies them, and committed or pasted
text plus Backspace/Delete replace them. Without Shift, arrows collapse a range to
the corresponding edge. The address bar and supported single-line form fields
provide the same scalar-safe Shift+Left/Right and Shift+Home/End selection behavior.
Wrapping uses the shell's configured font,
not page font styles, and unsupported non-ASCII text is displayed as `?`. Wheel
scrolling is bounded to the available visual lines. Values are capped at 8192 UTF-16 code
units and truncated to `maxlength` without splitting surrogate pairs. A nonempty
value edited below `minlength` blocks submission; an untouched initial value does
not trigger too-short validation.

Enter or Space in a focused reset control restores each control owned by that form to its
renderer-reported initial `Value` and `Checked` state, clearing shell edits,
dirty/check overrides and textarea view state while preserving focus. It does
not navigate or run submission validation. Reset activation is limited to the
focused reset control (Enter/Space) or primary pointer click; it is not a default
submitter for implicit Enter in a text field.

With inline scripts opted in, activation first dispatches trusted `click`, then,
if allowed and the control remains eligible with a current form owner, a trusted
bubbling cancelable `reset` at that form. Canceling either suppresses the reset
default. Listener state deltas are reconciled on successful repaint; an allowed
reset overrides them for the returned compatible resettable control identities.
Scriptless reset remains synchronous. See [reset activation](scripting.md#reset-control-activation).

Enter in a focused text/search/email/tel/url/password/date/time/datetime-local/month/week/number field submits through the form's first submit
button (a disabled default button does nothing) or, without one, only when the
form has at most one text/search/email/tel/url/password/date/time/datetime-local/month/week/number field (implicit submission). Enter in a
textarea inserts LF and never triggers implicit submission. Form state is tab-local
and survives tab switches and same-document scroll/resize repaints whose control
metadata is unchanged; new document commits reset it, failed navigations keep it.

Submission includes named, non-disabled text/search/email/tel/url/password/date/time/datetime-local/month/week/number/range/checkbox/radio/select/textarea/hidden controls
plus the named activating submitter, in tree order. `_charset_` hidden fields
submit `UTF-8`; names/values normalize newlines to CRLF. Encoding is UTF-8
`application/x-www-form-urlencoded` (alphanumerics and `*-._` kept, space as `+`,
everything else `%XX`, lone surrogates as U+FFFD), replacing the action's query
and keeping its fragment. The result uses the ordinary current/new-tab navigation
transaction (HSTS, redirects, origin rotation, history). Page-initiated `file:`
and `data:` actions are rejected by the navigation broker. The query is capped
at 8192 characters and the resulting URL at the existing URL limit.

Trusted shell activation may submit HTTP(S) forms in HTTP(S) documents to
cross-origin HTTP(S) actions. The page source resolves HSTS before returning the
authorized action origin, which becomes the fixed redirect origin so a redirect
cannot forward the query to another origin. HTTPS documents still block
unupgraded HTTP actions. Opaque `data:`
documents cannot submit to HTTP(S) destinations. Custom `IPageSource`
implementations must explicitly support HTTPS downgrade protection for secure
page links and fixed-origin redirects for constrained form navigation; the
compatibility defaults fail visibly instead of silently using an unrestricted
source. These are stricter browser-broker rules for this form subset and link
handling, not general same-origin enforcement, CORS, or request authorization.

A nonempty form `action` resolves against the first `<base href>`; a missing or
empty action defaults to the final document URL. A selected submit button's
`formaction` overrides the form action and resolves against the same base URL;
an empty override uses the final document URL. Invalid or unsupported overrides
fail visibly only when that submitter is activated. An invalid, `data:`, or
`javascript:` base URL falls back to that document's fallback base URL. The resulting destination still
passes the browser's same-origin, local-file, opaque-origin, HSTS and downgrade
checks before any form values are serialized. `_self`, `_parent`, and `_top`
(including the first `<base target>` fallback) use the current tab; `_blank`
opens a new active tab in the source window. The selected button or input submitter's
`formtarget` overrides the form target, including an empty override selecting the current tab.
Other ASCII names target current-window named tabs, reusing when present or creating when absent.
Non-ASCII or whitespace-bearing targets remain visibly rejected. Target errors are separate
from other form errors: an invalid submitter affects only its own activation, and a
supported submitter override can replace an unsupported form/base target. Target checks
precede validation and value serialization; destination policy checks precede new-tab
creation. New-tab form preflight uses the source's shared HSTS store before checking
downgrade/fixed-origin policy, and the destination loader rechecks initial/redirect
policy without rebinding the document origin. Custom `IPageSource` implementations
inherit conservative initial checks through `ValidateNavigationTarget`; sources that
upgrade HTTP must explicitly provide equivalent HSTS-aware preflight.

Supported controls with a `form` attribute use the first element in tree order
with the exact matching `id` when that element is a `<form>`; otherwise they
have no owner and do not fall back to an ancestor. Controls without `form` use
their nearest ancestor form. Associated controls are submitted in document
tree order, including controls before or outside the form element. Visible,
enabled supported controls can also be focused or activated through visible text
in an explicit `<label for>` or the first supported labelable descendant of an implicit label. Nested interactive descendants remain independently clickable;
label activation emits no DOM form events. Label hit regions are bounded to 64
rectangles per control and 4096 per frame. A fieldset's `form=` owner does not transfer its descendant controls; each control keeps its own owner. Descendants
of disabled fieldsets are disabled except controls inside each fieldset's first
`legend` child; the inherited state prevents focus, validation and successful
submission, and nested fieldsets apply independently.
Form-associated `<output>` elements are not submittable controls; their rendered
content is omitted from browser form-control metadata and GET entries. `<input
type="button">` and `<button type="button">` are likewise non-submittable inert
controls: they are reported with kind `inert`, use their `value` or text content as
their label respectively, are focusable by pointer and Tab, and are painted by the
shell overlay. Activation never submits or navigates, and these controls do not
contribute GET entries or implicit-submission button counts. With script opt-in,
primary press/release on the same enabled button, Enter or Space dispatches one
trusted bubbling cancelable plain `click` Event; listener mutations repaint the
retained document. Static pages dispatch no event. There is no `onclick`, and
the input variant has no default label. `type=image`/`file`
remain unsupported.

Visible failures, without navigation and keeping the committed page: a form with
`method` post/dialog, unsupported `enctype`, unsupported named or non-keyword target
(including inherited `<base target>` or the selected `formtarget`), non-UTF-8 `accept-charset`, unsupported `form=` ownership on object, submitter overrides other than `formaction`, `formtarget` and `formnovalidate`, unsupported input types, invalid email/address-list, URL or number values, and reversed numeric bounds,
unsupported/empty `dirname` or non-LTR directionality, select `size` above 12 (including `+`-prefixed sizes above 1) or a zero single-select size, optgroups and unsupported select content,
`object` controls,
`datalist` controls, invalid/unsupported action schemes,
unsupported document encodings, HTTPS form downgrades not upgraded by HSTS,
required empty fields, edited too-short/overlong values, pattern mismatches,
unsupported pattern syntax, or query/URL limit overflow. Form-level `novalidate` and a selected submit button's `formnovalidate` skip supported constraint checks; address/scheme and origin protections still apply. `formaction` is supported, while the other submitter overrides remain unsupported.
There is no POST, constraint-validation UI, `SubmitEvent`/submitter exposure,
`keydown` events, `requestSubmit`, script submission, autofill, IME preedit, or
clipboard selection range support.
The trusted click path hydrates and reconciles only supported script-visible
value/checked/select state; its exact subset and stale-delta rules are in the
[scripting guide](scripting.md#typebutton-activation). Text edits emit `input`
only after an actual value change and `change` on blur; changed checkable/select
selections emit `input` then `change` on commit. Pristine text/search/tel/url/
password values follow the `value` attribute, and pristine textarea values
follow descendant text; script assignment and shell edits establish dirty
ownership, which the existing validated reset identities clear when applying
reset defaults. For opted-in pages, enabled submit-button pointer/Enter/Space
activation dispatches trusted `click`, validates the resulting staged state in
the browser, then dispatches a trusted bubbling/cancelable plain `submit` Event
at the current form owner. Canceling click suppresses validation and submit;
canceling submit suppresses navigation. Successful handler mutations remain
visible after repaint when either default is canceled or validation blocks
submission. An allowed event continues through the existing bounded GET
submission path. This does not expose `SubmitEvent` or `submitter`, nor enable
`requestSubmit`, script submission, POST, or `FormData`. Other input
types/sanitizers, `.defaultValue`, checked/selected dirty state, broader reset
semantics, and `beforeinput` remain deferred.

## Navigation and page policy

Response `Content-Security-Policy` parsing has a bounded header-only foundation
(spec ID `csp3`). It recognizes `default-src`, `script-src`, `script-src-elem`,
`style-src`, `style-src-elem`, `style-src-attr`, `form-action`, and `base-uri`
source lists containing `'none'`, `'self'`, exact HTTP(S) origins,
`*`, HTTP(S) DNS host sources (including wildcard subdomains), the
`data:`, `http:`, and `https:` scheme sources for resources, strict nonce
sources, and SHA-256/384/512 hash sources for inline script/style elements.
The `http:` source also matches HTTPS resources as a secure upgrade; `https:`
does not match HTTP resources.
Nonces match exactly; hashes match the exact parsed element text encoded as
UTF-8; policies intersect. Explicit `'unsafe-inline'` allows inline elements
and style attributes only when that source list has no nonce or hash sources.
The first duplicate directive wins, unsupported
directives produce diagnostics, and unsupported source expressions fail visibly.
Wildcard host sources such as `https://*.example.test` match subdomains but not
the apex host. Exact DNS host sources such as `https://cdn.example.test` match
only that host. Omitted ports match only the scheme's default port; numeric and
`*` port parts are supported. DNS host sources support exact path matching and
trailing-slash directory prefixes, comparing percent-decoded path segments only
for the initial URL; CSP3 ignores source paths after a redirect.
The bare `*` source matches HTTP(S) URLs and URLs using the protected document's
scheme; it does not match unrelated schemes. Paths on IP-literal sources and
non-root query/fragment components remain unsupported.
`form-action` checks the bounded GET form submission target before serializing
query values; it does not fall back to `default-src` and does not restrict links
or address-bar navigation.
`base-uri` checks the first usable `<base href>` against its own source list,
without `default-src` fallback. A blocked base falls back to the final document
URL consistently for browser stylesheet/import discovery and renderer link/form
resolution. The browser sends only this bounded base-URL snapshot to renderer
workers (IPC v42); later script mutations to `<base href>` do not change the
snapshot in this subset.
Inline script and style elements need a matching nonce or content hash, or
non-overridden `'unsafe-inline'`, when an applicable source list is present.
`style-src-elem` governs inline style elements and linked/imported stylesheets,
falling back through `style-src` to `default-src`. `style-src-attr`
independently governs style attributes with the same fallback; matching hashes
require `'unsafe-hashes'`. Nonces never apply to style attributes.
HTTP and HTTPS main-document navigation requests send
`Upgrade-Insecure-Requests: 1` on each request hop, including redirects. HTTPS
navigation sends it on all hosts without consulting a preload list; subresources
do not carry the header. This request signal does not by itself upgrade a URL or
authorize a destination.

The valueless `upgrade-insecure-requests` directive (source ID
`upgrade-insecure-requests`) rewrites HTTP linked/imported stylesheet URLs to
HTTPS before CSP, fixed-origin and bad-port checks, including each redirect.
The development shell also upgrades HTTP GET form actions and same-origin
page-initiated HTTP link targets, including redirects, before applicable
`form-action`, page-navigation authorization, downgrade and bad-port checks; an
explicit HTTP port 80 maps to HTTPS's default port 443, while other explicit
ports and URL components are preserved. Cross-origin link navigations are not
upgraded (forms are the exception). Explicit address-bar navigations and other
request types do not inherit the page's upgrade policy.
`script-src-elem` governs script checks with fallback through `script-src` to
`default-src`; it is checked before each browser-brokered external classic
script request and redirect. The policy checks linked stylesheets and CSS imports against the effective
`style-src-elem` source list before each browser-owned request and redirect; the
existing stricter same-origin HTTP(S) stylesheet rule remains in force.
Event-handler and `javascript:` hashes, meta policies, report-only mode,
malformed wildcard forms, other scheme sources, reporting, frames, and the remaining
directives are deferred.

Page-initiated link and form navigation to `file:` and `data:` URLs is blocked;
explicit address-bar navigation remains available. This prevents page content
from choosing privileged local-file loading or constructing navigable `data:`
documents through the broker. Local `file:`
documents also cannot initiate HTTP(S) link or form navigation, preventing an
untrusted local page from sending form values to a remote endpoint. Forms in
opaque `data:` documents also block HTTP submissions (subject to a prior HSTS
upgrade), and block HTTPS form submissions as well because their origin is
opaque. HTTP(S) documents may submit forms to a cross-origin HTTP(S) action only
through trusted shell activation; HSTS resolves the effective target before its
origin is fixed across redirects. Trusted HTTP(S) link activation uses the same
effective-target preflight, then reauthorizes every HSTS-resolved redirect
through the browser-owned loader, including links from opaque `data:` documents
to HTTPS. Forms remain fixed to their authorized action origin so query data is
not forwarded by a redirect. HTTPS and opaque documents continue to reject
unupgraded HTTP targets.
Users can still enter an explicit URL in the address bar. These are narrow
guards, not filesystem sandboxing: locally selected file documents remain
privileged/trusted content, and there is no general origin/CORS/CSP or local-file
isolation policy yet.

BrowserController owns independent per-tab IPageSource/IPageRenderer instances.
GetPageSource uses a separate ResourceLoader per tab, with **4 MiB responses**,
existing redirect/deadline limits and cookies **off**. Fetch is asynchronous;
completion is observed in the main-thread pump. In single-process mode,
DOM/style/layout, HarfBuzz and Skia run on a dedicated renderer-owner thread;
the browser pumps asynchronous load/render replies, including while external
classic scripts pause parsing for a browser-owned asynchronous fetch. In
multiprocess mode those operations run on each worker's main thread and script
fetches use bounded request/response IPC. SDL and chrome stay on the browser UI
thread in both modes.

Only `text/html` is accepted, except that explicitly selected local files
without MIME metadata are treated as HTML. There is **no MIME sniffing**.
The same tab loader also fetches supported linked stylesheets before publication
(see the stylesheet policy below); a stylesheet failure fails the navigation.
Decoding uses `HtmlEncodingSniffer`: a BOM first (even when the Content-Type
charset is unknown), then a valid MIME charset, then the HTML prescan of the
first 1024 bytes (`<meta charset>`, `http-equiv` pragma, XML declaration), then
explicit UTF-8 fallback. The diagnostics name the chosen source, declaration
offset, confidence and ignored labels. Unlike the spec, an unknown Content-Type
charset without a BOM still fails visibly instead of falling through to the
prescan. There is no statistical/locale sniffing or reparse when the tree
builder sees a later declaration. Unsupported MIME fails visibly. HTTP error-status HTML
can render; status codes and transport diagnostics remain visible.

`LoadedPage.Origin` is associated with the **final response URL**, after redirects.
Tuple identity comes from that URL; every new opaque document gets a distinct
identity even when the same `BrowserUrl` is reused for reload or another tab.
The retained document and ordinary metadata record copies preserve identity.
URL and origin are get-only to prevent `with { Url = ... }` from leaving a stale
origin; a changed URL requires a new document.

`BrowserTab.Origin` is the browser-owned **committed origin**: read-only to
callers, null until the first successful publication, and set by
`BrowserController` only in the same UI-pump step that publishes the
document's page, history entry and retained document, after rendering and
`IPageRenderer.CommitDocument` succeed. A pending, stale or superseded load or
render, a load/render failure or a rejected commit leaves the previous origin
(or null). Retained resize and tab moves keep the same instance; reload or a
new data/file document publishes a new opaque identity; tuple navigations
update to the final URL's origin. A renderer crash keeps the committed origin
until a fresh load succeeds. The origin is never derived from the worker. This
is identity only: it does not authorize requests. Page-initiated URLs matching
`about:blank` inherit the initiating committed origin; browser-UI `about:blank`
loads get a fresh opaque origin. The selected origin is stored with the bounded
history entry and retained across reload/traversal. Page-created blank
documents also snapshot the initiator renderer's effective document base URL;
the browser carries that distinct `AboutBaseUrl` through navigation, history,
reload and traversal. The renderer reports its effective base (including a
first usable `<base href>` and bounded parser-script changes) to both local and
process callers. Missing renderer metadata blocks the page-initiated blank
navigation rather than guessing from the response URL. Address-bar/UI blank
navigation retains its opaque-origin behavior and has no inherited base
snapshot. Same-document fragment entries retain the blank document's snapshot.
Sandbox-origin selection, other inherited contexts, same-origin/CORS/CSP
enforcement, site isolation and production navigation policy remain
unimplemented; explicitly selected
development navigation is unchanged.

**Origin-isolated navigation renderers.** `BrowserController` accepts an
optional `isolateOrigins` policy (`IsolatesOrigins`); low-level/test controllers
default to one renderer per tab. `DevelopmentShell` always enables it when a
renderer path is set, so every multiprocess CLI mode (confined or explicitly
unsandboxed) rotates renderers with no opt-out. After loading, the authoritative
final `LoadedPage.Origin` is compared with the committed document origin via
`SecurityOrigin.IsSameOrigin` (never serialized `null` or the requested URL):

- the first document uses the tab's pristine renderer; once any content has
  been sent to it (even a canceled or failed render) it is no longer pristine;
- same-origin tuple navigations, reloads and traversals reuse the committed
  renderer; new opaque documents (including browser-UI `about:blank`, data:,
  file: and reloads of those) and cross-origin documents get a new factory
  renderer before content is sent. Page-initiated `about:blank` inherits its
  creator's origin and is same-origin with that document;
- the candidate is owned by the pending operation. The old renderer, document,
  title, origin, history and pixels stay published until the candidate's
  `RenderAsync`, `CommitDocument` and the history commit all succeed; then the
  candidate is promoted and the previous renderer disposed in the same pump step;
- factory, render, commit or history failures, cancellation, stale/superseded
  completions and tab/window/controller close dispose the candidate without
  touching the committed renderer. Retained resize always uses the committed
  renderer and never rotates or reruns scripts. Only the committed renderer's
  `TakeFailure` is polled, so crash recovery restarts that renderer.

This is strict per-origin top-level navigation rotation only: there is no site
computation, cross-site frame isolation, sandbox or other inherited-origin
selection, browser-wide same-origin/CORS/CSP policy or production request
authorization.

The shared VisualWeb.PageRendering StaticPageRenderer collects connected embedded `style` blocks
and supported linked stylesheets in document (cascade) order, taking style child text. Inline attributes also participate.
Leading `@import` rules using a string or `url()` are expanded at
their cascade positions, including nested imports. Optional media lists containing
exact `all`/`screen`/`print` media types are supported for imports and stylesheet
media attributes; conditional/layer imports and late imports fail explicitly.
Named stylesheet sets, non-CSS types and media outside that exact subset fail
explicitly. Media lists that omit `all` and `screen` are ignored by this
screen-only renderer: they neither
fetch a linked print stylesheet nor apply an embedded print style block or
its imports. Nested CSS `@media` groups also support empty or exact
`all`/`screen`/`print` lists, preserving cascade order and skipping print-only
contents; nested imports are never fetched. Compound media queries remain
unsupported and fail visibly.

Bounded linked and imported stylesheets are brokered by the browser, never by renderers.
`GetPageSource` parses the decoded document with the renderer's exact parser
options (bounded managed parsing in the browser process, for discovery only),
then fetches each supported classic `link rel=stylesheet` (tokens ASCII
case-insensitive; `href` resolved with Core.Url against the document base URL,
using the final response URL as fallback)
through the same tab-local `ResourceLoader`, sharing the shell session HSTS store,
before the document is published. Requests keep cookies disabled and the bad-port
and HSTS checks. HTTP(S) stylesheets must remain same-origin with the final
document URL across every redirect; cross-origin requests and redirect targets,
including imports, fail before the request is sent. This intentionally rejects cross-origin CSS
loads that ordinary HTML permits. HTTPS documents also block HTTP stylesheet
URLs and HTTPS-to-HTTP redirects before the downgraded request is sent. This
narrow policy applies to linked and imported stylesheets; it is not a general
mixed-content policy. HTTP(S)
documents can load same-origin HTTP(S) and data URLs; `file:` and opaque `data:`
documents can load only data URLs. This prevents local/opaque page content from
using the privileged browser broker to access additional local files or trigger
network requests. This is a narrow stylesheet policy, not general request authorization. Links
without a nonempty `href` create no sheet, as in HTML.
Alternate/titled/disabled links, `media` other than absent/`all`, `type` other than
absent/empty/`text/css`, `crossorigin`, `integrity`, `referrerpolicy`, the obsolete
`charset` attribute and unsupported schemes fail navigation. The first `<base href>`
resolves relative stylesheet URLs; invalid, `data:`, and `javascript:` base values
fall back to the final response URL. Cross-origin destinations remain blocked before
request, even when introduced by a base URL. Each linked or imported response
must be 2xx `text/css` (no sniffing or quirks-mode fallback), at most 1 MiB of body bytes and 256 Ki decoded characters.
Decoding follows the CSS fallback encoding order (BOM, Content-Type charset,
exact `@charset "…";` prefix with UTF-16 mapped to UTF-8, document encoding).
A valid leading `@charset` marker is consumed as an encoding signature before
CSS parsing; unknown labels fail instead of falling through. The browser recursively
loads unconditional imports from both embedded and linked sources; relative imports
use the final URL of their containing stylesheet, and cycles are bounded by the
unique-URL limit. At most 32 unique linked/imported URLs, with a 1 MiB UTF-8 JSON
budget for the whole collection, are published on `LoadedPage.Stylesheets` as data
only (request URL, final base URL and decoded text; no headers, DOM or capability).
Any stylesheet failure fails the whole navigation,
so the committed document, frame, history and origin are retained and no partial
document is published. Cross-origin candidates receive only this data, never
fetch authority. Renderers look up each link's resolved URL and fail
visibly when a link added or changed by an enabled inline script was not provided.
Conditional/layer/late `@import`, `url()` resources, fonts, images, CORS/SOP and
general mixed-content policy for other subresources remain unimplemented; the narrow HTTPS stylesheet downgrade
guard does not provide those policies. Caching remains unimplemented; unsupported CSS
still yields diagnostics that fail layout.
Scripts are inert by default; the explicit
`--enable-inline-scripts` phase-11d option executes bounded inline and
browser-brokered external classic scripts as the parser reaches them, before
parsing continues. See the
[scripting guide](scripting.md) for exact classification, limits and deviations.
Its phase-11e bindings also allow bounded attributes and node creation/mutation;
new inline styles and tree edits participate in the post-script paint pass,
but inserted script elements never execute.
Phase 11f enables finite native Promise/queueMicrotask checkpoints between
classic scripts and before paint, sharing task deadlines and DOM/queue budgets.
Callback failure rejects navigation; retained resize never reruns jobs.
There is no HTML event loop; only bounded page-event host retention below persists.
Phase 11g also enables bounded synchronous synthetic Event/EventTarget dispatch
and Node/document capture/target/bubble listeners. Caught listener failures
still reject navigation. No automatic input/load events or `on*` handlers run.
Phase 11h runs finite loading/interactive/DOMContentLoaded/complete readiness
and readystatechange events before paint, with native checkpoints between
stages and shared navigation budgets. Listener failures preserve the published
page; retained resize never repeats lifecycle. The initial scripts are
parser-blocking, but this finite lifecycle remains an approximation, not the
complete HTML scheduling model, a full Window interface, or Window/load support.
Phase 11i exposes bounded querySelector/querySelectorAll and Element
matches/closest. Static list wrappers retain node identity; query-driven
lifecycle style/title changes participate in paint and retained resize.
Scoped `:scope` queries and root-scoped `:scope` stylesheet rules feed the same
lifecycle paint/retained resize path; selector failures stay transactional.
Filtered `:nth-child`/`:nth-last-child` queries and stylesheet rules also feed
that path in local and process rendering, with strict-list failures preserving
the committed document and exact retained pixels.
Phase 11j adds className/live classList; lifecycle token mutations feed CSS
queries and class selectors before paint, with transactional page failure.
Phase 11k adds bounded live tree inspection/navigation for lifecycle callbacks;
failed inspection cannot publish a candidate or displace retained DOM.
Phase 11l adds reflected IDs and attribute toggles that feed lookup/selectors
before painting, retaining the same transactional navigation behavior.
Phase 11m allows bounded in-place style/title CharacterData edits during
lifecycle; text identity and retained DOM resize remain unchanged.
Phase 11n allows bounded style/title Text splitting during lifecycle;
retained resize uses both resulting nodes without script reexecution.
Phase 11o allows bounded lifecycle Node normalization with atomic subtree
preflight, surviving Text identity and detached suffix data preservation.
Styles/title are recomputed before paint; retained resize never renormalizes.
Phase 11p lets lifecycle scripts compare live DOM structure via bounded
isEqualNode, without changing publication, retained DOM or script scheduling.
Phase 11q exposes readonly Node/Element metadata for lifecycle scripts,
preserving bounded string outputs, owner identity and transactional resize.
Phase 11r allows ordered attribute snapshots/presence checks in lifecycle
scripts, without changing stylesheet discovery or retained resize policy.
Phase 11s allows comment/instruction creation and target inspection in lifecycle
scripts. They are inert non-Text barriers, excluded from stylesheet/title text;
no pseudoattribute reactions, loading or dynamic script scheduling is added.
Phase 11t allows lifecycle self-removal of style/title nodes. Discovery and
paint use the final live tree; failed candidates retain the committed DOM,
and resize still recomputes without reexecuting scripts.
Phase 11u lets lifecycle scripts inspect document.doctype and its readonly
name/public/system identifiers. Existing parser legacy-mode rejection,
no identifier fetching and transactional/retained rendering remain unchanged.
Phase 11v allows lifecycle scripts to deep-clone style elements and insert
them into the live tree; detached clones have no style effect until insertion.
Cloned script elements remain inert; dynamic insertions do not schedule scripts.
Pass 5 retains each opted-in document's renderer-local host/listeners. Primary
pointer activation (press/release on the same anchor) dispatches a trusted
bubbling, cancelable `click` Event at that anchor, repaints the retained DOM and
follows the link only if not canceled. IPC v42 introduced `click`/`click-result`;
v43 adds a required bounded `LinkEventType` (`click` or `auxclick`) on requests.
Only document ID, link index, destination URL, event type and a canceled flag cross
the worker boundary. Failures and the shared 1024 link-event-per-document bound
invalidate the host, keep the previous frame and require reload. Static mode is
unchanged. Pass 6 extends dispatch to focused-link Enter, Shift+Enter and Ctrl+Enter;
these remain click events (no keyboard events are synthesized), and cancellation
suppresses the matching navigation/tab default. Pass 7 adds click dispatch before
opted-in Ctrl+primary background-tab activation. Pass 8 adds opted-in middle-pointer
`auxclick` before the active-new-tab default; cancellation prevents tab creation.
Both types use plain Events without PointerEvent metadata. See the
[scripting guide](scripting.md#focused-link-click-dispatch-pass-6).
Phase 4 adds the same plain click for enabled rendered `type=button` controls,
including outside forms, using a distinct data-only IPC request. Focus blur/focus
events precede pointer clicks; stale, disabled or changed targets are rejected.
IPC v57 carries bounded `input`/`change`/`submit` control-event requests and
validated state deltas. The submit activation nonce and pending continuation are
renderer-local; the browser sends the matching continuation/cancel request over
IPC. The browser serializes per-tab event operations and retains user edits
across intervening same-document cancellations. IPC v54 hydrates bounded
script-visible value/checked/select state before click
dispatch and reconciles validated deltas after successful repaint. Stale
incompatible controls (and a radio group whose membership changed) are dropped;
the remaining batch applies atomically. IPC v55 adds the bounded reset-control
click/reset sequence; submit click behavior and
type=button default action is added.
Engine.Content's new RenderParsed entry point keeps this collection policy
outside the engine pipeline and avoids parsing twice. GET/MIME/decoding remains
browser-owned in both modes.
Browser GET navigation inherits Engine.Net Fetch bad-port blocking: HTTP(S)
addresses or redirects to a blocked port (for example `:6000`) fail with a
visible tab error and keep the committed page, history and origin. There is no
bypass flag; see the [networking guide](networking.md#fetch-bad-port-blocking).

Existing HTML/CSS/text/layout/paint subsets remain enforced. **The shell
does not override author CSS to make unsupported pages appear successful.**
Adjacent block-sibling and eligible first/last block-child vertical margins
collapse. The welcome page also overrides bold/italic UA defaults for the
configured regular face. Unsupported executable script features in opt-in mode, layout algorithms, CSS diagnostics and
paint features remain errors. See [HTML](html-dom.md), [CSS](css.md),
[text/layout](text-layout.md) and [painting](painting.md).

Successful load **and rendering** commit history, final redirected URL, title
and current frame atomically. Failure preserves the old document/frame and
history index; the address retains the attempted URL, with a red error status
and stderr diagnostic. Reload replaces the current entry rather than appending. A
new successful navigation discards the forward branch. Back/Forward between
entries created by local fragment navigation retains the current document and
restores the target fragment scroll without loading; traversal to another document
refetches/rerenders it at that entry's saved, extent-clamped scroll position. There
is no bfcache, iframe history, History API or session persistence.

New loads cancel previous loads/renders for that tab. Generation checks prevent late
stale results from replacing newer content; closing a tab cancels its loads
and disposes its loader and local font owner or worker process. Minimized/too-short windows defer
completed page rendering until a usable viewport exists. Static-mode resizing rerenders
the retained decoded HTML; opt-in scripting retains the committed mutated DOM
and never reruns scripts on resize. Neither refetches. Worker loss requires
explicit reload for scripted pages; unsupported resize output
is reported and stale-size frames are not presented.
Oversize windows receive an explicit title/stderr framebuffer-limit error;
they pause presentation/loading completion until resized smaller without
terminating other windows.

Chrome is rendered separately from page styles and composed with the current
page frame below its 120-logical-unit header. Physical sizes match each native
surface exactly, including fractional pixel density: a division/multiplication
round-trip is rounded down by one double ULP only when needed to prevent
`ceil` creating a spurious extra pixel. Pointer targets use native logical
coordinates, not physical framebuffer coordinates.

## Limits and trust boundary

| Shell limit                                             |   Default |
| ------------------------------------------------------- | --------: |
| Windows                                                 |         8 |
| Total tabs                                              |        32 |
| History entries per tab                                 |       128 |
| Typed address UTF-16 characters                         |      8192 |
| Pending loads, including canceled ones not yet finished |        64 |
| Frame pixels per page/window                            | 4,194,304 |
| Response bytes per tab load                             |     4 MiB |

History evicts the oldest entry at its configured count limit. Other limits
fail explicitly. Engine stage budgets still apply separately; these are not
a single process-wide memory bound. Only the current decoded HTML and frame
are retained per tab; parsed DOM is retained in the renderer for scrolling/resize,
with at most one unpublished candidate alongside the committed document.
Render-stage objects are not shared between tabs or retained as a history cache. Font owners and loaders are
tab-local, while immutable configured font file paths and the chrome renderer
are shell-level resources.

Page interaction is a bounded shell-owned subset. Textual links support the
pointer, keyboard traversal, focus and target behavior described above. Simple
GET forms and the listed controls use browser-owned focus, editing and
submission; they do not receive DOM form or input events. Visible shaped text
supports bounded drag/double/triple-click selection, keyboard extension and
clipboard copy; editable address and supported text fields also support
bounded selection and replacement. Vertical document scrolling is available
through wheel/keyboard input and the browser-owned scrollbar; horizontal root
scrolling is available through horizontal/shift-wheel, Left/Right and its
browser-owned scrollbar. These features do not provide general DOM focus
management or general pointer, keyboard or input dispatch. On opted-in pages,
a shell-owned change between existing rendered links or visible enabled
supported controls dispatches trusted `blur` then `focus` plain Events,
including pointer focus, sequential Tab/Shift+Tab traversal and transitions
between page targets and browser chrome. They are non-bubbling, non-cancelable
and composed; they are not `FocusEvent` instances and do not expose
`relatedTarget`, `activeElement` or automatic DOM focus management. OS-window
focus is excluded. Trusted `click`/`auxclick` dispatch remains limited to the
link activations described above.

General CSS overflow semantics beyond the documented nested-wheel subset,
horizontal scrolling, downloads, persistent
sessions, complete browser history, page storage, images and media remain
unsupported. Parser-blocking classic page scripts remain explicit opt-in, not a full
event loop. Native page crashes can terminate the entire shell in single-
process mode; multiprocess mode contains worker failures to their tab.
Browser-native chrome/platform crashes remain shell failures. Supported
renderer confinement and bounded origin/CSP/CORS measures do not establish
production-safe browsing: general request authorization and full web security
policies remain unfinished. Do not infer those guarantees from process
separation; see the [remaining-work tracker](../plans/Missing.md).
General DOM focus beyond rendered links and visible enabled supported form
controls remains unavailable.

## Validation

```sh
dotnet test tests/VisualWeb.Browser.Tests/VisualWeb.Browser.Tests.csproj
dotnet run --project src/Apps/VisualWeb.Browser -- \
  --development-single-process --allow-unsandboxed-development --font tests/Engine.Text.Tests/Data/NotoSans.ttf \
  --smoke --backend dummy
dotnet run --project src/Apps/VisualWeb.Browser -- \
  --development-single-process --allow-unsandboxed-development --font tests/Engine.Text.Tests/Data/NotoSans.ttf \
  --smoke --backend x11
```

These explicit unsandboxed opt-outs are only for trusted offline development
fixtures; `--smoke` itself never bypasses confinement. To exercise the required
profile, use normal `--multiprocess` with `--renderer` as in the platform guides.
Smoke checks use hidden native windows and offline HTML data URLs. They
verify actual SDL surface pixels, keyboard shortcut routing/address focus,
tab/window lifecycle, moved identities and back/forward history. `--backend
dummy` and `--skip-text-input` are restricted to smoke mode; the latter is
an explicit exclusion for compositors lacking text-input support, not a
claim that keyboard/IME works. `--url` is disallowed in smoke mode to preserve
offline deterministic input.

Every CLI `--smoke` backend buffers host wall-clock timing records and writes
them to stderr after operation handling and shell/window-system cleanup;
ordinary CLI and library callers do not enable them by default. For example:
`smoke-timing phase=smoke.new-tab renderer=0 request=0 ms=123.456`.
Each record has exactly the named phase, numeric renderer and request IDs, and
invariant-culture milliseconds with three decimal places. Zero means not
applicable. IDs are local to one diagnostic sink, not OS process IDs; a new
worker lifetime gets a new renderer ID. Windows smoke additionally records
aggregate staging counts/bytes, never page paths, HTML, URLs or secrets. Other
existing diagnostics may still appear.

Phases include `cli.parse-preflight`, `cli.total`, `shell.window-system`,
`shell.construct`, `smoke.open-window`, `smoke.run`, `smoke.initial-page`,
`smoke.new-tab`, `smoke.navigate`, `smoke.presentation`, `smoke.back`,
`smoke.forward`, `smoke.window-tab-lifecycle`, `shell.dispose` and
`shell.window-system-dispose`. Presentation work occurs in shell ticks during
the preceding waits; `smoke.presentation` times the subsequent pixel checks.
Scopes emit on failure where entered, including cleanup; they do not imply
success. Measurements are elapsed wall time, not CPU time. Nested scopes and
asynchronous work overlap, so their durations cannot be summed.
Recording uses a sealed, thread-safe data-only buffer with 4,096 preallocated
timing slots and 4,096 aggregate inventory slots, and no caller callbacks or
writers. A separate 4,096-slot store holds fixed-code startup diagnostic errors.
Overflow in any record kind is latched during recording and reported
as an explicit error on export, not silently truncated. Export takes a
snapshot of completed records rather than awaiting still-running scopes.
`SmokeTimings.WriteTo` formats invariantly regardless of the
writer's culture, and propagates writer/capacity errors. It retains no writer;
library callers must export outside resource-ownership and exception-unwinding
paths and serialize exports to their writer. CLI export runs after handled
failures, but is bypassed for an unexpected escaping exception to avoid masking
that exception. A killed/hung browser cannot export its buffered diagnostics.
See [renderer timings](renderer-processes.md) for worker and Windows stages.

For Windows confined and explicitly unsandboxed worker launches, the same
opt-in enables the private `--smoke-startup-timings` worker argument.
Required Linux sandbox bootstrap launches do not receive this argument;
host Hello measurements still apply there. The argument is not a browser CLI
option, script policy, or a confinement opt-out. Ordinary no-timings launches
do not request or parse worker startup batches.

The worker writes two invariant-culture stderr lines after writing its normal
Hello message:

```text
smoke-worker-startup v=1 managed-ms=... confinement-ms=... renderer-ms=... hello-ms=...
smoke-worker-startup-end v=1
```

The fixed, ordered fields measure managed argument preflight, confinement
verification, static renderer/font construction,
and the Hello write. They contain no paths, page content, URLs, environment
values or OS process IDs. The host exports validated durations as the existing
`smoke-timing` schema with phases `worker.managed-preflight`,
`worker.confinement-verification`, `worker.renderer-construction`, and
`worker.hello-write`, using the owning renderer ID and request zero.
`renderer.hello-receive` and `renderer.hello-validation` subdivide the existing
host `renderer.hello` measurement. Scopes are not proof of a successful
handshake; an intentionally closed startup need not complete its batch.
After a successful Hello, collection waits for a terminal batch/error/EOF
outcome under the existing exchange deadline. A missing or unterminated partial
batch at that deadline is explicitly reported; intentional startup cancellation
does not report an incomplete batch as an error.

Parsing retains at most 256 characters of a line, accepts only the versioned
fixed batch and finite durations from zero through 86,400,000 milliseconds,
and continues draining stderr
after invalid or overlong input. Ordinary diagnostics retain the existing
8192-character tail. Invalid startup input is reported without echoing it as
`smoke-diagnostic-error renderer=... code=...`, with a fixed
`worker-batch-malformed`, `worker-batch-duplicate`, `worker-batch-overlong`,
`worker-batch-partial`, or `worker-batch-missing` code, at most once per worker.
Connection disposal makes the parser terminal, cancels its read and retains
synchronous native cleanup outside the renderer lock. The optional subsequent
stderr-drain join has a separate one-second bound, not a new startup/render
deadline. Exceeding it reports `worker-drain-timeout` rather than waiting
indefinitely; late reads cannot publish more startup records. This does not
claim that every native Windows synchronous read is interruptible. Diagnostic
error rows mean the collection is invalid or incomplete, even if the page
operation itself succeeded.
Worker durations and host wait durations use independent measurements;
subtracting them does not establish a precise IPC, scheduling, or runtime-host
gap. The first worker timestamp follows the initial flag scan; pre-managed
startup is not measured. Stdout framing/messages, native
resource ownership, confinement and configured deadlines are unchanged.

When Windows smoke diagnostics are enabled, the existing enclosing
`windows.copy-runtime` record is preserved and is accompanied by three fixed
aggregate phases for each component: `windows.copy-runtime.hostfxr`,
`windows.copy-runtime.shared-runtime`, and `windows.copy-runtime.dotnet`, each
with `.copy` and `.metadata` records. The component aggregate is its complete
wall-clock interval; `.copy` sums only the actual `File.Copy` calls, while
`.metadata` sums the named directory creation, enumeration, attribute and
optional file-length operations performed while staging that component. These
named-operation sums are disjoint, but do not account for path construction,
inventory bookkeeping or other traversal/instrumentation overhead. Therefore
neither subtracting copy time from a total nor adding the component records is
a measure of metadata or of the enclosing phase. Component records share the
renderer ID with the enclosing Windows stages. A failed component still
reports its attempted intervals; later components are not attempted. With
diagnostics disabled there are no new timestamps, length reads or traversal.

Windows smoke exports also include one aggregate per renderer lifetime, for
example:
`smoke-inventory v=1 renderer=1 units=files,bytes app-files=91 app-bytes=... app-non-rid-files=... app-non-rid-bytes=... app-active-rid-files=... app-active-rid-bytes=... app-other-rid-files=... app-other-rid-bytes=... app-symbol-files=... app-symbol-bytes=... runtime-files=... runtime-bytes=...`.
File/byte pairs count files successfully staged from the app tree and runtime
tree (host/fxr, selected shared runtime, and `dotnet.exe`). App partitions
`non-rid`, `active-rid`, and `other-rid` are disjoint and sum to the app total.
The `.pdb` symbol pair is an explicitly overlapping subset of those app
partitions. Other RID assets are only classified by RID; they are not asserted
to be unused fallback assets. Counts come from the existing copy traversal,
which skips reparse points; there is no separate inventory walk. The optional
inventory path reads file lengths during that traversal; when diagnostics are
disabled there is no inventory metadata read. Inventory output contains no
paths or file contents. The `units=files,bytes` schema is versioned separately
from the unchanged `smoke-timing ... ms=...` format.

The [browser suite](../tests/VisualWeb.Browser.Tests/) exercises exact history/
limits, failed and stale navigation, close/move lifecycle, MIME/encoding and
stylesheets, actual native CPU frames, physical density composition and
address/button events using a fake window system. Ordinary tests do not
initialize displays or contact remote hosts.

Official references use the independently refreshed [cache](standards.md):
`html` style-block/session-history sections, `url`, `encoding`, `mime-sniffing`,
`fetch`, CSS documents and SDL video/input/surface APIs. No additional live
document fetch occurs during tests.

### Phase-9 validation outcome

Validated on Linux x64: all **36 projects** build and all **11,616 tests** pass,
without failures or skipped cases. Totals: Browser 42, Content 5, Paint 24,
Text 17, Layout 39, CSS 203, HTML 7,202, DOM 17, Core 3,815, Networking 210,
Platform 19 and SpecCache 23. First-party formatting and editor diagnostics
are clean; independently, all **43 cached references** remain fresh.

Actual SDL dummy and X11 hidden-window smoke checks pass with **10 presented
frames each**, including reading the composed blue page pixel from the native
SDL surface. Wayland shell keyboard/IME, Windows/arm64 native execution and
real high-DPI desktop behavior still require suitable target environments;
fractional-density frame composition is covered by deterministic tests, not
claimed as desktop certification.

Phase-10a process-separation results and current totals are recorded in the
[renderer process guide](renderer-processes.md#phase-10a-validation-outcome).
