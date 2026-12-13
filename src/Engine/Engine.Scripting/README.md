# Engine.Scripting

Phase-11a ClearScript/V8 native host with one thread-owned isolate/context per
instance, bounded source and copied primitives, heap/stack/ArrayBuffer settings,
deadline/cancellation interruption and invalidated-context refusal.
Phase 11b adds classic execution with native persistent global lexical state
and prevalidated ordered batches sharing one deadline. Primitive observations
remain a separate indirect-eval operation. No HTML script scheduling is implied.
Plain hosts install no CLR objects or DOM bindings. Optional phase-11c live
document.title/getElementById/element textContent facades use one privately
captured primitive-only delegate, never CLR node/type/exception exposure.
Phase 11e extends this bridge with bounded attributes, element/text/fragment
creation, document roots and branded Node navigation/mutation. Native checked
algorithms preserve tree invariants; all non-document wrappers share one
lifetime identity budget. Attribute/tree/resource failures precede mutation.
Native direct-target attribute observers can record script-driven attribute
changes, but are never exposed to JavaScript. Their queue limit failures
leave attributes and all observer queues unchanged and latch task failure.
The static browser still
executes no page scripts by default. PageRendering's phase-11d opt-in composes
these APIs for post-parse inline classics, not HTML scheduling. Full Web IDL
and event loops remain deferred. Phase 11f optionally installs bounded native
queueMicrotask with Promise FIFO ordering and verified per-script checkpoints.
Its private controller supports task-scoped reserve/commit/cancel for
mutation notifications, sharing the same pending/total quotas and failure
latch; it is captured privately by the DOM bootstrap, not exposed to pages.
Committed jobs cannot be refunded and outstanding reservations
prevent a clean task checkpoint.
Document hosts with microtasks expose bounded MutationObserver/MutationRecord
facades backed by native unified queues. Options, old values, subtree/transients,
static NodeLists and per-observer notification checkpoints are supported;
notifications use creation-order snapshots and the native Promise FIFO. The
host retains at most 64 observers and 65,536 aggregate record units. Scheduling
and retention are preflighted before matching writes; callbacks and record
transfers share task budgets. Callback exceptions invalidate the task rather
than report and continue. No persistent event loop or full conformance is implied.
Script bridge mutations and `ExecuteTrustedNativeMutation` schedule notifications.
The latter reserves before managed work and publishes primitive dirty IDs after
native scopes return, reusing an active parser task's deadline/work/text/queue
budgets rather than resetting them. Distinct caller cancellation is linked through
native work, notifications and exit. Managed record preflight stages bound-document
identities for each complete native plan, committing only after all preflight
succeeds. Caught native identity/text/retention/work quota failures still latch task
failure, without partially consuming identity reservations. Completed earlier native
operations are not rolled back. Preflight never creates JS wrappers or enters
page callbacks. PageRendering uses it for actual parser
intervals ending at script completion/EOF, releasing reservations before classics
and draining notifications before subsequent script/readiness stages. Trusted
managed actions cannot reenter JS. Unscoped direct DOM library writes retain
records without automatic JS scheduling. Existing retained page-event tasks,
including supported shell-edit `input`/`change`, also deliver listener-driven
observer cycles before repaint; failed callbacks invalidate the host.
Browser-owned form state remains separate and produces no fabricated
MutationRecords; the browser shell dispatches bounded trusted edit events.
One execution shares its deadline/DOM budget across all callbacks; task failures
invalidate the host. Inline pages enable it under the existing script opt-in,
then retain the idle host for bounded trusted page-event dispatch, including type=button clicks
(`DispatchTrustedClick`). Persistent event loops/rejection reporting remain deferred.
For trusted button clicks, the host accepts only bounded data snapshots keyed by
`ControlId`, installs script-visible value/checked/select state in its own
renderer-local wrappers, dispatches the existing click, then returns data-only
deltas after successful dispatch. Select selection tracks ordered option
identity locally so duplicate option values remain distinguishable; no DOM/V8
objects cross IPC. For text/search/tel/url/password inputs, pristine `.value`
follows the `value` attribute; pristine textarea `.value` follows descendant
text. Script assignments and shell edits establish renderer-local dirty
ownership, including when an edit equals the default, so later default-source
changes affect only pristine values. Text inputs strip line breaks and textarea
values normalize line endings to LF. Validated reset identities clear this
dirty state when existing reset defaults are applied; no `.defaultValue` API or
broader reset semantics are implied. Other input types/sanitizers,
checked/selected dirty state, `beforeinput`, submit, `requestSubmit`, script
submission and general activation defaults remain deferred. Failed event tasks
return no deltas and invalidate the host under the existing deadline and
failure policy.
Phase 11g optionally installs native Event/EventTarget and synthetic Node/
document dispatch with snapshotted propagation paths, listener identity/once/
passive semantics and shared invocation/depth limits. Callback errors and
caught quota violations invalidate tasks. No automatic browser events or
new CLR callbacks are installed; plain hosts remain unchanged.
Phase 11h optionally enables readonly document readiness and a one-shot
ExecuteInitialDocumentBatch with interactive/DOMContentLoaded/complete events,
private trusted dispatch and native checkpoints between stages. Requires
document/events/microtasks; all stages share the initial task budgets.
This finite post-parse approximation does not add the full Window interface,
Window/load or retain V8. PageRendering's opted-in page-script hosts install
only `window === globalThis` and the URL `webkitURL` legacy alias; plain and
document-only hosts remain unchanged.
Phase 11w adds import-free inline module evaluation after parsing and after the
interactive transition, before DOMContentLoaded. A private native-JavaScript
monitor waits for module-evaluation promises and top-level await under the same
deadline, cancellation, DOM and microtask budgets. Modules have no loader,
static/dynamic imports fail, and no CLR callbacks or Task/promise conversion
are exposed.
Phase 11i adds document/element/fragment queries, static branded NodeList
snapshots and Element matches/closest via Engine.Css's bounded selector matcher.
Result identities are preflighted atomically and native matching observes
task cancellation. Unsupported selector features fail explicitly. `:scope`
uses the receiver (closest: original receiver) as the explicit scoping root;
fragments are virtual roots and documents resolve to the document element.
Filtered `:nth-child(An+B of S)`/`:nth-last-child(An+B of S)` reuse that same
scope and shared matching budget; strict-list syntax and unsupported features
retain distinct SyntaxError/TypeError handling.
Phase 11j adds reflected className and same-object live classList token facades,
with ordered-set mutation, indexed access/iteration, atomic validation and
shared callback/text/deadline budgets. It reuses the primitive attribute bridge;
full DOMTokenList WebIDL and DOMException objects remain deferred.
Phase 11k adds bounded contains/isSameNode/getRootNode, hasChildNodes,
parentElement and element-only child/sibling navigation. Live results preserve
wrapper identity, ownership and shared task budgets; shadow DOM and live
children/childNodes collections remain deferred.
Phase 11l adds reflected id and toggleAttribute with DOMString/Boolean
conversion, native validation and existing atomic attribute storage limits.
Mutated IDs and toggled attributes feed live lookup/selectors and final paint.
Phase 11m adds nodeValue and branded CharacterData data/length/substring/edit
bindings with UTF-16 unsigned offsets and atomic result/storage limits.
Lifecycle edits preserve text-node identity and feed final styles/title/paint.
Monotonic stage/return checks reject expired finite tasks even when the native
interrupt timer callback is delayed; no timeout values are relaxed.
Phase 11n adds branded Text splitText/wholeText. Split preflights data, subtree,
identity and output budgets before mutation; contiguous reads remain live and
bounded. Original node/listener identity and retained resize remain stable.
Phase 11o adds Node.normalize over a shared iterative native plan, atomically
preflighting descendant, surviving-run and shared task text budgets. Empty
descendant Text nodes disappear; adjacent runs preserve the first nonempty
identity and detached data/listeners, without allocating/recycling handles.
Phase 11p adds isEqualNode with optional null operands, both-wrapper ownership
and iterative structural equality. Both complete non-null trees/payloads are
preflighted against traversal/attribute/shared-text budgets even for identity
or obvious mismatches. No descendant wrappers are allocated.
Phase 11q adds readonly Node.nodeName/ownerDocument and Element.localName/
tagName/namespaceURI/prefix. Native ASCII-only HTML casing, detached ownership,
same document facade and string/callback budgets remain intact; adopted
wrappers cannot expose a foreign document.
Phase 11r adds constant-time hasAttributes and bounded ordered getAttributeNames.
Fresh mutable arrays use captured length-prefixed primitive decoding, preserve
native ordering/recovered names and allocate no node wrappers. Attr/NamedNodeMap
and namespace-aware duplicate qualified names remain deferred.
Phase 11s adds bounded document comment/instruction factories and readonly
branded target, reusing native validation and all shared factory budgets.
Raw CharacterData editing, listener identity and non-Text barriers apply;
pseudoattributes/reactions, automatic resource loading and scheduling are deferred.
Phase 11t adds privately branded, unscopable ChildNode.remove with
parent-descendant/ancestor and cancellation preflight, no identity allocation
or recycling, and retained detached descendants/ownership/listeners.
Phase 11u adds document.doctype and privately branded readonly doctype
name/publicId/systemId. Lookup bounds immediate document children and reuses
wrapper identity; fields share individual/task output and callback budgets.
Detached values remain readable, adopted wrappers reject; no identifier
fetching or parser mode-selection expansion is added.
Phase 11v adds shallow/deep cloneNode on branded non-Document wrappers.
It preflights the copied tree, per-element attributes, shared primitive text,
identity and cancellation before detached native cloning. Parent links and
listeners do not copy; cloning Document facades is explicitly unsupported.
The bounded native live-Range subset exposes `Range`, `document.createRange`,
live endpoints, selection and inspection, stringification, `deleteContents`,
`insertNode`, `cloneContents`, `extractContents`, `createContextualFragment` and the four comparison constants. Insertion preflights source and
destination capacity, Text split storage and projected endpoint identities before
the native commit. Content cloning bounds copied node payloads and shared work
before publishing a fresh detached fragment; partial data charges the full source.
Extraction reserves result and projected boundary identities together and checks
partial-copy payloads before the native transaction; fully contained nodes move.
Contextual fragments use the bounded HTML parser and start-node context,
including an HTML `frame` context through the existing Data/in-body parser path.
They retain bound-document ownership and do not mutate the context; `frameset`,
SVG and MathML contexts remain unsupported. Parsed scripts stay inert when
inserted through the existing DOM bridge: no dynamic scheduling or resource
loading is added. Trusted Types remain unsupported.
Range registration and
iterator-aware mutations share the private primitive-only bridge's bounded
work, identity, ownership, cancellation/deadline and failure-latching rules.
Other Range content operations and members and DOMException objects remain deferred.
The current increment exposes a bounded script-facing TreeWalker over native
DomTreeWalker: all seven navigation methods, readonly root/whatToShow/filter
and settable currentNode, with live owner-checked node wrappers. Filters may be
null, callable functions or callback-interface objects whose `acceptNode`
operation is looked up at invocation time. Callable filters receive `undefined`
as `this`; object operations receive the filter as `this`. Return values use
Web IDL unsigned-short conversion and NodeFilter's constants are available on a
frozen native-JavaScript `NodeFilter` object. The bridge carries primitive
identities and results only; its captured callback invoker is private to the
host and never exposes V8 or CLR objects.

The native traversal applies `whatToShow` before callbacks, descends through
`FILTER_SKIP` and prunes at `FILTER_REJECT`. Filtering observes live mutations.
Same-walker recursive filtering is rejected; callback-thrown values propagate
unchanged and can be caught by script without committing a partial traversal
cursor. Native/limit/cancellation failures use the bounded bridge's existing
script error mapping; DOMException objects remain deferred. Limits are 1,024
retained walkers per host, 8,192 native traversal work units per call and
65,536 shared per task, in addition to the shared 4,096 DOM bridge/callback
operations per task and 1,024 node-wrapper identities per host. Callback,
identity, traversal-work and timeout/cancellation limit failures latch task
failure; cursor publication is atomic. The NodeIterator increment adds
`createNodeIterator`, readonly root/referenceNode/pointerBeforeReferenceNode/
whatToShow/filter, nextNode/previousNode and compatibility no-op detach.
Reject/skip do not prune descendants; live pre-removal repair follows both
pointer directions and active filter candidates. It reuses this same private
filter invoker, conversions, brands and exception transport.
Limits are 1,024 retained iterators/host separately from walkers, 8,192 work
units/navigation and per native mutation/registration preflight, and 65,536
task-shared units across both traversals, registration/pruning and mutations.
Every script DOM bridge call installs the synchronous mutation scope, even
without iterators or ranges, including nested filters. Native observer projection
shares that work and linked cancellation/deadline. The work bound can reject
wide removals, splits or normalization below the independent node-count cap;
native work and observer-quota failures latch even when caught.
Registration work can exhaust a task before the lifetime cap. Shared callback,
text, identity, deadline and cancellation budgets apply; failed preflight does
not write tree/data/ownership/cursors. Prospective result/reference identities
are reserved together before publication, and caught resource failures inside
filters prevent publication and latch task failure. Already completed callback
mutations are not rolled back. Disposal clears retention and the private invoker.
No new CLR bridge is exposed. Full generated Web IDL/DOMException objects,
other Range operations remain deferred; the bounded
script Range subset is described above. See the cached DOM Standard
[Traversal](../../../specs/cache/dom.html#traversal),
[NodeFilter](../../../specs/cache/dom.html#interface-nodefilter) and
[TreeWalker](../../../specs/cache/dom.html#interface-treewalker),
[Range](../../../specs/cache/dom.html#interface-range) sections.
WHATWG URL completion phase 5 adds branded native-JavaScript `URL` and
`URLSearchParams` facades over the Core URL APIs, including live searchParams
linkage, URL static methods, USVString conversion, mutable component attributes
and bounded iterable/forEach behavior. The private bridge carries only strings
and integer handles. This is interface-specific behavior, not generated
Web IDL. Opted-in loaded-page hosts also expose the bounded `href` stringifier
and URL component properties on `<a>`/`<area>` facades; broader URL/document
integration remains deferred. `HTMLBaseElement.href` resolves against the
document fallback base URL (the final page URL ordinarily, or the inherited
snapshot in a page-created `about:blank`) and reflects USVString writes, without
modeling frozen base state. Browser-UI-created blank documents have no inherited
base snapshot; `srcdoc` remains unsupported.
`HTMLBaseElement.target` reflects the content attribute as a bounded `DOMString`,
without changing shell navigation metadata already collected for a page.
Bound document hosts also reflect `target` on `<a>` and `<area>` facades
independently of page URL binding.
Bound Element facades also provide bounded `innerHTML`, `outerHTML` and
`insertAdjacentHTML` over HTML fragment parsing and checked mutations.
Inserted scripts remain inert; markup is not sanitized and DOMException
objects and Trusted Types remain unsupported.
Per-tab V8 isolates supplement, not replace, renderer process confinement.
See the [scripting guide](../../../docs/scripting.md) for exact scope and deployment.

Official document IDs: `ecmascript`, `webidl`, and `html` for the event loop.
Native API references: `clearscript-v8` and `clearscript-v8-constraints`.
Binding sources: `dom` for lookup/textContent, attributes, factories and mutations,
`url`/`webidl` for URL interfaces and string conversion, and `html`/`webidl`
for title and DOM string conversion. Full generated Web IDL remains deferred.
See the [standards workflow](../../../docs/standards.md) and
[architecture](../../../docs/architecture/overview.md).
