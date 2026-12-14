# Per-tab renderer process separation

Phase 10a added **process separation, not OS confinement**. Phase 10b added
the [Linux x64/ARM64 confinement](linux-confinement.md) profile; Windows provides a separate
[AppContainer/Job Object profile](windows-confinement.md). Both use
required CLI policy or library `requireSandbox: true`; unsupported platforms/configurations
fail closed. Low-level `ProcessPageRenderer` and `DevelopmentShell` API defaults
remain unsandboxed for library/test callers; they are not the CLI launch policy.
Multiprocess shells rotate tab worker processes on cross-origin and new
opaque-document navigations ([origin-isolated navigation](browser-shell.md));
same-origin navigations keep the worker. Do not browse hostile content: origin
policy, cross-site frame isolation and production guarantees remain unfinished. Confinement never falls
back to unsandboxed launch.

## Launch

Build the solution first, then run from the repository root:

```sh
dotnet build VisualWeb.slnx
dotnet run --no-build --project src/Apps/VisualWeb.Browser -- \
  --multiprocess \
  --renderer src/Apps/VisualWeb.Renderer/bin/Debug/net11.0/VisualWeb.Renderer.dll \
  --font tests/Engine.Text.Tests/Data/NotoSans.ttf
```

The renderer DLL or native apphost path and font are trusted operator choices,
not page-controlled options. Keep the renderer's runtime configuration,
dependencies and native assets beside it. DLL launches use the host beside the
active .NET runtime, not whichever `dotnet` appears first on `PATH`; this avoids
accidentally launching .NET 11 workers with an unrelated .NET 8 installation.
Custom runtime layouts can supply the `ProcessPageRenderer` API's explicit
`dotnetPath`; native apphosts need no host lookup. Self-contained/single-file
distribution has not been certified.
Optional `--font-bold`, `--font-italic` and `--font-bold-italic` paths configure
the same explicit page style faces in local and process rendering; see
[font configuration](browser-shell.md#run-it). Font paths are startup-only
trusted configuration, never IPC/page data. Every worker and replacement loads
its own thread-owned shaping/painting resources. Confined Linux remaps only
the selected files into `/font`; Windows stages only those additional files.
No new filesystem directories, process capabilities or protocol fields are added.
Apphost runtime-root configuration follows the official
[.NET host environment reference](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-environment-variables#dotnet_root-dotnet_rootx86-dotnet_root_x86-dotnet_root_x64),
cached as `dotnet-host-environment`.

`--multiprocess` is recommended. Legacy `--development-multiprocess` also
defaults to `requireSandbox: true`; `--require-sandbox` remains a compatible
redundant assertion in either multiprocess mode. Public option parsing calls
`LinuxRendererResources.RequireSupport` or `WindowsRendererSandbox.RequireSupport`
before SDL, content loading or worker launch; failures propagate without fallback.

Unsandboxed execution requires `--allow-unsandboxed-development`, an explicit
trusted-content acknowledgement, with `--development-multiprocess` or
`--development-single-process`. It is rejected with normal `--multiprocess`
or `--require-sandbox`. Single-process without this acknowledgement, with
`--require-sandbox`, or with `--renderer` is rejected. Choose exactly one mode;
duplicate options are rejected. `--smoke` and scripts do not bypass confinement.
The SDL warning identifies the selected mode and says **NO SANDBOX** only for
explicit development opt-outs. Controls and page support are unchanged; see the
[shell guide](browser-shell.md).

## Ownership and asynchronous publication

- The browser owns SDL windows/input, chrome, tab identities, history,
  per-tab bounded GET loaders, MIME/encoding policy and process supervision.
- One worker is launched lazily for each tab when rendering is required. It
  owns native page fonts, HTML/DOM, embedded stylesheet collection, CSS,
  layout and Skia painting. No DOM/native handles cross the channel.
- [VisualWeb.PageRendering](../src/Apps/VisualWeb.PageRendering/) shares static
  page policy between local and worker hosts without networking, backend or
  chrome dependencies. Engine.Content remains an offline pipeline.
- The worker has no resource-loading code or window backend. That alone does
  not prevent OS access. Required CLI confinement is a separate platform policy.
- Main-thread pumps observe asynchronous load/render tasks without blocking
  on worker replies. Only successful, current-generation frames commit URL,
  history, title and content. Stale/canceled results cannot publish.
- Scrolling/resizing repaint the retained parsed DOM without a fetch/reparse.
  Opt-in inline scripting keeps mutations without repeating execution. Superseded repaints
  cannot publish; failed resizes clear wrong-sized frames. Moving tabs keeps
  their worker/state; closing tabs cancels their work and terminates their worker.

The worker's main thread performs native rendering and font disposal.
Browser-side chrome remains a separate main-thread native owner.

## Private stream protocol v57

Each tab has its own inherited stdin/stdout pipe pair. There is no public
socket, shared multiplexed channel or page-selected endpoint. Stdout carries
protocol only; stderr is continuously drained into a bounded 8192-character
diagnostic tail to avoid redirected-pipe deadlocks.
The client uses portable BCL process/pipe APIs because the existing platform
process contract does not expose redirected streams; OS-specific confinement
still belongs in platform backends.

Optional smoke startup diagnostics use only a bounded fixed-schema stderr
batch, not extra IPC fields or stdout messages. Windows confined and
explicitly unsandboxed worker launches can report managed preflight,
confinement verification, native font/renderer construction and Hello-write
durations; required Linux sandbox bootstrap does not enable worker reporting.
Host-side Hello receive/validation timings remain available. Worker and host
measurements do not share an interval, and pre-managed startup is unmeasured.
Required startup collection uses the existing exchange deadline; optional
post-cleanup drain joining is independently bounded to one second and reports
an explicit diagnostic error on timeout, without moving native disposal into
background work.
See the [smoke schema and bounds](browser-shell.md#validation).

Messages start with twelve bytes: ASCII `VWR1`, little-endian signed int32
metadata byte count, then little-endian signed int32 pixel byte count.
UTF-8 JSON metadata follows, then optional raw tightly packed opaque BGRA.

| Bound                                                            |                                                     Value |
| ---------------------------------------------------------------- | --------------------------------------------------------: |
| Protocol version                                                 |           53, explicitly present; v1 through v52 rejected |
| Metadata bytes                                                   |                                                    32 MiB |
| JSON nesting                                                     |                                                        16 |
| Decoded HTML UTF-16 characters                                   |                                                      4 Mi |
| URL/title/status/error/diagnostic characters                     |                                                 8192 each |
| Response diagnostics                                             |                                                        64 |
| Physical frame pixels                                            |                                                 4,194,304 |
| Raw BGRA bytes                                                   |                                                    16 MiB |
| Startup/render/exchange deadline                                 |                                     30 seconds by default |
| Request scroll offset                                            |                          finite, 0 through 1e9 CSS pixels |
| Frame/document scroll height                                     |                   finite, 0 through 10,000,000 CSS pixels |
| Visible textual anchors per frame                                |                                                      4096 |
| Visible rectangles per anchor                                    |                                                        64 |
| Absolute destination URL                                         |                               8192 UTF-16 characters each |
| Serialized link metadata                                         |                                    1 MiB UTF-8 JSON total |
| Unique focus-target identities per frame                         |                                              at most 5120 |
| Distinct form-control identities per document lifetime           |                                                      4096 |
| Forms / form controls / select options / label targets per frame |                                  256 / 1024 / 1024 / 4096 |
| Associated-label rectangles per control / frame                  |                                                 64 / 4096 |
| Form action, control name/value/label and option value/label     |                               8192 UTF-16 characters each |
| Pattern per text field / patterns per frame                      |                                256 UTF-16 characters / 64 |
| Serialized form metadata                                         |                                    1 MiB UTF-8 JSON total |
| Visible text fragments per frame                                 |                                                    32,768 |
| Serialized text-selection metadata                               |                                    1 MiB UTF-8 JSON total |
| Linked/imported stylesheets per render request                   | 32 unique absolute serialized URLs (8192 characters each) |
| Linked/imported stylesheet text                                  |                             256 Ki UTF-16 characters each |
| Serialized stylesheet collection                                 |                                    1 MiB UTF-8 JSON total |

The startup `hello` has ID zero and a nullable sandbox profile. Required Linux
confinement confirms `linux-bwrap-seccomp-cgroup-v2`; required Windows
confinement confirms `windows-appcontainer-job-v1`. This metadata requires
protocol v2 originally; phase 11d advanced to v3 for document/repaint/script policy,
basic scrolling advanced to v4 for request `ScrollY` and reply `ScrollHeight`,
textual links advanced to v5 for frame-only `LinkTargets` and exact CSS viewport/scale,
linked stylesheets advanced to v6 for the required request-only `Stylesheets` array,
keyboard links advanced to v7 for per-anchor grouped `LinkTargets` rectangles,
and simple forms advance to v8 for required frame-only `Forms` and `FormControls`,
then bounded text selection advances to v9 for frame-only `TextTargets`, because
older receivers strictly reject unknown fields. Telephone inputs advance the
protocol to v10 by adding the `tel` kind; bounded multiline textarea values and
the `textarea` kind advance it to v11; minlength metadata advances it to v12;
bounded `pattern` metadata advances it to v13; editable `url` inputs advance it
to v14; `email` inputs advance it to v15; checked-state metadata for checkbox
inputs advances it to v16; radio inputs advance it to v17; number bounds advance
it to v18; number step-grid metadata advances it to v19; range controls advance it to v20; reset-control metadata advances it to v21; bounded single-select option metadata is included in v24; the bounded `date` control kind and strict ISO date values are added in v25; bounded `time` controls and strict time values are added in v26; bounded `month` controls and strict month values are added in v27; bounded `week` controls and strict ISO week values are added in v28; bounded `multiple` email address-list metadata and validation advance the protocol to v29; bounded form-control placeholder metadata advances it to v30; submitter `formnovalidate` metadata advances it to v31; resolved submitter `formaction` metadata advances it to v32; bounded textarea hard-wrap metadata advances it to v33; safe form and submitter browsing-context target metadata advances it to v34; form-level `novalidate` metadata advances it to v35; the `inert` kind for visible `<input type="button">` advances it to v36. `inert` controls carry a label (the input `value` or button text content) and no
submitter metadata. Bounded document-space anchor offsets advance the protocol to
v37 so keyboard traversal can scroll rendered text links into view while visible
rectangles remain viewport-clipped. Document-space anchor offsets advance it to v37, allowing bounded keyboard traversal to scroll rendered text anchors into view while visible rectangles remain viewport-clipped.

Bounded `datetime-local` controls advance the protocol to v38. Required nullable
`Dirname` advances it to v39: a non-null name is nonempty, at most 8192 UTF-16 code
units, and valid only on text/search/email/tel/url/password inputs and textarea.
It counts toward the combined 1 MiB form JSON budget. Only supported LTR scope
is accepted; the browser appends the companion with value `ltr` immediately after
the successful control's value. No bidi algorithm or DOM identity crosses IPC.
Version 40 adds each stylesheet's required serialized absolute `BaseUrl`, the
final response URL used to resolve relative `@import` rules. Request `Url`,
`BaseUrl`, and decoded CSS remain data only; no response headers or fetch capability
cross IPC. Version 41 adds an optional serialized absolute render-request
`BaseUrl` override for CSP-approved document base resolution; it is data only
and carries no CSP policy or fetch capability. Version 42 added the request kind
`click`; version 43 added its required `LinkEventType` field, strictly limited to
`click` or `auxclick`. Version 44 adds bounded visible label-text rectangles to
form controls, without DOM identifiers or native objects. Click requests carry
the document GUID, explicit script opt-in and either the stable target identity
or the legacy link index plus expected destination URL; no HTML/pixels/viewport
cross. The empty `click-result` reply carries a required `DefaultPrevented` flag.
Version 48 adds required unique bounded `FocusTargetId` values to rendered links
and eligible controls. It adds a strictly scoped `focus` request with document
GUID, script opt-in, target identity and `focus`/`blur` event type, plus an empty
`focus-result`. IDs are opaque renderer-local identities, not DOM IDs or handles.
The worker dispatches into its retained renderer-local host; no DOM/V8 object or
navigation capability crosses IPC. Event-only fields are rejected on other
message kinds, and older versions fail closed.
Version 49 adds bounded `script-request`/`script-response` messages for an
opted-in parser pause. The worker sends only the absolute HTTP(S) script URL,
document/request identities and a bounded request sequence; the browser applies
its navigation deadline and script loader policy, then returns bounded source
text or an explicit error. No renderer fetch capability or response headers
cross IPC, and request/response identity must match exactly.

Version 50 adds an optional bounded canonical `AboutBaseUrl` to render
requests, carrying the initiating document's effective base URL only for
page-created `about:blank` fallback. It remains separate from the CSP-approved
`BaseUrl` override. Frame replies carry the renderer's required canonical
`DocumentBaseUrl`, including its selected `<base href>` and bounded
parser-script mutations. Both fields are scoped to their render-request/frame
message kinds and contain URL strings only; DOM, origin identity, CSP policy,
and fetch capabilities remain browser/renderer-local.

Version 51 adds `button-click` as a click request discriminator, requiring a
bounded nonzero focus-target ID and forbidding link index/URL. The worker
revalidates that the committed rendered target is connected, enabled, and
currently a type=button control; only the cancellation flag returns.

Version 52 adds a `reveal` request for a decoded fragment ID in the committed
retained document, with bounded CSS viewport and scroll coordinates. The worker
dispatches any supported `beforematch` events and repaints without reparsing or
rerunning scripts. It carries no HTML, DOM handles, or V8 values; ordinary
render replies return the resulting frame and bounded fragment metadata.

Version 53 adds required, positive `ControlId` values for every emitted supported
form control. IDs are unique per frame, scoped to the owning document, stable
across retained repaint and reorder, and never recycled during that document's
lifetime. Hidden, disabled and offscreen controls also have IDs. Exhausting the
4,096-identity lifetime limit fails rendering explicitly. The IDs are separate
from focus targets and do not enable browser-value reconciliation. A fresh parse
cannot reuse a currently retained document GUID; retained repaints must reuse the
existing document.

Version 54 adds a data-only form-state snapshot to trusted `button-click`
requests and bounded state deltas to successful `click-result` replies. State is
keyed by `ControlId`; it contains only supported value, checkedness, and ordered
select option selectedness/value data. The renderer hydrates its own script
facades before dispatch and returns state only after successful dispatch. No DOM,
V8, or option identity crosses IPC. Both request and delta arrays are limited to
1,024 entries, 8,192 UTF-16 code units per string, 1,024 options per control,
and 1 MiB serialized JSON. Browser reconciliation discards stale/incompatible
entries (the whole affected radio group if membership changes) and atomically
applies only the completely validated compatible batch after repaint. Malformed
or over-limit batches fail the event transaction.

Version 55 adds `reset-click` requests with the same bounded form-state
snapshot and a nonzero focus target. A successful `click-result` may include
`ResetControlIds`: null means no reset default, otherwise at most 1,024 unique
positive per-document control IDs, each at most 4,096. A canceled click cannot
carry the list. This is a bounded implementation strategy, not a form identity:
the form and event targets stay renderer-local. Browser preflight rejects
malformed lists atomically; missing or incompatible IDs are ignored after repaint.

Version 56 adds `control-event` requests for trusted `input` and `change`
dispatch, keyed by a nonzero per-document `ControlId`. Each request carries one
or both ordered event names and a bounded form-state snapshot; successful
`control-event-result` replies carry only validated state deltas. Event names,
state kinds, request identity, and existing aggregate form-state limits are
strictly checked. The renderer retains the event target and DOM/V8 objects
locally; browser edits and script deltas are reconciled transactionally after
retained repaint.

Version 57 adds a submit-button click request with a per-activation nonce, a
`submit` control-event continuation carrying the same nonce, and an explicit
activation-cancel request. The browser validates the post-click state before
dispatching `submit`; only the renderer that owns the pending nonce can dispatch
or cancel that continuation. Submit-event results contain bounded state deltas,
and renderer-local event targets/DOM/V8 objects never cross IPC. Malformed,
stale, or mismatched identities fail closed.

Forms require `OpenInNewTab` and nullable `TargetError`, separate from other form
errors so a selected submitter can override the form/base target. Controls require
nullable `FormTargetOpenInNewTab` (null inherits, false selects current tab, true
selects a new active tab) and nullable `FormTargetError`. Overrides/errors are valid
only for submit buttons, mutually exclusive, and diagnostics are nonempty with
the existing 8192-character and 1 MiB combined form metadata limits. A form target
error cannot coexist with `OpenInNewTab=true`. Raw target names and browsing-context
capabilities never cross IPC. Missing fields and older versions fail closed.
Requests have increasing positive IDs;
`render` carries decoded HTML, URL, HTTP status/diagnostics, the browser-fetched
linked stylesheet collection (request URL plus decoded CSS text only) and CSS viewport/
scale and a nonnegative bounded CSS-pixel scroll offset, a nonempty document GUID,
the last committed document GUID, explicit
parser-blocking classic-script opt-in and retained-document repaint intent. Script policy is
fixed by the first request and cannot change within a tab channel. Publication
acknowledgement pins the worker's prior candidate on the next request; another
candidate cannot evict the committed DOM. These fields are rejected on replies
and handshakes. A reply is `frame` (title/status/CSS viewport/scale/pixel dimensions/stride/pixels/scroll height and bounded link/form/text targets) or `error`
(explicit page failure). No navigation/fetch command can be initiated by a
worker. No V8/DOM objects cross IPC. Optional parser-blocking classic execution uses
the [finite scripting policy](scripting.md); v42+ link events and v48 focus/blur
dispatch are bounded hooks. General DOM input/events, event loops and display-list
IPC remain deferred. The browser separately brokers bounded link,
form and fragment-selection behavior.

Every frame supplies a link array, empty when there are no visible links; requests,
errors and handshakes cannot carry one. Each target has a required nonempty `Rects`
array (at most 64 rectangles) and an absolute serialized `Url`. Each rectangle has
required numeric X/Y/Width/Height. Each anchor also has a unique positive v48
`FocusTargetId`. Groups follow first-visible-fragment paint order;
separate anchors remain separate even when their URLs are identical. There are no DOM/native handles or DOM element identifiers. Group indices are
frame-local; the v48 focus-target identity is opaque and document-scoped.
Coordinates are finite and nonnegative, extents are positive and contained in the
CSS viewport. Missing, duplicate and unknown rectangle fields fail closed.
The browser verifies the exact requested CSS viewport/scale, not just rounded
physical dimensions, before accepting the frame and its targets. URL parsing,
anchor count, per-anchor rectangle count and total serialized UTF-8 link bytes are bounded in both modes;
the existing 32 MiB complete-header bound also remains enforced.
Unsupported destination schemes are rejected visibly by browser activation,
never executed by a worker.

Every v21 frame also supplies required `Forms`, `FormControls` and `TextTargets`
arrays (empty when absent); other messages cannot carry them. A form is `{Action, Error}`:
either an absolute serialized `http`/`https`/`file`/`data` action with a null
error, or an empty action plus a nonempty renderer diagnostic for an
unsupported form (method/enctype/target/accept-charset/base/control
cases). A control is `{Form, Kind, Name, Value, Label, Pattern, Disabled, ReadOnly,
Required, MinLength, MaxLength, BeforeLink, Rect, ControlId, FocusTargetId, Checked, Minimum, Maximum, Step,
StepAny}` with kind `text`/`search`/`email`/`tel`/`url`/`date`/`time`/`month`/`week`/`number`/`range`/`checkbox`/`radio`/`textarea`/`hidden`/`submit`/`reset`/`button`/`inert`, a form index or -1, a label for submit/reset/inert controls and button text, `Pattern` null when absent, `Checked` true only for a checked checkbox or radio; finite number/range-only `Minimum` and `Maximum` (null for number unless specified; required for range), positive `Step` (default 1, or null when `StepAny`); `StepAny` disables grid validation; range values are serialized finite, clamped and step-aligned. A `date` value, when nonempty, must use bounded `YYYY-MM-DD` Gregorian syntax for years 0001–9999; a `time` value, when nonempty, must use strict `HH:mm`, `HH:mm:ss` or `HH:mm:ss.fraction` syntax (one to three fractional digits, no leap second); a `month` value, when nonempty, must use a positive year with at least four ASCII digits and a month from `01` through `12`; a `week` value, when nonempty, must use a positive year with at least four ASCII digits, `-W`, and a valid ISO week number (including 53 only in 53-week years). A `select` control also carries a required `Options` array of `{Value, Label, Disabled, Selected}` records; only one option can be selected, its value must match the control value, and aggregate option count is bounded. `MinLength` and `MaxLength` -1
when absent, and `BeforeLink` in `[0, LinkTargets.Count]` giving merged
tree-order traversal against link groups. Visible controls carry one
viewport-contained CSS-pixel border box; hidden controls never have one.
Eligible visible controls carry a unique positive v48 `FocusTargetId`;
controls without supported visible focus behavior carry zero.
These are data-only snapshots of parsed/mutated DOM attributes: no element
handles, no script events and no submission command cross IPC. The browser
alone edits values, builds the GET URL and navigates through its broker.
`TextTargets` contains visible shaped text fragments and clipped viewport rectangles
(up to 32,768 targets/1 MiB JSON). The browser uses it for coarse fragment-level
drag selection and copy; it carries neither DOM identity nor renderer capabilities.
Text target count, character and UTF-8 JSON limits are checked in both local
and process renderers before accepting a page frame.

Document-origin association does not add principal fields to IPC: the browser keeps its
`LoadedPage.Origin`, while worker reconstruction from the URL creates a local
origin. Neither tuple nor opaque browser principals are transmitted or used
for renderer authorization. Retained repaint uses the existing document GUID
and retained DOM, not reconstructed origin identity. The tab's committed
origin is browser state: it changes only after a successful render and
`CommitDocument`, and a worker crash or failed render leaves it unchanged until
a fresh reload publishes. With origin isolation (always on in multiprocess
shells) a cross-origin or new opaque document renders in a new
`ProcessPageRenderer` worker; the previous worker and committed document stay
retained until the candidate commits, then the previous worker is disposed. A failed or stale candidate worker is
killed without affecting the committed worker. No principal crosses IPC.
Cross-process principal sharing, site computation and cross-site
frame isolation remain later work.

Receivers reject wrong magic/version, missing version/kind, duplicate or
unknown JSON fields, malformed/truncated messages and excessive lengths.
Metadata is validated before pixel allocation. Frames require finite bounded
geometry, exact `width * 4` stride, exact byte count and alpha 255 everywhere.
The browser additionally verifies the request ID and exact physical dimensions
`ceil(CSS viewport * scale)` before copying/publishing a frame.
Reply scroll height must be at least the requested CSS viewport height; scroll
fields on other message kinds fail. The worker clamps the offset to the actual
root border-box extent without altering layout or allocating a taller bitmap.
Canvas backgrounds cover the document's scrollable extent under the viewport
clip. Stage command/glyph/pixel budgets remain in force.

A channel permits only one reader/writer; the client serializes complete
request/reply exchanges and assigns IDs in wire order. New-document cancellation
or protocol failure invalidates the channel rather than attempting resynchronization.
Canceled queued retained repaints never send a request; an already in-flight
retained repaint drains its complete reply under the original deadline and then
reports cancellation. Its successor keeps the same channel/DOM. This does not
extend deadlines; timeouts, disposal or malformed replies still stop the worker.
These are per-message/stage budgets, **not** a whole-browser memory cap.

## Failures, restart and validation

Supported page-subset errors are explicit error replies and retain the worker
for the next request. Disconnects, malformed/mismatched replies, startup/render
deadlines and new-document cancellation terminate only the client's owned worker.
The next navigation starts a replacement. Retained scroll/resize after worker loss
explicitly requires reload, rather than reconstructing the DOM or rerunning scripts.
Queue timeouts do not kill an unrelated active
exchange. Idle exits are reported once to the owning tab, preserving its last
frame/history and any pending browser fetch; reload or that pending navigation
can recover. EOF waits for exit and final stderr within the existing deadline.
Other tabs' processes and frames are unaffected.
Phase 10d exercises this lifecycle under actual Linux cgroup pressure through a
private confined test peer: native OOM invalidates the exchange and a later render
starts a fresh scope; CPU-throttled requests remain cancelable/deadline-bounded;
task denial followed by joined threads leaves the channel usable. Canceling a
queued request does not stop the active exchange. Closing a pressured tab
collects only its scope and never publishes its stale result or failure.
Unexpected worker exceptions go to stderr and exit nonzero, not success-shaped
fallback frames.

[IPC tests](../tests/Ipc.Tests/) exercise exact framing, fragmentation, bounds,
strict JSON, truncation, opacity and cancellation. The
[browser tests](../tests/VisualWeb.Browser.Tests/) launch actual .NET workers,
verify exact blue pixels/fractional scale and PID reuse, kill one of two owned
workers, verify controller-level containment/history and reload restart, and
test cancellation and disposal. The private
[test peer](../tests/Renderer.TestPeer/) deterministically supplies wrong IDs,
wrong sizes, transparent frames, partial-message exits, oversized stderr and
startup/render hangs. DLL and native apphost launches both have exact-pixel tests.
The peer's Linux resource mode uses the production confinement bootstrap and
the same kernel-backed exhaustion helpers as LinuxSandboxSmoke. Its trusted
outer supervisor survives the nested worker's OOM long enough to report
`memory.events oom_kill` on stderr; it never parses page content or alters the
production renderer. Controller tests preserve the last committed frame/history
on failed OOM navigation, deliver one tab-local failure and recover on reload.
Async fake renderers separately prove stale navigation/resize and closed-tab
results cannot publish. No test needs remote networking or a display.

For trusted offline development fixtures only, use the same native shell smoke
with an explicit unsandboxed development opt-out (not a confinement test):

```sh
dotnet run --no-build --project src/Apps/VisualWeb.Browser -- \
  --development-multiprocess --allow-unsandboxed-development \
  --renderer src/Apps/VisualWeb.Renderer/bin/Debug/net11.0/VisualWeb.Renderer.dll \
  --font tests/Engine.Text.Tests/Data/NotoSans.ttf --smoke --backend dummy
```

Repeat with `--backend x11` or a suitable target backend. Windows/arm64,
Wayland shell keyboard/IME and real desktop high-DPI still require target
validation. Linux x64/ARM64 and Windows confinement have separate documented profiles;
the ARM64 extension still requires observed native confinement evidence.
Official .NET process/pipes and exact-stream
references are in the independently refreshed [standards cache](standards.md);
tests never fetch them.

CLI smoke timing additionally records `renderer.start`, `renderer.hello`,
`renderer.render-request`, `renderer.exchange` and `renderer.dispose` for
export on browser stderr. Renderer IDs
identify each attempted worker lifetime, including replacements after failures
and opaque-origin rotations; request IDs are the existing per-renderer-object
IPC IDs and may restart with a new object. Correlate by the pair, not by request
alone. Zero request denotes worker-wide work; an exchange canceled before a
worker is assigned can have renderer zero. Exchange excludes time queued before
its request ID is assigned, and includes startup, Hello and failure cleanup
when applicable. Worker stdout remains exclusively IPC. Optional `SmokeTimings`
injected by a library caller enables the same host diagnostics; the default is
disabled, and the caller explicitly exports after cleanup with `WriteTo`.
`renderer.render-request` is restricted to IPC `render` requests (including
retained-document repaints), not focus/click exchanges. It starts immediately
before the channel write, after successful startup/Hello, and ends after the
response is read, brokered script exchanges finish, reply identity and viewport
are validated, frame pixels are copied into the browser result, and the final
cancellation check completes. It also records exceptions from these steps, but
excludes subsequent worker-stop cleanup in the exchange's catch handlers.
Pre-write startup/Hello failures have no render-request record.
On Windows, the same smoke export can include per-worker copy inventories and
the split process/streams, AppContainer-profile and staged-directory disposal
timings described in the [confinement guide](windows-confinement.md).
The [smoke schema and overlap limits](browser-shell.md#validation)
apply to all backends.

### Phase-10a validation outcome

Validated on Linux x64: all **39 projects** build and all **11,653 tests** pass
with no failures or skips. Browser has 61 cases and IPC 18; the existing
engine/platform/cache suites remain passing. First-party formatting and editor
diagnostics are clean. Independently, all **46 official cached references**
are fresh.

Actual multiprocess SDL dummy and X11 hidden-window smoke pass, including
reading composed page pixels from the native surface, tab movement, history
and multiple windows. Native renderer apphost launch also passes dummy smoke
and fractional-scale exact-pixel testing. Existing single-process dummy/X11
smoke still passes. Process separation is verified; OS confinement and the
target checks listed above are not delivered by this stage.
