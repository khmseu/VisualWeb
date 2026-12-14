# Standards sources, support status, and local reference documents

The authoritative source registry is [specs/manifest.json](../specs/manifest.json).
It records IDs, official URLs, local filenames, fetch/check timestamps and HTTP
validators. The local HTML files live under `specs/cache/`; this generated
directory is ignored by git to avoid large document churn. The registry is
tracked. Each developer/agent checkout bootstraps its own local cache once.
Implemented subsets and explicit omissions are recorded in the support inventory
below.

From the repository root:

```sh
dotnet run --project tools/SpecCache -- specs/manifest.json
```

Missing/empty files are fetched even if metadata is fresh. Otherwise files last
checked **more than 30 days ago** are revalidated using ETag/Last-Modified when
available. A 304 advances `checkedAt`, not `fetchedAt`; successful downloads
advance both. Fresh files cause no HTTP requests. Refresh is explicit: builds
and tests never download or refresh documents. Agents should run the refresh
as part of standards-dependent work, not every tool call.

Keep cache documents for offline work. Failed downloads retain existing copies,
leave failed entries stale and return a nonzero exit code; report stale evidence
instead of silently claiming current standards. `--force` revalidates every
entry (it still uses conditional requests where possible).

## Initial document ownership

| IDs                                                                                                             | Used by                                                                                                                                               |
| --------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| `url`, `encoding`, `mime-sniffing`                                                                              | Core URL, Encoding and MIME (Core.Encoding also cites `html` for the charset prescan)                                                                 |
| `unicode-idna`, `unicode-bidi`                                                                                  | URL internationalized domains and Unicode bidi defaults                                                                                               |
| `fetch`                                                                                                         | Networking and resource policies                                                                                                                      |
| `rfc6797`                                                                                                       | Bounded, memory-only DNS-host HSTS learning/upgrades shared within a browser shell session                                                            |
| `http-cookies`, `dotnet-cookie-container`, `dotnet-http-handler`                                                | Basic session cookies and HTTP transport, not full browser cookie policy                                                                              |
| `html`, `dom`                                                                                                   | HTML parser, DOM and live callable/object-filter TreeWalker subset, navigation, bounded button click and reset activation, event loop, legacy hints   |
| `pointerevents4`                                                                                                | Bounded trusted link `click`/`auxclick` event naming; pointer metadata remains unsupported                                                            |
| `css-syntax`, `selectors`, `css-cascade`, `css-values`, `css-overflow`                                          | CSS parsing, computed styles and bounded overflow properties                                                                                          |
| `css-color`, `css-color-5`, `css-values-5`, `css-sizing`, `css-backgrounds`                                     | Initial computed colors, bounded CSS Color 5 `color-mix()` and its CSS Values 5 mix-percentage normalization, dimensions and physical borders         |
| `css-mediaqueries-5`, `css-conditional-3`                                                                       | Screen-only `all`/`screen`/`print` media-type lists for stylesheet imports and nested `@media` rules                                                  |
| `css-text-decoration`, `css-text-decoration-4`                                                                  | Bounded combinations of underline/overline/line-through, solid/double style, color/thickness, shorthand expansion and ancestor decoration propagation |
| `css2-visual`, `css2-sizing`                                                                                    | Initial block/inline formatting and geometry constraints                                                                                              |
| `css2-lists`                                                                                                    | Bounded outside disc/circle/square/decimal markers and inherited list-style longhands                                                                 |
| `css-counter-styles`                                                                                            | Predefined zero-padded decimal, ASCII alphabetic and Roman markers, ranges and decimal fallback                                                       |
| `css2-tables`                                                                                                   | Canonical HTML automatic intrinsic columns, separate borders, top-aligned cells, bounded table-layer backgrounds and legacy table-border rendering    |
| `unicode-linebreak`                                                                                             | Bounded manual U+00AD, ASCII-hyphen and U+2010-HYPHEN breaks plus infix-separator no-breaks; not general Unicode line breaking                        |
| `harfbuzz-shaping`, `harfbuzz-font`                                                                             | Native shaping and font APIs                                                                                                                          |
| `css2-paint`, `skia-canvas`                                                                                     | Normal-flow display order and native CPU canvas API                                                                                                   |
| `css-box`, `css-display`, `css-inline`, `css-text`, `css-fonts`, `css-overflow`                                 | Layout, shaping, painting and overflow clipping                                                                                                       |
| `css-overscroll`                                                                                                | Scroll chaining and author control over boundary default actions                                                                                      |
| `ecmascript`, `webidl`                                                                                          | V8 host and bounded live DOM bindings, including callback-interface invocation and Web IDL primitive conversions                                      |
| `clearscript-v8`, `clearscript-v8-constraints`                                                                  | Pinned native host API, interruption, monitored heap/stack and ArrayBuffer limits                                                                     |
| `sdl-video`, `sdl-init`, `sdl-create-window`, `sdl-window-surface`, `sdl-events`, `sdl-text-input`, `sdl-linux` | Native windows, presentation and input                                                                                                                |
| `xdg-directories`, `dotnet-process`, `dotnet-process-start`, `windows-fonts`, `fontconfig`                      | OS paths, process launch/lifecycle and font sources                                                                                                   |
| `dotnet-process-pipes`, `dotnet-stream-read`                                                                    | Private renderer pipes, continuous diagnostic draining and exact framed reads                                                                         |
| `dotnet-host-environment`                                                                                       | Runtime host/root selection and deployment configuration                                                                                              |
| `bubblewrap`, `linux-seccomp`, `libseccomp`, `linux-resource-limits`                                            | Linux renderer namespace/mount isolation, exact syscall filter and resource limits                                                                    |
| `linux-cgroup-v2`, `systemd-run`, `systemd-resource-control`                                                    | Hard per-worker memory/swap/task/CPU accounting and transient scope lifecycle                                                                         |
| `windows-appcontainer`, `windows-process-attributes`, `windows-job-objects`                                     | Windows renderer token isolation, startup attributes and process limits                                                                               |

Add further official standards and native API references as their interfaces
are introduced. CSS drafts and living standards change: cite the exact section,
record the checked date and state the implemented subset. WPT/html5lib datasets
are test inputs managed separately, not substitutes for these documents.
Core tests and embedded encoding tables have explicit
[provenance and licensing](core.md#pinned-sources-and-licenses).
The approved IDNA baseline is stable Unicode 17, not Unicode 18 preview.
Networking has separate [pinned WPT data URL fixtures](../tests/Engine.Net.Tests/Data/README.md).
HTML uses pinned [html5lib token/tree fixtures](../tests/Engine.Html.Tests/Data/README.md)
and [official named-reference data](../src/Engine/Engine.Html/Data/README.md).
Data is independent of the monthly document cache. The current cached HTML
Standard includes processing-instruction tokenization; the fixture guide records
the compatibility translation for three obsolete tokenizer error names.
CSS has separate [pinned WPT An+B data](../tests/Engine.Css.Tests/Data/README.md);
the [CSS guide](css.md) identifies finite property/value support and the
current Selectors Level 4 whitespace rule for `:empty`.
Text/layout uses a separate [pinned OFL Noto Sans font](../tests/Engine.Text.Tests/Data/README.md)
for offline native shaping evidence, not a standards-document download.

## Interface citation convention

Use XML docs linking the official source and anchor, plus the registry ID:

```csharp
/// <summary>Parses a URL using the supported WHATWG algorithm subset.</summary>
/// <remarks>
/// Spec: url; <see href="https://url.spec.whatwg.org/#concept-basic-url-parser">basic URL parser</see>.
/// </remarks>
```

Read the corresponding section in `specs/cache/url.html` first. OS/internal
interfaces need relevant SDL/.NET/OS API documentation when appropriate,
not invented web-standard citations. The tool keeps source HTML with its
copyright/license notices intact; cached standards remain subject to their
publishers' terms and are not project-authored documentation.

## Support status

This inventory records the current support status of web-platform standards
and related specifications used by VisualWeb. It is a scope guide, not a
conformance declaration or a substitute for the subsystem documentation and
tests. A standards citation, cached source, or passing fixture family does not
by itself establish conformance.

### Approximate coverage estimates

The percentages are coarse engineering estimates of how much of each standard's
applicable feature surface appears implemented, inferred from the scope
described by each row and its linked guides. They use 5% increments and are not
calculated from normative clauses, test counts, or a formal coverage model.
Estimates across different standards, or rows that group multiple standards,
are not rigorous apples-to-apples measurements; the
[Missing priority](../plans/Missing.md#recommended-priority) uses them only as
a rough selection heuristic. They are not conformance scores; the scope
descriptions and subsystem guides remain the authoritative account of behavior
and omissions.

- **~0%** means no implementation of the described standard features.
- **~5%–~95%** means a documented subset is implemented.
- **100%** is reserved for a standard whose complete applicable requirements
  have been demonstrated. VisualWeb currently makes no full-conformance claim
  for any web standard in this inventory.

The scope is the web standards and Unicode/RFC sources in the
[standards registry](../specs/manifest.json) that define implemented or
planned web-facing behavior. SDL, .NET, OS, HarfBuzz, Skia and ClearScript
documents are implementation/API references, not web-platform conformance
claims, and are not listed as supported standards here.

### Implemented subsets

The [TreeWalker](../specs/cache/dom.html#interface-treewalker) binding is a
bounded script-facing facade over the native live cursor. It supports all
seven navigation methods, readonly `root`/`whatToShow`/`filter` and a
settable `currentNode`; filters accept null, callable functions and
callback-interface objects with dynamically read `acceptNode` operations.
The binding applies `whatToShow` before callback invocation and uses Web IDL
unsigned-short return conversion for accept/skip/reject behavior. Walker
ownership, live mutation, callback exceptions, task-shared work limits,
cancellation, timeout, failure latching and atomic cursor publication are
documented in
[Scripting](scripting.md#bounded-live-treewalker). Native
`DomDocument.CreateNodeIterator` implements live previous/next traversal for
supported node types, DOM filter/mask behavior, and pre-removal
reference/candidate repair across native removal and adoption. It has bounded
internal traversal and cancellation hooks, plus operation-wide bounded native
registration/pruning, adoption and mutation-repair preflight. Checked mutation
paths, including normalization and replace-all, stage all repair/tree/data/
ownership writes before commit. An internal validator covers the prospective
result and reference/pointer after filter mutation. These are internal opt-in
work/cancellation mechanisms, not a general DOM transaction facility.
The script-facing NodeIterator now exposes createNodeIterator and standard
readonly configuration/live cursor members, next/previous traversal and no-op
detach for supported nodes. Callable/object NodeFilters reuse TreeWalker's
private primitive-only machinery; reject never prunes descendants. Result and
prospective reference identity/ownership are checked before publication.
Iterator-aware script mutations install the native scope, including nested
callbacks, sharing task work with registration and both traversals. Retention,
callback/text/identity, cancellation/deadline, failure latching and atomic
mutation/publication limits apply. See [NodeIterator](scripting.md#bounded-live-nodeiterator).
The native `Range` foundation supports creation, validated live boundaries,
selection, boundary comparison, point/intersection inspection, Text-only
stringification, native content cloning, extraction, deletion, insertion and
surrounding (including Text splits,
moves and fragments), and preflighted
repair for represented node types across checked tree and CharacterData
mutations. Native `DomStaticRange` retains immutable boundaries and checks their
current tree validity under the cancellable traversal scope; its constructor
allows disconnected, reversed and out-of-bounds boundaries but rejects
doctypes. The bounded script `StaticRange` exposes immutable boundaries and
collapsed state with ownership and retention limits, not the native validity
check or full prototype inheritance. The bounded script binding exposes the `Range()` constructor and
`document.createRange()`, live readonly endpoints/collapsed/common-ancestor
properties, boundary setters and selection, collapse/comparison, cloning,
no-op detach, point/intersection queries, `toString`, `deleteContents`, `insertNode`,
`cloneContents`, `extractContents`, `surroundContents`, `createContextualFragment`, and the four constants. It uses
wrapper identity/ownership preflight and shared cancellable mutation budgets.
Stringification shares the traversal and text budgets and is limited to 65,536
UTF-16 output code units.
Deletion checks prospective boundary identity and edited CharacterData storage
before the native transactional mutation. Insertion checks subtree capacity,
split storage and projected endpoint identity before native publication.
Script content cloning checks copied payloads, work and output identity before
publishing a detached fragment. Script extraction reserves result and boundary
identities and checks copied payloads before committing. Script surrounding
preflights copied payloads, source and projected destination capacity, split
storage and boundary identity. Contextual fragments use
the bounded HTML fragment parser with start-node context selection, including
HTML `frame` elements via the existing Data/in-body parser path. The detached
result retains bound-document ownership without mutating its context;
`frameset` contexts remain unsupported. SVG and MathML context fragments use
the bounded foreign-content rules; foreign serialization and DOM namespace APIs
remain unsupported. Parsed scripts stay
inert after DOM-bridge insertion, with no dynamic scheduling or resource
loading. Trusted Types and custom-element reactions are deferred.
Other Range content operations and unlisted Range members remain unsupported.
Document hosts with microtasks expose a bounded script `MutationObserver` and
`MutationRecord` facade: native queues, copied options and records, static
NodeLists, creation-order pending snapshots and per-observer drains use the
shared Promise FIFO and task quotas. Callback exceptions invalidate the task;
full observer conformance and a persistent event loop remain unsupported.
Notifications cover script bridge mutations and explicit trusted host native
tasks, including PageRendering parser continuation intervals ending at script
completion/EOF. Native publication returns before JS delivery, which precedes
the next classic/readiness stage without resetting task quotas or reducing
classic pending capacity. Retained trusted event listeners share observer
delivery with their event task before repaint. Unscoped direct library writes
retain records without autoqueueing JS delivery. Form state remains browser-owned
and produces no fabricated DOM records. The bounded HDF-013 subset includes
trusted `input`/`change` dispatch for supported shell edits and renderer-local
dirty/default tracking for text/search/tel/url/password inputs and textarea;
pristine values follow their input `value` attribute or textarea descendant
text, script assignment and shell edits establish dirty ownership, and the
existing validated reset identities clear that local dirty state. This is not
full HTML form-state conformance: other input types/sanitizers,
`defaultValue`, checked/selected dirty state, broader reset semantics,
`beforeinput`, `SubmitEvent`/submitter exposure, `requestSubmit`, script
submission, POST and `FormData` remain deferred. Opted-in submit-button
activation additionally dispatches trusted click and submit Events around
browser-side validation and the existing bounded GET default; cancellation
suppresses the subsequent default while successful handler state is reconciled
after repaint. This is not full form-submission conformance. Coverage estimates
remain unchanged.
See [bounded MutationObserver](scripting.md#bounded-mutationobserver).
Opted-in reset-control activation additionally dispatches a trusted click and
conditional cancelable reset before bounded browser-owned reset defaults; this
is not general HTML form reset or submission conformance. See
[reset control activation](scripting.md#reset-control-activation).
See [submit activation](scripting.md#submit-activation-hdf-013) for the separate
bounded user-activation continuation.
Native-only direct-target `DomAttributeObserver`,
`DomCharacterDataObserver` and `DomChildListObserver` provide bounded per-type
queues. `DomMutationObserver` provides an optional single queue for all three
record types so callers can retain cross-type order; its mutation-plan
projection follows logical journal order through moves, fragments, normalization
and Range operations. Partial Range extraction models recursively extracted
temporary fragments and their grouped drain into ancestor clones separately
from physical staging; this is not a claim of complete mutation chronology for
all algorithms. Native per-registration options select types and independently
retain attribute and CharacterData old values; an optional copied bounded
attribute filter uses exact ordinal stored-name matching, including empty-filter
and HTML ASCII-lowercasing behavior. The native options require explicit kind
selection rather than DOM dictionary defaulting; the supported HTML attribute
namespace is always null. These queues are
transactionally preflighted with tree/data/cursor writes, bounded by
combined regular/transient registrations, record counts and retained units.
An optional native group shares the same retained-unit accounting across up to
64 observers with aggregate transaction preflight; it does not add script
delivery.
The unified observer supports subtree matching and source-deduplicated
transient registrations for detached descendants, including logical suppressed
removals and Range fragments. Overlapping matches enqueue one record per
observer and combine old-value requests. Attribute setters use the same
selection and quota rules. These native queues expose no callbacks, microtask
delivery or script API. The rough DOM estimate is unchanged.
The unified native queue also offers an explicit per-observer notification
checkpoint, separately from `TakeRecords`; it drains a snapshot even when
empty, preserves regular registrations and invokes no callback or microtask.
Transients are removed at the checkpoint (including an empty queue), not at
`TakeRecords`; reobserve removes transients sourced from the replaced
registration and disconnect removes all. This is not DOM notification delivery.
Native mutation work and observer projection use the same per-operation/task
budgets for all script callers, including hosts with no live cursors. Count
limits are independent ceilings, not a guarantee that every mutation below
those counts fits the work budget.
The internal mutation journal now records ordered removal, insertion and record
points with immutable projected target ancestry, including suppressed removals,
fragment replacement/drain, replace-all and normalization; native observer
preflight consumes its events for subtree matching and transactional transient
projection. Script/callback delivery remains unsupported.
Native surrounding preflights the entire transaction; unlike the standard's
sequential steps, even later hierarchy failures do not publish partial changes.
Only remaining Range operations are deferred; the documented subset above is
implemented. See
[Bounded live Range](scripting.md#bounded-live-range).

Script-facing `Element.innerHTML` and `outerHTML` use context-sensitive
[HTML fragment parsing](../specs/cache/html.html#parsing-html-fragments) and
the [HTML fragment serialization algorithm](../specs/cache/html.html#html-fragment-serialisation-algorithm),
with getter/setter behavior from
[HTML `innerHTML`](../specs/cache/html.html#the-innerhtml-property) and
[`outerHTML`](../specs/cache/html.html#the-outerhtml-property). `outerHTML`
replaces the element with a checked fragment using its parent element as parser
context, or a body context for a `DocumentFragment` parent; detached targets
are unchanged and `Document` parents are rejected. Native insertion follows
[DOM replace](../specs/cache/dom.html#concept-node-replace). The implementation
is limited to supported HTML-only parser contexts; the current script error
bridge does not expose the required `NoModificationAllowedError` DOMException
brand. Operations are bounded by explicit budgets, do not sanitize output, and
do not execute or schedule inserted scripts or load resources.
Bounded [`insertAdjacentHTML`](<../specs/cache/html.html#the-insertadjacenthtml()-method>)
supports all four positions using checked multi-node insertion and the standard
parent/receiver context selection, including body substitution and ordinary
template children. The script bridge reports invalid positions and parents
without DOMException objects; Trusted Types and sanitization are unsupported.
`frame` fragment contexts now use the existing Data tokenizer and in-body
rules, with context-document ownership and no frame loading or rendering.
In-body fragment recovery ignores `frame` starts with a parse error; a
`frame` context also ignores `frameset` starts because no body is on its
fragment stack. Exact node/error limits and cancellation are covered by tests.
frameset,
unsupported table/select algorithms, namespaces and shadow roots remain out of
scope. The HTML (~20%) and DOM (~20%) estimates are unchanged.

For an in-body table start, HTML tree construction closes an in-scope
paragraph only when the document is not in quirks mode; quirks mode preserves
the paragraph around the table. The overall HTML estimate remains unchanged.

The [in-body](../specs/cache/html.html#parsing-main-inbody) ignored
table-structure start-tag rule also applies inside selects and select-context
fragments. Unmatched table-structure end tags in that in-body select context
use generic end-tag recovery; in-cell rules remain separate.
In initial, before-html, before-head, in-head and after-head modes, structure
start and end tags follow the existing document-mode reprocessing and
unexpected-end-tag rules.
In scripting-disabled head-noscript mode, table starts close `noscript` and
are reprocessed, whereas table end tags are ignored with a parse error.
Table and table-structure tokens in after-body and after-after-body modes
report a parse error and are reprocessed in-body; after-body also applies to
HTML fragments.
In frameset, after-frameset and after-after-frameset modes, those tokens
report a parse error and are ignored.
The same frameset-mode recovery ignores `svg` and `math` starts; foreign
content is not constructed in those frameset modes.
Column-group fragments also diagnose and ignore those starts when the current
node is not a `colgroup`; foreign starts in an open document `colgroup` remain
unsupported.
The overall HTML estimate remains unchanged.

For an in-body `select` start, the select fragment context ignores the token;
otherwise an in-scope select is closed and the token ignored, while a select
beyond a scope boundary does not prevent insertion. Table-mode starts continue
to use foster parenting. Other select algorithms remain bounded.
For an in-body `input` start, the select fragment context ignores the token;
otherwise an in-scope select is closed before inserting the input, while an
out-of-scope select remains open. In-table hidden inputs retain their separate
insertion rule.
Generic in-body end-tag recovery (including option and optgroup ends)
stops at special elements and generates implied ends except the matching name
before the misnesting check, including in fragments.
Select ends instead require a select in scope, generate implied ends and close
it, diagnosing any remaining descendants; non-boundary special elements do not
block this scope-based rule.
In-body non-heading block and button ends similarly generate implied ends
before checking remaining descendants when the target is in scope. Fostered
and fragment paths share this behavior. Heading ends require any heading in
scope, generate implied ends and close the nearest heading, with a diagnostic
for a mismatched name or remaining descendant.
In-body `li`, `dd` and `dt` ends require their respective scope and generate
implied ends except for the target before diagnosing remaining descendants.
In-body `body` and `html` ends require body scope and diagnose open-stack
elements outside the standard's allowed set before switching insertion modes.
In-body `base`, `basefont`, `bgsound`, `link` and `meta` starts use in-head
insertion without reconstructing active formatting.
In-body `option` starts generate implied end tags except `optgroup` when select
is in scope, diagnose an option still in scope, and reconstruct formatting.
Without an in-scope select, only a current option is closed before insertion.
In-body `optgroup` starts generate all implied end tags with a select in scope,
diagnose a remaining in-scope option or group, and reconstruct formatting.
Without an in-scope select, they close only a current option.
In-body `hr` starts close an in-button-scope paragraph using implied end tags,
then generate implied ends and diagnose remaining in-scope options or groups
only when a select is in scope. Fragment and fostered paths use the same rule.

Document `noscript` uses the
[parser scripting state](../specs/cache/html.html#parser-scripting-disabled).
Disabled scripting selects the dedicated
[in-head-noscript mode](../specs/cache/html.html#parsing-main-inheadnoscript)
in the head and ordinary
[in-body handling](../specs/cache/html.html#parsing-main-inbody) in the body;
enabled scripting selects RAWTEXT through the
[in-head](../specs/cache/html.html#parsing-main-inhead) and in-body rules. This
does not add full script preparation. `noscript` fragment contexts use the
fragment algorithm's scripting-disabled Data state; the API does not expose
scripting-enabled fragment parsing. See the
[HTML fragment parsing algorithm](../specs/cache/html.html#parsing-html-fragments).
The overall HTML estimate remains unchanged.

HTML tree construction includes token-snapshot active formatting, the
order-independent three-entry Noah's Ark rule, reconstruction and
template/caption/cell markers, plus the no-furthest-block and bounded
furthest-block adoption-agency branches. Nested table starts inside captions use
the bounded in-body table rules and restore caption mode on close, including
template contents and caption fragments. Furthest-block recovery includes
inner-loop clone/removal, bookmark/index shifts, reparenting and open-stack/list
replacement. The outer loop is capped at eight iterations, inner-list removal
follows the after-three-iterations rule, generated nodes count toward parser
limits, and adjusted fragment/template insertion parents are honored.
Non-whitespace table text uses the last open template's contents as the foster
location when it follows all open tables, including when no table is open.
Nested anchor and `nobr` starts use bounded adoption recovery, with original-anchor
removal and `nobr` post-adoption reconstruction respectively. Non-hidden input
starts in table, table-body and row modes use in-body handling with bounded
foster-parent insertion; inputs in cells use ordinary in-body insertion.
Body/head starts and unmatched head ends in table, table-body and row modes use
the corresponding fostered in-body recovery; body attributes merge into the
existing body, and head tags are not inserted.
`br` and `hr` starts and end tags in those table modes also follow in-body
handling with bounded foster-parent insertion. `</br>` is handled as a `br`
start tag; an unmatched `</hr>` is ignored by in-body recovery. Block-element
starts and end tags in those modes also follow in-body handling with bounded
foster-parent insertion. This covers the `image` alias, `img` and `wbr` start
and end tokens, `div`, `p`,
`pre`, `listing`, `h1`-`h6`, `li`, `dd`, `dt`, `button`,
`address`, `article`, `aside`, `blockquote`, `center`, `details`, `dialog`,
`dir`, `dl`,
`fieldset`, `figcaption`, `figure`, `footer`, `header`, `hgroup`, `main`,
`menu`, `nav`, `ol`, `search`, `section`, `summary` and `ul`. Other supported
void-element tokens (`area`, `base`, `basefont`, `bgsound`, `embed`, `keygen`,
`link`, `meta`, `param`, `source` and `track`) use the same bounded route;
resource loading is not implied. `textarea` starts and unmatched end tags use
the same route; starts enter RCDATA with initial-line-feed suppression, and the
matching end tag restores the original table insertion mode. `title` starts
and unmatched end tags use the same route, entering RCDATA without initial-LF
suppression. `iframe`, `noembed` and `noframes` starts and unmatched end tags
also use that route with RAWTEXT tokenization; no browsing context or resource
loading is added. `xmp` starts and unmatched end tags also use the route,
retaining its in-body paragraph/formatting handling before RAWTEXT. `pre` and
`listing` retain initial-line-feed suppression. Template starts and matching
ends in table, table-body and row modes use in-head/template processing and
restore the originating table insertion mode on close. Template contents select
bounded table modes for supported caption/column/section, row and cell starts.
A `select` start within template content uses the bounded in-body/select parser;
templates started while processing a select use bounded in-body/template
processing, do not route their contents through the enclosing select's token
rules, and resume the enclosing select's token handling on close, including
for select-context fragments. The fragment-context `select` start rule still
applies inside template content.
Other unsupported table/template algorithms remain
unsupported. Form starts inside template contents, including template-context
fragments, ignore and preserve the outer form pointer; in-body form ends close
an in-scope form, while in-table starts insert and pop without changing the
pointer. The script-facing form property and other scripting remain deferred;
the bounded native DOM query is documented below.
Outside template contents, a form end clears the form pointer before its scope
check, including when a table or fragment puts the pointed-to form out of scope.
An in-scope form end generates implied end tags and removes the pointed-to form
from the open stack, leaving misnested descendants open with a diagnostic.
Other in-body end-tag closures may pop the pointed-to form from the open stack
while leaving the form pointer set; later form starts remain ignored until a
form end clears it. Adoption's form-removal guard paths are unreachable in the
current HTML-only stack because `form` is special and becomes the furthest
block rather than a removed intermediate node. The code guards remain
defensive; no separate parser behavior is required for them.
Formatting-element start/end tags, including `a`, and `span`
start/end tags use bounded in-body foster parenting in table, column-group,
table-body and row modes, including existing bounded nested-anchor and
nested-`nobr` recovery. `option`, `optgroup` and `label` starts and ends use the
same path; column-group fallback closes the open `colgroup` before table-mode
reprocessing, and unmatched `label` ends receive in-body recovery. Bounded
adoption selects the first special element below the formatting element and
uses the foster insertion location for reparenting when needed.
`abbr`, `cite`, `data`, `dfn`, `kbd`, `mark`, `q`, `samp`, `sub`, `sup`,
`time` and `var` start and end tags also use bounded fostered in-body handling
in these modes; other non-special names, including unknown and custom element
names, use the same path. Unmatched ends retain in-body recovery; no
custom-element reactions are implemented.
`applet`, `marquee` and `object` start/end tags use bounded in-body
active-formatting-marker handling, including fostered processing in table,
table-body and row modes. This creates static DOM elements only; plugin,
external-resource behavior remain unsupported. Fragment parsing with these
contexts uses the same bounded in-body handling.
Other end tags not covered by table-specific rules use the generic fostered
in-body fallback in table, table-body and row modes. The default table-mode
branch still fails closed for unhandled special starts; a source audit found
no reachable supported HTML-only token for that fallback.
`select` starts and unmatched end tags in those modes also use bounded fostered
in-body handling; an open select uses the existing bounded select-token rules.
`ruby`, `rb`, `rtc`, `rp` and `rt` start/end tags use the same path, retaining
the existing bounded ruby annotation recovery.
`plaintext`
starts and unmatched end tags use in-body foster parenting in those modes; a
start switches to PLAINTEXT and consumes the remainder of the input as literal
text. Character tokens are buffered as table text only when the current node is
`table`, `tbody`, `template`, `tfoot`, `thead` or `tr`; otherwise they use
in-body handling, preserving text inside a fostered element. Non-whitespace
table-character runs (including
adjacent whitespace) are foster-parented before the nearest table when the
current node is table-related; whitespace-only runs stay in the table.
Non-whitespace runs reconstruct active formatting at the foster location when
needed. If a parser-script callback detaches the last open table, fostered
table text appends to the preceding open-stack element. When the table is
moved directly under a `Document`, fostered text is discarded under the
[insert a character algorithm](https://html.spec.whatwg.org/multipage/parsing.html#insert-a-character);
other parented tables retain insertion before the table. `frame` and
`frameset` starts in table modes also use the generic
fostered in-body fallback without adding frame browsing contexts, loading or
rendering. This increment does not change the coarse HTML percentage below.
Unimplemented table start tokens requiring foster parenting remain unsupported.
The unchanged ~20% HTML estimate also includes bounded document-mode frameset
tree construction (including frameset-ok gating and nested frame nodes); this
does not implement frame browsing contexts, resource loading or rendering.
The native DOM also provides a computed form-owner query for built-in listed
form-associated elements; parser-inserted association state, custom elements
and script-facing form APIs remain unsupported. The coarse HTML estimate remains
unchanged.
Ordinary in-body parsing and body-context fragments also report a parse error
and ignore `caption`, `col`, `colgroup`, `tbody`, `thead`, `tfoot`, `tr`, `td`
and `th` start tags instead of rejecting the document. This does not broaden
table-mode recovery or the selected tree-fixture families; the coarse HTML
estimate remains unchanged.

Opted-in parser-inserted inline classics ignore `async` and `defer` and run at
their parser position, per HTML
[script preparation](https://html.spec.whatwg.org/multipage/scripting.html#prepare-the-script-element)
(local ID `html`). External classic `async`/`defer` scheduling remains unsupported;
the coarse HTML estimate remains unchanged.

The opted-in loaded-page script facade also reflects
[`HTMLElement.hidden`](https://html.spec.whatwg.org/multipage/interaction.html#dom-hidden)
using the cached HTML getter/setter rules (local ID `html`). The bounded HDF-014
subset supports `content-visibility:hidden` only on block layout, and reveals
connected hidden ancestors only for same-document fragment navigation. The
standards estimates remain rough and do not imply broader CSS Containment or
HTML conformance.
An offline local/process browser regression composes the supported table
parser, script-driven DOM queries/`innerHTML`, and form-control snapshots; it
does not expand the HTML or DOM conformance estimates.

| Standard or source ID                                                                                       | Approx. % | Current scope                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| ----------------------------------------------------------------------------------------------------------- | --------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| WHATWG URL (`url`)                                                                                          | ~80%      | URL parsing, resolution, serialization, origin values, `canParse()`, `parse()`, and `toJSON()` through the immutable Core facade and vendored parser; immutable component setters and a Core `MutableBrowserUrl` with mutable URL components, stable `SearchParams` identity and bidirectional query linkage; optional legacy query encoding for eligible special schemes; injected blob-entry origins with path-URL fallback; conservative display serialization that omits credentials, converts IDN hosts, and elides bidi-sensitive path/query/fragment data; bounded JavaScript `URL` and `URLSearchParams` constructors, static methods, component attributes, live `searchParams`, string/sequence/record initialization, mutation and read methods, size, Web IDL iterator objects, `forEach()` and serialization in the scripting host. URL-specific Web IDL descriptors, function lengths, optional arguments, string/USVString conversion, receiver checks, and supported union/sequence/record conversion are implemented. Opted-in page-script hosts expose the `webkitURL` legacy alias on a minimal `window === globalThis`; this is not the full Window interface. The limited `document.URL`/`documentURI` and `Node.baseURI` bindings are described under DOM; blob registries, broader URL/document integration and complete URL-standard conformance are not claimed. See [Core](core.md#url), [Browser shell](browser-shell.md), and [Scripting](scripting.md#url-interfaces).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| Unicode IDNA Compatibility Processing (`unicode-idna`) and Unicode Bidirectional Algorithm (`unicode-bidi`) | ~30%      | URL domain processing uses the approved stable Unicode 17 IDNA baseline, bounded bidi validation, domain-to-Unicode display conversion and bidi-sensitive display elision. This is not a general Unicode, IDNA or bidi implementation. See [Core](core.md#url).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| WHATWG Encoding (`encoding`)                                                                                | ~55%      | Encoding labels and whole-buffer decoding, BOM handling, bounded HTML charset prescan/sniffing, UTF-8 `TextEncoder.encode()`/`encodeInto()`, and a .NET `WebTextDecoder` subset (label, fatal and BOM options, plus incremental UTF-8, UTF-16LE/BE, EUC-JP, GBK/gb18030, ISO-2022-JP, stateless single-byte and pair-based Big5/Shift_JIS/EUC-KR decoding) are implemented. `TextDecoderStream` and JavaScript/Web IDL bindings are deferred. See [Core](core.md#encoding).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| WHATWG Fetch (`fetch`)                                                                                      | ~15%      | A privileged GET-only loader implements selected URL, redirect, body-limit and bad-port behavior, with separate opt-in same-origin and credentialless CORS subsets. It is not script-visible Fetch or browser-wide request policy. See [Networking](networking.md).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| RFC 6265 HTTP State Management (`http-cookies`)                                                             | ~20%      | Basic bounded session cookies are opt-in and loader-owned; this is not full browser cookie policy or persistent storage. See [Networking](networking.md#basic-cookies-not-full-browser-cookie-policy).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| RFC 6797 HSTS (`rfc6797`)                                                                                   | ~25%      | Explicitly injected, bounded, memory-only session learning and upgrades for authenticated HTTPS DNS hosts. Preload, persistence, and broader HSTS policy are absent. See [Networking](networking.md#session-hsts).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
| Upgrade Insecure Requests (`upgrade-insecure-requests`)                                                     | ~5%       | The browser adds the bounded main-document `Upgrade-Insecure-Requests: 1` signal; broader policy and URL-upgrade behavior are not implemented. See [Networking](networking.md#main-document-navigation-request-signal).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| WHATWG HTML (`html`)                                                                                        | ~20%      | First-party tokenization and a bounded static document-tree subset, including ordinary in-body `option`/`optgroup` insertion, select-context handling and recovery, bounded ruby construction, textarea RCDATA, token-snapshot active formatting, nested anchor/`nobr` start recovery and a bounded furthest-block adoption-agency recovery (inner-loop clones/removals, bookmark shifts, reparenting, including foster insertion, and stack/list replacement), document templates with nested fragment-backed content in the ordinary supported in-body subset (template-content scripts remain inert; template start/end in table, table-body and row modes use in-head processing; template content uses the bounded table subset for table, caption/column/section, row and cell starts; select starts use bounded in-body/select parsing, while other unsupported table algorithms within template content and foreign content remain unsupported), bounded foster parenting for `a` start/end handling, `option`/`optgroup` starts and ends, and scripting-state-aware `noscript` handling in table-related modes, formatting reconstruction for fostered table text, and a bounded context-sensitive static fragment parser for supported in-body, table, select, template, RCDATA, RAWTEXT, ScriptData and PLAINTEXT contexts; unsupported contexts and algorithms fail explicitly. Parser-blocking opt-in inline/external classic scripts and post-parse import-free inline modules with deadline-bounded top-level `await` (`defer` is ignored for modules); opted-in loaded-page script hosts expose the `href` stringifier and URL components on `<a>`/`<area>` against the bounded current document base URL. Document-bound hosts reflect `<a>`/`<area>` `target` as DOMString. `HTMLBaseElement.href` resolves against the document fallback base URL (the inherited snapshot for page-created `about:blank`), returns invalid raw input, and reflects USVString writes; `HTMLBaseElement.target` reflects DOMString even without a page URL. Page-created `about:blank` inherits the initiator's effective document base URL, while UI-created blanks do not; the renderer reports its effective base after parser-script changes. The full frozen-base lifecycle and metadata refresh after later mutations remain unsupported. Invalid, `data:`, and `javascript:` base candidates fall back consistently in the script and stylesheet paths. HTML charset sniffing is separately bounded. Layout honors `<wbr>` and `&shy;` as bounded optional line breaks. CSS supports bounded legacy body colors and `<hr>` presentational hints. Full tree construction, fragment conformance, module imports/resources, other scheduling, broad element behavior and complete script preparation are not implemented. See [HTML and DOM](html-dom.md), [CSS](css.md), [Scripting](scripting.md) and [Text and layout](text-layout.md). |
| WHATWG DOM (`dom`)                                                                                          | ~20%      | Renderer-local nodes, checked mutations, attributes and selected bounded script operations; native templates retain separate inert content fragments, nested adoption and cloning. Loaded-page hosts expose readonly Document URL/documentURI and live bounded baseURI, hyperlink URL components and base href, with inherited about:blank fallback policy. Bounded script TreeWalker and NodeIterator use native live cursors and shared callable/object NodeFilters, masks, Web IDL unsigned-short conversion, mutation/reentrancy and exact callback exceptions. NodeIterator includes root/reference/pointer/mask/filter, next/previous and no-op detach, with live pre-removal repair and prospective result/reference validation. A bounded native/script Range subset provides live endpoints, selection, comparison, cloning, point/intersection inspection and mutation repair over represented node types. Document hosts with microtasks expose a bounded [MutationObserver](scripting.md#bounded-mutationobserver) facade with native records and Promise-FIFO notification. Retention, shared traversal/registration/mutation preflight, callback/text/identity, cancellation/deadline and caught-failure latching limits apply. Full DOMException objects, remaining Range operations, full MutationObserver conformance, shadow DOM and generated Web IDL remain deferred. The rough percentage is unchanged. See [HTML and DOM](html-dom.md), [TreeWalker](scripting.md#bounded-live-treewalker), [NodeIterator](scripting.md#bounded-live-nodeiterator) and [Range](scripting.md#bounded-live-range).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| Pointer Events Level 4 (`pointerevents4`)                                                                   | ~5%       | A bounded set of trusted link `click`/`auxclick` event naming and dispatch hooks; pointer metadata and the PointerEvent interface are unsupported. See [Browser shell](browser-shell.md) and [Scripting](scripting.md).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| ECMAScript (`ecmascript`)                                                                                   | ~90%      | ClearScript/V8 runs bounded opt-in classic scripts and import-free inline modules with deadline-bounded top-level `await`. Module import resolution and `SharedArrayBuffer`/`Atomics` are disabled. This estimate covers ECMAScript language features; browser-specific globals, timers, workers and a persistent HTML event loop are host/platform APIs and are not counted. See [Scripting](scripting.md).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| Web IDL (`webidl`)                                                                                          | ~15%      | Selected manually implemented DOM and URL facade semantics, including interface brands, URL operation/property descriptor shape, function lengths, optional arguments, URLSearchParams iterator objects, required-argument checks, DOMString/USVString conversion and the sequence/record/union conversions needed by URL APIs. This is not a general binding layer: generated bindings, broad type conversion, general overload resolution and complete prototype/constructor behavior remain deferred. See [Scripting](scripting.md).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| UAX #14 Line Breaking (`unicode-linebreak`)                                                                 | ~5%       | Static text layout supports manual U+00AD breaks, a narrow ASCII/U+2010 hyphen subset and infix-separator no-breaks, not general Unicode line breaking. See [Text and layout](text-layout.md).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |

For the WHATWG DOM inventory row, both native and bounded script-facing
NodeIterator are implemented for the documented node subset, not a full DOM
or generated Web IDL conformance claim; the overall DOM estimate is unchanged.

**HTML/DOM estimate recheck (2026-12-06):** The ~20% figures remain
subjective, not measured coverage. Since the previous inventory review, the
implemented surface has grown: HTML gained bounded parser recovery and
context-sensitive markup operations; DOM gained bounded TreeWalker,
NodeIterator, Range and StaticRange bindings, plus native direct-target
mutation-observer queues and a bounded script MutationObserver facade. Large areas remain absent:
for HTML, full tree construction and foreign-content integration beyond bounded
inline SVG/MathML, frames, broad element
behavior, media and general script scheduling; for DOM, shadow trees,
namespace-aware APIs, full mutation-observer conformance, full DOMException and Web IDL
behavior. See the [deferred register](../plans/html-dom-deferred.md) and
[HTML/DOM completion plan](../plans/html-dom-full-completion-plan.md).
These observations support a substantial but incomplete subset, not a
defensible recalculation in 5-point increments. The two unchanged numbers
should not be interpreted as measured equality or as evidence that no progress
occurred. A comparable numerical reassessment requires an agreed, explicitly
weighted feature inventory and evidence for each item.

### CSS standards

VisualWeb has a first-party static CSS implementation with a finite property,
selector, layout and paint subset. Unsupported syntax/features produce
diagnostics or explicit failures rather than a claim of general browser CSS
support. See the [CSS](css.md), [Text and layout](text-layout.md), and
[Painting](painting.md) guides for exact details.

| Standards / source IDs                                                                                                           | Approx. % | Current scope                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| -------------------------------------------------------------------------------------------------------------------------------- | --------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| CSS Syntax Level 3 (`css-syntax`)                                                                                                | ~35%      | Tokenization (including opt-in unicode-range descriptor tokens), stylesheet/declaration parsing and bounded recovery; not CSSOM or complete at-rule semantics.                                                                                                                                                                                                                                                                                            |
| Selectors Level 4 (`selectors`)                                                                                                  | ~25%      | Static selectors and selected functional/pseudo-class selectors; dynamic states, pseudo-elements, `:has`, namespaces and other listed unsupported features remain unsupported.                                                                                                                                                                                                                                                                            |
| CSS Cascade and Inheritance Level 5 (`css-cascade`)                                                                              | ~20%      | Static source-ordered cascade, inheritance and a finite computed-value set; not the complete cascade or CSSOM.                                                                                                                                                                                                                                                                                                                                            |
| CSS Values and Units Level 4 (`css-values`)                                                                                      | ~15%      | A finite set of supported value forms and units; unsupported values are diagnosed.                                                                                                                                                                                                                                                                                                                                                                        |
| CSS Values and Units Level 5 (`css-values-5`)                                                                                    | ~5%       | Bounded two-color mix-percentage normalization for the supported `color-mix()` subset; other weighted mix notations and value features remain unsupported.                                                                                                                                                                                                                                                                                                |
| CSS Containment Level 2 (`css-contain-2`)                                                                                        | ~2%       | `content-visibility` supports `visible`, `hidden` and `auto`; layout implements only `hidden` on `display:block`, retaining the element's own padding/border box, skipping descendants and using zero automatic content height. `auto` and other layout combinations fail explicitly; this is not general CSS Containment. See [CSS](css.md) and [Text and layout](text-layout.md).                                                                       |
| CSS Conditional Rules Level 3 and Media Queries Level 5 (`css-conditional-3`, `css-mediaqueries-5`)                              | ~5%       | Comma-separated `all`, `screen` and `print` media-type lists for bounded `@media` and browser `@import` handling; conditions and other media types are unsupported.                                                                                                                                                                                                                                                                                       |
| CSS Color Level 5 (`css-color-5`)                                                                                                | ~5%       | Exactly two supported colors mixed in default/explicit Oklab, Lab, XYZ D50 (`xyz-d50`), XYZ D65 (`xyz-d65`/`xyz`), sRGB or linear-light sRGB with bounded percentage normalization and premultiplied alpha; other interpolation spaces, out-of-gamut Lab/Oklab/XYZ results, relative colors, device CMYK, `light-dark()` and `contrast-color()` remain unsupported.                                                                                       |
| CSS Color Level 4 (`css-color`)                                                                                                  | ~60%      | The finite named, hex, RGB, HSL, HWB, bounded CIE Lab/LCH and Oklab/Oklch, in-gamut `color(srgb ...)` and `color(srgb-linear ...)`, plus `color(display-p3 ...)` and `color(display-p3-linear ...)` values converted to 8-bit sRGB with Ray Trace mapping for out-of-gamut results; `color(a98-rgb ...)`, `color(prophoto-rgb ...)`, `color(rec2020 ...)`, `color(xyz-d50 ...)`, `color(xyz-d65 ...)` and its `xyz` alias still require in-gamut results. |
| CSS Sizing Level 3 and CSS 2.2 sizing (`css-sizing`, `css2-sizing`)                                                              | ~15%      | Supported dimensions and initial block/inline geometry constraints only.                                                                                                                                                                                                                                                                                                                                                                                  |
| CSS Backgrounds and Borders Level 3 (`css-backgrounds`)                                                                          | ~15%      | Selected solid backgrounds and physical solid/inset/outset/dotted/dashed/double/groove/ridge borders, plus bounded canvas/body background propagation; images, gradients, radii and broader effects are unsupported.                                                                                                                                                                                                                                      |
| CSS 2.2 visual formatting, CSS Box, Display, Inline and Text (`css2-visual`, `css-box`, `css-display`, `css-inline`, `css-text`) | ~10%      | Finite horizontal LTR block/inline layout, first-line indentation, final-line alignment, ASCII text-transform, bounded word-spacing, pre-wrap and break-spaces (including preserved-space wrapping around supported atomic form controls), `<wbr>`, manual U+00AD and bounded U+2010 hyphen opportunities, whitespace and selected line breaking; advanced layout, bidi, writing modes and full overflow behavior are absent.                             |
| CSS Fonts Level 4 (`css-fonts`)                                                                                                  | ~5%       | Explicitly registered faces and a bounded family/size/weight/style selection model; no fallback, synthetic styles, font download or general font-feature support.                                                                                                                                                                                                                                                                                         |
| CSS Text Decoration Level 3 (`css-text-decoration`)                                                                              | ~15%      | Bounded distinct combinations of underline/overline/line-through with solid/double style, computed color and shorthand components; registered-font metrics and originating-element propagation; blink, other styles/behavior unsupported.                                                                                                                                                                                                                 |
| CSS Text Decoration Level 4 (`css-text-decoration-4`)                                                                            | ~5%       | Bounded non-inherited thickness values (auto/from-font, named widths, nonnegative supported lengths/percentages) for the existing three line types; other Level 4 behavior is unsupported.                                                                                                                                                                                                                                                                |
| CSS 2.2 lists and CSS Counter Styles Level 3 (`css2-lists`, `css-counter-styles`)                                                | ~10%      | Bounded disc/circle/square, decimal, ASCII alphabetic and Roman list markers and related properties.                                                                                                                                                                                                                                                                                                                                                      |
| CSS 2.2 Tables (`css2-tables`)                                                                                                   | ~10%      | Static table construction/layout for documented captions, columns, groups, rows, cells and bounded legacy table-border rendering; this is not general table layout.                                                                                                                                                                                                                                                                                       |
| CSS 2.2 painting order (`css2-paint`)                                                                                            | ~10%      | Normal-flow backgrounds, selected borders, markers and shaped text in a CPU raster pipeline; stacking contexts, transforms and broad painting behavior are unsupported.                                                                                                                                                                                                                                                                                   |
| CSS Overflow Level 3 (`css-overflow`)                                                                                            | ~5%       | Only the finite properties/values documented by the CSS guide; general overflow clipping and scrolling are not implemented.                                                                                                                                                                                                                                                                                                                               |
| CSS Overscroll Behavior Level 1 (`css-overscroll`)                                                                               | ~0%       | Scroll chaining and author control over boundary actions are not implemented.                                                                                                                                                                                                                                                                                                                                                                             |

### Referenced but not implemented

| Standard or source ID                    | Current relationship                                                                                                                        |
| ---------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| WHATWG MIME Sniffing (`mime-sniffing`)   | MIME type parsing/serialization exists, but context-dependent byte sniffing and MIME classification are deferred. See [Core](core.md#mime). |
| Content Security Policy Level 3 (`csp3`) | A redirect-count signal can support caller-owned policy checks; the loader does not parse or enforce CSP. See [Networking](networking.md).  |

The Public Suffix List (`public-suffix-list`) is pinned data used by the bounded
networking matcher and HSTS policy, not a web-platform standard whose full
behavior VisualWeb claims to implement. Likewise, passing WPT, html5lib, or
other focused tests is evidence for only the tested cases and documented
subset.

### Keeping this inventory current

When a change adds, removes, or materially changes standards-defined behavior:

1. Update the relevant status and scope row here in the same change.
2. Keep the owning subsystem guide and standards registry consistent; add a
   registry entry when a newly referenced source is introduced.
3. Use a coarse approximate coverage estimate unless the complete applicable
   standard has been verified; describe important omissions explicitly. Do not
   infer support from a citation, project name, API shape, or test count.

For source refresh and cache workflow, see the instructions at the start of
this document; for interface citation rules, see the
[Interface citation convention](#interface-citation-convention).
