# Ipc.Contracts

Version-53 data-only hello/render/frame/error messages, confirmed sandbox
profile handshake and exact
viewport/text/frame budgets. No DOM, V8, native handles or broker capabilities.
Each private channel serves one tab with monotonically increasing request IDs.
Render requests carry nonempty document identities, publication acknowledgement,
retained-document repaint intent and explicit inline script policy. These are
data-only values; older protocol versions fail closed.
Requests include bounded finite nonnegative CSS-pixel `ScrollY`; frames include
bounded finite `ScrollHeight`. Scroll fields are restricted to their message kinds.
Frame replies also carry the exact CSS viewport/scale and required `LinkTargets`
(empty when absent from the page). Up to 4096 visible positive rectangles fit
entirely inside that viewport; absolute serialized URLs have at most 8192
characters each, and the full link JSON array has a 1 MiB UTF-8 budget.
Targets cannot appear on requests, errors or handshakes. Missing, duplicate or
unknown target fields fail closed. Scheme policy belongs to browser activation.
Frames also require `Forms` (at most 256) and `FormControls` (at most 1024)
arrays with a 1 MiB combined UTF-8 JSON budget, 8192-character strings, valid
form indices, supported kinds, nondecreasing `BeforeLink` positions and
viewport-contained rectangles (never for hidden inputs). A form either has an
absolute http/https/file/data action or an empty action with a nonempty error.
Required form `OpenInNewTab`/nullable `TargetName`/`TargetError`/`NoValidate`
and submitter nullable `FormTargetOpenInNewTab`/`FormTargetName`/`FormTargetError`
carry current/new-tab or bounded current-window named-target metadata plus diagnostics.
Null overrides inherit, false selects current tab, and true selects new tab.
Named targets must be ASCII and contain no whitespace; submitter target choice
and error are mutually exclusive and restricted to submit buttons. Target errors
remain separate from other form errors.

These are internal contracts, not a web standard. See the
[private stream protocol and wire-format limits](../../../docs/renderer-processes.md#private-stream-protocol-v57).
Every control requires nullable `Dirname` metadata. Non-null names must be
nonempty, at most 8192 UTF-16 code units, and restricted to text/search/email/tel/url/password
or textarea; their JSON counts toward the aggregate form budget. The renderer
accepts only supported LTR scope and the browser emits `ltr`; directionality
algorithms and DOM identity do not cross IPC. Missing fields and older versions
fail closed.
Render requests may carry a serialized absolute `BaseUrl` override (at most
8192 characters) for the browser-approved document base URL; the worker uses it
for stylesheet, link and form resolution without receiving response policies or
fetch capabilities.
Render requests may separately carry a serialized absolute `AboutBaseUrl`
fallback for page-created `about:blank`; it does not pin or replace the blank
document's own `<base href>`. Frame replies require the renderer-discovered
effective `DocumentBaseUrl`, bounded to 8192 characters. Each field is
restricted to its matching message kind.
Render requests require a `Stylesheets` array (rejected on other kinds): at most
32 unique absolute serialized URLs (8192 characters each) with decoded CSS text of
at most 256 Ki characters each and a 1 MiB UTF-8 JSON budget for the whole array.
These are browser-fetched data; the renderer never receives fetch capability.
Frame replies also require `TextTargets`: up to 32,768 visible shaped text clusters,
with nonempty bounded text, clipped viewport rectangles and a 1 MiB UTF-8 JSON
budget. The browser uses this snapshot for browser-owned selection at exact
HarfBuzz cluster boundaries; multi-character ligatures and combining clusters
remain indivisible. No DOM identity or native object crosses IPC.
`FragmentTargets` has at most 4,096 entries with 8,192-character IDs. Both the
sum of their UTF-8 ID bytes and their serialized JSON are limited to 1 MiB.
Limit diagnostics retain the existing common prefix and identify which byte
guard failed.

Version 48 adds unique bounded opaque per-document focus-target identities for
links and eligible controls plus strictly scoped trusted focus/blur requests.
These IDs are not DOM identifiers or handles; focus replies contain no page data.
The browser and worker validate identity uniqueness and the aggregate target
limit. Version 51 adds a button-click discriminator requiring a nonzero target ID,
without link URL or index. Version 52 adds a data-only retained `reveal` request
with a committed document ID, decoded fragment ID, and bounded viewport/scroll
values. Version 53 requires a unique positive document-scoped `ControlId` for
each emitted form control, independent of focusability. IDs remain stable over
retained repaints and are never recycled within the bounded document lifetime.
Version 54 adds a bounded data-only form-state snapshot to button-click requests
and validated state deltas to successful click results. Renderer-local DOM/V8
objects and option identities never cross IPC. See the
[protocol limits](../../../docs/renderer-processes.md#private-stream-protocol-v57).
Version 55 adds `reset-click` and an optional bounded unique control-ID list
for an allowed reset default. Form ownership and DOM event targets remain local.
Version 56 adds bounded trusted `input`/`change` control-event requests and
validated state deltas in their matching results; event targets and DOM/V8
objects remain renderer-local.
Version 57 adds nonce-bound submit-button click, `submit` event continuation
and cancellation messages. The browser retains validation and navigation
policy; event targets and DOM/V8 objects remain renderer-local.
