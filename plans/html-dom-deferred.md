# HTML/DOM Deferred Features

This is the revisit-ready backlog for HTML/DOM work postponed by the
[prioritized support roadmap](whatwg-html-dom-completion-roadmap.md). These are
not permanent exclusions. Reclassify an item when a common-site requirement
needs it, a dependency becomes available, or implementation cost falls.

The initial list was checked against the current subsystem guides, standards
inventory, `plans/Missing.md`, implementation markers, and focused tests. It is
not an exhaustive audit; Phase 1 may still refine each item's exact algorithm
scope. HTML/DOM estimates remain rough heuristics, not conformance scores.

| ID      | Deferred area                                                    | Spec reference                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            | Current boundary                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               | Why postponed                                                                                                                                                                                                                                                                                                                         | Revisit when                                                                                                                                                                                                        |
| ------- | ---------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| HDF-001 | Shadow DOM, slotting, and custom-element reactions               | WHATWG DOM `dom`, Shadow trees; WHATWG HTML `html`, Custom elements.                                                                                                                                                                                                                                                                                                                                                                                                                                                      | Native shadow trees, slot assignment, custom-element registries/reactions, and script bindings are not implemented.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            | Requires coordinated tree, lifecycle, event, styling, and script-host semantics beyond ordinary light-DOM pages.                                                                                                                                                                                                                      | A supported site needs Web Components, or the tree/lifecycle foundations make a bounded implementation practical.                                                                                                   |
| HDF-002 | Advanced DOM mutation and inspection APIs                        | WHATWG DOM `dom`: [Traversal](../specs/cache/dom.html#traversal), [NodeFilter](../specs/cache/dom.html#interface-nodefilter), [TreeWalker](../specs/cache/dom.html#interface-treewalker), [NodeIterator](../specs/cache/dom.html#interface-nodeiterator), [Range](../specs/cache/dom.html#interface-range), and [Mutation observers](../specs/cache/dom.html#mutation-observers).                                                                                                                                         | Bounded script traversal/Range operations and MutationObserver facades share task work, callback/text/identity, cancellation and failure budgets. Script bridge and trusted native parser intervals use native records and Promise-FIFO notifications; retained event-listener cycles drain before repaint. Limits remain 64 observers, 256 records/observer, 65,536 aggregate retention units, 4,096 DOM calls/task, 1,024 node identities and shared microtask quotas. Direct library writes remain unscoped. Browser-owned form state produces no fabricated records; HDF-013 adds trusted input/change for supported shell edits. Complete native form-state integration beyond this subset, full observer conformance, DOMException objects, generated Web IDL and remaining Range APIs remain deferred.                                                                                                                                                                                                                  | Remaining APIs need separately bounded semantics, ownership/limit rules, and focused conformance evidence.                                                                                                                                                                                                                            | Implement remaining interfaces in separately approved increments.                                                                                                                                                   |
| HDF-003 | Full Web IDL and broad interface surface                         | Web IDL `webidl`; WHATWG HTML `html`; WHATWG DOM `dom`.                                                                                                                                                                                                                                                                                                                                                                                                                                                                   | Only selected script facades and conversion rules exist; generated bindings and the complete HTML/DOM interface set are absent.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                | Broad binding generation is a substantial cross-cutting project and would expose features outside the prioritized target.                                                                                                                                                                                                             | The common API inventory stabilizes and shared binding infrastructure can reduce the cost of multiple needed interfaces.                                                                                            |
| HDF-004 | Frame browsing contexts and plugins                              | WHATWG HTML `html`, iframe/embedded-content and navigation algorithms.                                                                                                                                                                                                                                                                                                                                                                                                                                                    | Static frame/frameset nodes may parse, but frame loading, nested browsing contexts, plugin behavior, and associated lifecycle are not implemented.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             | Requires navigation, resource, process, and isolation policy beyond building the parent document tree.                                                                                                                                                                                                                                | A concrete supported-site requirement and reviewed frame/process security model are available.                                                                                                                      |
| HDF-005 | Namespace-aware foreign content and SVG/MathML behavior          | WHATWG HTML `html`, foreign-content parsing; add SVG/MathML source IDs only if their standards are directly used.                                                                                                                                                                                                                                                                                                                                                                                                         | SVG/MathML starts and fragment contexts fail explicitly. Basic foreign-content insertion is deferred because the native DOM hardcodes the HTML namespace and the parser lacks namespace-aware token/attribute adjustment. Styling, layout, and rendering are also unsupported.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 | Correct support crosses parser insertion/breakout rules, namespace-preserving DOM nodes and attributes, CSS matching, and possibly rendering; a partial tag-only parser would create misleading trees.                                                                                                                                | A separately bounded namespace-aware DOM/parser design and exact fixture scope are approved; SVG rendering stays separately assessed.                                                                               |
| HDF-006 | Canvas and advanced graphics                                     | WHATWG HTML `html`, Canvas; related graphics APIs require separate inventory if promoted.                                                                                                                                                                                                                                                                                                                                                                                                                                 | Canvas APIs, rasterization semantics, WebGL/WebGPU, and their script bindings are not part of the current HTML/DOM subset.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     | Requires a new graphics/API surface and platform/resource considerations.                                                                                                                                                                                                                                                             | A common supported application requires it and a bounded graphics milestone is approved.                                                                                                                            |
| HDF-007 | Audio, video, and broad media behavior                           | WHATWG HTML `html`, Media elements.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       | Media playback, codecs, controls, streaming, and related resource lifecycle are not implemented.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               | Requires media backends, resource scheduling, platform integration, and additional security/resource limits.                                                                                                                                                                                                                          | A media requirement and supported backend policy are established.                                                                                                                                                   |
| HDF-008 | Full resource loading, Fetch/CSP, and cross-origin policy        | WHATWG Fetch `fetch`; CSP `csp3`; HTML resource-fetching algorithms `html`.                                                                                                                                                                                                                                                                                                                                                                                                                                               | Existing loading is a bounded privileged subset; full Fetch, CSP, caching, and broad subresource scheduling are not implemented.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               | Security-sensitive cross-cutting behavior must not be approximated or bypass current broker/confinement rules.                                                                                                                                                                                                                        | A separate reviewed networking/security plan supplies the required policy and tests.                                                                                                                                |
| HDF-009 | Workers, service workers, and storage                            | WHATWG HTML `html`, Workers; service-worker/storage spec IDs must be added to the manifest if promoted.                                                                                                                                                                                                                                                                                                                                                                                                                   | Worker execution, service-worker lifecycle, and browser storage APIs are not implemented.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      | Requires separate execution contexts, persistence/lifecycle, process/resource policies, and additional standards.                                                                                                                                                                                                                     | A specific common-site need is approved with isolation and storage requirements.                                                                                                                                    |
| HDF-010 | External script scheduling and module graphs                     | WHATWG HTML `html`, [async](https://html.spec.whatwg.org/multipage/scripting.html#attr-script-async), [defer](https://html.spec.whatwg.org/multipage/scripting.html#attr-script-defer), and [the end](https://html.spec.whatwg.org/multipage/parsing.html#the-end); Fetch `fetch`.                                                                                                                                                                                                                                        | Inline classic `async`/`defer` attributes are ignored and execute at parser position; import-free inline modules are bounded. External classic `async`/`defer`, external module graphs, imports/import maps, dynamic import, and module loading remain unsupported.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            | Standard deferred/async fetching must not block parsing; deferred classics and modules must be integrated in document order before DOMContentLoaded, while async scripts depend on completion order. Current source IPC is a parser-pause, one-request-at-a-time path; serializing downloads after parsing would change fetch timing. | A reviewed broker/scheduler preserves parallel fetch behavior, script/module ordering, existing URL/CSP/deadline/budget policy, failure publication semantics, and local/process tests.                             |
| HDF-011 | Remaining specialized HTML tree construction                     | WHATWG HTML `html`, Parsing and the relevant element algorithm.                                                                                                                                                                                                                                                                                                                                                                                                                                                           | SVG/MathML support is deferred under HDF-005; frameset fragment contexts remain unsupported. Table-mode defaults and foster insertion retain fail-closed invariant guards, but source audits have found no reachable supported HTML-only input for these fallbacks. The unreachable adoption form-removal guard plan was dropped; the code guards remain defensive. The `frame` fragment context uses bounded Data/InBody parsing; no frame loading/rendering is added.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        | Lower expected use than ordinary document, form, and interaction behavior; individual low-cost parser fixes may be promoted earlier.                                                                                                                                                                                                  | A regression or representative page shows a compatibility failure, or the fix is a safe low-cost addition.                                                                                                          |
| HDF-012 | Platform accessibility tree and assistive-technology integration | Related platform accessibility work, outside the WHATWG HTML/DOM target; add the applicable spec IDs if promoted.                                                                                                                                                                                                                                                                                                                                                                                                         | The engine does not provide a complete platform accessibility tree or mappings.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                | Cross-platform accessibility semantics and native integration are a separate project, not implied by DOM nodes or ARIA attributes.                                                                                                                                                                                                    | A separately scoped accessibility effort defines platform APIs, semantics, and target validation.                                                                                                                   |
| HDF-013 | Scripted form activation events and live control state           | WHATWG HTML `html`, [button activation](https://html.spec.whatwg.org/multipage/form-elements.html#the-button-element), [form submission](https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#form-submission-algorithm), [form reset](https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#resetting-a-form); WHATWG DOM `dom`, [event dispatch](https://dom.spec.whatwg.org/#concept-event-dispatch) and [preventDefault](https://dom.spec.whatwg.org/#dom-event-preventdefault). | Increments 1–3: bounded `value`/`checked`/select state hydration and validated deltas for trusted type=button clicks, reset activation, and shell-edit `input`/`change` events. Increment 4: opted-in submit-button activation dispatches trusted `click`, then browser-side bounded GET validation, then a trusted bubbling/cancelable plain `submit` Event; canceling either event suppresses the remaining/default action while successful handler mutations are retained. The existing bounded GET default runs only after an allowed submit event. Text edits emit `input` after actual value changes and `change` on blur; changed checkable/select state emits both in order on commit. Reset dispatches trusted click then reset before existing browser defaults. No attributes/MutationRecords are synthesized. Deferred: full per-type setter/default/dirty semantics, email and other input sanitizers, `beforeinput`, `requestSubmit`, script submission, POST, `FormData`, and `SubmitEvent`/submitter exposure. | Browser values remain shell-owned. Repaint can mutate control identity/ownership, so deltas require strict compatibility checks. Failures must preserve the prior published frame and browser edits; IPC carries only data, with existing control identity/count/string/option/JSON bounds.                                           | Later increments must define full setter/default semantics and transactional event/default ordering without weakening bounded IPC, cancellation/failure latching, local/process parity, or browser-value ownership. |
| HDF-014 | Hidden-until-found reveal lifecycle                              | WHATWG HTML `html`, [hidden attribute states](https://html.spec.whatwg.org/multipage/interaction.html#the-hidden-attribute), [ancestor revealing algorithm](https://html.spec.whatwg.org/multipage/interaction.html#ancestor-revealing-algorithm), and [hidden rendering rule](https://html.spec.whatwg.org/multipage/rendering.html#hiddenCSS); CSS Containment Level 2 `css-contain-2`.                                                                                                                                 | Implemented bounded subset: `content-visibility:hidden` on `display:block` retains the element's own padding/border box, skips descendants and uses zero automatic content height. Same-document fragment navigation reveals a retained connected target's still-hidden ancestors target-outward; opted-in pages dispatch trusted plain `beforematch`, while scriptless pages remove attributes without V8. The event path/state are rechecked, and reveal consumes the per-document trusted page-event budget. Find-in-page, scroll-to-text, `content-visibility:auto`, and other layout combinations remain unsupported or fail explicitly.                                                                                                                                                                                                                                                                                                                                                                                  | The supported trigger and finite layout subset are intentionally narrow; expanding reveal to search or general content visibility requires separate navigation, event, scrolling, and layout semantics and evidence.                                                                                                                  | Promote only when a separately scoped trigger or layout subset has standards-backed ordering, bounds, cancellation, retained-page semantics and local/process tests.                                                |
| HDF-015 | Parent-context dynamic markup insertion                          | WHATWG HTML `html`, [`outerHTML`](https://html.spec.whatwg.org/multipage/parsing.html#the-outerhtml-property) and [`insertAdjacentHTML()`](<https://html.spec.whatwg.org/multipage/parsing.html#the-insertadjacenthtml()-method>); WHATWG DOM `dom`, node replace/insert algorithms.                                                                                                                                                                                                                                      | Bounded script-facing `innerHTML`, `outerHTML` and `insertAdjacentHTML()` use the supported HTML-only parser and checked mutations. Unsupported contexts, DOMException brands, Trusted Types, sanitization and custom-element reactions remain outside the subset.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             | Broadening requires unsupported parser contexts and the shared binding/security features tracked elsewhere; the current bridge reports errors without DOMException objects.                                                                                                                                                           | Extend parser contexts and shared Web IDL/DOMException and Trusted Types support in their respective workstreams.                                                                                                   |

The current script bridge surfaces invalid `outerHTML`/`insertAdjacentHTML`
parents and invalid insertion positions without the required DOMException brands.

HDF-015 also depends on the DOM Standard's [pre-insert](https://dom.spec.whatwg.org/#concept-node-pre-insert)
and [replace](https://dom.spec.whatwg.org/#concept-node-replace) algorithms.

## Owners and prerequisites

| ID      | Likely owner                                                      | Main prerequisite                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| ------- | ----------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| HDF-001 | Engine.Dom, Engine.Scripting, Engine.Css                          | Shadow-tree identity/lifecycle, slot assignment, event/style integration, and bounded bindings.                                                                                                                                                                                                                                                                                                                                                                                                        |
| HDF-002 | Engine.Dom, Engine.Scripting                                      | Native and bounded script Range subsets and transactional native observers are implemented. Document/microtask hosts expose bounded script observers with primitive records and Promise-FIFO delivery for bridge mutations and trusted native/parser tasks. Native form-state/input semantics, full observer conformance and remaining Range operations remain deferred.                                                                                                                               |
| HDF-003 | Engine.Scripting                                                  | A stable common-interface inventory and reusable Web IDL conversion/prototype infrastructure.                                                                                                                                                                                                                                                                                                                                                                                                          |
| HDF-004 | VisualWeb.Browser, PageRendering, Engine.Net, IPC                 | Reviewed frame navigation/resource policy, renderer ownership, and process/isolation design.                                                                                                                                                                                                                                                                                                                                                                                                           |
| HDF-005 | Engine.Html, Engine.Dom, Engine.Css, Engine.Layout, Engine.Paint  | Namespace-preserving native elements/attributes, foreign-content insertion and breakout algorithms, exact HTML tree fixtures, then separately scoped SVG/MathML styling and rendering.                                                                                                                                                                                                                                                                                                                 |
| HDF-006 | Engine.Paint, Platform backends, Engine.Scripting                 | Bounded graphics API, native ownership, raster/resource budgets, and platform validation.                                                                                                                                                                                                                                                                                                                                                                                                              |
| HDF-007 | Engine.Net, Platform backends, PageRendering                      | Supported codecs/backends, resource policy, media lifecycle, and native resource limits.                                                                                                                                                                                                                                                                                                                                                                                                               |
| HDF-008 | Engine.Net, VisualWeb.Browser, PageRendering                      | A separate reviewed Fetch/CSP/CORS policy and broker integration; no confinement or request-policy weakening.                                                                                                                                                                                                                                                                                                                                                                                          |
| HDF-009 | Engine.Scripting, VisualWeb.Browser, Platform backends            | Execution-context isolation, persistence policy, process/resource limits, and added standard sources.                                                                                                                                                                                                                                                                                                                                                                                                  |
| HDF-010 | PageRendering, Engine.Scripting, Engine.Net, Browser/IPC          | Concurrent broker requests, deferred classic/module ordering, async completion ordering, URL/CSP policy, shared budgets/deadlines, and transactional error behavior.                                                                                                                                                                                                                                                                                                                                   |
| HDF-011 | Engine.Html, Engine.Dom                                           | Focused fixture evidence and separate effort estimates for remaining table/recovery algorithms; promote only bounded, low-cost cases.                                                                                                                                                                                                                                                                                                                                                                  |
| HDF-012 | Platform backends and a separate accessibility workstream         | Cross-platform semantics, native API choice, target validation, and applicable standards inventory.                                                                                                                                                                                                                                                                                                                                                                                                    |
| HDF-013 | VisualWeb.Browser, PageRendering, Engine.Scripting, IPC           | Bounded control identity/state hydration, trusted shell-edit events, renderer-local dirty/default tracking for text/search/tel/url/password inputs and textarea, and opted-in submit-button click/submit events around the existing bounded GET default are implemented. Remaining work includes other input types/sanitizers, `defaultValue`, checked/selected dirty state, broader reset semantics, `beforeinput`, `SubmitEvent`/submitter, `requestSubmit`, script submission, POST and `FormData`. |
| HDF-014 | VisualWeb.Browser, PageRendering, Engine.Layout, Engine.Scripting | Broader search triggers, additional content-visibility/layout cases, or other reveal semantics need separate standards-backed scope and local/process tests; fragment-only reveal and its bounded layout subset are implemented.                                                                                                                                                                                                                                                                       |
| HDF-015 | Engine.Html, Engine.Dom, Engine.Scripting                         | Parent-derived fragment contexts, checked multi-node replace/insert operations, and transactional conversion/limit/cancellation tests.                                                                                                                                                                                                                                                                                                                                                                 |

**HDF-002 status update:** native `DomAttributeObserver` provides bounded,
direct-target attribute records with optional old values and transactional
queueing. `DomCharacterDataObserver` separately supplies direct-target
CharacterData records with optional old values and transactional bounded
queueing. Native `DomChildListObserver` now projects immutable added/removed
arrays and sibling snapshots from the transaction-local `DomMutationJournal`.
Grouped replacement, replace-all, fragment, normalization and Range mutations
preflight all registered observers with operation/task work and cancellation
before tree/data/cursor/queue writes; limits bound registrations, records and
retained node references. The typed facilities remain native-only. The
unified native observer supports filters, subtree and transient registrations.
Document hosts with microtasks now expose bounded script MutationObserver and
MutationRecord facades over unified native queues. Notifications for
script bridge mutations and trusted host native tasks share the native Promise FIFO; creation-order
pending snapshots drain records and transients separately at each observer's
turn. Groups preflight 65,536 aggregate native retention units across up to 64
observers, and scheduling capacity is checked before matching writes.
Unscoped native writes retain records without automatically scheduling
JavaScript delivery. PageRendering wraps actual parser continuation intervals,
returning from native publication before delivery and subsequent classic/readiness
callbacks, under one shared task deadline and quotas. Retained event-listener
observer cycles deliver before repaint. Form state remains browser-owned and
produces no fabricated DOM records; HDF-013 adds trusted input/change dispatch
for supported shell edits. `beforeinput` and complete native form-state semantics
remain later work.
Callback errors invalidate the task rather than reporting and continuing;
full Web IDL/observer conformance is not claimed.
Native `DomStaticRange` retains immutable boundary
points and checks current validity with cancellable traversal. The bounded script
`StaticRange` exposes the immutable points and collapsed state with ownership
and retention limits; native validity and full prototype inheritance are not
exposed. The native live-Range foundation and bounded script
binding described below are implemented. The script subset includes the
`Range()` constructor and `document.createRange()`, readonly live endpoints,
collapsed/common-ancestor state, boundary setters and selection,
collapse/comparison, independent cloning, no-op detach, point/intersection
queries, Text-only `toString`, `deleteContents`, `insertNode`, `cloneContents`,
`extractContents`, `surroundContents`, `createContextualFragment`, and the four constants. Stringification shares
the traversal and callback text budgets and limits output to 65,536 UTF-16
code units. It shares operation-wide native preflight
with checked tree/CharacterData mutations, plus the script host's identity,
ownership, cancellation/deadline and failure-latching limits. Native
`DeleteContents` atomically preflights selected nodes, edits, and live range/
iterator repairs. The script binding preflights resulting identity and
CharacterData storage. Native `SurroundContents` additionally combines extraction,
wrapper insertion and range selection in one atomic plan; later errors leave no
partial tree writes, unlike the standard's sequential algorithm. Its script
binding preflights copied payloads, source and projected destination capacity,
split storage and boundary identity. Contextual fragments use bounded HTML fragment parsing;
inserted scripts stay inert and Trusted Types are unsupported. Other Range content
operations, other unlisted Range operations, and
full observer conformance and native form-state/input integration beyond
HDF-013 remain deferred. No full Range conformance is
claimed.

**HDF-011 frame-context update:** The bounded
[frame-fragment plan](frame-fragment-context-complete.md) is complete:
native Data/InBody context parsing, frame/frameset start recovery, exact
node/error limits and cancellation, and existing Range fragment ownership/
identity and inert-script integration. Frameset/foreign contexts and frame
loading/rendering/browsing contexts remain deferred.

**HDF-011 audit (2026-12-13):** Source review covered the explicit parser
failures, current HTML-only token classification, table modes, non-whitespace
table text and fostered insertion. The apparent active-form-pointer adoption
branches and the table/foster fallback exceptions were not reachable under the
inspected standard and parser invariants. The complete `Engine.Html.Tests`
project passed (7,925 tests). No parser behavior changed. The dedicated
active-form-pointer plan was dropped; its investigation remains in the project
history. HDF-011 Phase 1 remains open for a representative, standards-backed
failure or broader inventory; foreign-content and frameset scope remain
deferred.

## Phase 1 audit evidence

- **HDF-001:** The [HTML/DOM guide](../docs/html-dom.md#dom-boundary-and-invariants)
  defers shadow DOM and most special-element behavior.
  [DomBindings.cs](../src/Engine/Engine.Scripting/DomBindings.cs) explicitly
  defers custom-element options; the existing DOM and scripting test projects
  contain no shadow-tree or custom-element suite.
- **HDF-002:** [DomNode.cs](../src/Engine/Engine.Dom/DomNode.cs),
  [DomCharacterData.cs](../src/Engine/Engine.Dom/DomCharacterData.cs),
  [DomRange.cs](../src/Engine/Engine.Dom/DomRange.cs), and normalization now
  implement a native-only live Range foundation: creation, supported-node
  boundary validation/setting, collapse and comparison, plus transactional
  repair for checked tree/CharacterData mutation paths.
  The approved native NodeIterator prerequisite now supplies operation-wide
  cancellable work preflight for registration/pruning, adoption and repairs
  across checked mutation paths, plus prospective result/reference/pointer
  validation. [DomMutationPlan.cs](../src/Engine/Engine.Dom/DomMutationPlan.cs)
  stages writes before commit; [IteratorMutationPreflightTests.cs](../tests/Engine.Dom.Tests/IteratorMutationPreflightTests.cs)
  covers exact work failures, cancellation and atomic tree/data/ownership/
  registry/cursor behavior. The script NodeIterator increment now wires this
  scope through iterator-aware DOM bridge calls and nested filters, sharing
  work with both traversals and reusing the private NodeFilter invoker.
  [Script NodeIterator tests](../tests/Engine.Scripting.Tests/NodeIteratorTests.cs)
  cover live traversal/repair, callback conversion/mutation/reentrancy/errors,
  exact shared work/callback/retention limits, atomic failures, brands/ownership,
  prospective identity, cancellation/deadline, privacy and cleanup.
  The bounded script Range increment exposes the `Range()` constructor and
  `document.createRange()`, readonly endpoints/collapsed/common-ancestor
  properties, boundary setters and selection, collapse/comparison, cloning,
  no-op detach, point/intersection queries, Text-only stringification and constants.
  [Script Range tests](../tests/Engine.Scripting.Tests/DomRangeBindingTests.cs)
  cover defaults, Web IDL conversions/branding, disconnected roots, UTF-16
  offsets, selection and live clone repair, adoption/identity ownership,
  retention/disposal, exact shared work, cancellation and atomic resource
  failure. Selected content operations and bounded contextual fragments are
  implemented; other Range members,
  full MutationObserver conformance, native form-state/input integration beyond
  the bounded HDF-013 shell-edit events,
  DOMException objects and full Web IDL remain
  deferred.
- **HDF-003:** The [scripting guide](../docs/scripting.md) describes bounded
  bindings and defers general Web IDL. Existing scripting tests cover selected
  interfaces and conversion behavior, not generated interface-wide bindings.
- **HDF-004:** The HTML guide and `Engine.Html` README state that frames do not
  create browsing contexts or load resources. [TreeTests.cs](../tests/Engine.Html.Tests/TreeTests.cs)
  cover static frameset parsing, not nested navigation or frame lifecycle.
- **HDF-005:** [HtmlParser.cs](../src/Engine/Engine.Html/HtmlParser.cs)
  explicitly rejects `svg` and `math`; tree and fragment tests verify explicit
  unsupported failures. [DomElement.cs](../src/Engine/Engine.Dom/DomElement.cs)
  hardcodes `NamespaceUri` to the HTML namespace, and its attributes have no
  namespace identity. A parser-only increment would therefore produce
  incorrect foreign trees; namespace-aware parsing and DOM support are deferred.
- **HDF-006/HDF-007:** Canvas and media are listed among later browser
  capabilities in the [approved foundation roadmap](browser-foundation-plan.md)
  and have no corresponding implemented engine project/test suite.
- **HDF-008:** The [networking guide](../docs/networking.md) and
  `plans/Missing.md` describe the loader as a bounded privileged subset, not
  full Fetch/CSP. Existing network/browser tests exercise selected policies
  only.
- **HDF-009:** The [project map](../docs/project-map.md) and approved foundation
  roadmap defer workers and storage; no worker/storage engine or test suite is
  present.
- **HDF-010:** [InlineScriptTests.cs](../tests/VisualWeb.Browser.Tests/InlineScriptTests.cs)
  verifies parser-pausing external classics and explicit scheduling rejection;
  [ModuleExecutionTests.cs](../tests/Engine.Scripting.Tests/ModuleExecutionTests.cs)
  verifies imports fail without a loader. The current source broker is a
  parser-pause request/response path, so external async/defer requires a
  different bounded scheduling design; the inline classic no-op attributes do
  not add asynchronous fetching.
- **HDF-011:** `HtmlParser` retains fail-closed guards for unhandled special
  table-mode starts and impossible foster insertion locations. A source audit
  found no reachable supported HTML-only input for these guards or the
  adoption form-removal branches: `form` is special, so the first such form is
  the furthest block, not a node popped in the no-block or inner-loop branches.
  `AdoptionWithFormAsFurthestBlockKeepsFormPointerUntilEndTag` tests that
  adoption retains the pointer. The dedicated unreachable guard-path plan was
  dropped; no parser behavior change was needed. [Full completion plan](html-dom-full-completion-plan.md) Phase 1
  remains in progress for a future representative failure or broader
  inventory. `TableTextAfterTemplateInOpenStackFostersIntoTemplateContent`,
  `TableTextFostersIntoTemplateWhenNoTableIsOpen` and
  `TableFragmentFostersTextIntoLastOpenTemplateAndHonorsLimits` cover the
  adjacent table-text fix, including text merging, fragment ownership and limits.
  `FosteredTableTextUsesOpenStackParentAfterScriptDetachesTable` covers the
  previously unsupported table-text location when a parser callback removes the
  last open table; `FosteredTableTextUsesMovedTableParentRatherThanOpenStackParent`
  preserves the parented-table path. `FosteredTableTextIsDiscardedWhenCallbackMovesTableToDocument`
  covers the document-parent case, where the character insertion algorithm
  discards text without allocating a node, and checks cancellation.
  `FosteredDetachedTableTextHonorsNodeLimitAndCancellation`
  covers the detached-table limits and cancellation, while
  `TableFragmentFosteredTextAppendsAtSyntheticRoot` checks the separate
  no-open-table fragment location. Other fail-closed invariant branches remain
  explicit; they are not currently known
  reachable gaps.
  `SelectIgnoresTableStructureStartAndKeepsOptionContent` and
  `SelectContextIgnoresTableStructureStart` cover in-body ignored
  table-structure starts inside selects and select fragments;
  `SelectTableStructureStartRecoveryHonorsLimitsAndCancellation` checks
  node/error budgets and cancellation. `SelectIgnoresUnmatchedTableStructureEnd`
  and `SelectContextIgnoresUnmatchedTableStructureEnd` cover generic in-body
  recovery for unmatched structure end tags; `SelectInCellPreservesCellEndTagRecovery`
  preserves the distinct in-cell closing behavior.
  `EarlyTableStructureTagsRecoverThroughDocumentModes` covers structure starts
  and ends across early document modes, with
  `TableStructureEndInHeadDoesNotCloseHead` and
  `EarlyTableStructureRecoveryHonorsLimitsAndCancellation` covering head
  preservation and parser budgets.
  `TableStructureTagsInHeadNoscriptFollowTheirDistinctRecoveryRules` and
  `TableStartInHeadNoscriptIsReprocessedInBody` cover the head-noscript
  recovery path; table end, scripting-enabled raw text, budgets and
  cancellation are separately tested.
  `TableStructureTagsAfterBodyReenterInBodyRecovery`,
  `TableStartAfterBodyReentersTableParsing` and
  `ParseFragment_htmlContextRecoversTableStructureTagAfterBody` cover after-body
  reprocessing in documents and HTML fragments; limits and cancellation are
  separately tested.
  `TableTagsInFramesetModesAreIgnored` covers table and structure start/end
  tags in all three frameset modes; `TableTagsInFramesetModesHonorLimitsAndCancellation`
  checks node/error limits and cancellation.
  `ForeignStartsInFramesetModesAreIgnored` covers ignored `svg` and `math`
  starts in those modes; limits, cancellation and foreign-content failures
  outside them remain separately tested.
  `ColumnGroupContextIgnoresForeignStarts` checks the same ignored starts in
  column-group fragments, with separate limit, cancellation and real open
  `colgroup` failure tests.
  `SelectStartBeyondScopeBoundaryCreatesInnerSelect` and
  `SelectStartBeyondTableScopeBoundaryUsesFosterParenting` cover scope-aware
  select starts, while fragment tests cover ignoring starts across boundaries
  and inside templates. Separate tests check node/error limits and cancellation.
  `InputStartBeyondSelectScopeBoundaryKeepsOuterSelect` and
  `InputStartBeyondTableScopeBoundaryUsesFosterParenting` cover input scope
  recovery; fragment tests cover template input ignoring, the in-table hidden
  input exception and error limits. A separate document test checks node
  limits and cancellation.
  Select-end regressions cover scope boundaries, non-boundary special elements,
  implied endings, template and fragment contexts, table foster processing and
  error limits; other select algorithms remain bounded.
  Option/optgroup-end regressions cover ordinary descendants, special-element
  barriers, implied ends, select fragments, error limits and cancellation.
  Generic end-tag regressions additionally cover implied ends for ordinary
  elements, remaining non-implied descendants, special barriers and fragments.
  Non-heading block and button end regressions cover implied ends, remaining
  descendants, scope boundaries, fragments and foster parenting. Heading end
  regressions cover mismatched names, implied ends, scope boundaries, fragments,
  foster parenting, parser error limits and cancellation.
  `li`, `dd` and `dt` end regressions cover target-excluding implied ends and
  remaining non-implied descendants.
  `body` and `html` end regressions cover allowed and disallowed open-stack
  elements, error limits and cancellation.
  `base`, `basefont`, `bgsound`, `link` and `meta` start regressions cover
  in-head insertion without active-formatting reconstruction.
  Option-start regressions cover select scope, implied ends, misnesting,
  formatting reconstruction, fragment and table paths, and parser limits.
  Optgroup-start regressions cover its distinct implied-end and diagnostic
  rules, scope boundaries, select fragments, foster parenting and limits.
  `hr`-start regressions cover paragraph closure, select and table scope,
  fragment handling, remaining-option diagnostics and parser limits.
  Fragment contexts `svg`, `math`, `frame`, and `frameset` are explicitly
  rejected. [TreeTests.cs](../tests/Engine.Html.Tests/TreeTests.cs) includes
  `UnsupportedTableRecoveryFailsExplicitly` and
  `UnsupportedTreeAlgorithmsFailExplicitly`; remaining work must still map each
  common parser failure to the pinned fixture family or a focused test.
- **HDF-012:** Platform accessibility integration is outside the HTML/DOM
  implementation boundary in the [architecture guide](../docs/architecture/overview.md);
  it remains related work, not a claim about a missing DOM node algorithm.
- **HDF-013:** The [browser-shell guide](../docs/browser-shell.md) describes
  shell-owned form editing/submission and the bounded type=button click path;
  [ButtonClickEventTests.cs](../tests/VisualWeb.Browser.Tests/ButtonClickEventTests.cs)
  covers the local/process state bridge and stale/failure behavior. Increment 1
  supports bounded value, checkedness and ordered select selectedness hydration
  before an already-supported trusted button click, then compatible validated
  deltas after successful repaint. Increment 2 adds trusted click and conditional
  reset events on reset activation, with browser-owned defaults applied by bounded
  control identity after repaint. Increment 3 adds trusted `input`/`change` on
  shell edits with per-control commit timing and bounded IPC state reconciliation.
  Increment 4 adds opted-in submit-button click/submit events around the existing
  bounded GET default, with browser-side validation and transactional handler-state
  publication. `SubmitEvent`/submitter, `requestSubmit`, script submission, POST,
  `FormData`, `beforeinput`, unsupported per-type setters and broader activation
  defaults remain deferred.
- **HDF-014:** The implemented subset is documented in [Text and layout](../docs/text-layout.md),
  [Scripting](../docs/scripting.md#fragment-reveal-beforematch-hook-hdf-014),
  and [Browser shell](../docs/browser-shell.md#navigation-and-page-policy).
  [HiddenRenderingTests.cs](../tests/VisualWeb.Browser.Tests/HiddenRenderingTests.cs)
  covers local/process rendering, scriptless/script-enabled reveal and
  Back/Forward. Find-in-page, scroll-to-text, general `content-visibility:auto`,
  and unsupported display/layout combinations remain deferred.
- **HDF-015:** The [scripting guide](../docs/scripting.md#bounded-element-innerhtml-and-outerhtml)
  documents bounded `innerHTML`, `outerHTML` and `insertAdjacentHTML`.
  [HtmlFragmentSerializer.cs](../src/Engine/Engine.Html/HtmlFragmentSerializer.cs)
  provides child-list and whole-element serialization; the script binding and
  [InnerHtmlTests.cs](../tests/Engine.Scripting.Tests/InnerHtmlTests.cs) cover
  parent-context `outerHTML` replacement, fragment-parent body context,
  detached/document-parent behavior, and preservation on parse failure.
  `insertAdjacentHTML()` tests cover all positions, parent/receiver context,
  fragments, template ordinary children, input conversion, explicit failures,
  inert scripts and destination limits.

## Register maintenance

For each entry, keep the current support evidence and the exact missing behavior
specific. When work starts, record its roadmap phase and dependencies. When it
is implemented, remove or mark the item complete and link the tests/docs that
establish the result. If it is intentionally dropped, preserve that decision
and rationale rather than deleting the history.
