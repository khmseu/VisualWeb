# What is missing

## Overall assessment

**The architectural foundation is largely delivered, but VisualWeb is still a development browser for a narrow HTML/CSS subset—not yet a general-purpose browser or safe for untrusted websites.**

The biggest remaining gaps are page interaction, real-world standards compatibility, and production-grade security/isolation.

### What already satisfies the original plan

| Original requirement                         | Current state                                                                                                                                                                                                                                                                                                                                                    |
| -------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| C# monorepo with separate browser subsystems | Implemented: platform, core standards utilities, networking, HTML/DOM, CSS, text/layout, painting, scripting, IPC, and applications. See the `project map`.                                                                                                                                                                                                      |
| Encapsulated OS dependencies                 | Implemented through platform abstractions and Linux/Windows backends using SDL. See the `platform guide`.                                                                                                                                                                                                                                                        |
| Tabs and multiple windows                    | Implemented, including tab creation, closing, switching, and moving between windows. See the `browser shell guide`.                                                                                                                                                                                                                                              |
| Isolation between tabs                       | Partially delivered: multiprocess mode has one renderer per tab and committed origin (rotated on cross-origin/opaque navigation), bounded IPC, deadlines, and tab-local crash/restart handling. Browser CLI multiprocess modes require supported OS confinement by default. **Process separation is not complete web security.** See the `process architecture`. |
| Architecture prepared for standards growth   | Present: subsystem boundaries, official-spec references/cache, and targeted conformance fixtures. This is preparation, not comprehensive standards implementation.                                                                                                                                                                                               |

## What is still missing

### 1. Production-safe browsing and stronger isolation

This is the most important gap before accepting arbitrary web content.

**Origin-selection update (2026-10-23):** Page-initiated `about:blank` now
inherits its initiating committed origin, while browser-UI blank loads stay
opaque; history retains the selected origin across reload and traversal. This
narrows the inherited-origin gaps below only for this supported top-level case.
Sandboxed documents and other inherited-origin contexts remain unsupported.

- Security-origin identity is partially implemented: immutable tuple/opaque URL origins and `LoadedPage` origins from the final response URL, with fresh opaque identity per new document and stable identity for retained repaint/metadata copies. Tabs expose a browser-owned committed origin published atomically with successfully rendered documents. Page-initiated top-level `about:blank` now inherits its initiating committed origin; browser-UI blank loads remain opaque, and history preserves the selected origin across reload/traversal. Other inherited-origin and sandbox selection remain missing. Engine.Net has a same-origin restricted GET mode (`LoadSameOriginAsync`) that checks the initial URL and every redirect against a fixed HTTP(S) request origin; the browser applies it to same-origin HTTP(S) linked and imported stylesheets. Cross-origin HTTP(S) linked/imported stylesheets use a bounded credentialless CORS subset: send the document `Origin`, require one final `Access-Control-Allow-Origin` value matching that origin or `*`, and reject redirects that leave the effective initial stylesheet origin. This deliberately restrictive subset is not full Fetch CORS or production-safe request authorization. Top-level navigation remains without general request authorization; the development shell confirms cross-origin page-initiated requests and typed HTTP(S) address-bar requests that differ from the committed document. When no document is committed, every typed HTTP(S) address-bar submission is confirmed before transport. Both Engine.Net entry points (and therefore browser navigation) block Fetch bad ports for HTTP(S) URLs and every redirect hop. Bounded session HSTS is implemented: one memory-only DNS-host policy store per shell session, shared across tabs/windows in all modes, authenticated HTTPS first-header learning and initial/redirect upgrades before destination checks; valid STS fields from public suffixes are rejected with diagnostics using the pinned ICANN+PRIVATE list (including its prevailing-default treatment of single-label hosts such as `localhost`), while standalone loaders opt in explicitly. The final-response CSP subset applies `upgrade-insecure-requests` URL rewriting to browser-brokered linked/imported stylesheet URLs and redirects; shell navigation URL rewriting remains limited to its documented page-initiated cases. Separately, HTTP and HTTPS main-document navigation hops send `Upgrade-Insecure-Requests: 1`; subresources do not. HTTPS navigation always sends the signal without a host-specific preload list. This request signal is not URL rewriting or authorization. It also enforces `form-action` for browser-brokered GET form submissions before query serialization, without `default-src` fallback or affecting links/address-bar navigation. No HSTS persistence/preload, browser-wide same-origin enforcement, full Fetch CORS, general CSP enforcement, general mixed-content policy, or storage partitioning is implemented. HTTPS documents also block HTTP linked and imported stylesheets and downgrade redirects unless an applicable UIR directive first upgrades them.
- Navigation has a development-shell confirmation increment: cross-origin page-initiated link/form destinations and typed HTTP(S) address-bar destinations wait before transport; when no document is committed, every typed HTTP(S) address-bar destination is confirmed because no source origin exists. Automatically started shell HTTP(S) loads, including launch URLs opened through `OpenWindow`, use the same confirmation before their first request, and every redirect hop that changes origin relative to the preceding request prompts separately, including a return to a previously seen origin. The prompt reveals only the destination origin. During page-initiated requests the address bar retains its prior value; address-bar submissions retain the typed destination. The built-in new-tab welcome page is a `data:` URL; other non-HTTP(S) shell navigation and direct low-level `BrowserController.Navigate` calls remain unchanged. This is explicit user confirmation, not production request authorization.
- The non-HTTP(S) exception in the preceding shell summary is refined by the top-level `file:` and `data:` confirmation increments below. The built-in `data:` welcome page and other non-HTTP(S) shell navigation remain unchanged.
- Top-level navigation renderer swaps are implemented: every multiprocess shell mode (confined or explicitly unsandboxed) rotates to a fresh renderer for cross-origin final origins and every new opaque document, transactionally after render/commit/history success, reusing it for same-origin navigation. Page-initiated `about:blank` inherits the initiating origin and can reuse its renderer. Low-level controllers keep the per-tab default. There are no cross-site frames or frame isolation, no site computation, no sandbox or other inherited-origin selection, and no SOP/CORS/CSP or production request authorization.

  The CORS limitation here means general request authorization: the new
  credentialless CORS subset applies only to linked/imported stylesheets and
  does not provide general SOP, CORS or CSP enforcement.

- The CLI secure-by-default renderer milestone is delivered: recommended `--multiprocess` and legacy `--development-multiprocess` require supported confinement before SDL/content/worker startup, without fallback. Unsandboxed execution requires explicit `--allow-unsandboxed-development` trusted-content acknowledgement in a development mode (mandatory for single-process), rejected with normal mode or `--require-sandbox`. `--require-sandbox` remains a redundant compatible assertion; low-level library/test renderer defaults are unchanged. This does not deliver production request authorization or complete web security.
- Native Linux ARM64 confinement is implemented with the same fail-closed namespace/mount/seccomp/cgroup/resource guarantees as x64. The native Linux x64/ARM64 workflow passed on commit `bc22600`, including the full solution tests, confinement/resource-exhaustion smokes, V8 and browser checks ([run](https://github.com/khmseu/VisualWeb/actions/runs/39194869543)); this closes the previously recorded native ARM64 evidence gap. This does not certify desktop Wayland/IME, high-DPI behavior or production-safe browsing.
- A complete pinned Public Suffix List has a bounded immutable matcher for exact, wildcard, exception, IDNA and prevailing-default rules across ICANN and PRIVATE sections. HSTS now rejects authenticated STS fields from public suffixes with a response diagnostic; the list is not used for registrable-domain/site computation or broader request policy.
- The browser/network broker remains privileged; production request authorization is unfinished. Page-initiated `file:`/`data:` links and forms and linked file stylesheets are rejected, while explicit address-bar navigation remains available. Local file documents also cannot initiate HTTP(S) link/form navigation; HTTPS page-initiated links/forms block cleartext requests and downgrade redirects unless HSTS upgrades the destination before transport. Opaque `data:` links block cleartext HTTP navigation and opaque documents cannot submit forms to any HTTP(S) destination. Trusted shell activation now permits HTTP(S) links and HTTP(S) document forms to target cross-origin HTTP(S) destinations. Link navigation reauthorizes every HSTS-resolved redirect through the browser-owned loader; form navigation instead fixes the effective action origin across redirects so query data cannot be forwarded to another origin. HTTPS and opaque documents still reject unupgraded HTTP targets. Custom `IPageSource` implementations that cannot enforce per-hop link authorization, fixed-origin form redirects, or HTTPS downgrade protection fail closed. A bounded final-response CSP parser models intersecting `default-src`/`script-src`/`script-src-elem`/`style-src`/`style-src-elem` policies plus `style-src-attr` style-attribute policy with `style-src` then `default-src` fallback with `'none'`, `'self'`, exact HTTP(S) origins, the bare `*` source (HTTP(S) and the protected document's scheme), HTTP(S) DNS host sources, including wildcard subdomains (not the apex; omitted ports match only default ports, numeric and `*` ports are supported; DNS-host paths support exact and trailing-slash prefix matching on percent-decoded segments only for initial requests, as CSP3 ignores source paths after a redirect; IP-literal paths remain unsupported), `data:`/`http:`/`https:` resource scheme sources (including CSP3's HTTP-to-HTTPS scheme upgrade), strict nonce-source matching, and SHA-256/384/512 hash sources; matching nonces or hashes of exact UTF-8 inline element text or non-overridden `'unsafe-inline'` permit script/style elements, and non-overridden `'unsafe-inline'` permits style attributes; matching hashes also permit exact style-attribute text only with `'unsafe-hashes'` (no event-handler or `javascript:` authorization); inline style elements and linked/imported stylesheet destinations use `style-src-elem` with `style-src` then `default-src` fallback and are authorized before each request/redirect while preserving fixed-origin HTTP(S) stylesheet checks (a same-host request may be upgraded to HTTPS by UIR). `upgrade-insecure-requests` applies only to brokered linked/imported stylesheet URLs and redirects; `script-src-attr`, meta/report-only policies, navigation upgrades and broader directives remain unfinished. Local file and opaque `data:` documents cannot trigger linked/imported HTTP(S) stylesheet requests (`data:` stylesheets require an applicable CSP source list to allow `data:` explicitly); HTTP(S) documents can load only same-origin HTTP(S) linked/imported stylesheets, with cross-origin redirects rejected, plus CSP-authorized `data:` sheets. These are narrow restrictions, not local-document confinement or general request authorization; non-shell initiation and broader SOP/CORS/CSP remain unfinished. Linked stylesheet discovery and CSS `@import` parsing reject `file:` destinations, and HTTPS documents block HTTP linked/imported stylesheets and downgrade redirects unless a UIR directive upgrades the request first.
  In the shell-configured path, page-initiated cross-origin form redirects use these per-hop confirmations instead of silently following or applying the low-level fixed-action-origin form restriction; direct low-level controllers retain their existing restrictions unless given a policy.
  UIR's bounded shell integration upgrades HTTP GET form actions (including cross-origin actions) and same-origin page-initiated HTTP links, including redirect destinations, before applicable `form-action`, page-navigation authorization, downgrade and bad-port checks. Cross-origin link navigations are not upgraded. Explicit port 80 maps to HTTPS's default port 443; non-default ports and URL components are preserved. Form query values are sent only after the existing cross-origin confirmation. Explicit address-bar navigation does not inherit document-policy URL rewriting, but its HTTP(S) main-document hops carry the generic UIR header signal. Other resource types and non-shell controller paths remain unchanged. The cross-origin form/redirect confirmation regression now waits for the browser-owned prompt before accepting, avoiding repeated Enter events resubmitting a form while asynchronous redirect authorization is pending.

- The bounded response-header CSP `base-uri` subset checks the first usable `<base href>` without `default-src` fallback. A disallowed base resolves stylesheet/import discovery, renderer links and form actions against the final document URL. The effective URL crosses IPC v41 as data only; dynamic base mutations are unimplemented and lower-priority work.

Evidence: `networking trust boundary`, `isolation architecture`, and `Linux confinement architecture policy and evidence boundary`.

Shell history-navigation increment: HTTP(S) Back/Forward/Reload targets use
the development-shell authorizer. Cross-origin history destinations prompt
against the currently committed document, and origin-changing redirects prompt
relative to each preceding hop. HTTPS documents block HTTP history targets and
downgrade redirects before transport. This does not close the broader
production-authorization gap or change low-level controllers without an
authorizer.

Shell top-level file-navigation increment: explicit `file:` loads from the
address bar, `OpenWindow(file:)`, and cross-document file Back/Forward/Reload
confirm before file I/O and show the canonical file URL path without its query
or fragment. Page-initiated file links/forms remain blocked; same-document
fragment history does not reload or prompt. Direct low-level controller calls
remain unchanged. This does not isolate filesystem access.

Shell top-level data-navigation increment: explicit `data:` loads from the
address bar, `OpenWindow(data:)`, and cross-document Back/Forward/Reload
history now require confirmation before loading. The prompt identifies a data
URL without displaying its payload. The built-in welcome page remains exempt,
including in history; page-initiated data links/forms and direct low-level
controller behavior remain unchanged. This remains a DevelopmentShell policy,
not production request authorization.

### 2. Basic interaction with pages

The shell supports bounded textual link activation and horizontal/vertical
document scrolling, including Ctrl+Home/End outside editable controls;
broader page interaction is still missing:

- Textual `<a href>` links and empty/non-text anchors with non-empty measurable
  block geometry (from the anchor itself or rendered descendants) support primary left-click (release must remain over the same anchor)
  and Tab/Shift+Tab/Enter navigation in shell, local and actual
  renderer-process paths; middle-click opens
  the visible link in a new active tab and Ctrl+primary-click opens it in a
  background tab, regardless of its target. On opted-in pages, middle-click
  first dispatches trusted cancelable `auxclick`; cancellation suppresses the
  active-new-tab default. Shift+Enter opens the focused link
  in a new active tab; Ctrl+Enter opens it in a background tab. Enabled drawn
  chrome controls precede rendered links in traversal; focusing an offscreen
  anchor scrolls it into view. Ctrl+L retains address editing. Focus is per-tab,
  with shell-only outlines across visible rectangles and no page raster changes.
  IPC v28 introduced grouped visible rectangles plus bounded `_blank` target
  metadata (4096 anchors, 64 rectangles each, 1 MiB metadata); IPC v37 adds
  document-space offsets for offscreen anchors, without element IDs/DOM/native
  handles. v28 also added bounded fragment-ID offsets for
  same-document scrolling, without element IDs/DOM/native handles. Fragment
  links update same-document URL history and bounded per-entry scroll positions,
  then repaint the retained document without a resource load; rendered element IDs,
  text-bearing legacy `<a name>` targets,
  and empty-fragment top scrolling are supported. `_blank` opens an active tab in the source window through the
  existing broker policy; `_self`, `_parent`, and `_top` use the current tab,
  and the first `<base target>` supplies fallback for links. Other ASCII target
  names are scoped to the current window and reuse a matching named tab or create
  one when absent. Hyperlink URLs resolve against
  the first `<base href>` (invalid/data/javascript bases fall back to the final
  response URL); form actions and linked stylesheets use the same resolution.
  Successful document commits and resize repaints clear frame-local anchor focus;
  retained scroll repaints preserve the focused anchor. Failed navigation preserves it. Hovering visible link rectangles draws a
  shell-owned outline without changing renderer pixels. Empty inline anchors and
  non-text anchors without measurable rendered block geometry remain unsupported.
  Primary non-link/control/non-text page clicks now clear focused page targets.
  Sequential focus ordering honors valid signed-32-bit `tabindex` values on
  rendered links and visible enabled supported form controls: positive values
  precede zero/default values in ascending order, ties retain tree order, and
  negative values are skipped. Invalid or omitted values retain tree order;
  values outside the supported signed-32-bit range fail visibly, and other
  elements do not become focusable through `tabindex`.
  On explicitly opted-in pages, focused-link Enter, Shift+Enter and Ctrl+Enter
  also dispatch the retained trusted click event before their existing current,
  active-new-tab or background-new-tab default action; Ctrl+primary pointer
  activation dispatches it before opening the background tab. `preventDefault()`
  cancels those defaults. Opted-in middle-click also dispatches trusted bubbling,
  cancelable `auxclick` before its active-new-tab default; static mode and
  unmodified page keyboard events remain unchanged. These are plain Events, not
  PointerEvents with pointer metadata.
  General hit-testing, DOM focus/keyboard events and other page input remain missing.
  See [shell controls](../docs/browser-shell.md#controls).
- A bounded simple-forms subset supports shell-owned `input`
  text/search/email/tel/url/password/date/time/datetime-local/month/week/number/range/color/checkbox/radio/hidden/submit/reset,
  `textarea`, single-select and multiple `select`, `button` submit/reset controls, and inert `input type=button`/`button type=button` controls; supported successful controls
  submit current/new-tab GET urlencoded queries via IPC v39 data-only metadata and the ordinary
  navigation transaction; supported controls use finite inline-block layout with
  bounded fallback dimensions and unsupported form semantics fail visibly.
  Visible enabled supported controls also activate through visible text in an
  explicit `<label for>` or the first supported labelable descendant; nested
  interactive descendants remain independent. On opted-in pages, reset activation
  dispatches trusted `click` then `reset` before restoring defaults; submit-button
  activation dispatches trusted `click`, performs bounded validation, and then
  dispatches trusted `submit` before the existing GET default. Cancellation
  suppresses the default while retaining successful handler mutations after
  repaint. These are plain Events; `SubmitEvent`/submitter and general form-event
  behavior remain unsupported.
  Label hit metadata is bounded to 64 rectangles per control and 4096 per frame.
  Reset controls are shell-owned: pointer activation or Enter on the focused
  reset control restores all controls owned by its form to their initial values
  and checked states, clears their edited/dirty/check state, preserves focus,
  and does not navigate or run submission validation. Text-field implicit Enter
  continues to target only a submitter and never activates reset controls.
  Single-selects expose bounded direct options, default selection, disabled-option
  skipping and Up/Down/Home/End/PageUp/PageDown keyboard selection. Page keys move
  by the visible popup row count and skip disabled options. Bounded committed-text prefix
  search selects matching enabled options and cycles repeated single-character
  input. Enter/Space or a primary click opens a browser-owned popup; it supports
  pointer option selection, hover highlighting and wheel scrolling through longer
  lists, with Escape/outside-click dismissal. Text fields
  and textareas display bounded placeholders
  without changing submitted values. Email `multiple` supports sanitized
  comma-separated address lists. Single-select controls with a bounded `size` from 2 through 12 render as
  browser-owned listboxes with pointer selection and existing keyboard selection. A shell-owned, row-bounded
  first visible option supports wheel scrolling over enabled listboxes (consumed at bounds, no page scroll), offset
  pointer mapping and keyboard auto-visibility; it survives retained repaints and resets with the form. Bounded nested
  vertical wheel scrolling is now supported for definite-height block containers styled with
  `overflow-x:hidden` and `overflow-y:auto`; general CSS overflow semantics and DOM scroll events remain unsupported.
  Multiple selects preserve bounded initially selected options and use the
  browser-owned popup for pointer toggles; selected rows are highlighted, enabled toggles retain the popup,
  and the closed control shows the selected count. Enabled selections submit in option order and reset restores
  their initial state. Multiple-select keyboard interaction now uses an independent enabled-option cursor:
  unmodified Up/Down/Home/End/PageUp/PageDown navigate without changing selections or wrapping; page keys use
  the visible popup row count (one when closed), skip disabled options, and leave the cursor unchanged if a
  full step exceeds the list. The cursor starts at the first enabled selected option, otherwise the first
  enabled option, is kept visible/highlighted, follows pointer toggles, and resets with the form.
  Space/Enter opens a closed popup; non-repeated Space toggles while retaining an open popup, Enter dismisses,
  and Escape/Tab/outside clicks dismiss without reverting toggles. Empty/all-disabled options are inert;
  retained repaints preserve cursor/selection. Multiple selects with an explicit `size` 2..12 render as
  browser-owned listboxes without a popup: selected rows are highlighted and the focused cursor outlined, the
  shared row-bounded first visible option supports wheel scrolling and offset pointer toggles of enabled options,
  cursor keys keep the cursor visible, non-repeated Space toggles it, Enter is consumed, and reset restores
  selection/cursor/offset. Absent/invalid/0/1 `size` keeps the popup (no HTML default of four rows); `size` above
  12 is a visible form error. Multiple-select committed-text prefix search moves the independent cursor without changing selections,
  skips disabled options, cycles repeated single-character matches, keeps popup/listbox rows visible and
  shares the single-select scalar/deadline bounds. Ctrl+A selects every enabled option without moving the
  independent cursor; empty/all-disabled lists remain unchanged. Shift+Up/Down extends/contracts the
  enabled-option range from the cursor where Shift selection began, replacing selections outside that range;
  releasing Shift or unmodified cursor movement resets the anchor. Shift+Home/End extends to the first/last
  enabled option with the same anchor. Other Shift/range selection and
  platform-native behavior remain unsupported; DOM keyboard events,
  `beforeinput`, and events outside the bounded shell-edit `input`/`change`
  subset are not implemented. Optgroups flatten
  into the option list, prefix group labels, and propagate disabled group state.
  Date inputs use strict `YYYY-MM-DD` Gregorian values for years 0001–9999,
  sanitize invalid initial values to empty, and validate nonempty values, `required`,
  and valid `min`/`max` bounds before submission; no calendar picker is implemented.
  Bounded date step grids are supported; `pattern`, length, `list`, `multiple` and
  `dirname` are rejected visibly. Time values use strict bounded HTML time
  syntax with generic text editing and validation; no clock picker is implemented,
  while bounded step grids are supported and remaining constraint attributes are rejected.
  Datetime-local combines bounded Gregorian dates (0001–9999) and millisecond-precision
  times without timezones, using generic shell editing, focus and pointer caret placement,
  implicit GET submission, required/min/max and bounded step validation (default 60 seconds).
  Initial/submitted values normalize to `T` and shortest time strings; invalid initial
  values become empty, invalid edits block validation, and reset restores normalized initial
  values. Readonly/disabled and validation bypass use existing form policy; bypassed invalid
  editor text submits empty. Pattern/length/list/multiple/dirname/placeholder semantics
  remain visibly rejected; pickers, localization, timezone UI, wider years/precision and
  DOM form APIs/events remain missing.
  Month values use positive years of at least four digits and months 01–12, with generic
  text editing and validation; no month picker is implemented, bounded step grids are
  supported, and remaining constraint attributes are rejected. Week values enforce valid
  ISO week-years (including the 52/53-week boundary), bounded continuous step grids,
  and generic text editing; no week picker is implemented and remaining constraint attributes
  are rejected. Number inputs support finite floating-point syntax, optional finite min/max
  bounds and step-grid validation; `step=any` disables the grid, absent/invalid
  steps default to 1, and reversed ranges are surfaced as form errors. The step
  base is a valid minimum, otherwise the valid initial value, otherwise zero.
  Grid calculations use bounded binary64 precision and fail closed beyond the
  reliable value-to-step ratio range. Range controls have bounded min/max/step
  metadata (defaults 0–100/step 1), initial range/grid sanitization, keyboard/pointer
  adjustment, bounded GET submission and shell-owned slider painting.
  Textareas support bounded rows/columns, multiline shell editing, measured soft
  wrapping with visual-line-aware caret movement and caret-driven/wheel-controlled
  independent line-window scrolling, plus newline-normalized GET entries. Form-level `novalidate` and a selected submit button's `formnovalidate` bypass supported constraint checks. Disabled fieldsets disable descendant controls except those within their first `legend` child; nested disabled states apply independently.
  `formaction` selects a submitter-specific base-resolved action; textarea
  `wrap=hard` applies bounded explicit-column line breaks only during submission.
  Focused submit and reset controls activate on Enter or Space; Space on a focused
  inert button has no submission/navigation effect.
  Form `target` and first `<base target>` fallback support `_blank` as a new active
  tab; `_self`, `_parent`, and `_top` retain current-tab behavior. Other ASCII
  names target current-window named tabs, reusing when present or creating when
  absent. A selected button/input submitter's `formtarget` overrides that fallback.
  Invalid non-ASCII or whitespace-bearing overrides affect only that submitter
  and fail before value serialization or request/tab startup. None bypass destination or origin restrictions; new-tab destination
  checks run before tab creation, with shared HSTS applied before downgrade checks.
  Visible text/search/email/tel/url/password/date/time/datetime-local/month/week/number/color/checkbox/radio/textarea/select controls support pointer focus without starting page text
  selection. Pointer clicks in single-line text fields and textareas place the
  caret at a shell-font glyph boundary; page-font hit-testing remains absent.
  Editable text-like fields, textareas and the address bar support scalar-safe
  Shift+Arrow/Home/End range selection, shell-owned highlighting, Ctrl+C copy,
  and replacement by committed text, paste, Backspace or Delete. Textarea
  vertical extension follows measured visual lines; Ctrl+A select-all remains
  supported. Single-select
  popup option selection is browser-owned, bounded to 12 displayed rows, and wheel-scrollable.
  Clipboard support remains bounded to selection copy and paste into focused
  editable text/search/email/tel/url/password/date/time/datetime-local/month/week/number/textarea
  fields or the selected address bar. General forms remain
  missing: POST/multipart, other input types beyond text/search/email/tel/url/password/date/time/datetime-local/month/week/number/range/color/checkbox/radio/reset,
  broader textarea behavior and bidi directionality,
  full constraint-validation UI and semantics, submitter overrides other than
  `formaction`/`formtarget`/`formnovalidate`, form events/scripted submission, unsupported `form=` ownership on object, intrinsic widget sizing, control margins, autofill and non-UTF-8 submission
  encodings. See
  [simple GET forms](../docs/browser-shell.md#simple-get-forms).
  Bounded `dirname` is implemented for text/search/email/tel/url/password inputs
  and textarea using the repository's LTR-only scope: a nonempty name of at most
  8192 UTF-16 code units crosses IPC v39 and emits an adjacent `ltr` entry after
  each successful named value. Disabled/unnamed controls emit neither entry;
  read-only values submit both and reset preserves names. Companion names use
  existing CRLF/UTF-8 serialization and form metadata/query limits. Other control
  kinds, empty names, RTL/auto on controls or ancestors and bdi/bdo ancestry fail
  visibly (including controls omitted from layout). Bidi, direction switching,
  DOM events and broader form behavior remain missing.
- A bounded browser-owned selection supports mouse drag across visible non-link
  HarfBuzz text clusters, Ctrl+A to select all visible clusters, Ctrl+C to copy,
  and Escape to clear the selection. SDL-reported double-clicks on visible
  non-link text select the same-line run of letters, numbers, combining marks
  and supported connector punctuation containing the hit cluster; whitespace
  and punctuation remain single-cluster selections. SDL-reported triple-clicks
  select the visible shaped clusters on the hit cluster's visual line, including
  whitespace and punctuation, without crossing lines. Each exact LTR shaping
  cluster is a selection unit, so ordinary supported characters are individually selectable while
  multi-character ligatures and combining clusters remain indivisible; no
  estimated intra-cluster caret positions are used. Primary clicks on anchors
  navigate on release, while a drag beginning over a visible link selects
  clusters instead of activating it. Drags beginning in ordinary text can include
  anchor clusters. Shift+primary click extends an existing cluster selection to a
  visible cluster, including link text without navigating; Shift+click misses keep
  the existing selection unchanged. Shift+Left/Right moves the active endpoint by
  one paint-order cluster, Shift+Up/Down moves to the nearest cluster on an
  adjacent visual line, and Shift+Home/End extends to that line's boundary.
  Selection resets on successful
  document/scroll/resize publication and on page clicks before new control/link
  interaction.
  Bounded root document scrolling is implemented on both axes. Vertical
  scrolling uses wheel, Arrow Up/Down, Page Up/Down, Home/End and Ctrl+Home/End;
  horizontal scrolling uses wheel X, Shift+wheel Y, Arrow Left/Right and its
  browser-owned scrollbar. Both retain DOM/scripts across local/process repaints,
  preserve/clamp per-tab offsets on resize, restore per-history-entry offsets and
  keep layout viewport/frame dimensions fixed. Root horizontal extent is the
  maximum supported measurable right edge, bounded at 10,000,000 CSS pixels;
  negative-left-origin scrolling and nested horizontal overflow are excluded.
  Browser-owned vertical and horizontal scrollbars support click-to-position and drag scrolling.
  Bounded nested vertical wheel scrolling with edge chaining is implemented for
  definite-height block containers styled with `overflow-x:hidden` and
  `overflow-y:auto`; unconsumed wheel delta chains to document scroll. General CSS
  overflow semantics, nested horizontal scrolling and DOM scroll events remain missing.
- The shell does not dispatch general pointer/keyboard input to pages or provide
  general DOM focus management. Pass 9 adds bounded trusted focus/blur
  notifications for changes among existing rendered links and visible enabled
  supported controls on opted-in pages, including pointer focus,
  Tab/Shift+Tab and page/chrome transitions. Blur precedes focus; OS-window
  focus and new focusable elements are excluded. These are plain composed Events
  with no `FocusEvent`, `relatedTarget` or `activeElement`, not general page input.
  It implements only the documented bounded link, form, and control
  interactions. For `--enable-inline-scripts` pages, primary-pointer, Ctrl+primary
  and focused-link keyboard activation dispatch trusted bubbling, cancelable plain
  `click` Events before browser-owned link activation. Middle-click dispatches a
  plain `auxclick` Event before its active-new-tab default. `preventDefault()`
  suppresses those defaults (dom: event dispatch; html: links created by a and area
  elements; pointerevents4: click/auxclick). They are not PointerEvents and expose
  no pointer metadata. Focus/blur share the per-document 1024 trusted-event bound
  with click/auxclick; IPC v48 carries unique bounded per-document target IDs,
  not DOM handles. Modifier/keyboard events, form/control defaults and all other
  browser-generated DOM event delivery remain unavailable to scripts.
- No downloads, persistent browser sessions, or complete history behavior. History
  stores URLs, per-entry two-axis scroll positions and internal same-document grouping:
  Back/Forward between user-created fragment entries retains the active document
  and restores fragment scrolling without a load; cross-document traversal reloads
  at the saved bounded horizontal and vertical scroll positions. Script History
  API and bfcache are absent.

This is a substantial gap even for a modest usable browser.

The development-shell guide's limits summary and scrolling overview now reflect
the implemented bounded link, form, selection, root two-axis scrolling and
nested vertical wheel-scrolling behavior above.
General DOM input events, `tabindex` focus for elements outside the supported
link/form targets, downloads, persistent sessions, complete history, nested
horizontal overflow and unsupported CSS overflow features remain missing; this
increment does not implement general overflow semantics.

Evidence: `page limitations`, `input dispatch`, and `history implementation`.

### 3. Loading complete web pages

Besides the main HTML resource, bounded classic linked stylesheets and CSS imports are loaded:
the browser (never the renderer) fetches supported `link rel=stylesheet` sheets
(media absent or an exact comma-separated list using only `all`/`screen`/`print`,
with lists excluding both `all` and `screen` ignored by the screen-only renderer;
type absent/`text/css`, no title/alternate/disabled/CORS/integrity)
with the tab loader and shared session HSTS store, cookies off, resolved against the
first `<base href>` (falling back to the final response URL). Recursive leading
`@import` rules using a string or `url()` are fetched from embedded and
linked sheets, with relative imports resolved against the containing sheet's final
response URL and expanded at their cascade positions. Optional comma-separated
import media lists containing exact `all`/`screen`/`print` media types are
supported; lists excluding both `all` and `screen` are ignored by the
screen-only renderer. Linked and imported sheets
share a 32-unique-URL cap, 256 Ki character/1 MiB body per sheet and 1 MiB IPC
budget. Same-origin HTTP(S) sheets are restricted to the final document origin
across redirects. Cross-origin HTTP(S) sheets use credentialless CORS: the
document Origin is sent and one final Access-Control-Allow-Origin must match it
or be `*`; redirects are restricted to the effective initial stylesheet origin.
This intentionally narrow policy is not full Fetch CORS. Any stylesheet failure
fails the navigation. Missing pieces include:

- Conditional/layer/late CSS imports, `url()` resources, non-classic script
  resources and unsupported classic-script attributes, images,
  fonts, media, and frame resources; media queries beyond exact comma-separated
  `all`/`screen`/`print` type lists, alternate/titled linked sheets,
  full CORS/SOP and
  general mixed-content policy for subresources. CSP `upgrade-insecure-requests`
  upgrades brokered linked/imported stylesheet requests and redirects; shell
  navigation rewriting remains limited to documented same-origin links and GET
  forms. HTTP and HTTPS main-document navigation sends `Upgrade-Insecure-Requests: 1`
  on every request hop, without preload-host classification; subresources remain
  excluded. This request signal does not upgrade URLs.
- General resource discovery, scheduling, and lifecycle integration (stylesheets are
  discovered from the pre-script parse only; script-added or changed links fail visibly,
  and there are no load/error events or incremental rendering).
- General HTTP methods/request bodies, streaming responses, HTTP caching, and authentication challenges.
- Full cookie policy and persistence. The browser currently disables cookies; the networking library’s optional cookie subset rejects Domain, SameSite, and Partitioned attributes.
- MIME sniffing. The byte-level HTML charset prescan (`<meta charset>`, pragma, XML declaration; first 1024 bytes) now feeds navigation decoding, but statistical/locale encoding detection, container inheritance and the parser's reparse on a later conflicting declaration are absent.

Unsupported linked-stylesheet semantics are explicitly rejected rather than merely
ignored. When page scripts are opted in, inline and external classic scripts
execute in parser order at their parser position. External HTTP(S) classic
source is fetched by the browser through a bounded CSP-checked, cookie-free
broker. Import-free inline modules run after parsing and before
`DOMContentLoaded`; top-level `await` must settle within the shared script
deadline. Module imports, external modules and a module loader remain
unsupported, as do `async`/`defer` scheduling, external-classic
integrity/CORS/referrer-policy/fetch-priority/nonce attributes and full HTML
script preparation.

Evidence: `stylesheet collection`, `script classification`, `HTML loading policy`, and `networking scope`.

### 4. General HTML and DOM compatibility

The tokenizer is considerably more complete than the tree builder. A bounded
static table subset now builds `colgroup`/`col`, table sections, rows and cells,
including implied `colgroup`/`tbody`/`tr` wrappers and scoped closure. Captions
use the existing in-body content subset and reprocess table tokens that close
them. Non-whitespace table-character runs, including adjacent whitespace, are
foster-parented before the nearest table when the current node is
table-related, reconstructing active formatting at the foster insertion location
when needed; whitespace-only runs remain in place without reconstruction. Character tokens use
in-body handling when the current node is not `table`, `tbody`, `template`,
`tfoot`, `thead` or `tr`, so text following a fostered element start stays
inside that element.
In-table `script`/`style` start tags use script-data/raw-text parsing and return
to their original table insertion mode; script content remains inert.
`type=hidden` inputs are inserted as void table children with a parse-error
diagnostic. Non-hidden input start tags in table, table-body and row modes use
in-body handling with bounded foster-parent insertion; inputs in cells use
ordinary in-body insertion. `br` and `hr` start and end tags in those table
modes also use in-body handling with bounded foster-parent insertion. `</br>`
is handled as a `br` start tag, while an unmatched `</hr>` is ignored by
in-body recovery. Block-element starts and end tags in those modes also use
in-body handling with bounded foster-parent insertion. `img` and `wbr` starts
and end tags in those modes also use in-body handling with bounded
foster-parent insertion. `image` start and end tokens use the
same path; the start-tag alias is recovered as `img`. `textarea` starts and
unmatched end tags in those modes also use fostered in-body handling; starts
enter RCDATA with initial-line-feed suppression, and the matching end tag
restores the table insertion mode. `title` starts and unmatched end tags use
the same route, entering RCDATA without initial-line-feed suppression.
`iframe`, `noembed` and `noframes` starts and unmatched end tags also use
that route with RAWTEXT tokenization; this adds no browsing contexts or
resource loading. `noscript` starts in table, column-group, table-body and row
modes use fostered in-body insertion. With scripting disabled, end tags use the
same path; with scripting enabled, the start enters RAWTEXT and the matching
end restores the originating table mode. `frame` and `frameset` starts use the
generic fostered in-body fallback in table, table-body and row modes; this
does not add browsing contexts, frame loading or rendering. Column-group mode
closes `colgroup` and reprocesses those tokens in table mode.
`xmp` starts and unmatched end tags use the same route
after the in-body paragraph/formatting handling. Block-element starts
and end tags in those modes use the same path: `div`, `p`,
`pre`, `listing`, `h1`-`h6`, `li`, `dd`,
`dt`, `button`, `address`, `article`, `aside`, `blockquote`, `center`,
`details`, `dialog`, `dir`, `dl`, `fieldset`, `figcaption`, `figure`, `footer`,
`header`, `hgroup`, `main`, `menu`, `nav`, `ol`, `search`, `section`, `summary`
and `ul`. `pre` and `listing` retain initial-line-feed suppression. Other
supported void elements `area`, `base`, `basefont`, `bgsound`, `embed`,
`keygen`, `link`, `meta`, `param`, `source` and `track` also use the bounded
foster-parented in-body path; this does not add resource loading. Formatting
element start/end tags, including `a`, and `span` start/end tags use bounded
in-body foster parenting in table, column-group, table-body and row modes.
This includes the existing bounded nested-anchor and nested-`nobr` recovery.
`option`, `optgroup` and `label` starts and ends use the same path. Column-group
fallback closes the open `colgroup` before table-mode reprocessing, and
unmatched `label` ends receive in-body recovery. Bounded adoption reparenting
uses the foster insertion location when needed. `select`
starts and unmatched end tags also use bounded fostered in-body handling; an
open select uses the existing bounded select-token rules. `ruby`, `rb`, `rtc`,
`rp` and `rt` start/end tags use the same path with existing bounded ruby
recovery. `abbr`, `cite`, `data`, `dfn`, `kbd`, `mark`, `q`, `samp`, `sub`,
`sup`, `time` and `var` starts and ends also use the bounded fostered in-body
path; other non-special names, including unknown and custom element names,
also use that path, and unmatched ends retain in-body recovery. Custom-element
reactions are not implemented.
`plaintext` starts and
unmatched end tags in those modes use the same path; a start switches to the
PLAINTEXT tokenizer state, so the rest of the input remains literal text.
Unimplemented table start tokens requiring foster parenting remain
unsupported. `applet`,
`marquee` and `object` start/end tags use their in-body
active-formatting-marker rules in documents, including fostered handling in
table, table-body and row modes. This creates static DOM elements only; plugin
behavior and external resources remain unsupported. Fragment contexts for
these names use the same bounded in-body behavior.
Other end tags not covered by table-specific rules use the generic fostered
in-body fallback in table, table-body and row modes. Unimplemented table start
algorithms remain explicit failures.
Template starts
and matching ends in table, table-body and row modes use in-head/template
processing and restore the table insertion mode on close. Template content uses
the bounded table algorithms for supported `table`, caption/column/section,
row and cell starts through the `in template` insertion-mode rules; EOF in
these modes closes open templates with diagnostics. A `select` start within
template content uses the bounded in-body/select parser; nested selects and
other unsupported table algorithms and broader template behavior remain
unsupported.
Forms in template contents and template-context fragments ignore and preserve
the outer form pointer; in-body form ends close in-scope forms and in-table
form starts insert and pop without setting the pointer. `DomFormControls`
provides a computed form-owner query for the built-in listed form-associated
elements using current tree/attribute state; parser-inserted associations,
form-associated custom elements and script-facing form APIs remain missing.
In table mode, a nested table start closes the current in-scope table and
reprocesses the token; nested tables inside cells and captions remain
descendants and restore the enclosing insertion mode when closed. This also
applies in template contents and caption-context fragments. In-table form starts follow the
form-pointer exception and pop the inserted form from the open-element stack;
repeated starts are ignored while the pointer is set. In-table form end tags
use in-body handling, clearing the pointer before the scope check; an
out-of-scope form stays open and can contain a later form. This also applies
to form pointers inherited from fragment contexts outside templates. In-scope
form ends generate implied end tags and remove only the pointed-to form from
the open stack, reporting misnesting without closing remaining descendants.
Other in-body end-tag closures may pop a pointed-to form from the open stack
without clearing its pointer; new forms remain ignored until a form end tag
clears the pointer. The adoption-agency guards for removing the pointed-to form
are unreachable under the current HTML-only special-element stack. Duplicate
`html` start tokens in table, section and row
modes merge missing root attributes without inserting a new element. Body/head
starts and unmatched head ends in table, table-body and row modes also use
fostered in-body handling: body attributes merge into the existing body, head
starts retain the in-body ignore behavior, and head ends use ordinary
unmatched-end recovery. The table-mode fallback still fails closed for
unhandled special starts; the current source audit found no reachable supported
HTML-only token for that fallback. Rendering supports only the
[basic automatic table subset](../docs/text-layout.md#basic-automatic-tables). Other remaining
parser work includes:

- Static document-mode frameset tree construction now supports nested
  `<frameset>` and `<frame>` nodes, frameset-ok gating, and the after-frameset
  modes. Frame browsing contexts, resource loading, rendering, and frameset/frame
  fragment contexts remain unsupported.
- Document templates now parse in head/body with a bounded template
  insertion-mode stack. Ordinary supported in-body content and nested templates
  are constructed under each native `Content` fragment and use the inert
  template-contents owner document; template descendants do not become ordinary
  template children or document descendants. Insertion-mode reset returns to the
  surrounding head/body mode, fragment nodes count toward the parser node limit,
  and template-content scripts do not invoke the parser completion callback.
  Template starts and matching ends in table, table-body and row modes use
  in-head/template processing and restore the table insertion mode. Template
  contents use the bounded table algorithms for supported table,
  caption/column/section, row and cell starts. Select modes, other unsupported
  table algorithms, foreign content in template integration, and most
  script-facing template bindings remain unsupported. Bounded script-facing
  `Element.innerHTML` now uses the supported context-sensitive fragment parser
  and serializer subset described in
  `docs/html-dom.md`; it is not sanitized and unsupported contexts still fail.
  General forms (only the
  simple form-pointer subset exists), select handling requiring tree-building
  algorithms outside the currently supported in-body subset, and other
  specialized parsing algorithms also remain incomplete.
- Bounded `HtmlParser.ParseFragment` now returns a context-document-owned
  `DocumentFragment` for existing in-body, table, select and template insertion
  modes plus the `html` context's before-head mode, and initializes RCDATA,
  RAWTEXT, ScriptData and PLAINTEXT states from supported text contexts without
  an appropriate end tag. `noscript` contexts use the scripting-disabled Data
  state; the API does not expose a scripting-enabled fragment mode. It also
  seeds the bounded form pointer from the context ancestry. The synthetic parser
  root is omitted from the result; fragment nodes honor parser limits and
  cancellation.
  SVG/MathML contexts use the bounded foreign-content rules; frameset/frame
  and other unsupported contexts fail explicitly.
  The bounded script-facing `Element.innerHTML` uses this parser and native
  fragment serialization without claiming full fragment conformance. It does
  not add general table/select algorithms; unsupported tree-construction
  algorithms remain deferred.
- Document `noscript` now follows the parser scripting state: disabled scripting
  uses the dedicated in-head-noscript mode in the head and ordinary in-body
  parsing in the body; enabled scripting uses RAWTEXT in either location.
  Fragment contexts now follow the fragment algorithm's scripting-disabled
  Data-state behavior; the API does not expose a scripting-enabled fragment
  mode. This does not add full script preparation.
- Active formatting now retains token attribute snapshots, applies the
  order-independent three-entry Noah's Ark rule, reconstructs entries and
  respects template/caption/cell markers. Formatting end tags implement the
  no-furthest-block branch and bounded furthest-block adoption-agency recovery:
  the inner loop clones formatting entries and removes non-formatting entries,
  including the after-three-entry removal rule; bookmark/index shifts,
  formatting-list replacement, furthest-block child reparenting and open-stack
  ordering are handled. Clones count toward `MaxNodes`; fragment roots and
  template content use adjusted insertion parents. The outer loop is capped at
  eight iterations, inner-list removal follows the after-three-iterations rule,
  and cancellation/open-stack depth checks remain active during recovery.
  Nested anchor starts now report a parse error, run adoption and remove the
  original anchor from the active-formatting list and open stack if still
  present before reconstruction. Nested `nobr` starts reconstruct before
  checking scope and, when in scope, report a parse error, run adoption and
  reconstruct again. Non-whitespace table text reconstructs formatting at the
  foster insertion location when necessary; adoption reparenting also uses that
  location when needed. The furthest block is the first special element below
  the formatting element on the open stack. The adoption algorithm and overall tree construction remain
  bounded subsets, not full HTML conformance or full anchor semantics.
  Focused tree/fragment tests cover recovery, markers, attributes, diagnostics,
  limits and cancellation; all 7,362 Engine.Html tests pass.

Fragment parsing validation: 32 focused cases and all 7,327 Engine.Html tests
pass. The final solution build has zero warnings/errors; the full solution test
run passes 17,323 tests with two conditionally skipped browser cases, and
solution format verification passes.

Ruby annotation elements now have bounded `rb`/`rtc`/`rp`/`rt` start-tag
construction and implied-end-tag handling; ruby-specific styling and layout
remain unsupported.

Legacy public/system doctypes now recover with `invalid-doctype` diagnostics
instead of rejecting the page. The complete HTML initial-mode identifier
tables select no-quirks/limited-quirks/quirks mode using ASCII comparisons,
preserve inert identifiers and never fetch DTDs. This removes a parser blocker,
not the remaining CSS/table/image rendering gaps or a claim of full quirks
layout support. In-body table starts now close an in-scope paragraph only in
no-quirks and limited-quirks modes; quirks-mode paragraphs remain open around
the table, matching the HTML in-body rule.
Validation: 35 parser classification/recovery cases plus a native content
fixture pass; one prior unsupported case is replaced by positive coverage.
The solution build and all 14,308 tests pass locally. Formatting reports only
the three previously documented baseline findings.

The DOM also lacks full Web IDL bindings, specialized HTML element behavior,
script-visible form state and APIs, parser-inserted form-owner state,
form-associated custom elements, custom-element reactions, and other browser
APIs; the browser-shell form state is a separate bounded shell-owned subset.
The opted-in script facade now includes bounded `HTMLElement.hidden`
reflection. HDF-014 adds bounded `hidden=until-found` layout and same-document
fragment reveal of connected hidden ancestors, dispatching trusted
`beforematch` target-outward on opted-in pages before removing remaining
hidden-until-found states and repainting; scriptless pages remove those states
without event dispatch. Find-in-page, scroll-to-text and general
content-visibility behavior remain unsupported.
Parser template construction remains a narrow static subset: table/select
algorithms beyond the documented bounded combinations, foreign-content
integration in templates, plugin/resource behavior and broad script bindings
are deferred. Bounded inline SVG/MathML parsing is supported in ordinary
in-body content and SVG/MathML fragment contexts; namespace DOM APIs, CSS
namespace selectors and foreign rendering remain unsupported. The bounded
HTML fragment serializer still rejects foreign elements, adds no
sanitization and does not implement unsupported parser algorithms. The
bounded static fragment API does not change the overall HTML/DOM support
assessment or rough percentages.

These are compatibility blockers: unsupported constructs can reject a page.

Evidence: `HTML tree-building scope`; focused tests cover the simple table subset,
including captions and fostered text; broader table conformance fixtures remain
outside the supported scope.

The prioritized common-feature plan and revisit-ready list of postponed HTML/DOM
gaps are tracked in the [HTML/DOM completion roadmap](whatwg-html-dom-completion-roadmap.md)
and [deferred register](html-dom-deferred.md).
The final integrated check combines table parsing, opt-in script DOM mutation,
form snapshot collection and retained resize in local and process rendering.
Phase 7 closes this bounded support-accounting pass without changing the rough
HTML/DOM estimates or claiming full conformance; see the
[roadmap completion report](whatwg-html-dom-completion-roadmap-complete.md).

### 5. General CSS, layout, and painting

The browser now accepts optional trusted `--font-bold`, `--font-italic` and
`--font-bold-italic` paths alongside its required regular font. Local and worker
rendering use exact 700 normal, 400 italic and 700 italic faces for ordinary
headings, bold/emphasis and combinations. Workers load and retain their own
native resources; Linux mounts only the selected files read-only, and Windows
stages only those files. Missing faces/files still fail visibly. This does not
add automatic family selection, synthesis, nearest-weight matching, weight 900,
oblique, variable axes or downloaded fonts. See
[explicit font configuration](../docs/browser-shell.md#run-it).
Validation adds 51 regressions: pinned native faces and exact styled pixels,
missing/partial/duplicate configuration, strict worker startup, local/process
shell wiring, confined/scripted workers and retained resize. Build and all
14,408 solution tests pass, as do the Linux denial smoke and confined CLI
four-face smoke. Formatting retains only the three established baseline findings.

HTML user-agent phrasing defaults now apply `font-size:larger` to `big`,
`font-size:smaller` to `small`, italic style to `dfn`, and the monospace family
to `tt`. Relative sizes reuse the existing parent-relative computation and
ordinary cascade. Shaping still requires explicitly registered matching faces,
including italic for `dfn`; there is no fallback or synthesis. Other HTML
phrasing rules and cross-style unbroken-word layout remain unsupported. See
the [phrasing font scope](../docs/css.md#cascade-and-computed-values).
Its 27 new CSS, layout, native-content and local/process browser cases pass;
the solution build, all 15,780 solution tests, solution formatting, local and
confined V8 smokes, and Linux confinement smoke also pass locally.

The HTML UA stylesheet now colors `:link` text `#0000EE`, so otherwise
unstyled links on simple pages are visually distinguishable. The existing
history-independent matcher treats every `a`/`area` with an `href` as
unvisited, even when navigation to its value is blocked. Normal cascade and
inheritance apply; disabling the UA sheet removes the default. Visited/active
styling and cursor behavior remain unsupported. The UA link underline is
described with the bounded text-decoration support below. See the
[link color scope](../docs/css.md#cascade-and-computed-values).
Its 26 new CSS, native-content and local/process browser cases pass, including
exact shared limits and scripted attribute recomputation. The solution build,
all 15,806 solution tests, solution formatting and local V8 smoke pass.

HTML `<font color>` now supplies a bounded presentational color hint using the
full HTML legacy color algorithm, including non-CSS malformed values, rather
than CSS color parsing. Normal cascade, inheritance and recomputation apply;
aggregate raw attribute processing has a configurable limit. `font face`
remains unsupported. See [CSS hint scope](../docs/css.md#cascade-and-computed-values).
All 1,053 CSS and 78 Content tests, focused local/process browser cases,
solution build, formatting and local V8 smoke pass. The serial full run passed
16,009 cases but failed the unchanged
`UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport` test while
authorization remained pending after all expected requests. The unmodified
test passed on base `257f0b1`; with a test-only 150 ms delay before its first
upgraded request, the same base test intermittently failed from duplicate
requests or a resource deadline. Those failures do not reproduce the exact
pending-authorization symptom or prove its cause. Three current focused
repetitions passed, and the temporary baseline worktree was removed.

HTML `<font size>` now supplies a separate bounded presentational hint using
the HTML legacy size algorithm and existing CSS absolute-size mapping.
Signed sizes are relative to 3 rather than the parent; parsing, cascade,
inheritance and recomputation are covered through native rendering and
local/process retained resize. An independent configurable aggregate raw UTF-16
budget bounds size attribute work. The solution build, all 16,043 solution
tests, formatting and local V8 smoke pass. Long inputs and pre-cancelled
computations are tested, but cancellation specifically during a scan has not
been deterministically tested. At the end of that increment `font face` and
broader font support remained open; that increment did not complete the priority.

HTML `<font face>` now supplies a bounded presentational `font-family` hint
parsed with the existing CSS family grammar. Valid family lists follow the
normal author-hint cascade, inheritance and recomputation; the shaper checks
listed names in order against explicitly registered faces, without implicit
fallback, downloads or synthesis. A separate aggregate raw UTF-16 budget counts
invalid as well as valid attributes. CSS tests (1,129) and Content tests (91)
pass, including native pixel comparison, retained resize, exact UTF-16 units,
and explicit failure when no listed face is registered. The full solution
suite (16,120 tests), solution build (zero warnings/errors) and formatting
verification also pass.

Canonical table layout in [TableLayout.cs](../src/Engine/Engine.Layout/TableLayout.cs)
supports bounded horizontal `colspan` and bounded `rowspan`. Column spans contribute intrinsic minimum/maximum constraints that
are shared equally across covered columns in increasing span order; arrangement
uses the combined track widths and internal spacing. Positive row spans are
capped at 65,534; `rowspan=0` covers the remaining rows of the explicit row
group, and spans cannot escape that group. Occupied slots shift later cells to
the first free contiguous run, with collision checks during grid reservation.
Any spanning-cell height deficit, including internal row spacing, is shared
equally across covered rows. Table, row-group and row backgrounds paint before
cell backgrounds so later rows cannot cover spanning cells.
`LayoutOptions.MaxTableColumns` (default 100,000) rejects oversized grids
before allocation. Repeated track work shares
`LayoutOptions.MaxTableColumnOperations` (default 10,000,000); row-span grid
and height work has the separate
[`LayoutOptions.MaxTableRowSpanOperations`](../src/Engine/Engine.Layout/StaticLayout.cs)
limit (default 1,000,000). Attribute scanning retains the shared text and
cancellation budgets. Focused layout tests cover geometry, row-group clipping,
HTML parsing and limits; paint tests verify overlapping row/cell background
order. Remaining table gaps include anonymous/arbitrary tables and other listed
exclusions.
The preceding `colspan` increment remains recorded in commit `3e568b1`:
layout (807), Content (92), all 16,130 solution tests, solution build and
format verification passed; Linux, Windows confinement and CodeQL CI passed
(runs 41342219697, 41342219768 and 41342218952).

Pass 4 implements positive `rowspan` values and `rowspan=0` through the end of
the current explicit row group, with collision-checked slot placement and
even row-height deficit distribution including internal spacing. The independent
`MaxTableRowSpanOperations` limit bounds grid and height work. Focused layout
(821) and paint (69) suites, the zero-warning solution build, all 16,163
solution tests and solution formatting verification pass locally. Commit
`a79f119` is pushed. Linux x64/arm64, Windows x64 and CodeQL CI passed; the
first Windows arm64 run hit a duplicate-request failure in the unrelated
`UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport` browser
test, and the isolated arm64 rerun passed (run 41367865554).

Pass 5 implements one first-element-child HTML caption above a canonical
table. `display:table-caption` is accepted and supplied by the UA stylesheet;
the wrapper matches the table border-edge width, and caption content does not
affect intrinsic columns. Caption and table backgrounds/borders use separate
geometry. `caption-side`, bottom captions and other documented table
exclusions remained unsupported at the end of Pass 5. CSS (1,139), layout (823)
and paint (70) focused suites pass locally. The zero-warning solution build,
all 16,168 solution tests and formatting verification pass. Commit `b0d0441`
is pushed; Linux development, Windows confinement and Push on main workflows
pass (runs [41387361158](https://github.com/khmseu/VisualWeb/actions/runs/41387361158),
[41387361276](https://github.com/khmseu/VisualWeb/actions/runs/41387361276)
and [41387360887](https://github.com/khmseu/VisualWeb/actions/runs/41387360887)).

Pass 6 adds canonical column/group displays and bounded HTML `span` expansion
for `colgroup`/`col`. Nonnegative CSS widths computed to pixels on a column
constrain that track's minimum and maximum; a group width raises the minimum
across its tracks, shared evenly. Percentage widths and backgrounds on either
element remained unsupported at that pass. CSS (1,140), Layout (834), the
zero-warning solution build and
format verification pass locally. The complete solution test run passes
(15,786 tests). Commit [`c677ceb`](https://github.com/khmseu/VisualWeb/commit/c677ceb95714b3acfb8491dfb027274ef3998ec9)
is pushed; Linux development, Windows confinement and Push on main CI pass
(runs [41403577075](https://github.com/khmseu/VisualWeb/actions/runs/41403577075),
[41403577187](https://github.com/khmseu/VisualWeb/actions/runs/41403577187) and
[41403576947](https://github.com/khmseu/VisualWeb/actions/runs/41403576947)).

Pass 7 adds bounded column-group and column `background-color` layers. Layout
stores one complete cell rectangle for each background on the cell's originating
group/column, so spans crossing track/group boundaries retain CSS 2.2 coverage.
The painter orders these layers below row-group/row/cell backgrounds; alpha
composites through the existing raster path, and the layer geometry shares table
operation and paint-command limits. Percentage widths and other table gaps
remain unsupported. Layout (833) and Paint (71), the zero-warning solution
build, all 16,180 solution tests and solution formatting verification pass
locally. Commit `879982f` is pushed; Linux x64/arm64, Windows x64/arm64 and
Push on main CI pass (runs [42340535912](https://github.com/khmseu/VisualWeb/actions/runs/42340535912),
[42340535879](https://github.com/khmseu/VisualWeb/actions/runs/42340535879) and
[42340535497](https://github.com/khmseu/VisualWeb/actions/runs/42340535497)).

Pass 10 adds row-group and row `background-color` support, painted in CSS 2.2
table-layer order beneath cells. Layout (807), Content (93), the
zero-warning solution build, all 16,131 solution tests and solution formatting
verification pass locally; column backgrounds were unsupported at that earlier
point and are implemented by Pass 7 above.

The HTML UA stylesheet now applies the ordinary `hidden` rendering rule through
the normal cascade. An override may make a hidden element visible, but
descendants cannot escape an ancestor whose computed display remains `none`.
Hidden controls remain eligible for submission under the normal successful-control
rules, and hidden scripts/styles remain active. Button labels omit computed
`display:none` descendants; a rendered select with such descendants fails
explicitly because popup visibility is not yet separate from option selection
and submission. The first matching DOM ID, or named anchor when no ID matches,
blocks later duplicates from becoming fragment scroll targets even if hidden.
The bounded `hidden=until-found` layout and same-document fragment
reveal/`beforematch` behavior are implemented; find-in-page, scroll-to-text,
general content-visibility and specialized `<embed hidden>` layout remain
unsupported. See the
[hidden rendering scope](../docs/css.md#cascade-and-computed-values)
and [layout boundaries](../docs/text-layout.md#layout-entry-point).
Widget and ancestor fragment targets use rendered geometry; protocol limits
apply to emitted identities, while ancestor traversal is separately bounded and
cancellable. The solution build, all 15,907 solution tests, format verification
and local V8 smoke pass.

The HTML UA stylesheet gives `listing`, `xmp` and `plaintext` the existing
`pre` block, 1em vertical margin, monospace and preserved-whitespace defaults.
Their distinct parser modes remain unchanged: `listing` parses ordinary markup,
while apparent markup inside `xmp` and `plaintext` remains literal. Focused
CSS, HTML, layout, native-content and local/process browser tests pass;
the solution build, all 15,943 solution tests, format verification and local
V8 smoke also pass. Broader whitespace algorithms remain unsupported.

HTML `search` now receives the standard UA `display:block` default through
the normal cascade. The existing parser closes an open paragraph at its start,
and ordinary block and form descendants use the existing layout path instead
of being rejected as block descendants of an inline. Focused CSS, layout,
native-content and local/process browser tests pass, including process-backed
GET submission and exact matched-selector limits. The solution build, all 15,953
solution tests, format verification and local V8 smoke also pass. This adds no
search widget or new form, accessibility or layout algorithm.

Standard named colors now cover all 148 opaque CSS Color 4 names, rather than
only the 16 basic colors plus orange/rebeccapurple. Common ordinary stylesheet
values such as lightgray, whitesmoke and darkslategray no longer reject a page.
Exact sRGB channels, gray/grey aliases and case/escape handling use the existing
bounded color parser across text, backgrounds and borders. This does not add
system colors, new functional color spaces, gradients or broad color management.
Its 155 regressions, solution build and all 14,563 solution tests pass locally;
formatting reports only the three established baseline findings.

Modern space-separated `rgb()` and `rgba()` now use the same bounded sRGB
output, including mixed number/percentage components, optional slash alpha,
and static `none` components. Legacy comma syntax remains supported.
Missing-component preservation and interpolation remain unsupported; see the
[CSS color scope](../docs/css.md#cascade-and-computed-values).
Its 35 regressions, solution build and all 14,711 solution tests pass locally;
formatting reports only the three findings reproduced on base `ad0bca6`.

The finite color parser now also accepts in-gamut `hsl()`/`hsla()` syntax,
including hue angles, legacy commas, modern components and alpha. Values
requiring out-of-gamut mapping remain diagnostics; other color spaces and
interpolation remain unsupported. See the [CSS color scope](../docs/css.md#cascade-and-computed-values).
Its 50 regressions, solution build and all 14,761 solution tests pass locally;
formatting reports only the three findings reproduced on base `ad0bca6`.

The finite color parser now also supports CSS Color 4 `hwb()` values: hue
angles, numeric/percentage/`none` whiteness and blackness, optional slash alpha,
and achromatic normalization when whiteness plus blackness is at least 100.
Comma syntax is rejected, and results use the existing bounded 8-bit sRGB
representation. Other color spaces, interpolation and missing-component
preservation remain unsupported. See the [CSS color scope](../docs/css.md#cascade-and-computed-values).

The finite `background` shorthand now accepts one supported color and optional
`none`, with transparent reset when the color is omitted. CSS-wide keywords,
currentColor, inline/source-order/important cascade and existing limits apply.
Images, multiple layers and positioning/sizing/repeat/attachment/box components
remain explicit whole-declaration diagnostics, not partial color application.
Its 31 regressions, solution build and all 14,594 solution tests pass locally;
formatting reports only the three established baseline findings.

The finite `font` shorthand now expands style/weight/size/line-height/family
atomically, with mandatory size/family, optional style/weight and slash
line-height, CSS-wide keywords and resets of omitted supported fields.
Existing units, relative sizes/weights and family lists are reused.
Non-normal variants/widths, oblique angles and system fonts remain diagnosed.
This does not add new font longhands, downloads, fallback or synthesized faces.
Its 52 regressions, solution build and all 14,646 solution tests pass locally;
formatting reports only the three established baseline findings.

CSS absolute lengths `in`, `cm`, `mm`, `Q`, `pt` and `pc` now use their fixed
CSS-pixel ratios in the existing length-valued properties and shorthands.
Viewport units and additional font-relative units remain unsupported.
See the [CSS length scope](../docs/css.md#cascade-and-computed-values).
Thirty new regressions, the solution build and all 14,676 solution tests pass
locally. Formatting reports only the three findings reproduced on base `ad0bca6`.

The static `:any-link` pseudo-class matches HTML `a` and `area` elements with
an `href` attribute in stylesheets and DOM queries. It follows current attribute
presence, including empty or non-navigable values, without changing navigation
policy or exposing history. See the
[static selector scope](../docs/css.md#static-selectors). Its 28 regressions,
the solution build and all 14,789 solution tests pass locally; local V8 smoke
passes. Formatting reports only the three findings reproduced on base `ad0bca6`.

The static `:link` pseudo-class now matches the same HTML hyperlinks, treating
all links as unvisited without consulting browsing history. This
privacy-preserving policy follows Selectors Level 4; `:visited` remains an
explicit unsupported selector, including in mixed selector lists. CSS cascade,
live DOM queries and retained page rendering share the existing matcher.
The increment adds 30 regression cases and removes two obsolete unsupported-selector cases.
The solution build, local V8 smoke, all 816 CSS, 352 Scripting, 30 Content,
1,212 Browser and 14,972 solution tests pass locally. Formatting reports only
the three findings reproduced on base `ad0bca6`; changed C# files pass separately.

The screen-only CSS engine now evaluates nested `@media` groups with an empty
or comma-separated `all`/`screen`/`print` list. Active groups retain their
cascade positions; print-only contents are skipped. Unsupported conditions and
active nested imports remain diagnostics, and nested imports are never fetched.
This does not implement feature queries, device-dependent evaluation or general
conditional rules. See [screen media-type rules](../docs/css.md#screen-media-type-rules).
Its 36 new regressions, solution build and all 14,825 solution tests pass locally.
Formatting reports only the three findings reproduced on base `ad0bca6`.

The finite CSS cascade accepts `none`, `underline`, `overline` and `line-through` for the
`text-decoration` shorthand and `text-decoration-line`, including the existing
`initial`, `inherit`, `unset` and `revert` CSS-wide keywords. The UA `:link`
rule supplies both its unvisited blue color and an underline; `ins` and `u`
also receive the HTML underline default, while `del`, `s` and `strike` receive
the HTML line-through default. Paint uses each decorating ancestor's color and
exact registered OpenType metrics for underlines and line-throughs; overlines
use registered font cap height and underline thickness as a bounded UA metric
policy. Descendant `none` does not cancel an ancestor decoration, and missing
line-through metrics fail explicitly. Other decoration
style/color/thickness values, atomic-inline decoration and skip-ink remain
unsupported.

Bounded solid inline `background-color` now creates one merged rectangular
fragment per text-backed non-replaced inline element and line. Fragments use
laid-out text/space advances, paint before their line's text with ancestor
layers first, and are limited by `LayoutOptions.MaxInlineBackgroundOperations`
(default 1,000,000). Inline margins/padding/borders and backgrounds on or around
atomic widgets or line breaks remain explicit failures; image/gradient
backgrounds, clipping, radii and zero-advance ink remain unsupported. The HTML
`mark` UA default integrates this path with yellow background and black text;
author overrides remain in the normal cascade. See the [layout](../docs/text-layout.md#ordinary-flow),
[CSS](../docs/css.md) and [painting](../docs/painting.md) guides.
Validation: the full solution build passed with zero warnings, all 16,154
solution tests passed, and `dotnet format VisualWeb.slnx --verify-no-changes
--no-restore --exclude third_party` passed.
Commit `7bd6e99` is pushed. Linux x64/arm64, Windows x64/arm64 and CodeQL
checks passed ([Linux](https://github.com/khmseu/VisualWeb/actions/runs/41359886765),
[Windows](https://github.com/khmseu/VisualWeb/actions/runs/41359886868),
[CodeQL](https://github.com/khmseu/VisualWeb/actions/runs/41359886768)).

The earlier underline-only parser increment added 36 regressions and its
extension added CSS default/cascade, native underline-pixel and descendant-
propagation coverage. CSS (1,102), Paint (65) and Content (88) tests passed;
the solution build and formatting verification passed. The changed-tree full
suite passed 16,077 tests on retry and the base suite at `3d00c0f` passed
16,072. An earlier local full run and first Windows x64 CI run timed out in the
unchanged `UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport`
test; both the local full-suite retry and Windows x64 CI rerun passed, but no
root cause was established. Commit `c6f13b1` was pushed and Linux, Windows
x64/arm64 and CodeQL CI passed.

Pass 1 adds CSS line-through cascade/defaults, paint-command/metric, native
pixel/scroll and retained content-pixel coverage. Focused CSS (1,134), Paint
(67) and Content (96) suites pass. The solution build has zero warnings, all
16,141 solution tests pass, and formatting verification passes. Commit
`f7a83d5` is pushed; Linux, Windows x64/arm64 and CodeQL CI pass (runs
41350401406, 41350401385 and 41350401525).

Pass 2 adds the HTML UA underline defaults for `ins` and `u` through the
existing cascade and paint path. CSS (1,136) and Content (98), the zero-warning
solution build, all 16,145 solution tests and solution formatting verification
pass locally. Commit, push and CI status remain to be verified.

The current engine implements finite static block/inline rendering. Missing essentials include:

- Flexbox, grid, broader tables, floats and positioning; margin collapse is implemented
  for adjacent block siblings and eligible parent/first-or-last block-child edges.
- Conditional/feature-based media queries, custom properties, calculations, modern selectors, and broader CSS properties. (`:scope`, `:any-link`, `:link` and filtered `:nth-child(An+B of S)`/`:nth-last-child(An+B of S)` are supported for stylesheets and DOM queries; `:has`, visited/dynamic state, namespaces and pseudo-elements remain missing.)
- Images/replaced elements, general controls and broader list
  styling, decorations, nested scrolling, and general overflow layout. Root
  horizontal document scrolling is browser-owned and does not implement CSS overflow.
- Default `ul`, `menu` and legacy `dir` unordered lists now render with outside markers, including
  nested and empty items. UA items use `display:list-item`; inherited
  `list-style-type:disc/circle/square/decimal/decimal-leading-zero/none`, the alphabetic and Roman
  styles `lower-alpha`/`upper-alpha`/`lower-roman`/`upper-roman` and the
  `lower-latin`/`upper-latin` aliases, outside positioning and no marker image
  are supported. Graphical markers use bounded geometry and current-color
  ellipse or rectangle painting, not synthetic DOM text. Ordered lists use separately shaped
  decimal (including zero-padded), ASCII alphabetic or Roman markers with `start`, `reversed` and `li value`;
  alphabetic ordinals wrap bijectively and fall back to decimal at zero or below.
  Roman styles use decimal fallback outside 1..3999, not extended overlines.
  Zero-padded decimal counts a negative sign toward its two-character minimum.
  Nested lists have
  independent numbering, hidden/non-list-items do not count, and marker
  suppression preserves numbering. CSS square and hollow circle markers reuse
  the same bounded outside position and current color as discs, using a filled
  rectangle or a single clipped, inset outline command respectively. The
  HTML UA marker defaults now use circles with one list ancestor and squares
  with two or more; ordered lists remain decimal, author styles still override
  UA rules. `menu` has `ul`-equivalent block/padding and bounded list layout.
  `dir` uses its HTML block/padding/marker defaults and bounded direct-`li`
  geometry as presentation only, without DOM list ownership or ordered-list
  behavior.
  HTML UA list margins are 1em above and below outer lists and zero on
  descendants of `dir`/`dl`/`menu`/`ol`/`ul`; vertical writing and
  arbitrary `display:list-item` elements remain unsupported.
  Numbering attributes accept HTML integer
  syntax within signed 32-bit limits and fail visibly beyond that range.
  Legacy `type` hints support ASCII-case-insensitive disc/circle/square/none
  on `ul`/`li` and exact `1`, `a`, `A`, `i` and `I` on `ol`/`li`, using the author presentational
  hint origin and shared CSS assignment budget. `menu` attributes `type`,
  `start` and `reversed` do not affect list rendering. Unsupported or malformed
  types on the supported hint elements, other marker styles, inside positioning
  and arbitrary list-item elements remain explicit failures. See the
  [list layout scope](../docs/text-layout.md#default-unordered-lists) and
  [paint guide](../docs/painting.md#paint-order-and-supported-output).
  Local validation: the decimal increment adds 19 regressions covering CSS,
  exact numbering/geometry/budgets, native marker pixels, offline content and
  local/process retained repainting; the solution build and all 14,253
  solution tests pass. Solution formatting still reports
  only the three existing findings reproduced on base commit `81bb414`.
  The earlier finite `list-style` shorthand increment supported
  disc/square/decimal/none, outside positioning, image none, resets and CSS-wide
  keywords; invalid or unsupported components diagnose the complete declaration
  atomically instead of partially applying values. Its initial 20 CSS/native-content
  regressions, solution build and all 14,273 solution tests passed locally;
  formatting retained only the same three documented baseline findings.
  The square-marker increment adds 23 CSS, layout, paint, content and browser
  regressions. The solution build and all 14,911 solution tests pass locally;
  formatting reports only the three findings reproduced on base `ad0bca6`.
  The circle increment extends the same shorthand and covers CSS cascade,
  geometry and limits, transparent center and single-composite pixels, large
  scroll offsets, offline content, and retained local/process browser repainting.
  The solution build and all 15,025 solution tests pass locally, with 53 net new
  cases. Solution formatting reports only the three findings reproduced on
  base commit `b47a5a0`; other changed C# files pass separately.
  The subsequent nested-UA increment changes the earlier all-disc nested
  default. The solution build and all 15,045 solution tests pass locally;
  formatting reports only those same three baseline findings, while all
  C# files changed in this increment pass a targeted format check.
  The nested-UA margin increment adds 20 CSS/layout/content/browser
  regression cases. The solution build and all 15,065 solution tests pass;
  formatting reports only the same three baseline findings, and changed C#
  files pass a targeted format check.
  The list-type presentational hint increment adds 32 net CSS, layout,
  native-content and local/process browser regression cases. Its solution
  build, V8 smoke and all 15,097 solution tests pass locally. The solution
  formatter reports only the three findings reproduced on base `b47a5a0`,
  including two in unchanged lines of `StaticLayout.cs`; the other changed
  C# files pass a separate format check.
  The alphabetic-marker increment adds 54 net regression cases across CSS,
  layout, paint, native content and local/process browser rendering. Its
  solution build, local V8 smoke and all 15,151 solution tests pass. The
  solution formatter reports only the three findings reproduced on base
  `b47a5a0`, including two unchanged lines of `StaticLayout.cs`; the other
  changed C# files pass a separate format check.
  The Roman-marker increment adds 61 net regression cases across CSS, layout,
  paint, native content and local/process browser rendering, including all
  3,999 values in both Roman styles against an independent reference. The
  solution build, local V8 smoke and all 15,212 solution tests pass; solution
  formatting reports only the same three baseline findings, with all other
  changed C# files passing a targeted format check.
  The zero-padded decimal increment adds 35 net regressions covering the entire
  -10..10 boundary, cascade, layout, budgets, native pixels and retained browser
  rendering. The solution build, local V8 smoke and all 15,247 solution tests
  pass; solution formatting reports only the same three baseline findings, with
  all other changed C# files passing a targeted format check.
  The `menu` list-layout increment adds 13 net CSS, layout, paint, native-pixel
  and browser regressions. The solution build, local V8 smoke and all 15,260
  solution tests pass; the solution formatter reports only the same three
  baseline findings, with other changed C# files passing a targeted check.
- Transforms, gradients, rounded borders, stacking contexts, and advanced compositing.

Nonwrapping `white-space:pre/nowrap` now accepts supported Latin/common
punctuation (including ordinary URL and hyphenated text) without soft wrapping;
spaces/forced breaks and horizontal overflow remain mode-appropriate.
`normal`/`pre-line` support a leading ASCII hyphen before a digit and internal
hyphens between ASCII letters/digits in one text node. Internal hyphens break
only before a letter, not before a digit; `-10` and `2026-10-31` stay
unbroken. A solidus between two ASCII letters or two ASCII digits likewise
stays unbroken, including `and/or`, `1/2` and `24/7`. These cases retain
source identity and share bounded break-search work and table sizing.
The ASCII infix separators `.`, `,`, `:` and `;` between ASCII letters/digits
in one text node likewise stay unbroken, allowing `example.com`, `1,000.25`
and `12:30` without changing space/hyphen breaks or intrinsic sizing.
Internal `@`, `_` and `+` between ASCII letters/digits in one text node also
stay unbroken, allowing `first.last+tag@example.com` and
`user_name@example.com` through the same bounded layout and retained rendering.
Other solidus forms, unsupported internal infix contexts (including adjacent
separators or non-ASCII neighbors), unsupported neighbors of those email
joiners, broader punctuation/Unicode-break algorithms, cross-node word shaping,
unsupported scripts/bidi/controls and missing-font handling remain unsupported.
Supported inline form controls now provide soft-wrap opportunities on both
sides in wrapping modes, including beside U+00A0; `pre`/`nowrap` remain
nonwrapping. Direct control adjacency to U+035C..U+0362 glue in wrapping
modes fails explicitly until line-break backtracking is implemented.
See [ordinary text flow](../docs/text-layout.md#ordinary-flow).
The earlier nonwrapping increment's 17 new regressions, solution build and all
14,357 solution tests pass; formatting retains only the three established
baseline findings.
The internal-hyphen increment adds 27 regressions covering deterministic
wrapping, work limits, intrinsic table sizing, native pixels, retained resize,
link geometry and visible text selection. The solution build, all 138 Layout,
26 Content, 1,200 Browser and 14,852 solution tests pass locally. Formatting
reports only the three findings reproduced on base `ad0bca6`.
The internal-solidus increment adds 33 regressions covering unbroken runs,
explicit exclusions, mixed hyphen work limits, table sizing, native pixels and
local/process retained link selection. The solution build, all 171 Layout,
29 Content, 1,206 Browser and 14,944 solution tests pass locally. Formatting
reports only the same three baseline findings; changed test files pass separately.
The ASCII infix-separator increment adds 48 layout, native-content and
local/process browser regression cases. Its solution build, local V8 smoke and
all 15,308 solution tests pass; the solution formatter reports only the three
baseline findings, with changed test files passing a targeted check. Earlier
full runs each hit an unchanged V8 or browser deadline test; both passed
individually and the subsequent serialized full run passed.
The email-joiner increment adds 74 net layout, native-content and local/process
browser cases, including exact table widths, work limits, cancellation and
retained link selection. The solution build, all 15,403 solution tests and
solution formatting verification pass locally, as does the local V8 smoke.
General email/URL breaking, automatic hyphenation and Unicode line breaking
remain unsupported; manual U+00AD opportunities in bounded ASCII words are now
supported.
The bounded numeric and atomic-control increment adds 350 net layout,
native-content and local/process browser cases. It covers negative numbers,
dates, fractions, mixed hyphen opportunities, intrinsic widths, whitespace,
explicit glue rejection and retained selection. The solution build, all 15,753
solution tests, solution formatting and local V8 smoke pass.

HTML `align` presentational hints on `p` and `h1`–`h6` now map exact
ASCII-case-insensitive left/right/center/justify values to the existing
`text-align` cascade and layout paths. Invalid values and other elements are
ignored. Focused CSS, layout, native-content and local/process browser tests
cover cascade, assignment limits, mutation, wrapped geometry and retained
resize; no broader alignment behavior is added. See
[HTML rendering hints](https://html.spec.whatwg.org/multipage/rendering.html#tables-2)
(local ID `html`).
Focused validation: CSS align filter 21 passed; layout alignment/justification
filter 29 passed; native-content alignment/justification filter 5 passed;
local/process browser alignment/justification filter 6 passed. The CSS project
regressions also passed (1,033 cases), and formatting verification of the
modified C# files passed. An initial complete run passed 15,986 cases and
failed one unchanged shell form-navigation test. The same assertion failed on
base commit `087954f` with a test-only 150ms external-transport delay, and
passed with that delay when Return was sent only for pending confirmations;
the exact cause of the original failure remains unproven. A complete rerun
passed 15,986 cases and failed the unchanged
`UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport` shell test
with a resource deadline. That same test and deadline were reproduced on
baseline `37dc296` with a test-only 100ms transport delay; the precise cause
of either uninstrumented full-run failure is not established. Both tests
passed three subsequent focused repetitions.

The previously rejected `text-align:justify` now supports bounded English
inter-word justification on soft-wrapped lines. Collapsed ASCII spaces absorb
equal shares of positive slack; final and forced-break lines remain
start-aligned, and source/selection/link geometry follows the expanded glyph
advances. A no-break space on a line needing expansion and a missing shaped
space glyph fail explicitly. Other justification methods, `text-align-last`,
`text-justify`, broader script handling and Unicode word separators remain
unsupported. See [ordinary text flow](../docs/text-layout.md#ordinary-flow).
This increment adds 21 net regression cases. The solution build, local V8
smoke and all 15,329 solution tests pass, including 338 Layout, 42 Content and
1,236 Browser cases. The solution formatter reports the same three baseline
findings on unchanged lines; all changed test files pass a targeted check.

Basic canonical HTML tables now support automatic intrinsic column sizing,
separate borders, one or two spacing lengths (one for both axes, or horizontal
then vertical), the HTML `cellspacing`, nonzero `table[width]`,
`table[cellpadding]`, bounded `table[border]`, and nonzero `td`/`th` `height`
hints,
top-aligned text/block cells, and table/cell/row/group/column background colors
and solid borders through ordinary paint flow. Table widths act as minima;
header/footer groups are ordered around body groups.
`cellpadding` sets the four equal padding sides of corresponding cells from a
non-negative integer pixel value, with bounded aggregate attribute work.
Nonzero pixel `height` values on `td`/`th` set minimum cell heights; percentage
cell heights fail explicitly because CSS 2.2 does not define their row-sizing
behavior. Other table-part `height` attributes remain unsupported.
Bounded horizontal `colspan` distributes spanned intrinsic minimum/maximum
constraints equally across tracks; the total column grid is capped by
`LayoutOptions.MaxTableColumns` before allocation and repeated track work by
`LayoutOptions.MaxTableColumnOperations`. Positive `rowspan` and `rowspan=0`,
one caption, and bounded column/group tracks and widths are supported as
documented. Anonymous/arbitrary CSS tables, collapsed borders, fixed layout,
nested tables/widgets, percentages inside cells and other legacy presentation
attributes (including `height` on other table parts, `border` on table parts
other than `table`, and `nowrap` outside `td`/`th`) remain unsupported. See the
[exact supported scope and limits](../docs/text-layout.md#basic-automatic-tables).
The table increment adds 32 regressions covering CSS, intrinsic/actual geometry,
exact work limits and cancellation, native pixels, and local/process
scroll/link/retained resize behavior. Build, touched suites and all 14,340
solution tests pass locally. Formatting reports only the three established
baseline findings, not new table findings.

Pass 10 accepts row-group and row `background-color` on canonical tables.
Existing parent-before-child paint traversal paints these layers below cells,
so transparent cells reveal row colors and row spacing reveals the group color.
Margins, padding, borders and row/group sizing remain unsupported. Column
backgrounds were unsupported at that earlier point and are implemented by
Pass 7 above. Layout (807), Content (93), the zero-warning solution build, all
16,131 solution tests and solution formatting verification pass locally.

**A particularly restrictive current limitation:** parent-edge margin collapsing is limited to eligible first/last block-child edges without intervening content, borders or padding (bottom propagation additionally requires auto height and zero min-height). Some CSS values parse successfully but remain unsupported downstream in layout or paint.

HTML `div[align]` now supplies the bounded `text-align` presentational hints
`left`, `right`, `center`, `middle` and `justify`, with ASCII-case-insensitive
matching and `middle` mapped to `center` through the existing cascade. Legacy
HTML `center` is block-level by default and supplies the same bounded
`text-align:center` presentational hint. `table[align=center]` supplies
horizontal auto-margin hints, centering supported explicit-width tables.
HTML `figure` now receives 40px left/right user-agent margins in the supported
horizontal LTR subset; its captions remain ordinary block flow. HTML
`address` now defaults to italic through the UA sheet and still requires an
explicitly registered italic face for rendering.
The HTML table-cell `align` attribute now maps `left`, `right`, `center`,
`middle` and `justify` on `td`/`th` to `text-align`, with ASCII-case-insensitive
matching and `middle` mapped to `center`; `absmiddle` also maps to `center` on
these six table elements. The same values on `tr`, `thead`, `tbody` and `tfoot`
now map to inherited `text-align`. Legacy over-constrained descendant-margin
alignment, table left/right floats and other alignment targets remain
unsupported. CSS `vertical-align:baseline`, `middle` and `bottom` now position
canonical table-cell contents against their final row height, including the
complete height and internal spacing of row-spanning cells; `top` remains the
UA default. Pass 8 adds explicit CSS-parser and exact single-/multi-row-span
geometry regressions. CSS (1,142), Layout (839), Content (99) and Paint (71)
tests pass; the solution build has zero warnings/errors, all 16,188 solution
tests pass, and solution format verification passes. Commit `8edd05b` is pushed;
Linux development, Windows confinement (x64/arm64) and CodeQL CI pass (runs
42357015761, 42357015749 and 42357015436). On the CI-recording commit, the
unchanged Windows x64 navigation test intermittently duplicated requests on
the first run; the failed-job-only rerun passed, so Windows run 42357742176 is
green. The Pass 8 increment adds 14 CSS cascade cases, 13 layout
acceptance/rejection cases and one retained-resize pixel regression. CSS
(1,116), Layout (798), Content (89), the solution build (zero warnings/errors),
all 16,105 solution tests and format verification pass.

Pass 9 adds HTML `td`/`th` `valign=top`, `middle` and `bottom` as
ASCII-case-insensitive author presentational hints, using the existing
single-row and row-span alignment behavior. At that time, baseline, invalid
cell values and row/group `valign` remained unsupported and failed explicitly
at layout. CSS
(1,149), Layout (852), the zero-warning solution build, all 16,208 solution
tests and formatting verification pass locally. Commit `ce09478` is pushed and
Linux x64/arm64, Windows x64/arm64 and CodeQL CI pass (runs 42362747599,
42362747677 and 42362747202).

Pass 10 adds CSS and HTML `td`/`th` baseline alignment, including row-spanning
cells. A cell's first in-flow line baseline (or its content bottom if empty)
aligns with the maximum baseline offset among baseline-aligned cells starting
in the row. For baseline row-spans, any added height uses the existing even
deficit distribution; CSS 2.2 does not define this row-height policy. UA cells
remain top-aligned, and row/group `valign` remains unsupported.
CSS (1,152), Layout (853) and Content (100) tests pass. The solution build
reports zero warnings/errors; all 16,213 solution tests and formatting
verification pass. The retained-content regression verifies baseline `valign`
against equivalent CSS across resize. Commit `348ad31` is pushed; Linux x64/arm64,
Windows x64/arm64 and CodeQL CI pass (runs 42373689351, 42373689357 and
42373689317).

The caption-placement increment supports CSS 2.2 `caption-side:top/bottom`,
including inherited bottom positioning for the existing first-child caption.
Bottom captions follow the table box and contribute to wrapper height without
changing intrinsic column sizing. Multiple, later-child and non-HTML captions
remain unsupported. CSS tests (1,152), Layout tests (854), the zero-warning
solution build, all 16,214 solution tests, solution format verification and
`git diff --check` pass locally. Commit `ef3247f` is pushed; Linux, Windows
confinement and CodeQL CI pass (runs
[42379320965](https://github.com/khmseu/VisualWeb/actions/runs/42379320965),
[42379321055](https://github.com/khmseu/VisualWeb/actions/runs/42379321055) and
[42379320829](https://github.com/khmseu/VisualWeb/actions/runs/42379320829)).

Pass 2 supports CSS 2.2 percentage widths on canonical `col` and `colgroup`
elements. Definite-width tables resolve against the table width; automatic
tables use a bounded deterministic solve against their final width. A
column-group deficit is shared evenly across its tracks. Constraints without
a finite solution fail explicitly. Layout tests (858), the zero-warning
solution build, all 16,218 solution tests and format verification pass locally.
Commit `dee2a86` is
pushed; Linux, Windows confinement and CodeQL CI pass (runs
[42381800740](https://github.com/khmseu/VisualWeb/actions/runs/42381800740),
[42381800852](https://github.com/khmseu/VisualWeb/actions/runs/42381800852) and
[42381800232](https://github.com/khmseu/VisualWeb/actions/runs/42381800232)).

Pass 3 extends inherited CSS 2.2 `border-spacing` to accept one or two
nonnegative lengths. One length applies to both axes; two values specify
horizontal then vertical spacing. Relative `em`/`rem` values compute to
absolute pixels, and layout uses the horizontal value for column geometry and
the vertical value for row and rowspan geometry. CSS tests (1,155), Layout
tests (859), the zero-warning solution build, all 16,222 solution tests,
format verification and `git diff --check` pass locally. Commit `9102c49` is
pushed; Linux (Run 42384229690), Windows confinement (Run 42384229722) and
CodeQL (Run 42384229517) pass.

Pass 4 supports the HTML `table[cellspacing]` presentational hint: values that
parse as non-negative integers set equal horizontal and vertical pixel spacing.
Malformed values add no hint, and normal author CSS overrides the hint. CSS
tests (1,161), Layout tests (861), the zero-warning solution build, all 16,230
solution tests, format verification and `git diff --check` pass locally.
Commit `146952f` is pushed; Linux (Run 42388005024), Windows confinement
(Run 42388005016) and CodeQL (Run 42388004385) pass.

Pass 5 extends percentage `col`/`colgroup` constraints to auto-width tables.
The bounded solver resolves them against the final table width, charges
repeated work to the shared table-column operation limit, and rejects
constraints without a finite solution. Regression coverage includes final
width resolution, overlapping group/column constraints, unsatisfiable
percentages and the operation limit. Layout (867), the zero-warning solution
build, all 16,236 solution tests, solution format verification and
`git diff --check` pass locally. Commit `de132ad` is pushed; Linux (Run
42396138538), Windows confinement (Run 42396138531, x64/arm64) and CodeQL
(Run 42396138216) pass.

Pass 6 supports the HTML `table[width]` presentational hint through the
standard nonzero dimension parser. Positive lengths map to pixels and
percentages resolve against the containing block; zero and invalid values add
no hint, while values outside the finite numeric range fail explicitly.
CSS and layout regressions cover parsing, cascade precedence, attribute/work
limits, actual table widths and continued rejection of width attributes on
other table parts. CSS (1,171), Layout (870), the zero-warning solution build,
all 16,249 solution tests, format verification and `git diff --check` pass
locally. The HTML cache was refreshed before implementation. Commit and CI
`fb73991` is pushed; Linux development (Run 42401385159), Windows confinement
x64/arm64 (Run 42401385143) and CodeQL (Run 42401384901) pass. Pass 6 is
complete.

Pass 7 extends the HTML table `align` presentational hint to `tr`, `thead`,
`tbody` and `tfoot`, accepting ASCII-case-insensitive `left`, `right`,
`center`, `middle` and `justify`; the inherited text alignment reaches cells.
Legacy alignment of over-constrained descendant margins remains unsupported,
and invalid row/group values still fail explicitly at layout. CSS (1,174),
Layout (891), the zero-warning solution build, all 16,273 solution tests,
format verification and `git diff --check` pass locally. Commit `ae7f1ae` is
pushed; Linux (Run 42474057086), Windows confinement x64/arm64 (Run 42474057143) and Push on main/CodeQL (Run 42474056897) pass. Pass 7 is
complete.

Pass 8 adds the local HTML rendering rule's `align=absmiddle` alias for
`text-align:center` on `td`, `th`, `tr`, `thead`, `tbody` and `tfoot`. CSS
cascade coverage, layout acceptance and exact centered-cell geometry verify
the behavior; other elements and unsupported table-alignment behaviors remain
unchanged. CSS (1,177), Layout (898), the zero-warning solution build, all
16,283 solution tests, solution format verification and `git diff --check`
pass locally. Commit `25e1ab4` is pushed; Linux development
([Run 42478735102](https://github.com/khmseu/VisualWeb/actions/runs/42478735102)),
Windows confinement x64/arm64
([Run 42478735101](https://github.com/khmseu/VisualWeb/actions/runs/42478735101))
and Push on main/CodeQL
([Run 42478735123](https://github.com/khmseu/VisualWeb/actions/runs/42478735123))
all pass. Pass 8 is complete; two increments remain in this ten-pass request.

Pass 9 supports HTML `valign=baseline/top/middle/bottom` on `tr`, `thead`,
`tbody` and `tfoot` as defaults for contained cells. The nearest row wins over
its row group, while cell CSS and cell `valign` hints override; this is a
bounded HTML compatibility rule, not general CSS inheritance. Invalid
row/group values and unsupported targets continue to fail explicitly.

CSS (1,183), Layout (908), the zero-warning solution build, all 16,299
solution tests, format verification and `git diff --check` pass locally.
Pass 9 is complete locally; one increment remains in this ten-pass request.
Commit `dd42bec` is pushed. Linux development
([Run 42485850844](https://github.com/khmseu/VisualWeb/actions/runs/42485850844)),
Windows confinement x64/arm64
([Run 42485850871](https://github.com/khmseu/VisualWeb/actions/runs/42485850871))
and Push on main/CodeQL
([Run 42485850925](https://github.com/khmseu/VisualWeb/actions/runs/42485850925))
pass.

Pass 10 selects bounded HTML `body[bgcolor]` support for simple-page
rendering. It reuses the legacy color parser and author presentational-hint
cascade, with an independent aggregate raw-attribute budget. CSS and offline
pixel regressions pass. CSS (1,191), Content (101), all 16,308 solution
tests, the zero-warning solution build, format verification and
`git diff --check` pass locally. Commit `49ab268` is pushed; Linux
development (Run 42490116966), Windows confinement x64/arm64 (Run 42490116900)
and Push-on-main/CodeQL (Run 42490116932) pass. Pass 10 and the requested
ten-increment run are complete.

For the next ten-increment request, Pass 1 adds HTML `body[text]` as a
bounded legacy-color `color` presentational hint. It inherits through ordinary
CSS, has an independent aggregate raw-attribute budget, and is verified by
focused cascade/budget tests and an offline rendered-pixel regression. CSS
(1,199), Content (102), the solution build (0 warnings/errors), and format
verification pass. The full solution run passed every test assembly except for
one `VisualWeb.Browser.Tests.InlineScriptTests.StructuralEqualityObservesLifecycleChangesWithTransactionalResize(process: True)`
V8 deadline timeout; the full Browser project had 1,332 passes and that single
failure. Rerunning the two cases of that test in isolation passed. No cause for
the full-run timeout is established. Commit `a571e76` is pushed; Linux
development (Run 42496849796), Windows confinement x64/arm64 (Run 42496849835),
and Push-on-main/CodeQL (Run 42496849427) all pass. Pass 1 is complete; nine
increments remain in this request.

Pass 2 implements the HTML `body[link]` legacy-color hint on document `:link`
elements only. The existing static selector intentionally treats links as
unvisited without history access; `vlink`/`:visited` and `alink`/`:active`
remain unsupported. Cascade, inherited glyph color, mutation, raw UTF-16 and
assignment limits, and offline pixel regressions pass. CSS (1,208), Content
(103), the solution build (0 warnings/errors), all 16,327 solution tests, and
format verification pass locally. Commit `8716cd6` is pushed; Linux development
(Run 42503046700), Windows confinement x64/arm64 (Run 42503046721), and
Push-on-main/CodeQL (Run 42503046339) pass. Pass 2 is complete; eight
increments remain in this request.

Pass 3 implements the explicitly documented gap in ordinary list rendering:
bounded `<dir>` support. It reuses the existing outside-marker layout for
direct `li` children and the HTML UA block, 40px start-padding, list-margin and
depth-dependent marker defaults. This is presentation only; it does not add
DOM list ownership, ordered-list behavior, inside markers, or arbitrary
`display:list-item` support. The local HTML source (`#lists`) was checked on
2026-11-08. CSS (1,209), Layout (909), and Content (104) tests pass. The
solution build has zero warnings/errors; all 16,330 solution tests and format
verification pass. The first solution-wide run encountered two unrelated
CPU-pressure browser-test failures; all three affected test cases passed in
isolation on the implementation, and the missing-cgroup-path failure also
reproduced on the unchanged base commit. The subsequent full solution run
passed. `git diff --check` passes. Commit `1429526` is pushed; Linux
development (Run 42510288621), Windows confinement x64/arm64
(Run 42510288595) and Push-on-main/CodeQL (Run 42510288546) pass.
Pass 3 is complete; seven increments remain.

The proposed Pass 4 `dd` indentation was already present in the CSS user-agent
stylesheet before the attempt. Commit `9a0f78c` added a duplicate declaration
and unnecessary CSS-budget increases but did not add behavior; the correction
removes the duplicate and restores the original budgets. The added CSS/layout
tests and documentation are retained to verify and describe the existing
support. This is not a completed increment; seven remain after Pass 3.

Evidence: `CSS scope`, `layout restrictions`, `painting limitations`, and
`specs/cache/html.html#lists`.

Pass 4 implements the HTML `bgcolor` presentational hint for
`table`, `thead`, `tbody`, `tfoot`, `tr`, `td` and `th`. The cached HTML
`#tables-2` rule maps these attributes to `background-color`; the existing
bounded legacy-color parser, author-hint cascade and table background paint
layers are reused. The new aggregate raw UTF-16 budget is separate from the
body-color limit. Background-image attributes and other elements' `bgcolor`
remain unsupported. Focused CSS (1,216) and Content (105) tests pass, as do
the zero-warning solution build and format verification. All 16,339 solution
tests pass on retry. The first full-suite run hit the unrelated
`ProcessTests.CpuThrottledExchangeCanBeCanceledOrTimedOutWithoutAffectingOtherTabs`
case because its transient cgroup `cpu.stat` path disappeared; both parameters
pass in isolation. Browser implementation and test sources are unchanged from
the pass base, and the same missing-path issue was previously reproduced on
base `1b749f6`. Commit [`dff4edd`](https://github.com/khmseu/VisualWeb/commit/dff4edd7e9595503b98df3c9a0e88ee10616f811)
is pushed. Linux development ([run](https://github.com/khmseu/VisualWeb/actions/runs/42524681927)),
Windows confinement ([run](https://github.com/khmseu/VisualWeb/actions/runs/42524681949))
and CodeQL ([run](https://github.com/khmseu/VisualWeb/actions/runs/42524681823))
all pass. Pass 4 is complete; six requested increments remain.

Pass 5 supports the HTML table `cellpadding` hint. A table's successfully
parsed non-negative integer supplies all four pixel padding properties to its
corresponding `td`/`th` cells through the author presentational-hint cascade.
Attribute scanning has an independent aggregate raw UTF-16 budget and parses
each table value once; nearest-table ownership keeps nested tables separate.
Invalid values add no hint, author CSS overrides the hint, and attributes on
other table elements remain unsupported. Focused CSS and layout tests cover
parsing, cascade, mutation, nested tables, exact geometry, assignment and
attribute limits, and unsupported attribute placement.
Local validation passes: CSS (1,225), Layout (912), solution build (zero
warnings/errors), format verification, and all 16,350 solution tests on retry.
The first full-suite run had one scripting deadline failure in an unchanged
test; its isolated rerun and the full-suite retry both pass. Commit
[`5770646`](https://github.com/khmseu/VisualWeb/commit/57706463914520f084567cdfae0d9b7bdc6daa16)
is pushed; Linux development
([run](https://github.com/khmseu/VisualWeb/actions/runs/42531254218)),
Windows confinement
([run](https://github.com/khmseu/VisualWeb/actions/runs/42531254221)) and CodeQL
([run](https://github.com/khmseu/VisualWeb/actions/runs/42531253690)) pass.
Pass 5 is complete; five of the ten requested increments remain.

Pass 6 supports the HTML boolean `nowrap` attribute on `td` and `th`. Attribute
presence maps to the existing `white-space:nowrap` author presentational hint,
and its value is ignored. The existing bounded nonwrapping layout path handles
intrinsic cell sizing; normal author CSS overrides the hint. `nowrap` on the
table, rows and row groups remains explicitly unsupported. CSS (1,229), Layout
(913), the zero-warning solution build, all 16,355 solution tests,
`dotnet format VisualWeb.slnx --verify-no-changes --no-restore --exclude
third_party`, and `git diff --check` pass locally. Commit
[`e24bf1e`](https://github.com/khmseu/VisualWeb/commit/e24bf1e12f04fff7c8e3ddf18e1a2c049a1378eb)
is pushed. Linux development
([run](https://github.com/khmseu/VisualWeb/actions/runs/42536481559)),
Windows confinement
([run](https://github.com/khmseu/VisualWeb/actions/runs/42536481451)) and
Push on main/CodeQL
([run](https://github.com/khmseu/VisualWeb/actions/runs/42536481151)) pass.
Pass 6 is complete; four requested increments remain.

Pass 7 implements the HTML `height` hint on `td`/`th`. Nonzero dimension values
map to CSS `height`; positive pixel values contribute to the existing minimum
cell-height layout. Zero and invalid values add no hint, and percentage cell
heights fail explicitly because CSS 2.2 does not define their row-sizing
behavior. A separate aggregate raw UTF-16 limit bounds the attribute scan.
`height` on tables, rows and row groups remains unsupported. CSS (1,233),
Layout (914), the zero-warning solution build, all 16,360 solution tests,
format verification and `git diff --check` pass locally. Feature commit
`d5726575be58e09658ab4224fba856e1bae3ed66` is pushed to `main`. Linux
development (run 42540838824), Windows confinement (42540838782) and
CodeQL/Push on main (42540838464) all pass. Pass 7 is complete; three of the
requested ten increments remain.

Pass 8 maps nonzero `td`/`th` HTML `width` dimensions to CSS `width`, under an
independent aggregate raw UTF-16 limit. The existing intrinsic cell-width
constraints handle positive pixel widths, including bounded `colspan`
distribution; normal author CSS overrides the hint. Zero and invalid values
add no hint. Percentage cell widths and `width` attributes on other table
parts remain explicitly unsupported. CSS (1,237), Layout (915), the
zero-warning solution build, all 16,365 solution tests, format verification and
`git diff --check` pass locally. Feature commit
`5da1a7ff62a5f16548599c49009a88ca85a1d8a8` is pushed to `main`. Linux
development (run 42545600550), Windows confinement (42545600498) and
CodeQL/Push on main (42545600021) all pass. Pass 8 is complete; two of the
requested ten increments remain. The separate tracker/context commit
`08bf613` also has passing Linux development (42546640879), Windows
confinement (42546640844) and Push on main/CodeQL (42546640429) workflows.

Pass 9 adds the HTML `tr[height]` dimension hint, including zero, through the
author presentational-hint cascade and an independent aggregate raw UTF-16
limit. Nonnegative pixel heights become row minimums combined with cell heights
and content; row CSS may override the hint. Percentage row heights fail
explicitly because CSS 2.2 does not define their behavior. Table and row-group
heights remain unsupported. CSS (1,241), Layout (915), all 16,369 solution
tests, the zero-warning solution build and format verification pass locally.
Feature commit `d27699f` is pushed to `main`; Linux development
([42550788954](https://github.com/khmseu/VisualWeb/actions/runs/42550788954)),
Windows confinement
([42550788843](https://github.com/khmseu/VisualWeb/actions/runs/42550788843))
and Push on main/CodeQL
([42550788551](https://github.com/khmseu/VisualWeb/actions/runs/42550788551))
all pass. Pass 9 is complete; one of the ten requested increments remains.

Pass 10 adds HTML `col[width]` as a CSS width presentational hint, including
zero and percentages, under its own aggregate raw UTF-16 limit. The existing
bounded column-sizing path applies pixel and percentage constraints, and
ordinary author CSS overrides the hint. `colgroup[width]` and width attributes
on other table parts remain unsupported. CSS (1,245), Layout (919) and the
zero-warning solution build pass locally. All 16,377 solution tests,
format verification and `git diff --check` also pass. Feature commit
`73c61c7` is pushed to `main`; Linux development
([42553906266](https://github.com/khmseu/VisualWeb/actions/runs/42553906266)),
Windows confinement
([42553906302](https://github.com/khmseu/VisualWeb/actions/runs/42553906302))
and Push on main/CodeQL
([42553905200](https://github.com/khmseu/VisualWeb/actions/runs/42553905200))
all pass. Pass 10 completes the requested ten increments.

Continuation after the ten-pass request adds the standard HTML `<hr>` UA
defaults and paints the required inset border with a deterministic 3D shade
choice. The defaults remain in the normal disableable UA cascade; other
non-solid border styles and legacy `hr` attribute hints remain unsupported.
This follow-up maps the standard `hr[width]` dimension hint into
the author presentational-hint cascade, including zero and percentages, with
an aggregate raw UTF-16 limit. The existing block-width layout path handles
the resulting size; other legacy `hr` hints remain unsupported. CSS (1,346),
Layout (1,001), the zero-warning solution build, all 16,581 solution tests,
format verification and `git diff --check` pass locally. Commit `23609d6` is
pushed; Linux (run
[43126817154](https://github.com/khmseu/VisualWeb/actions/runs/43126817154)),
Windows confinement
([43126816817](https://github.com/khmseu/VisualWeb/actions/runs/43126816817))
and CodeQL
([43126816471](https://github.com/khmseu/VisualWeb/actions/runs/43126816471))
pass. Pass 1 is complete; nine increments remain in this request.

Pass 2 supports the standard `hr[align]` values `left`, `right` and `center`
as physical horizontal-margin presentational hints. Invalid and unsupported
values add no hint, and ordinary author CSS still overrides the attributes.
CSS (1,348), Layout (1,002), the zero-warning solution build, all 16,584
solution tests, format verification and `git diff --check` pass locally.
Commit `d203532` is pushed; Linux development
([43130981709](https://github.com/khmseu/VisualWeb/actions/runs/43130981709)),
Windows confinement
([43130981534](https://github.com/khmseu/VisualWeb/actions/runs/43130981534))
and Push on main/CodeQL
([43130981386](https://github.com/khmseu/VisualWeb/actions/runs/43130981386))
pass. Pass 2 is complete; eight increments remain.

Pass 3 adds the standard solid-border hint for `hr[color]` and `hr[noshade]`,
and maps valid `hr[color]` legacy values to CSS `color`. The four border-side
longhands are emitted individually so they enter the supported cascade;
ordinary author CSS overrides them. Color-attribute scanning has an independent
aggregate raw UTF-16 limit. Empty and invalid color values leave `color`
unchanged while attribute presence still triggers the solid border. `hr[size]`
remains unsupported. CSS (1,350), the zero-warning solution build, all 16,586
solution tests, format verification and `git diff --check` pass locally.
Commit `e84de9e` is pushed; Linux development
([43135088646](https://github.com/khmseu/VisualWeb/actions/runs/43135088646)),
Windows confinement
([43135089070](https://github.com/khmseu/VisualWeb/actions/runs/43135089070))
and CodeQL
([43135088626](https://github.com/khmseu/VisualWeb/actions/runs/43135088626))
pass. Pass 3 is complete; seven increments remain.

Pass 4 implements the standard `hr[size]` hints. With `color` or `noshade`
present, the parsed non-negative integer sets all four border widths to half
its value; otherwise size 1 sets the bottom border width to zero and sizes
above 1 set height to size minus 2 pixels. Without `color`/`noshade`, size 0
and invalid values add no size hint. The scan has an independent aggregate raw
UTF-16 limit. CSS (1,352), Layout (1,003), the zero-warning solution build, all
16,589 solution tests, format verification and `git diff --check` pass locally.
Commit `91f7b7f` is pushed; Linux development
([43139094812](https://github.com/khmseu/VisualWeb/actions/runs/43139094812)),
Windows confinement
([43139094632](https://github.com/khmseu/VisualWeb/actions/runs/43139094632))
and CodeQL
([43139094157](https://github.com/khmseu/VisualWeb/actions/runs/43139094157))
pass. Pass 4 is complete; six increments remain.

Pass 5 implements bounded HTML `table[border]` rendering. Parsed
non-negative integers become four table border-width presentational hints;
parse errors default to 1px. When the value is nonzero or invalid, conditional
UA rules add outset table borders and 1px inset borders on corresponding cells;
zero does not activate those rules. The author-hint and UA origins remain
separate, with later UA rules retaining their cascade order. CSS (1,360),
Layout (1,004) and Paint (90) focused suites pass; the zero-warning solution
build, all 16,599 solution tests, format verification and `git diff --check`
pass locally. Commit `8ace1a1` is pushed; Linux development
([43145540509](https://github.com/khmseu/VisualWeb/actions/runs/43145540509)),
Windows confinement
([43145540433](https://github.com/khmseu/VisualWeb/actions/runs/43145540433))
and CodeQL
([43145540214](https://github.com/khmseu/VisualWeb/actions/runs/43145540214))
pass. Pass 5 is complete; five increments remain.

This ten-pass request begins by painting CSS `outset` borders with the
opposite deterministic light/dark sides, covering the common raised-edge
effect. `groove`, `ridge`, dashed, dotted and double border styles remain
unsupported. CSS
(1,246), Paint (73), Content (106), the zero-warning solution build and format
verification pass. A first parallel `dotnet test VisualWeb.slnx --no-build`
run hit one timeout in the unrelated browser navigation test
`ShellTests.UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport`;
that test passed in isolation on both base and working revisions. The full
serial-project rerun (`dotnet test VisualWeb.slnx --no-build -m:1`) passes all
16,381 tests. Commit `3304add49eafcc8dd920ea544e053365058c0ff2` is pushed.
Linux development
([42714571836](https://github.com/khmseu/VisualWeb/actions/runs/42714571836)),
Windows confinement x64/arm64
([42714571820](https://github.com/khmseu/VisualWeb/actions/runs/42714571820))
and Push on main/CodeQL
([42714571721](https://github.com/khmseu/VisualWeb/actions/runs/42714571721))
pass.

Pass 1 of the next ten-pass request paints CSS `outset` borders using the
opposite deterministic light/dark sides, producing a raised appearance.
Four-sided display-list geometry and CPU pixels are tested; `groove`, `ridge`,
dotted and double remain unsupported. The Paint suite (73), solution build
(zero warnings/errors), format verification and all 16,381 solution tests pass
locally. Commit `086e064` is pushed; Linux development
([42727229201](https://github.com/khmseu/VisualWeb/actions/runs/42727229201)),
Windows confinement x64/arm64
([42727229121](https://github.com/khmseu/VisualWeb/actions/runs/42727229121))
and Push on main/CodeQL
([42727229412](https://github.com/khmseu/VisualWeb/actions/runs/42727229412))
pass.

Pass 2 paints CSS `dashed` borders as square-ended segments, using three
border-widths per dash and two per gap, restarting at each physical side.
Every segment consumes the existing display-command budget. Paint tests cover
exact segment geometry/pixels and a command-limit failure. Other unsupported
border styles remain `groove`, `ridge`, `dotted` and `double`. The Paint (73)
and Content (106) suites, zero-warning solution build, format verification and
all 16,381 serial solution tests pass locally. The first full run exposed an
old Content assertion that `dashed` must fail; it was updated to retain the
failure check for `dotted`, then the final full run passed. Commit `90b9474`
is pushed; Linux, Windows confinement (x64/arm64) and CodeQL CI passed
([Linux](https://github.com/khmseu/VisualWeb/actions/runs/42732340775),
[Windows](https://github.com/khmseu/VisualWeb/actions/runs/42732340725),
[CodeQL](https://github.com/khmseu/VisualWeb/actions/runs/42732340478)).
Pass 2 is complete; eight increments remain in this request.

Pass 3 adds bounded CSS `groove` and `ridge` painting as paired outer/inner
shade bands, reusing the deterministic inset/outset shading in opposite
orders. Each band uses the existing display-command budget; `dotted` and
`double` remain unsupported. Paint (74), the zero-warning solution build,
format verification and all 16,382 serial solution tests pass locally. Commit
`d835936` is pushed; Linux, Windows confinement (x64/arm64) and CodeQL CI pass
([Linux](https://github.com/khmseu/VisualWeb/actions/runs/42737897730),
[Windows](https://github.com/khmseu/VisualWeb/actions/runs/42737897888),
[CodeQL](https://github.com/khmseu/VisualWeb/actions/runs/42737896350)).
Pass 3 is complete; seven increments remain in this request.

Pass 4 adds CSS `double` borders as two solid bands, each one third of the
border width, separated by a transparent one-third gap. Every band consumes
the existing display-command budget; `dotted` remains unsupported. Paint (75),
the zero-warning solution build, format verification and all 16,383 serial
solution tests pass locally. Commit `f85b76f` is pushed; Linux, Windows
confinement x64/arm64 and CodeQL CI pass. Pass 4 is complete; six increments
remain in this request.

Pass 5 adds CSS `dotted` borders as centered round dots whose diameter and gap
equal the border thickness. Every dot consumes the display-command budget;
sides too short to contain a full dot fail explicitly. Paint (77), Content
(106), the zero-warning solution build, format verification and all 16,385
serial solution tests pass locally. Commit `b06b2fc` is pushed; Linux, Windows
confinement x64/arm64 and CodeQL CI pass. Pass 5 is complete; five increments
remain in this request.

Pass 6 adds the CSS `text-decoration-color` longhand for underlines and
line-throughs. It follows the normal color cascade, defaults to `currentColor`,
and is non-inherited; a descendant's color cannot recolor an ancestor's
decoration. The shorthand remains limited to its supported line-only grammar.
CSS (1,247), Paint (79), the zero-warning solution build, format verification
and all 16,388 serial solution tests pass locally. Commit `b85319f` is pushed;
Linux (run 42763658777), Windows confinement x64/arm64 (run 42763659027) and
CodeQL (run 42763658072) pass. Pass 6 is complete; four requested increments
remain.

Pass 7 adds non-inherited `text-decoration-style` with initial `solid` and
bounded `double` rendering for underline and line-through. The shorthand now
accepts at most one supported line, style and color component each in any
order, resetting omitted values to `none`, `solid` and `currentColor`. Other
decoration styles remain unsupported. CSS (1,269), Paint (82), the
zero-warning solution build, format verification and all 16,413 serial solution
tests pass locally. Commit `384e99b` is pushed to `main`; Linux development
(run 42769753973), Windows confinement x64/arm64 (run 42769753360) and
CodeQL/Push on main (run 42769753102) all pass. Pass 7 is complete; three
requested increments remain.

Pass 8 adds `overline` to `text-decoration-line` and the `text-decoration`
shorthand. Paint uses the registered font's cap height and underline thickness
as its bounded UA metric policy; origin color/style, double bands, metric
validation and command limits are covered. CSS (1,272), Paint (84), the
zero-warning solution build, format verification and all 16,418 serial
solution tests pass locally. The first solution test run failed in the
unmodified browser cgroup-cleanup test when its `cpu.stat` file disappeared;
the complete rerun passed, including all 1,333 Browser tests. Commit
`266d245` is pushed; Linux development (run 42874627946), Windows confinement
x64/arm64 (run 42874627593) and CodeQL/Push on main (run 42874629254) pass.
Pass 8 is complete; two requested increments remain.

Pass 9 adds bounded `text-decoration-thickness` support from CSS Text
Decoration Level 4. The non-inherited longhand accepts `auto`, `from-font`,
the UA-mapped `thin`/`medium`/`thick` widths, and nonnegative supported
lengths/percentages; the four-component shorthand includes and resets it.
Underline, overline and line-through carry the selected thickness through
preflight and rasterization, with explicit zero suppressing the paint command.
CSS (1,287), Paint (88), the zero-warning solution build, all 16,437 solution
tests, format verification and `git diff --check` pass locally. Pass 9 is
committed as `98c6fa8` and pushed to `main`. Linux development, Windows
confinement x64/arm64 and CodeQL all pass. Pass 9 is complete; one requested
increment remains.

Pass 10 allows distinct combinations of `underline`, `overline` and
`line-through` in `text-decoration-line` and the `text-decoration` shorthand.
Duplicate lines and `none` combined with a visible line remain invalid;
unsupported values such as `blink` remain diagnostics. Each originating line
uses its own existing command and shares normal paint-budget preflight. CSS
(1,291), Paint (89), the zero-warning solution build, all 16,442 solution
tests, format verification and `git diff --check` pass locally. Commit
`002d38e` is pushed to `main`. Linux development (run 42893005649), Windows
confinement x64/arm64 (run 42893005685) and CodeQL (run 42893004754) pass.
The first Windows x64 attempt hit an unrelated Browser test timeout; the full
Windows rerun passed. Pass 10 completes the requested ten increments.

For the newly requested ten-pass run, Pass 1 adds inherited CSS
`text-indent` for bounded first-line indentation in ordinary block flow.
Lengths and percentages, including negative values, are supported; percentages
resolve against the block's content width. `hanging` and `each-line` remain
unsupported. Automatic table intrinsic sizing includes pixel indents and
rejects percentage indents explicitly. Focused CSS (1,302) and Layout (924)
tests pass. The solution build passed with zero warnings/errors; all 16,458
solution tests, format verification and `git diff --check` pass. Feature commit
`0dd3c9e` and integration commit `a072c01` are pushed. Upstream documentation
consolidation moved the standards inventory to [standards.md](../docs/standards.md),
where the new scope entry is retained. Linux (run
[42911691215](https://github.com/khmseu/VisualWeb/actions/runs/42911691215)),
Windows confinement (run
[42911692261](https://github.com/khmseu/VisualWeb/actions/runs/42911692261))
and CodeQL (run
[42911690623](https://github.com/khmseu/VisualWeb/actions/runs/42911690623))
pass on `a072c01`. See the [CSS scope](../docs/css.md#cascade-and-computed-values)
and [ordinary flow](../docs/text-layout.md#ordinary-flow).

Pass 2 adds inherited CSS `text-align-last` for the final formatted line and
lines preceding forced breaks. `auto`, start/end, left/right, center and
justify are supported; `match-parent` remains unsupported. Automatic table
intrinsic sizing measures unexpanded text. Focused CSS (1,317) and Layout (927)
tests pass; the solution build has zero warnings/errors, all 16,476 solution
tests pass, and format verification plus `git diff --check` pass. Commit
`3887986` is pushed to `main`. Linux (run
[42919437099](https://github.com/khmseu/VisualWeb/actions/runs/42919437099)),
Windows confinement (run
[42919437137](https://github.com/khmseu/VisualWeb/actions/runs/42919437137))
and CodeQL (run
[42919437408](https://github.com/khmseu/VisualWeb/actions/runs/42919437408))
pass. Eight increments remain after this pass. See the
[CSS scope](../docs/css.md#cascade-and-computed-values) and
[ordinary flow](../docs/text-layout.md#ordinary-flow).

Pass 3 adds inherited CSS Text `text-transform` for ASCII `uppercase` and
`lowercase`, with initial value `none`. Layout transforms text before shaping
without mutating DOM text or changing UTF-16 cluster positions; non-ASCII
letters fail explicitly, and `capitalize`, `full-width` and `full-size-kana`
remain unsupported. CSS (1,329), Layout (929), the zero-warning solution
build, all 16,490 solution tests, format verification and `git diff --check`
pass locally. Feature commit `0200283` is pushed to `main`. Linux development
(run [42925954320](https://github.com/khmseu/VisualWeb/actions/runs/42925954320)),
Windows confinement x64/arm64
(run [42925954248](https://github.com/khmseu/VisualWeb/actions/runs/42925954248))
and Push on main/CodeQL
(run [42925954109](https://github.com/khmseu/VisualWeb/actions/runs/42925954109))
all pass. Pass 3 is complete; seven increments remain.

Pass 4 adds inherited CSS Text `word-spacing`, initially `normal`, with
nonnegative supported lengths resolved to absolute lengths before inheritance.
Layout applies the spacing to collapsed and preserved ASCII spaces before line
fitting, including soft-wrap decisions. Negative lengths, percentages and
non-ASCII word separators remain unsupported; see the [CSS scope](../docs/css.md#cascade-and-computed-values)
and [ordinary flow](../docs/text-layout.md#ordinary-flow). CSS (1,344), Layout
(931), the zero-warning solution build, all 16,507 solution tests, format
verification and `git diff --check` pass locally. Feature commit `2dd5026` is
pushed to `main`; Linux development (run
[42931828540](https://github.com/khmseu/VisualWeb/actions/runs/42931828540)),
Windows confinement x64/arm64
([42931828466](https://github.com/khmseu/VisualWeb/actions/runs/42931828466))
and Push on main/CodeQL
([42931828462](https://github.com/khmseu/VisualWeb/actions/runs/42931828462))
pass. Pass 4 is complete; six increments remain.

Pass 5 supports bounded `white-space:pre-wrap`: ASCII spaces and segment-break
newlines are preserved, wrapping occurs after a sequence of spaces, and
line-ending spaces hang outside line alignment and intrinsic width. At the end
of Pass 5, mixed whitespace modes, preserved tabs/form feeds, `break-spaces`
and pre-wrap space runs adjacent to Unicode glue remained unsupported. CSS
(1,344), Layout (940), the zero-warning solution build, all 16,516 solution
tests, format verification and `git diff --check` pass locally. Feature commit
`23d1d91` is pushed to `main`; Linux development (run
[42938502799](https://github.com/khmseu/VisualWeb/actions/runs/42938502799)),
Windows confinement x64/arm64
([42938502824](https://github.com/khmseu/VisualWeb/actions/runs/42938502824))
and Push on main/CodeQL
([42938502178](https://github.com/khmseu/VisualWeb/actions/runs/42938502178))
pass. Pass 5 was complete with five further increments remaining. See the
[CSS scope](../docs/css.md#cascade-and-computed-values)
and [ordinary flow](../docs/text-layout.md#ordinary-flow).

Pass 6 adds bounded `white-space:break-spaces`: ASCII spaces and segment-break
newlines are preserved, with a soft-wrap opportunity after every space,
including between adjacent spaces. Trailing spaces contribute to line
alignment and automatic table intrinsic width. Mixed whitespace modes,
preserved tabs/form feeds, non-ASCII space separators, atomic-widget
boundaries, and preserved spaces adjacent to Unicode glue remain unsupported.
The Layout suite (946) and solution build (0 warnings/errors) pass; the full
solution suite (16,522), format verification and `git diff --check` pass.
Feature commit `5b498da` is pushed to `main`; Linux development
(run [42943325472](https://github.com/khmseu/VisualWeb/actions/runs/42943325472)),
Windows confinement x64/arm64
([42943325301](https://github.com/khmseu/VisualWeb/actions/runs/42943325301))
and Push on main/CodeQL
([42943325315](https://github.com/khmseu/VisualWeb/actions/runs/42943325315))
pass. Pass 6 is complete; four requested increments remain.

Pass 7 extends bounded `white-space:break-spaces` wrapping to supported atomic
inline form controls. Preserved spaces adjacent to a control can break
individually; exact-fit content remains on one line. General inline-blocks,
mixed whitespace modes, preserved tabs/form feeds, non-ASCII space separators
and preserved spaces adjacent to Unicode glue remain unsupported. The Layout
suite (951), solution build (0 warnings/errors), full solution suite (16,527),
format verification and `git diff --check` pass locally. Feature commit
`c69f482` is pushed to `main`; Linux development
(run [42949667326](https://github.com/khmseu/VisualWeb/actions/runs/42949667326)),
Windows confinement x64/arm64
(run [42949667251](https://github.com/khmseu/VisualWeb/actions/runs/42949667251))
and CodeQL
(run [42949666801](https://github.com/khmseu/VisualWeb/actions/runs/42949666801))
pass. Pass 7 is complete; three requested increments remain.

Pass 8 adds bounded HTML `<wbr>` opportunities to wrapping
whitespace modes and automatic table minimum-content sizing. Adjacent
same-style text is shaped together when unbroken and mapped to source nodes at
glyph-cluster boundaries; unsupported style/inline-wrapper boundaries and
clusters spanning source nodes fail explicitly. `pre` and `nowrap` suppress
the opportunity. The focused tests (16), Layout suite (967), solution build
(0 warnings/errors), full solution suite (16,543), format verification and
`git diff --check` pass locally. One initial full-suite run had a single
failure in the unrelated CPU-throttled browser process test; its two cases
passed in isolation and the full-suite rerun passed. Feature commit `c4e01e1`
is pushed to `main`; Linux development
(run [42957196183](https://github.com/khmseu/VisualWeb/actions/runs/42957196183)),
Windows confinement x64/arm64
(run [42957196261](https://github.com/khmseu/VisualWeb/actions/runs/42957196261))
and CodeQL
(run [42957195483](https://github.com/khmseu/VisualWeb/actions/runs/42957195483))
pass. Pass 8 is complete; two requested increments remain.

Pass 9 adds bounded manual U+00AD soft-hyphen opportunities between ASCII
letters or digits within one text node. The character is omitted from
unbroken shaping and shaped as the conditional glyph only when its break is
selected; `pre` and `nowrap` hide it. Leading, trailing, repeated and
non-ASCII-adjacent soft hyphens remain unsupported, as do general Unicode
line breaking and automatic hyphenation. Focused layout regressions (24),
native shaping (1), Engine.Layout (981), Engine.Text (18), solution build
(0 warnings/errors), full solution tests (16,558), format verification and
`git diff --check` pass locally. Feature commit `6ae83a3` is pushed to `main`;
Linux development
(run [42963750524](https://github.com/khmseu/VisualWeb/actions/runs/42963750524)),
Windows confinement
(run [42963748885](https://github.com/khmseu/VisualWeb/actions/runs/42963748885))
and CodeQL
(run [42963748532](https://github.com/khmseu/VisualWeb/actions/runs/42963748532))
pass. Pass 9 is complete; one requested increment remains. See
[Text and layout](../docs/text-layout.md#ordinary-flow).

Pass 10 adds bounded U+2010 HYPHEN soft-wrap opportunities in wrapping
whitespace modes when the character is internal to one text node and adjacent
to ASCII letters or digits. A break is allowed after U+2010 only before an
ASCII letter, and the visible hyphen remains on the broken line. `pre` and
`nowrap` do not wrap at U+2010. The existing greedy fitting, `<wbr>` interaction,
automatic table minimum-content sizing, cancellation and shared work budget
are retained. Leading, trailing, repeated and non-ASCII-adjacent U+2010
characters, other dash characters, general Unicode line breaking and automatic
hyphenation remain unsupported. Focused layout regressions (128), native
shaping (1), Engine.Layout (1,000), Engine.Text (19), solution build
(0 warnings/errors), full solution tests (16,578), format verification and
`git diff --check` pass locally. The exact line-break budget succeeds at 17
operations and fails at 16. Feature commit `f0570c5` is pushed to `main`;
Linux development
(run [42967745855](https://github.com/khmseu/VisualWeb/actions/runs/42967745855)),
Windows confinement
(run [42967745894](https://github.com/khmseu/VisualWeb/actions/runs/42967745894))
and Push on main/CodeQL
(run [42967745101](https://github.com/khmseu/VisualWeb/actions/runs/42967745101))
pass. Pass 10 completes the requested ten increments. See
[Text and layout](../docs/text-layout.md#ordinary-flow).

### 6. A persistent browser JavaScript environment

V8 and substantial bounded DOM bindings **are implemented**. JavaScript is not wholly missing.

However:

- Page scripting is disabled by default.
- Enabled scripts include bounded parser-blocking inline and browser-brokered
  external classic scripts.
- There is no persistent HTML event loop. Opted-in documents now retain their
  renderer-local host/listeners after initial execution, but only for bounded
  trusted link-event dispatch (1024 click/auxclick events combined per document; failures invalidate the
  host until reload); no timers, tasks or other callbacks run later.
- Bounded import-free inline modules with top-level `await` are implemented;
  module `defer` has no effect and is ignored. Module imports/loaders and
  `async` scheduling, classic `async`/`defer`, timers, workers, script-visible
  networking/storage, and full Window/Web IDL behavior remain unimplemented
  and lower-priority work.
- Synthetic events, finite lifecycle/microtask processing and the narrow link-click
  dispatch exist, but not general ongoing page interaction.
- WebAssembly is explicitly disabled in the current host.
- Clone cancellation coverage distinguishes pre-canceled calls (which do not
  invalidate an unused host) from cancellation during a still-running script after
  a successful clone. The script continues running after cloning so timer delays
  cannot let the cancellation regression finish without observing cancellation.

Evidence: `scripting scope`, `short-lived page script host`, and clone-cancellation
regressions.

### 7. Internationalization, accessibility, and broader web APIs

Remaining areas include:

- RTL/bidi, complex-script shaping, general Unicode line breaking and automatic
  hyphenation, font fallback, and automatic font matching. Manual U+00AD
  opportunities are supported only in the bounded ASCII subset documented in
  [Text and layout](../docs/text-layout.md#ordinary-flow).
- IME composition/preedit and accessibility integration. Clipboard support is
  bounded to browser-owned page-text copying and pasting or range copying in
  editable text/search/email/tel/url/password/date/time/datetime-local/month/week/number/textarea
  fields and the address bar. Page-text caret stops inside multi-character
  shaping clusters remain unsupported.
- Storage APIs, service workers, canvas, audio/video, WebGL/WebGPU, and the wider browser API surface.

Evidence: `text/layout exclusions`, `platform input limitations`, and `standards-growth roadmap`.

### 8. Distribution and comprehensive validation

Linux and Windows implementation and native CI configurations exist; Windows support should not be described as merely a placeholder.

Still outstanding:

- Real desktop validation for Wayland keyboard/IME and high-DPI behavior.
- Broader conformance coverage: current tests exercise selected WPT/html5lib fixtures, not the full web platform.
- Routine Linux confinement/resource-exhaustion coverage: Linux CI runs confined-renderer pixel/crash-restart, rejected-handshake/no-fallback, per-tab resource-scope isolation/cleanup, task-limit recovery, bounded CPU-throttle cancellation/deadline, inline-script deadline recovery, isolated kernel-OOM renderer/controller recovery, and tab-close-under-CPU-pressure cleanup integration tests.
- Production packaging, installation/update workflows, and deployment hardening. Current confinement requires trusted framework-dependent deployments; Linux self-contained/single-file deployment is unsupported.

Evidence: `platform validation`, `HTML conformance coverage`, `Linux CI`, `Windows CI`, and `deployment prerequisites`.

## Recommended priority

**Approved HTML/DOM workstream (2026-11-23):** For HTML/DOM work, follow the
[common-support roadmap](whatwg-html-dom-completion-roadmap.md) and its
[deferred register](html-dom-deferred.md): prioritize common website behavior,
then low-cost adjacent features, and keep the rest revisitable. This scoped
priority takes precedence over the general standards-estimate ranking for this
workstream; it does not change the ranking rule for other standards.

**Standards-priority update (2026-11-15; revised from 2026-11-12):** Before
each next standards-driven feature selection, consult the approximate coverage
estimates in [standards.md](../docs/standards.md#support-status). Rank only
partially implemented WHATWG standards and select a bounded, testable,
actionable gap for the standard or standards with the highest current estimate
between 0% and 100%; treat tied estimates equally and recalculate at the next
feature selection. At the 2026-11-15 inventory, WHATWG URL and WHATWG Encoding
were tied highest at ~30%. If the highest-ranked WHATWG standard has no
actionable Missing item, consider the next-highest partial WHATWG estimate.
Other standards, including ECMAScript and CSS standards, are not candidates
under this rule. These estimates are rough ordering heuristics, not conformance
scores. Keep unsupported behavior explicit and do not mark a standard complete
or claim full support without evidence covering its applicable requirements.
Once no actionable standards-driven increment remains, continue with the
existing recommended priorities below, in their current order.

**URL and Encoding estimate review (2026-11-16):** Following a request to
verify both estimates, [standards.md](../docs/standards.md#support-status) now
gives WHATWG URL ~60% and WHATWG Encoding ~55% rather than ~30% each. The URL
estimate credits the vendored parsing, host (IDNA/IPv4/IPv6/opaque),
serialization and origin machinery, validated with no skips against the full
pinned WPT `urltestdata.json` (896 vectors), `toascii.json` and
`IdnaTestV2.json` fixtures; the chief missing surface is the mutable URL API
with state-override parsing, `searchParams` linkage, `URLSearchParams`
sort/iteration and sequence or record initialization, and the parser's legacy
query encoding-override. The Encoding estimate credits the
complete label table (228 labels to 40 encodings), the official index data,
whole-buffer decoders for every encoding in the standard with the spec's
state-machine rules, the decode/BOM-sniff hooks and the UTF-8
`TextEncoder.encode()`/`encodeInto()` operations; all legacy encoders,
incremental/streaming decoding and the `TextDecoder`/stream classes remain
missing. These remain coarse ordering heuristics, not conformance audits.
Under the standards-priority rule, WHATWG URL (~60%) is now the single highest
partial WHATWG estimate for the next standards-driven selection, with WHATWG
Encoding (~55%) next; the earlier ~30% tie statement is superseded.

**Standards-selection update (2026-11-14):** ECMAScript remains highest at
~85%, but its remaining tracker gaps require module loaders/resources or
persistent event-loop capabilities that are outside approved phase 11w. The
next partial estimates are HTML and DOM (~20%); this pass selected the
standards-defined HTML behavior that `defer` has no effect on inline modules.
It does not enable module `async`, imports or external module loading.

**ECMAScript estimate review (2026-11-14):** Following a request to reassess
the estimate, [standards.md](../docs/standards.md#support-status) now gives
ECMAScript ~90% rather than ~85%. The estimate counts ECMAScript language
features; browser-specific globals, timers, workers and the persistent HTML
event loop are host/platform behavior and are excluded. Module import
resolution and `SharedArrayBuffer`/`Atomics` remain disabled. This is still a
rough estimate, not a conformance audit; ECMAScript remains the highest
partial estimate.

**Standards-selection update (2026-11-14, after estimate review):** For this
pass, ECMAScript remained the highest partial estimate (~90%) but its remaining
tracked items require work outside approved phase 11w. CSS Syntax and CSS Color
were tied next at ~35%; CSS Color was selected because its documented finite
color parser had a concrete, bounded gap in the standard `hwb()` notation.
This pass adds that syntax and its static sRGB conversion. The CSS Color
estimate is now ~40%; CSS Syntax at ~35% is consequently the highest remaining
partial estimate for the next selection. The earlier note selecting HTML/DOM
as next is superseded by this re-evaluation.

**CSS Syntax selection update (2026-11-14):** The next bounded gap was the
optional `unicode-range` token extension, explicitly excluded from the existing
tokenizer. `CssOptions.EnableUnicodeRangeTokenExtension` now enables typed
inclusive ranges for hexadecimal, wildcard and hyphenated forms; the option
defaults off so ordinary tokenization is unchanged. This is syntax support
only: `@font-face`, descriptor validation, font loading and font selection
remain unsupported. CSS Syntax remains approximately 35% and remains the
highest partial standard for the next selection; these estimates are rough
ordering heuristics, not conformance scores. The local `css-syntax` source was
checked 2026-11-07 in the manifest and was fresh, so no cache refresh was
needed. CSS tests (1,387), Debug and Release solution builds, Debug and Release
full-suite runs (16,653 each), and format verification pass. No CSS-specific
native smoke applies.

**Next standards selection (2026-11-14):** Rechecking the remaining gaps after
the Unicode-range tokenizer extension found no comparably bounded CSS Syntax
increment in the tracker: its remaining at-rule semantics are broad and span
other feature specifications. CSS Color remains higher at ~40% versus CSS
Syntax at ~35%, and its documented unsupported `color()` syntax has a bounded
in-gamut `color(srgb ...)` subset. This pass adds that subset with explicit
diagnostics for unsupported spaces and out-of-gamut channels. The local
`css-color` source was checked 2026-11-07 in the manifest and was fresh; no
refresh was needed. Validation and remaining gaps are recorded after the
implementation below.

**Local validation:** The CSS test project passes (1,404 tests); Debug and
Release solution builds have zero warnings/errors; both full solution test runs
pass all 16,670 tests; `dotnet format ... --verify-no-changes` and
`git diff --check` pass. No CSS-specific native smoke applies.
Commit `02c13ac` is pushed to `main`. Linux development
([run 43608274646](https://github.com/khmseu/VisualWeb/actions/runs/43608274646)),
Windows confinement on x64/arm64
([run 43608274684](https://github.com/khmseu/VisualWeb/actions/runs/43608274684))
and CodeQL
([run 43608274473](https://github.com/khmseu/VisualWeb/actions/runs/43608274473))
all pass.

**Next CSS Color selection (2026-11-14):** After the in-gamut `color(srgb ...)`
increment, the still-unsupported `srgb-linear` predefined space is the next
bounded `color()` extension. The fresh local CSS Color 4 section specifies its
range and transfer function. This pass adds in-gamut linear-light sRGB converted
to the existing 8-bit sRGB representation; other spaces and gamut mapping
remain unsupported.

**Local validation:** The CSS test project passes (1,421 tests); Debug and
Release solution builds have zero warnings/errors; both full solution test runs
pass all 16,687 tests; `dotnet format ... --verify-no-changes` and
`git diff --check` pass. The code review approved the implementation. No
CSS-specific native smoke applies.
Commit `6f2cf3c` is pushed to `main`. Linux development
([run 43612068563](https://github.com/khmseu/VisualWeb/actions/runs/43612068563)),
Windows confinement
([run 43612068566](https://github.com/khmseu/VisualWeb/actions/runs/43612068566))
and CodeQL
([run 43612068784](https://github.com/khmseu/VisualWeb/actions/runs/43612068784))
all pass. Linux ARM64's initial run and first failed-job rerun hit the same
stale-pixel assertion in the unchanged browser shell test; the next failed-job
rerun passed on ARM64. Linux x64 and Trunk checks passed on the initial run;
Windows x64/ARM64 and CodeQL passed.

**Local validation:** 14 focused Display-P3 cases and all 1,435 CSS tests pass.
Debug and Release solution builds have zero warnings/errors; both full
solution suites pass all 16,701 tests; format verification passes. Code review
approved the implementation. No CSS-specific native smoke applies.
Feature commit `6ecc220` was pushed with remote main updates integrated by
merge commit `375cfb5`. Linux development
([run 43617047610](https://github.com/khmseu/VisualWeb/actions/runs/43617047610)),
Windows confinement
([run 43617047675](https://github.com/khmseu/VisualWeb/actions/runs/43617047675))
and CodeQL
([run 43617046891](https://github.com/khmseu/VisualWeb/actions/runs/43617046891))
all pass. Linux passed on x64/ARM64 with Trunk checks; Windows passed on
x64/ARM64. The run also included upstream commit `893a937`, which adds a
wait-for-pages step to the previously flaky shell repaint test.

**Pass 5 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40% versus CSS Syntax at ~35%). After encoded Display-P3,
this increment adds linear-light Display-P3 (`color(display-p3-linear ...)`):
the same primaries and D65 white point, but linear input channels. Inputs stay
bounded to [0,1], and converted values outside sRGB remain diagnosed rather
than gamut-mapped. CSS Color 4 section 10.5 and the conversion algorithm in
sections 11 and 19 are in the local cache, checked 2026-11-07 and fresh.

**Pass 5 implementation (locally validated):** The existing P3 matrix now
accepts linear channels without source gamma decoding before applying the sRGB
output transfer function. Numeric/percentage inputs, `none`, slash alpha,
case-insensitive space names, bounded source channels, sRGB-gamut rejection
and atomic shorthand behavior are covered. Thirteen focused linear Display-P3
cases and all 1,447 CSS tests pass. Debug/Release solution builds have zero
warnings/errors, and both full suites pass all 16,713 tests. Format verification
and `git diff --check` pass. Commit `cc550b8` is pushed. Linux development
([run 43621051210](https://github.com/khmseu/VisualWeb/actions/runs/43621051210))
and CodeQL
([run 43621051599](https://github.com/khmseu/VisualWeb/actions/runs/43621051599))
pass. Windows confinement
([run 43621051186](https://github.com/khmseu/VisualWeb/actions/runs/43621051186))
passes on x64/arm64. Pass 5 is complete; five of the ten requested increments
remain.

**Pass 6 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40% versus CSS Syntax at ~35%). The next finite `color()`
space, A98 RGB, defines `[0,1]` channels, percentages, its transfer exponent
and D65 primaries/conversion in CSS Color 4 sections 10.6, 11 and 19. This
increment adds bounded `color(a98-rgb ...)` conversion only for results inside
sRGB; other spaces and gamut mapping remain unsupported. The local source was
checked 2026-11-07 and is fresh.

**Pass 6 implementation (focused tests pass):** The A98 transfer exponent and
the cached D65 conversion matrices now feed the shared sRGB gamut check and
rounded 8-bit output. The standards' A98 example, numeric/percentage channels,
`none`, alpha, invalid syntax/ranges and atomic shorthand behavior have
regressions; 13 focused tests and all 1,460 CSS tests pass. Debug/Release
solution builds have zero warnings/errors; both full suites pass all 16,726
tests. Format verification and `git diff --check` pass. Commit `b0ef6e6` is
pushed; Linux development
([run 43625000259](https://github.com/khmseu/VisualWeb/actions/runs/43625000259)),
Windows confinement
([run 43625000194](https://github.com/khmseu/VisualWeb/actions/runs/43625000194))
and CodeQL
([run 43624999793](https://github.com/khmseu/VisualWeb/actions/runs/43624999793))
all pass.

**Pass 7 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40%). The next bounded profile selected is `rec2020`
(CSS Color 4 section 10.8), with [0,1] channels, a 2.4 transfer exponent and
D65 primaries. Its conversion can reuse the existing sRGB gamut rejection and
8-bit output policy. D50 ProPhoto RGB, other color spaces and gamut mapping
remain unsupported; the local CSS Color cache checked 2026-11-07 is fresh.

**Pass 7 implementation (locally validated):** `color(rec2020 ...)` applies
the 2.4 transfer exponent and the composed D65 conversion matrix, then reuses
the shared sRGB gamut check and 8-bit encoding. Thirteen focused tests and all
1,473 CSS tests pass. Debug/Release solution builds have zero warnings/errors;
both full test suites pass all 16,739 tests. Format verification and
`git diff --check` pass. Feature commit `26f354f` is pushed. Linux development
([run 43629055052](https://github.com/khmseu/VisualWeb/actions/runs/43629055052)),
Windows confinement
([run 43629055107](https://github.com/khmseu/VisualWeb/actions/runs/43629055107))
and CodeQL
([run 43629054825](https://github.com/khmseu/VisualWeb/actions/runs/43629054825))
all pass. Pass 7 is complete; three of the ten requested increments remain.

**Pass 8 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40%). The next increment adds `color(xyz-d65 ...)` and its
`color(xyz ...)` alias from CSS Color 4 section 10.9. Unlike RGB profiles,
XYZ channels are not range-clamped; D65 XYZ converts directly to linear sRGB,
and results outside the supported sRGB output gamut remain diagnostics.
`xyz-d50` and gamut mapping remain unsupported. The local CSS Color cache
checked 2026-11-07 is fresh.

**Pass 8 implementation (locally validated):** `color(xyz-d65 ...)` and
`color(xyz ...)` use the CSS Color 4 D65 XYZ-to-linear-sRGB matrix. Finite
numeric/percentage channels, including values outside [0,1], are preserved
through conversion; only out-of-sRGB results are diagnosed. Thirteen focused
tests and all 1,486 CSS tests pass. Debug/Release solution builds have zero
warnings/errors; both full suites pass all 16,752 tests. Format verification
and `git diff --check` pass. Feature commit `efe9268` is pushed. Linux
development
([run 43633273119](https://github.com/khmseu/VisualWeb/actions/runs/43633273119)),
Windows confinement
([run 43633272906](https://github.com/khmseu/VisualWeb/actions/runs/43633272906))
and CodeQL
([run 43633272613](https://github.com/khmseu/VisualWeb/actions/runs/43633272613))
all pass. Pass 8 is complete; two of the ten requested increments remain.

**Pass 9 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40%). The next increment adds `color(xyz-d50 ...)` from CSS
Color 4 section 10.9. Its finite XYZ components are not range-clamped;
conversion applies the specification's Bradford D50-to-D65 adaptation before
the existing XYZ-D65-to-linear-sRGB conversion. Results outside the supported
sRGB output gamut remain diagnostics. The local CSS Color cache checked
2026-11-07 is fresh. D50 values, aliases in other profiles, gamut mapping and
higher-precision color management remain outside this increment.

**Pass 9 implementation (locally validated):** `color(xyz-d50 ...)` applies
the CSS Color 4 Bradford adaptation, then reuses the bounded XYZ-D65-to-linear-
sRGB conversion and final sRGB gamut check. Finite numeric/percentage
components, including `none` and slash alpha, share the existing `color()`
parser. Twelve focused tests cover the CSS example and white, neutral values,
alpha, syntax/range failures, gamut rejection and atomic shorthands. All 1,497
CSS tests pass; Debug/Release solution builds have zero warnings/errors; both
full suites pass all 16,763 tests. Format verification and `git diff --check`
pass. Feature commit `10c7b37` is pushed. Linux development
([run 43637147140](https://github.com/khmseu/VisualWeb/actions/runs/43637147140))
and CodeQL
([run 43637147000](https://github.com/khmseu/VisualWeb/actions/runs/43637147000))
pass. Windows x64 and ARM64
([run 43637147165](https://github.com/khmseu/VisualWeb/actions/runs/43637147165))
also pass after rerunning the failed ARM64 job; its initial failure was an
unmodified external-script test exceeding its V8 execution deadline. Pass 9 is
complete; one of the ten requested increments remains.

**Pass 10 selection (2026-11-14):** CSS Color remains the highest actionable
partial standard (~40%). The final increment adds bounded `color(prophoto-rgb
...)` support from CSS Color 4 section 10.7. It applies the specified gamma-1.8
transfer curve with its linear toe, converts through the ProPhoto-to-D50-XYZ
matrix and uses the existing Bradford D50-to-D65 and XYZ-to-sRGB path. Results
outside the supported sRGB output gamut remain diagnostics. The local CSS Color
cache checked 2026-11-07 is fresh; gamut mapping and high-precision color
management remain out of scope.

**Pass 10 implementation (locally validated):** `color(prophoto-rgb ...)`
accepts bounded numeric/percentage channels, `none` and slash alpha. It uses
the CSS Color 4 gamma-1.8 transfer curve with its linear toe, converts through
the ProPhoto-to-D50-XYZ matrix and reuses the bounded Bradford/D65 XYZ-to-sRGB
path. Out-of-sRGB results remain diagnostics. Fourteen focused tests cover the
standard color example, the linear toe, neutral channels, alpha, syntax/range
failures, gamut rejection and atomic shorthands. All 1,511 CSS tests pass;
Debug/Release solution builds have zero warnings/errors; both full suites pass
all 16,777 tests. Format verification and `git diff --check` pass. Feature
commit `e9211b4` is pushed to `main`. Linux development
([run 43641784100](https://github.com/khmseu/VisualWeb/actions/runs/43641784100)),
Windows confinement
([run 43641784214](https://github.com/khmseu/VisualWeb/actions/runs/43641784214))
and CodeQL
([run 43641783907](https://github.com/khmseu/VisualWeb/actions/runs/43641783907))
all pass. This is the tenth and final requested increment.

**Next standards selection (2026-11-14):** Starting a new ten-increment run,
ECMAScript remains the highest estimate (~90%), but its remaining tracked
gaps require module loading or persistent browser event-loop behavior outside
approved phase 11w. CSS Color (~40%) is the highest actionable partial
standard, ahead of CSS Syntax (~35%). This increment adds bounded CSS Color 4
`lab()` conversion into the existing 8-bit sRGB representation. Lightness is
clamped as specified, a/b percentages use the -125..125 reference range, and
the two lightness endpoints map to black/white; other out-of-sRGB results
remain diagnostics rather than receiving general gamut mapping. The rough
CSS Color estimate is now ~45%; interpolation, missing-component preservation,
other device-independent color functions and high-precision output remain
unsupported.

**Pass 1 local validation:** All 15 focused `lab()` cases and all 1,526 CSS
tests pass. Debug and Release solution builds complete with zero warnings or
errors; both full solution test runs pass all 16,792 tests. Solution format
verification and `git diff --check` pass. No CSS-specific native smoke applies.

**Pass 2 standards selection (2026-11-14):** CSS Color is now estimated at
~45%, still above CSS Syntax at ~35%; ECMAScript remains higher overall but
its remaining tracker gaps are outside phase 11w. The next explicit CSS Color
gap is `lch()`: a bounded CIE LCH parser can use the existing Lab D50-to-sRGB
path after converting chroma and hue to a/b. This pass will preserve negative
chroma clamping, L clamping, hue-angle forms and alpha, while retaining the
existing explicit diagnostic for non-endpoint colors outside sRGB.

**Pass 2 implementation and local validation:** `lch()` accepts numeric or
percentage lightness/chroma, hue angles, `none` and slash alpha. Chroma
percentages map 100% to 150; negative chroma clamps to zero, and hue is
powerless at chroma <= 0.0015. The parser converts polar coordinates through
the existing Lab D50-to-sRGB path, clamps lightness and retains explicit
diagnostics for other out-of-gamut results. Nineteen focused cases and all
1,545 CSS tests pass. Debug/Release solution builds have zero warnings/errors;
both full solution test runs pass all 16,811 tests. Formatting verification
and `git diff --check` pass. Commit `ef8a24d` is pushed. Linux development
([run 43652149635](https://github.com/khmseu/VisualWeb/actions/runs/43652149635))
and CodeQL
([run 43652149331](https://github.com/khmseu/VisualWeb/actions/runs/43652149331))
pass. Windows confinement
([run 43652149569](https://github.com/khmseu/VisualWeb/actions/runs/43652149569))
also passes. No CSS-specific native smoke applies.

**Pass 3 standards selection (2026-11-15):** ECMAScript remains the highest
estimate (~90%), but its remaining tracked gaps are outside approved phase
11w. CSS Color (~50%) remains the highest actionable partial standard, ahead
of CSS Syntax (~35%). The CSS Color 4 `oklab()` function is absent from the
parser and CSS tests; the local cache is fresh (`checkedAt` 2026-11-07). This
selection adds only bounded `oklab()` conversion: clamp lightness, map percent
a/b from -100%..100% to -0.4..0.4, map `none` to zero, accept slash alpha,
convert through Oklab D65 to XYZ D65 and existing sRGB conversion, and diagnose
non-endpoint out-of-gamut results. `oklch()` remains a separate gap.

**Pass 3 implementation and local validation:** The parser supports the bounded
`oklab()` subset described above, including endpoint black/white mapping and
atomic color shorthands. Eighteen focused cases and all 1,563 CSS tests pass.
Debug/Release solution builds have zero warnings/errors; both full solution
test runs pass all 16,829 tests. Formatting verification and `git diff --check`
pass. Commit `bc1cf94` is pushed. Linux development
([run 43655547872](https://github.com/khmseu/VisualWeb/actions/runs/43655547872)),
Windows confinement
([run 43655547863](https://github.com/khmseu/VisualWeb/actions/runs/43655547863))
and Push on main/CodeQL
([run 43655547850](https://github.com/khmseu/VisualWeb/actions/runs/43655547850))
pass, including Linux and Windows x64/arm64 checks. No CSS-specific native
smoke applies.

**Pass 4 standards selection (2026-11-15):** CSS Color (~55%) remains the
highest actionable partial standard after ECMAScript (~90%)'s phase-11w
boundary, ahead of CSS Syntax (~35%). `oklch()` remains absent from the CSS
parser and tests. The local CSS Color 4 cache is fresh
(`checkedAt` 2026-11-07); it specifies L mapping to 0..1, C percentages mapping
100% to 0.4, negative C clamping to zero, hue angles, and powerless hue when
C <= 0.000004. This bounded increment will convert polar values through the
new Oklab D65-to-sRGB path, retain explicit non-endpoint gamut diagnostics,
and exclude gamut mapping/interpolation.

**Pass 4 implementation and local validation:** The parser accepts bounded
`oklch()` values and converts polar chroma/hue to Oklab a/b before using the
existing D65-to-sRGB and gamut checks. Twenty focused cases and all 1,583 CSS
tests pass. Debug/Release solution builds have zero warnings/errors; both full
solution test runs pass all 16,849 tests. Formatting verification and
`git diff --check` pass. Commit `4e0779e` is pushed to `main`. Linux
development (run 43658994675), Windows confinement (run 43658994676), and
CodeQL (run 43658994696) passed.

**Pass 5 standards selection (2026-11-15):** CSS Color Level 4 remains the
highest actionable partial standard (~60%), but its interpolation gap has no
independent static consumer in the existing property set. To provide an
observable color-mixing value without approximating its default Oklab behavior,
this increment selects the bounded CSS Color Level 5
`color-mix()` subset: exactly two colors with explicit `in srgb`, percentage
normalization from CSS Values Level 5, and CSS Color 4 premultiplied-alpha
interpolation. Default Oklab, other interpolation spaces, nested mixes,
`currentColor` and missing `none` values remain diagnosed. Added local manifest
entries for CSS Color 5 and CSS Values 5; both sources downloaded successfully
on 2026-11-15 and were read before implementation.

**Pass 5 implementation and focused validation:** Added exactly-two-color
`color-mix(in srgb, ...)` parsing, optional 0..100% weights, omitted-weight
distribution, forced percentage normalization, residual-alpha scaling and
premultiplied interpolation. Twenty focused regressions and all 1,603 CSS
tests pass. Debug/Release solution builds have zero warnings/errors; both full
solution test runs pass all 16,869 tests; format verification and
`git diff --check` pass. Commit `c03d6bb` is pushed to `main`. Linux
development (run 43663310025), Windows confinement (run 43663310066), and
CodeQL (run 43663309766) passed.

**Pass 6 standards selection (2026-11-15):** Extend the bounded `color-mix()`
consumer to the CSS Color 5 default interpolation method, Oklab. The local
CSS Color 5 source specifies Oklab when no method is given; CSS Color 4 defines
the Oklab conversion and premultiplied-alpha interpolation. Before this
increment, the parser diagnosed both omitted methods and explicit `in oklab`
as unsupported. CSS Color 4 (`checkedAt` 2026-11-07), CSS Color 5 and CSS
Values 5 (`checkedAt` 2026-11-15) are present and fresh in the local cache.
The existing 8-bit sRGB representation remains the storage boundary; Oklab
mixes that convert outside sRGB remain diagnostics rather than receiving
gamut mapping. Other interpolation spaces and missing-component preservation
remain unsupported.

**Pass 6 implementation and local validation:** `color-mix()` now defaults to
Oklab and accepts explicit `in oklab`, using CSS Color 4 conversion and
premultiplied-alpha interpolation; out-of-sRGB results remain diagnosed. The
26 focused color-mix cases and all 1,609 CSS tests pass. Debug/Release solution
builds have zero warnings/errors; both full solution suites pass all 16,875
tests. Formatting and `git diff --check` pass. An initial Debug full-suite run
hit a V8 deadline in one unrelated process-renderer test; the isolated
two-case test and complete Debug retry both passed. The Release full suite also
passed. CSS-specific native smokes do not apply. Commit `8df2c07` is pushed to
`main`. Windows confinement (run 43668545852) and CodeQL (run 43668545368)
passed. Both Linux development architecture jobs passed their builds, tests
and native smokes, but the workflow failed in the separate Trunk checks job
because its configured `check uploads` / `check all` mode is no longer
supported. Pass 6's code-validation jobs are green; the Linux workflow as a
whole is not.

**Pass 7 standards selection (2026-11-15):** Extend the bounded two-color
`color-mix()` subset to explicit `in srgb-linear`. CSS Color 4 includes
linear-light sRGB in the rectangular interpolation-space grammar and specifies
its transfer-decoding/encoding; CSS Color 5 uses the same interpolation
framework for `color-mix()`. Preserve the existing static-color, alpha,
percentage-normalization and 8-bit sRGB boundaries. Other interpolation spaces,
nesting, missing components and gamut mapping remain unsupported.

**Pass 7 implementation and local validation:** `color-mix(in srgb-linear, ...)`
now transfer-decodes the existing sRGB channels, mixes in linear light with
premultiplied alpha, and re-encodes to the existing 8-bit sRGB result. Thirty
focused color-mix cases and all 1,613 CSS tests pass. Debug/Release solution
builds have zero warnings/errors; both full solution suites pass all 16,879
tests. Formatting and `git diff --check` pass. Commit, push and CI remain
pending at the time of the local validation record.

**Pass 7 commit, push and CI (2026-11-15):** Feature commit `7abf658` is
pushed. Linux development (run 43672624715), Windows confinement
(run 43672624685) and CodeQL (run 43672624384) all pass. Windows x64's first
attempt failed the existing slow
`UpgradeInsecureRequestsUpgradesPageLinkAndRedirectBeforeTransport` browser
test; the failed-job rerun passed, as did Windows ARM64. No code changes were
needed. Pass 7 is complete; three requested increments remain.

**Pass 8 selection (2026-11-15):** CSS Color Level 4 (~60%) remains the
highest actionable partially implemented standard; ECMAScript's higher rough
estimate has no remaining increment within approved phase 11w. Add explicit
`in lab` to the existing bounded two-color `color-mix()` subset. CSS Color 4
defines Lab as a rectangular interpolation space and premultiplied-alpha
handling; CSS Color 5 applies that method to `color-mix()`. Convert existing
8-bit sRGB inputs through D50 Lab, mix the three coordinates using the current
percentage normalization and alpha behavior, then convert back through the
existing sRGB gamut check. Keep exactly two static colors, 8-bit sRGB output,
and explicit diagnostics for out-of-gamut results; other interpolation spaces,
nested mixes, missing components and gamut mapping remain unsupported. The
local CSS Color 4 source (`checkedAt` 2026-11-07) and CSS Color 5 source
(`checkedAt` 2026-11-15) are fresh. See the [CSS Color 4 interpolation
definitions](../specs/cache/css-color.html#color-interpolation-method) and
[CSS Color 5 color-mix space](../specs/cache/css-color-5.html#color-mix-space).

**Pass 8 implementation and local validation:** Explicit `in lab` converts
8-bit sRGB inputs through CSS Color 4's linear-sRGB to XYZ D65, Bradford
D65-to-D50 and Lab transforms, then mixes the Lab coordinates with the existing
weight normalization and premultiplied-alpha behavior. Lab D50 converts back
through the existing sRGB gamut check and 8-bit output path. Five focused
regressions cover neutral and chromatic mixes, weights, translucent input,
shorthand expansion and out-of-gamut rejection. All 35 focused color-mix tests
and 1,618 CSS tests pass. Debug/Release solution builds have zero
warnings/errors; both full solution suites pass 16,884 tests. Format
verification and `git diff --check` pass. The three valid Lab regressions
failed before implementation as expected.

**Pass 8 commit, push and CI (2026-11-15):** Feature commit `ba54d25` is
pushed. Linux development (run 43677500402), Windows confinement
(run 43677500428) and CodeQL (run 43677500007) all pass, including Windows
x64/ARM64. Pass 8 is complete; two requested increments remain.

**Pass 9 selection (2026-11-15):** CSS Color Level 4 (~60%) remains the
highest actionable partially implemented standard; ECMAScript's higher rough
estimate still has no remaining increment within approved phase 11w. Add
explicit `in xyz-d65` and the CSS Color 4 `xyz` alias to the bounded
two-color `color-mix()` subset. Both names denote the D65 XYZ interpolation
space. Convert the existing 8-bit sRGB inputs to linear-light XYZ D65, mix the
three coordinates with the existing percentage normalization and
premultiplied-alpha behavior, then convert through the existing XYZ-D65-to-sRGB
gamut check. Keep exactly two static colors and 8-bit sRGB output; diagnose
out-of-gamut results instead of gamut mapping. The local CSS Color 4
(`checkedAt` 2026-11-07) and CSS Color 5 (`checkedAt` 2026-11-15) sources are
fresh. See the [CSS Color 4 interpolation space](../specs/cache/css-color.html#color-interpolation-method),
[XYZ space grammar](../specs/cache/css-color.html#typedef-xyz-space), and
[CSS Color 5 color-mix space](../specs/cache/css-color-5.html#color-mix-space).

**Pass 9 implementation (locally validated):** `in xyz-d65` and its `in xyz`
alias convert the two existing 8-bit sRGB inputs to linear-light XYZ D65,
apply the established percentage normalization and premultiplied-alpha mix,
and convert back through the XYZ-D65-to-sRGB gamut check and 8-bit output.
The existing Lab input conversion now shares the same sRGB-to-XYZ-D65 helper.
Five focused XYZ cases cover both spellings, neutral/chromatic output, weights,
transparency and zero-total weights; another focused case keeps `xyz-d50`
unsupported. The new valid XYZ cases failed before implementation with the
expected unsupported-value diagnostic. All 41 focused color-mix cases and
1,624 CSS tests pass. Debug and Release solution builds have zero
warnings/errors; both complete solution test suites pass 16,890 tests.
Format verification and `git diff --check` pass. Feature commit, push and
remote CI are recorded below.

**Pass 9 commit, push and CI (2026-11-15):** Feature commit `ee1d18b` is
pushed. Linux development (run 43681056081), Windows confinement
(run 43681056228, x64 and ARM64) and CodeQL (run 43681055444) all pass.
Pass 9 is complete; one requested increment remains.

**Pass 10 selection (2026-11-15):** Complete the bounded CSS Color 5
`color-mix()` interpolation-space subset with explicit `in xyz-d50`. Convert
the two existing 8-bit sRGB inputs through linear sRGB, XYZ D65 and the
CSS-Color-4 Bradford D65-to-D50 adaptation; mix XYZ D50 coordinates using the
existing percentage normalization and premultiplied-alpha behavior; convert
through the existing XYZ-D50-to-sRGB gamut check and 8-bit output. Keep the
two-static-color boundary and explicit out-of-gamut diagnostics; add no gamut
mapping, additional input colors or color-management precision. `xyz-d50` is
a separate `<xyz-space>` value; `xyz` remains the D65 alias. The local CSS
Color 4 (`checkedAt` 2026-11-07) and CSS Color 5 (`checkedAt` 2026-11-15)
sources are fresh. See the [CSS Color 4 interpolation space](../specs/cache/css-color.html#color-interpolation-method),
[XYZ space grammar](../specs/cache/css-color.html#typedef-xyz-space), and
[CSS Color 5 color-mix space](../specs/cache/css-color-5.html#color-mix-space).
**Pass 10 implementation (locally validated):** `in xyz-d50` converts the
existing 8-bit sRGB colors through linear sRGB and Bradford-adapted XYZ D50,
then applies the established percentage normalization and premultiplied-alpha
mix before the existing D50-to-sRGB gamut check. Five focused regressions
cover neutral/chromatic output, weights, transparency and zero-total weights;
valid XYZ-D50 cases failed before implementation with the expected unsupported
value diagnostic. All 45 focused `color-mix()` tests and 1,628 Engine.Css tests
pass. Debug and Release solution builds have zero warnings/errors; both full
solution test suites pass 16,894 tests. Format verification and `git diff
--check` pass. Feature commit `fd495ec` is pushed. Linux development
(run 43684336479), Windows confinement (run 43684336496, x64/ARM64) and
Push on main/CodeQL (run 43684336395) all pass. Pass 10 and the requested
ten-pass sequence are complete; other backlog priorities remain.

Within the remaining priorities, favor handling simple websites end to end
before advanced web applications. Start with mostly static, document-oriented
pages: readable text, ordinary styling, images, working links, scrolling and
basic forms. Choose small, testable increments that remove concrete blockers
on representative pages; do not require completion of an entire subsystem
before improving another.

## New standards-priority run (2026-11-15)

The previous ten-pass CSS Color sequence is complete. A new request asks for
ten separately validated increments. Pass 1 was selected before the
2026-11-15 priority-rule change described in [Standards-priority update](#recommended-priority);
that decision explicitly leaves this already-started CSS Color pass unchanged.
For Pass 1, CSS Color 4 (~60%) had been the highest actionable partial standard,
and the user selected **Ray Trace** (option 3) to map valid colors that convert
outside the bounded 8-bit sRGB output gamut. Simple component clipping is not
substituted for that algorithm. The local CSS Color 4 cache has
`checkedAt: 2026-11-07`, within the 30-day freshness window. See the
[Ray Trace algorithm](../specs/cache/css-color.html#GMA-Raytrace) and
[ray-casting algorithm](../specs/cache/css-color.html#cast-a-ray).

### Pass 1: Ray Trace mapping for Display-P3 colors

Apply the selected CSS Color 4 Ray Trace algorithm when bounded encoded or
linear Display-P3 channels convert to values outside sRGB. Preserve unchanged
results for in-gamut colors, the current 8-bit sRGB representation, and
diagnostics for invalid source channels and out-of-gamut conversions from other
color spaces. Do not claim general gamut mapping.

Implementation extracts reusable linear-sRGB/Oklab transforms and adds the
bounded four-iteration Ray Trace and RGB-cube ray intersection. Seven focused
cases cover mapped red, green and blue Display-P3 primaries, alpha preservation
and encoded/linear input forms; existing tests cover atomic shorthand
application. The CSS project passes all 1,633 tests, the solution build has
zero warnings/errors, formatting verification passes, and all 16,899 solution
tests pass. Commit `f600fba` is pushed; Linux development, Windows confinement
(x64 and arm64), and CodeQL workflows all pass. Do not repeat this CSS Color
item.

### Pass 2: UTF-8 TextEncoder encode()

WHATWG URL and Encoding are tied at ~30%; this pass selects a bounded Encoding
gap. `WebTextEncoder.Encode` implements the standard's UTF-8
`TextEncoder.encode()` operation as a .NET byte array, with empty default input
and U+FFFD replacement for unpaired surrogates. It does not expose a JavaScript
binding or implement `encodeInto()`, `TextEncoderStream`, or other encoders.
All six focused tests and the Core suite (3,997 tests) pass. The solution
build has zero warnings/errors, all 16,905 solution tests pass, and formatting
verification passes. Commit `81d1d6d` is pushed; Linux development, Windows
confinement (x64 and arm64), and CodeQL workflows all pass.

### Pass 3: UTF-8 TextEncoder encodeInto()

WHATWG URL and Encoding remain tied at ~30%; this pass continues the bounded
Encoding gap by implementing `TextEncoder.encodeInto()` in `WebTextEncoder`.
The .NET API writes only complete UTF-8 scalars that fit, reports UTF-16 code
units read and bytes written, and replaces unpaired surrogates with U+FFFD.
It is a core API, not a JavaScript binding. Four focused tests and all 4,001
Core tests pass. The solution build has zero warnings/errors, all 16,909
solution tests pass, and formatting verification passes. Commit `957105e` is
pushed to `main`; Linux, Windows confinement (x64 and arm64), and CodeQL
workflows pass.

### Pass 4: URLSearchParams string parsing and lookup

WHATWG URL and Encoding remain tied at ~30%; the two previous increments
covered bounded UTF-8 `TextEncoder` operations. This pass selects the
URLSearchParams string-initialization path: parse the URL-encoded string and
provide ordered-pair `size`, `get()` and `getAll()` read operations in a
bounded Core API. Mutations, stringification, URL-object linkage, iterable or
record initialization, and Web IDL remain unsupported. The local URL Standard
cache has `checkedAt: 2026-11-07` and is fresh; no refresh is needed.
Four focused tests and all 4,005 Core tests pass. The solution build has zero
warnings/errors, all 16,913 solution tests pass, and formatting verification
passes. Commit `8af42a6` is pushed to `main`; Linux, Windows confinement
(x64 and arm64), and CodeQL workflows pass.

### Pass 5: URLSearchParams append()

WHATWG URL and Encoding remain tied at ~30%; this pass continues the URL
subset with the separate `URLSearchParams.append(name, value)` operation.
Append scalar-value-normalizes both strings and adds a duplicate tuple at the
end without URL-object synchronization. Other mutation methods,
stringification, and Web IDL remain unsupported. The URL Standard cache is
fresh (`checkedAt: 2026-11-07`); no refresh is needed. Five focused
URLSearchParams tests and all 4,006 Core tests pass. The solution build has
zero warnings/errors, all 16,914 solution tests pass, and formatting
verification passes. Commit `6d4a1ec` is pushed to `main`; Linux development,
Windows confinement (x64 and arm64), and CodeQL CI pass. Pass 5 is complete;
five of the ten requested increments remain.

### Pass 6: URLSearchParams has(name)

WHATWG URL and Encoding remain tied at ~30%; this pass adds the name-only
`URLSearchParams.has(name)` read operation, using scalar-value name matching
over the existing ordered tuple list. The optional value filter,
URL-object linkage, other mutation methods, stringification, and Web IDL
remain unsupported. The URL Standard cache is fresh
(`checkedAt: 2026-11-07`); no refresh is needed. Six focused
URLSearchParams tests and all 4,007 Core tests pass. The solution build has
zero warnings/errors, all 16,915 solution tests pass, and formatting
verification passes. Commit `9c7fa7e` is pushed to `main`; Linux development,
Windows confinement (x64 and arm64), and CodeQL CI pass. Pass 6 is complete;
four of the ten requested increments remain.

### Pass 7: URLSearchParams has(name, value)

WHATWG URL and Encoding remain tied at ~30%; this pass adds the optional
value-filtering form of `URLSearchParams.has`, matching both scalar-value
name and value against one tuple. The existing name-only operation remains
available. Other mutations, URL-object linkage, stringification, and Web IDL
remain unsupported. The URL Standard cache is fresh
(`checkedAt: 2026-11-07`); no refresh is needed. Seven focused
URLSearchParams tests and all 4,008 Core tests pass. The solution build has
zero warnings/errors, all 16,916 solution tests pass, and formatting
verification passes. Commit `eff5b13` is pushed to `main`; Linux development,
Windows confinement (x64 and arm64), and CodeQL CI pass. Pass 7 is complete;
three of the ten requested increments remain.

### Pass 8: URLSearchParams delete(name)

WHATWG URL and Encoding remain tied at ~30%; this pass adds the
`URLSearchParams.delete(name)` operation, removing all tuples with a
scalar-value-normalized name while preserving unrelated entries and their
order. Value-filtered deletion, URL-object linkage, other mutation methods,
stringification, and Web IDL remain unsupported. The URL Standard cache is
fresh (`checkedAt: 2026-11-07`); no refresh was needed. Eight focused
URLSearchParams tests, all 4,009 Core tests, and all 16,917 solution tests
pass. The solution build has zero warnings/errors and formatting verification
passes. Commit `27702ca` is pushed to `main`; Linux development, Windows
confinement, and CodeQL CI pass (runs `43736476256`, `43736476224`, and
`43736475056`, respectively). Pass 8 is complete; two of the ten requested
increments remain.

### Pass 9: URLSearchParams delete(name, value)

WHATWG URL and Encoding remain tied at ~30%; this pass adds the optional
value-filtered `URLSearchParams.delete(name, value)` operation. It removes all
tuples whose scalar-value-normalized name and value both match, while retaining
name-only `delete(name)`. URL-object linkage, other mutations, stringification,
and Web IDL remain unsupported. The URL Standard cache is fresh
(`checkedAt: 2026-11-07`); no refresh is needed. Implementation and validation
are complete locally. Nine focused URLSearchParams tests, all 4,010 Core tests,
and all 16,918 solution tests pass. The solution build has zero
warnings/errors, and formatting verification passes. Commit, push, and CI
are complete: commit `d637bb7` is pushed to `main`; Linux development, Windows
confinement, and CodeQL runs `43739620711`, `43739621051`, and `43739619909`
all pass. Pass 9 is complete; one of the ten requested increments remains.

### Pass 10: URLSearchParams set(name, value)

WHATWG URL and Encoding remain tied at ~30%; this final requested pass adds
`URLSearchParams.set(name, value)`. It replaces the value in the first
same-name tuple and removes later duplicates, or appends a tuple if the name
is absent. Inputs use scalar-value normalization. URL-object linkage, other
mutations, stringification, and Web IDL remain unsupported. The URL Standard
cache is fresh (`checkedAt: 2026-11-07`); no refresh was needed. Eleven
focused URLSearchParams tests, all 4,012 Core tests, and all 16,920 solution
tests pass. The solution build has zero warnings/errors and formatting
verification passes. Commit `878dd06` is pushed to `main`; Linux development
(run `43742818336`), Windows confinement (run `43742818364`), and CodeQL
(run `43742818324`) all pass.

Support for WebDriver and/or WebDriver BiDi could be very helpful for debugging
the browser. Consider it as a cross-cutting development aid alongside the
priorities below; the choice of protocol and its scope remain open. See the
[AI standards references](../docs/AI-standards.md) for related specifications.

**Next standards selection (2026-11-16):** Following the estimate review above,
WHATWG URL (~60%) is the highest partial WHATWG estimate, ahead of Encoding
(~55%). This increment selects the bounded `URLSearchParams.toString()`
stringification path and its UTF-8 `application/x-www-form-urlencoded`
serializer. It is standalone: URL-object linkage, sorting, iteration, sequence
or record initialization, mutable URL setters, and the legacy query
encoding-override remain unsupported.

**Pass 1 implementation:** `UrlSearchParams.ToString()` now serializes its
ordered tuple list with the URL Standard's UTF-8 form percent-encoding rules,
including spaces as `+`, an ASCII-safe set, uppercase escapes, duplicate
preservation, and scalar-value replacement for unpaired surrogates. Focused
tests cover the serializer's edge cases. The estimate remains ~60%; this
bounded addition does not imply general URL conformance.

**Pass 1 validation:** The Core suite passes all 4,014 tests. Debug and Release
solution builds pass with outputs redirected to `/tmp`; the ordinary Debug
build command initially failed because the shared `/workspaces` filesystem
was full. Formatting verification passes. Debug and Release full-suite runs
each report 16,945 passed and 16 failed: one Platform test and 15 Browser
tests fail while stopping Linux renderer resource scopes because the system
session bus is unavailable (`Failed to connect to bus: No medium found`).
The Platform failure and a representative Browser failure reproduce on base
commit `7a81fd5`. No native subsystem smoke applies to this Core URL change.

### Pass 2: URLSearchParams sort()

WHATWG URL remains the highest partial WHATWG estimate (~60%), ahead of
Encoding (~55%). This increment adds standalone `URLSearchParams.sort()`,
ordering names by UTF-16 code units and retaining the original order of equal
names. URL-object linkage and the other unimplemented URLSearchParams
operations remain deferred. The URL Standard manifest timestamp was fresh,
but the local cache file was missing, so the SpecCache refresh was run
successfully before implementation.

`UrlSearchParams.Sort()` uses stable ordinal name ordering, which compares
UTF-16 code units, and leaves the tuple list unchanged until sorting succeeds.
Tests cover UTF-16 ordering across supplementary/BMP characters, stable
duplicate order, empty input and repeated sorting. The Core suite passes all
4,016 tests; the Debug solution build and formatting verification pass.

The full Debug solution run passes Core and all other non-browser suites but
fails one Platform test and 15 Browser tests while stopping confined renderer
resource scopes (`Failed to connect to bus: No medium found`). The Platform
failure and representative Browser failure both reproduce on base commit
`32e70c9`. The Release solution build could not complete because the
`/workspaces` filesystem ran out of space; no Release full-suite run was
possible. No native subsystem smoke applies to this Core URL change.

The first Linux CI run passed x64/ARM64 builds, tests and native smokes but
failed Trunk on Prettier/MD060 formatting for the standards inventory row.
Prettier 3.10.1 was applied; its local check passes. CI rerun for this
documentation-only correction passes: Linux development (run 43984637722),
Windows confinement (run 43984637511) and CodeQL (run 43984637434) all
succeeded. The separate Dev Environment Prebuilds workflow was still in
progress and is not part of the validation matrix.

### 2026-11-17 run, Pass 1: URLSearchParams sequence initialization

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds the constructor form that takes a sequence of name-value pairs:
`UrlSearchParams(IEnumerable<IReadOnlyList<string>>)` scalar-value-normalizes
each string, preserves order and duplicates, and throws `ArgumentException`
(the standard's `TypeError`) unless every pair has exactly two strings. Record
initialization, iteration, URL-object linkage and Web IDL remain unsupported.
Two focused tests and all 4,018 Core tests pass. The `url` cache file was absent
and the SpecCache refresh failed because the network was unavailable
(`Resource temporarily unavailable`); the implementation follows the
well-known constructor algorithm and no cached text was consulted. The
sandbox's SDK 11 mismatched `global.json`, so SDK 10.0.401 was installed
locally.

### 2026-11-17 run, Pass 2: URLSearchParams record initialization

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds `UrlSearchParams(IEnumerable<KeyValuePair<string, string>>)`, following the
`record<USVString, USVString>` conversion: keys and values are scalar-value
normalized, and a later key equal to an earlier one after normalization replaces
that value in the earlier position. Null strings throw `ArgumentException`.
Iteration, URL-object linkage and Web IDL remain unsupported. Two focused tests
and all 4,020 Core tests pass. The `url` cache is still unavailable offline (see
Pass 1).

### 2026-11-17 run, Pass 3: URLSearchParams entries iteration

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds `UrlSearchParams.Entries()`, a .NET live index-based enumerator of
name-value tuples matching the standard's iterable semantics: appends are seen
and removals shift later entries past the current index. `keys()`, `values()`,
`forEach()`, ECMAScript iterator objects, URL linkage and Web IDL remain
unsupported. Two focused tests and all 4,022 Core tests pass. The `url` cache
is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 4: URLSearchParams keys iteration

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds `UrlSearchParams.Keys()`, a live enumerator of tuple names built on
`Entries()`. `values()`, `forEach()`, ECMAScript iterator objects, URL linkage
and Web IDL remain unsupported. One focused test and all 4,023 Core tests pass.
The `url` cache is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 5: URLSearchParams values iteration

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds `UrlSearchParams.Values()`, a live enumerator of tuple values built on
`Entries()`. `forEach()`, ECMAScript iterator objects, URL linkage and Web IDL
remain unsupported. One focused test and all 4,024 Core tests pass. The `url`
cache is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 6: URLSearchParams forEach()

WHATWG URL (~60%) remains the highest partial WHATWG estimate. This increment
adds `UrlSearchParams.ForEach(Action<string, string>)`, invoking the callback
with `(value, name)` over the live entries. It completes the standalone
`URLSearchParams` operations; URL-object linkage, ECMAScript iterator objects
and Web IDL remain unsupported. One focused test and all 4,025 Core tests pass.
The `url` cache is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 7: URL.canParse()

WHATWG URL (~60%) remains the highest partial WHATWG estimate; standalone
`URLSearchParams` operations are now covered, so this pass targets the URL API.
`BrowserUrl.CanParse(input, base)` reports whether input parses, parsing a
non-null string base first and returning false for any base failure (including
an empty base, unlike the vendored string-base overload). Mutable setters,
`searchParams` linkage and Web IDL remain unsupported. Nine theory/fact cases and
all 4,034 Core tests pass. The `url` cache is still unavailable offline (see
Pass 1).

### 2026-11-17 run, Pass 8: URL hash setter

WHATWG URL (~60%) remains the highest partial WHATWG estimate. The vendored
parser has no state-override API, so this increment implements only the
fragment setter without modifying it: `BrowserUrl.WithHash(value)` returns a new
snapshot, removing the fragment for an empty value, otherwise dropping one
leading `#` and percent-encoding controls, space, `"`, `<`, `>`, `` ` `` and
DEL itself before re-parsing (tabs/newlines are encoded rather than stripped,
as in the fragment state with an override). Opaque-path trailing-space handling
relies on the vendored parser's re-parse behavior and is not independently
verified against the offline-unavailable spec text. Other setters, `searchParams`
linkage and Web IDL remain unsupported. Nine theory cases, one fact and all 4,044 Core tests
pass. The `url` cache is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 9: URL search setter

WHATWG URL (~60%) remains the highest partial WHATWG estimate. Like Pass 8 and
without touching the vendored parser, `BrowserUrl.WithSearch(value)` returns a
new snapshot: an empty value removes the query, otherwise one leading `?` is
dropped and controls, space, `"`, `#`, `<`, `>` and DEL are encoded before
re-parsing, so `#` stays query data, tabs/newlines are encoded rather than
stripped, and the fragment is retained; special-scheme `'` encoding comes from
the parser. Ten theory cases and one fact cover these and the 4,055-test Core
suite passes. `searchParams` linkage, other setters and Web IDL remain
unsupported. The `url` cache is still unavailable offline (see Pass 1).

### 2026-11-17 run, Pass 10: searchParams snapshot linkage

WHATWG URL (~60%) remains the highest partial WHATWG estimate. Because
`BrowserUrl` is immutable, live `URL.searchParams` linkage cannot exist.
This final pass adds the two directions explicitly: `CreateSearchParams()`
returns a detached `UrlSearchParams` parsed from the query, and
`WithSearchParams()` applies the URLSearchParams update steps (an empty
serialization removes the query; the fragment is retained) through
`WithSearch()`. Two focused tests and all 4,057 Core tests pass. Live linkage,
the remaining URL setters (`href`, `protocol`, credentials, host, port,
`pathname`; these need parser state overrides), the legacy query
encoding override and Web IDL remain unsupported. The `url` cache is still
unavailable offline (see Pass 1). This completes the requested ten passes.

## Second standards-priority run (2026-11-17)

The previous ten-increment run is complete. WHATWG URL (~60%) remains the
highest partial WHATWG estimate, ahead of Encoding (~55%). This requested
ten-pass run continues with small URL API increments. The `url` manifest entry
has a recent `checkedAt` timestamp, but the cached `url.html` document is
missing. SpecCache was run before implementation and failed to fetch sources
because network connections returned `Resource temporarily unavailable`;
the URL Standard section for `URL.href` was therefore unavailable locally.
No stale cached document was consulted.

### Pass 1: `URL.href` setter on the immutable facade

`BrowserUrl.WithHref(value)` parses an absolute URL string without a base and
returns a new snapshot, leaving the original unchanged. Relative, empty and
malformed values fail through the existing `UrlParseException` path. Focused
tests cover valid special and opaque URLs, rejection, and immutability. The
Core suite passes all 4,064 tests. The baseline full solution run before this
change had 1 Platform and 15 Browser failures while stopping Linux renderer
resource scopes because the system session bus is unavailable; this increment
does not touch those subsystems. The Debug solution build and format
verification pass. After freeing build-output space, the post-change full
suite completed with the same 1 Platform and 15 Browser failures, each due to
the unavailable system session bus. The Release solution build failed copying
native runtime files with `No space left on device`; no Release test result is
claimed.

### Pass 2: `URL.toJSON()`

`BrowserUrl.ToJson()` returns the serialized URL (`Href`) as the standard's
`toJSON()` operation does, including for opaque URLs. The Core suite passes all
4,066 tests. The Debug solution build and format verification pass; the full
Debug suite reports the same 1 Platform and 15 Browser session-bus failures
that reproduced before this run's changes. Release validation remains blocked
by the shared filesystem space limitation recorded in Pass 1. The URL cache
remains missing after the failed refresh documented above.

### Pass 3: `URL.parse()`

`BrowserUrl.ParseOrNull(input, base)` implements `URL.parse()`: it returns the
parsed snapshot, or null when the input or non-null base string is invalid.
Eight focused cases cover absolute and base-relative URLs, invalid input and
base handling, and null input. The Core suite passes all 4,074 tests. The Debug
solution build and format verification pass; the full Debug suite still has
only the 1 Platform and 15 Browser session-bus failures reproduced on the
pre-change base. Release validation remains blocked by the space limitation
documented in Pass 1.

### Pass 4: URL protocol setter

`BrowserUrl.WithProtocol(value)` handles valid scheme changes on the immutable
facade, normalizes scheme casing, drops a target scheme's default port through
the existing parser, and leaves the original unchanged. Invalid schemes and
forbidden special/non-special or file-scheme transitions are no-ops. Nine
theory cases and one null-input test cover these rules; all 4,084 Core tests
pass. The Debug solution build and format verification pass; the full Debug
suite has the same 1 Platform and 15 Browser session-bus failures reproduced
before this run. Release validation remains blocked by disk exhaustion.

### Pass 5: URL username and password setters

The local URL Standard was refreshed/confirmed from the manifest and read at
the `username`/`password` setter and userinfo percent-encode algorithms
(`url.html#dom-url-username`, `url.html#dom-url-password`,
`url.html#set-the-username`, and `url.html#set-the-password`). Immutable
`BrowserUrl.WithUsername()` and `WithPassword()` now preserve the other
credential and remaining URL components, apply the UTF-8 userinfo
percent-encode set, and leave URLs with no host or the `file:` scheme unchanged.
Focused tests cover preservation, empty values, forbidden setter characters,
Unicode/replacement handling, ineligible URLs, and tuple-origin identity.
Remaining URL API gaps include the host, port and pathname setters, live
`searchParams` linkage, legacy query encoding override, and Web IDL bindings.
All 4,096 Core tests pass; Debug and Release solution builds and full solution
test suites pass, as does solution format verification. No native platform
smoke applies to this Core-only change.

## Third standards-priority run (2026-11-17)

The user requested ten additional, separately validated increments. WHATWG URL
remains the highest partial WHATWG estimate (~65%), ahead of Encoding (~55%).
The local URL Standard is present and fresh (`checkedAt: 2026-11-16`); the
host-setter and basic-parser state-override algorithms were read locally.

### Pass 1: URL host setter

`BrowserUrl.WithHost(value)` applies the host setter to an immutable snapshot:
it parses and canonicalizes the supplied host, preserves the existing port
unless a valid new port is supplied, retains credentials and the existing
path/query/fragment, and leaves opaque-path URLs unchanged. Host parsing
failures leave the snapshot unchanged; if host parsing succeeds but the
supplied port is invalid, the changed host is retained with the original port,
matching the parser's state-override mutation order. Focused tests cover these
cases, special and non-special URLs, IPv6, default-port removal, delimiters,
file URLs, immutability and null input. Validation and commit status are
covered by 14 focused cases and all 4,110 Core tests. The Debug solution build
passes with zero warnings/errors; all 17,057 solution tests pass with two
expected skips, and solution format verification passes. No native platform
smoke applies to this Core-only change. Commit, push and CI status are recorded
after publication. Commit `87e1402` was pushed to `main`; Linux development
(`44088385733`), Windows confinement (`44088385542`), CodeQL (`44088384890`)
and Dev Environment Prebuilds (`44088384750`) all passed.

### Pass 2: URL port setter

`BrowserUrl.WithPort(value)` applies the port setter to an immutable snapshot.
An empty value clears the port; a valid decimal port is canonicalized, including
removal of the scheme's default port; invalid values and URLs that cannot have
a port remain unchanged. URL components and credentials are preserved. Focused
tests cover empty, default, zero, custom-scheme, leading-zero and
tab/newline-preprocessed values, invalid ranges and characters, ineligible
URLs, immutability and null input. Fourteen focused cases and all 4,124 Core
tests pass. The Debug solution build passes with zero warnings/errors; all
17,071 solution tests pass with two expected skips, and solution format
verification passes. No native platform smoke applies to this Core-only
change. Commit `ede73f5` was pushed to `main`; Linux development
(`44094692651`), Windows confinement (`44094692720`), CodeQL (`44094690634`)
and Dev Environment Prebuilds (`44094690005`) all passed.

### Pass 3: URL pathname setter

`BrowserUrl.WithPathname(value)` applies the pathname setter to an immutable
snapshot. It replaces the existing path using path-state parsing, preserves the
query and fragment (including empty delimiters), canonicalizes dot segments,
encodes path delimiters, and leaves opaque-path URLs unchanged. Thirteen focused
cases and all 4,137 Core tests pass. The Debug solution build passes with zero
warnings/errors, and solution format verification passes. An initial full
`dotnet test VisualWeb.slnx --no-build` run had one unrelated browser-process
test timeout in `FilteredNthQueriesAndStylesFeedTransactionalRetainedPaint`;
both process and in-process variants passed when rerun alone. The full solution
suite then passed with 17,084 tests and two expected skips. The full suite on
Pass 2's base commit `ede73f5` also passed with 17,071 tests and two expected
skips. No native platform smoke applies to this Core-only change. Commit
`89a0a0f` is pushed to `main`; Linux development (`44105348865`), Windows
confinement (`44105348933`), CodeQL (`44105347565`) and Dev Environment
Prebuilds (`44105347717`) all passed.

### Pass 4: URL hostname setter

`BrowserUrl.WithHostname(value)` applies the hostname state override to an
immutable snapshot, preserving the current port and all other URL components.
Invalid hostnames, inputs that include a port and opaque-path URLs leave the
snapshot unchanged; file-host canonicalization follows the URL parser. Eight
focused cases and all 4,145 Core tests pass. The Debug solution build passes
with zero warnings/errors, all 17,092 solution tests pass with two expected
skips, and solution format verification passes. No native platform smoke
applies to this Core-only change. Commit `e347ab4` is pushed to `main`; Linux
development (`44114988240`), Windows confinement (`44114988339`), CodeQL
(`44114987508`) and Dev Environment Prebuilds (`44114987695`) all passed.

### Pass 5: one-shot TextDecoder subset

URL remains the highest estimated partial standard (~65%), but the remaining
`searchParams` live linkage does not fit the immutable URL facade, and the URL
Standard describes non-UTF-8 form parsing only as non-conforming legacy server
behavior rather than specifying an override algorithm. With no bounded,
actionable URL gap for this facade, this pass selects the next-ranked WHATWG
Encoding standard (~55%). Its manifest entry is fresh (`checkedAt:
2026-11-07`); the cached TextDecoder constructor, options, decode and BOM
serialization algorithms were read, so no refresh was needed.

`WebTextDecoder` adds a one-shot .NET subset over the existing full-buffer
decoders: label resolution, canonical lowercase encoding name, fatal mode,
`ignoreBOM`, and complete-buffer decoding. Unsupported and replacement labels
throw; UTF-8/UTF-16 strip one leading BOM unless `ignoreBOM` is true. It does
not add stream state, `TextDecoderStream` or JavaScript/Web IDL bindings. Seven
focused tests and all 4,152 Core tests pass. Debug and Release solution builds
pass with zero warnings/errors; both full solution suites pass with 17,099 tests
and two expected skips, and solution format verification passes. No native
platform smoke applies to this Core-only change. The approximate Encoding
estimate remains ~55% because this is a bounded .NET subset and streaming and
bindings remain absent. Commit `a93cd3e` is pushed to `main`; Linux development
(`44127068505`), Windows confinement (`44127068447`) and CodeQL
(`44127068165`) and Dev Environment Prebuilds (`44127067713`) all passed.

### Pass 6: incremental UTF-8 TextDecoder

The next ranked actionable Encoding increment is bounded incremental UTF-8
decoding. `WebTextDecoder` now accepts the `stream` option for UTF-8, retaining
partial scalar and initial-BOM state across chunks, flushing pending input and
resetting on the final call. Streaming requests for other supported encodings
fail explicitly; their stateful decoder algorithms remain unimplemented.
Focused tests cover split scalars, incomplete input at flush, malformed
sequences, BOM split across chunks, fatal errors and unsupported encodings.
The 12 focused decoder tests and all 4,157 Core tests pass. Debug and Release
solution builds pass with zero warnings/errors; both full solution suites pass
with 17,104 tests and two expected skips, and solution format verification
passes. No native platform smoke applies to this Core-only change. Encoding
remains approximately 55%; this does not implement `TextDecoderStream` or
JavaScript/Web IDL bindings. Commit `045a6b5` is pushed to `main`; Linux
development (`44138002370`), Windows confinement (`44138002057`), CodeQL
(`44138001292`) and Dev Environment Prebuilds (`44138001342`) all passed.

### Pass 7: incremental single-byte TextDecoder

URL remains the highest estimated partial standard (~65%), but its remaining
`searchParams` linkage still conflicts with the immutable URL facade. This
continues the next actionable Encoding gap: the Encoding Standard's single-byte
decoders retain no per-byte state. `WebTextDecoder` now accepts streamed chunks
for supported stateless single-byte encodings in addition to UTF-8, retaining
the initial-BOM flag and resetting it on the final call. Unsupported multi-byte
streaming still throws explicitly. Focused tests cover chunked windows-1252,
fatal unmapped-byte behavior, reset and the unsupported Shift_JIS stream case.
All 14 focused decoder tests and 4,159 Core tests pass. Debug and Release
solution builds pass with zero warnings/errors; both full solution suites pass
with 17,106 tests and two expected skips, and solution format verification
passes. No native platform smoke applies to this Core-only change. The
approximate Encoding estimate remains ~55%; `TextDecoderStream`, streaming
multi-byte encodings other than UTF-8 and JavaScript/Web IDL bindings remain
deferred. Commit `c1b4bbd` is pushed to `main`; Linux development
(`44147752385`), Windows confinement (`44147752645`), CodeQL (`44147751479`)
and Dev Environment Prebuilds (`44147751887`) pass. The first Prebuild attempt
failed during template upload with manifest generation failure; rerunning the
workflow succeeded.

### Pass 8: incremental UTF-16 TextDecoder

The remaining `searchParams` linkage still does not fit the immutable URL
facade, so this pass continues the actionable Encoding work. The Encoding
Standard cache was manifest-checked on 2026-11-07 and is fresh; its shared
UTF-16 decoder and UTF-16LE/BE decoder definitions were reviewed.
`WebTextDecoder` now streams UTF-16LE and UTF-16BE, carrying incomplete byte
and leading-surrogate state across chunks. Its final flush emits one error for
combined pending UTF-16 state and reprocesses a non-low-surrogate code unit
after an unmatched high surrogate. Streaming for other unsupported multibyte
encodings still fails explicitly.

All 25 focused decoder tests and 4,170 Core tests pass. Debug and Release
solution builds pass with zero warnings/errors; both full solution suites pass
with 17,117 tests and two expected skips; solution format verification passes.
No native platform smoke applies to this Core-only change. The approximate
Encoding estimate remains ~55%; other multibyte streaming, `TextDecoderStream`
and JavaScript/Web IDL bindings remain deferred. Commit `81ff4f7` is pushed to
`main`; Linux development (`44164112835`), Windows confinement
(`44164112725`), Push on main (`44164112361`) and Dev Environment Prebuilds
(`44164112614`) all pass.

### Pass 9: incremental pair-based legacy TextDecoder

The remaining URL `searchParams` linkage still does not fit the immutable URL
facade, so this pass continues the actionable Encoding work. The Encoding
Standard cache remains fresh (`checkedAt: 2026-11-07`); the Big5, Shift_JIS and
EUC-KR decoder algorithms were reviewed. `WebTextDecoder` now retains
lead-byte state for the existing shared pair decoder across chunks, preserving
each encoding's mapping, invalid-trail consumption and ASCII reconsume
behavior. Other legacy multibyte encodings remain explicit one-shot paths.
All 41 focused decoder tests and 4,186 Core tests pass. Debug and Release
solution builds pass with zero warnings/errors; both full solution suites pass
with 17,133 tests and two expected skips; solution format verification passes.
No native platform smoke applies to this Core-only change. The Encoding
estimate remains ~55%; GBK/gb18030, EUC-JP and ISO-2022-JP streaming,
`TextDecoderStream` and JavaScript/Web IDL bindings remain deferred. Commit
`69a97e6` is pushed to `main`; Linux development (`44178691390`), Windows
confinement (`44178691496`), CodeQL (`44178690822`) and Dev Environment
Prebuilds (`44178691129`) all pass.

### Pass 10: incremental EUC-JP TextDecoder

URL (~65%) remains above Encoding (~55%), but its remaining live
`searchParams` linkage still conflicts with the immutable facade. The Encoding
Standard cache is fresh (`checkedAt: 2026-11-07`); its EUC-JP decoder algorithm
was reviewed. `WebTextDecoder` now streams EUC-JP while retaining its lead byte
and JIS0212 state across chunks, including the three-byte JIS0212 path. It
preserves half-width katakana, invalid-trail consumption, ASCII reprocessing
and final-flush behavior. Focused tests cover these mappings, split state and
fatal reset; all five focused decoder tests and all 4,191 Core tests pass.
Debug and Release solution builds pass with zero warnings/errors; both full
solution suites pass with 17,138 tests and two expected skips, and solution
format verification passes. No native platform smoke applies to this Core-only
change. The Encoding estimate remains ~55%; GBK/gb18030 and ISO-2022-JP
streaming, `TextDecoderStream` and JavaScript/Web IDL bindings remain deferred.
Commit `ea43ce9` is pushed to `main`; Linux development (`44189271100`),
Windows confinement (`44189271150`), CodeQL (`44189270313`) and Dev Environment
Prebuilds (`44189269907`) all pass.

**Next standards selection (2026-11-19):** The current support inventory ranks
WHATWG URL (~80%) ahead of WHATWG Encoding (~55%). The tracked bounded URL API
gaps have since been implemented; remaining URL omissions are broader
integration or full-conformance work without a narrower actionable Missing
item. Under the estimate-based priority rule, continue with the next-ranked
Encoding gap: streaming GBK/gb18030 decoding.

### Pass 11: incremental GBK/gb18030 TextDecoder

The cached Encoding Standard (`checkedAt: 2026-11-07`) defines GBK decoding as
the gb18030 decoder. `WebTextDecoder` now streams both labels through that
state machine, preserving the first, second and third pending bytes across
chunks, reprocessing invalid sequence bytes in order, and resetting after
flush or fatal errors. ISO-2022-JP streaming, `TextDecoderStream` and
JavaScript/Web IDL bindings remain unsupported. The Encoding estimate remains
~55%; this bounded decoder addition does not warrant recalculating the coarse
estimate.

The 50 focused `WebTextDecoderTests` and all 4,236 Core tests pass in Debug;
the Core suite also passes in Release. Debug and Release solution builds pass
with zero warnings/errors, and format verification passes. The solution-wide
test run encountered one unrelated Engine.Scripting deadline timeout in
`UrlComponentSettersMatchPinnedControlCharacterWptCases`; the complete
Engine.Scripting suite passed separately (399 tests), and the complete Browser
suite passed (1,394 tests, two conditional CPU-pressure skips). No native
platform smoke applies to this Core.Encoding change. Feature commit `b76f7e9`
is local and has not been pushed.

**Next standards selection (2026-11-19, after Pass 11):** The support inventory
still ranks URL (~80%) above Encoding (~55%). The tracked bounded URL API gaps
are implemented; its remaining omissions are broader integration or
full-conformance work without a narrower actionable Missing item. The next
bounded Encoding gap is ISO-2022-JP streaming.

### Pass 12: incremental ISO-2022-JP TextDecoder

`WebTextDecoder` now preserves the ISO-2022-JP decoder mode, output mode,
escape, lead/trail and output-flag state across chunks. Non-final chunks do not
act as end-of-queue; final flush applies the standard's incomplete-state and
reconsume rules. Fatal errors and final flush reset the stream. `TextDecoderStream`
and JavaScript/Web IDL bindings remain unsupported. The Encoding estimate
remains ~55%; this bounded decoder addition does not warrant recalculating it.

Focused coverage exercises split escapes and JIS characters, output-flag
behavior, invalid-escape reconsume, final flush and fatal reset. Every pinned
ISO-2022-JP decoder vector is also checked at every byte split.

All 53 `WebTextDecoderTests` and 4,260 Core tests pass in Debug; the Core suite
also passes in Release. Debug and Release solution builds pass with zero
warnings/errors, and the complete Debug and Release solution test suites pass.
The Browser suite reports 1,394 passed and two conditional CPU-pressure skips.
Formatting verification and `git diff --check` pass. No native platform smoke
applies to this Core.Encoding change.

1. **HTML recovery and ordinary rendering** for simple static pages. Prioritize
   common markup, lists, basic tables, common CSS, ordinary block/inline layout,
   and font handling so pages parse and remain readable instead of failing on
   routine constructs.
2. **Essential page resources** so those pages render as intended. Build on
   existing linked/imported stylesheet loading with images, required resource
   discovery and sizing, and commonly encountered stylesheet features. Broader
   media, frames and advanced resource scheduling have lower priority.
3. **Reliable basic navigation and interaction.** Build on existing links,
   root scrolling, selection and simple GET forms; prioritize remaining
   scrolling/overflow, keyboard focus and form issues that prevent using simple
   sites. Avoid adding advanced input APIs ahead of basic usability.
4. **Small amounts of page JavaScript** once the static browsing path works.
   Parser-blocking inline/external classic scripts and import-free inline
   modules with deadline-bounded top-level `await` are opt-in bounded subsets.
   Prioritize remaining DOM/event behavior and scheduling/lifecycle integration
   needed by simple interactions. Full application frameworks, module imports,
   workers and the wider browser API surface have lower priority.
5. **Broader production security and isolation** beyond the existing protections,
   including general request authorization and wider SOP/CORS/CSP coverage,
   before claiming safe browsing of arbitrary untrusted sites. Completing this
   entire backlog is not a prerequisite for simple-site compatibility work.
6. **Broader standards, accessibility, advanced layout/media/APIs and release
   engineering** as coverage expands beyond simple websites. WAI-ARIA support
   and WebMCP are lower-priority targets.

Preserve existing confinement, request restrictions, explicit development
opt-ins and fail-closed behavior throughout all priorities. Add the security
checks needed by each new resource or scripting capability as part of that
increment; this ordering does not authorize weakening safeguards or imply that
simple websites are safe to browse untrusted. Validate each increment with
focused regressions and representative offline simple-site fixtures.

_Priority order updated on 2026-10-28 to favor simple-site usability first;
debugging and later targets clarified on 2026-10-31. On 2026-11-12, an
HTML-first overarching objective was introduced, then superseded by the
estimate-based standards-selection rule above. The existing recommended
priorities retain their relative order and follow when no actionable
standards-driven increment remains. These are work-order changes, not new
implementation or validation claims._

*Status cross-checked against the implementation and subsystem guides on
2026-10-19. Native Linux x64/ARM64 and Windows x64/ARM64 CI passed for commit
`bc22600` ([Linux](https://github.com/khmseu/VisualWeb/actions/runs/39194869543),
[Windows](https://github.com/khmseu/VisualWeb/actions/runs/39194869712)). These checks are not full conformance, security, CI-matrix or
real-desktop validation.
