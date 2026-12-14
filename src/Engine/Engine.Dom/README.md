# Engine.Dom

Renderer-local HTML document, fragment, element, text, comment, processing
instruction and doctype nodes. Tree insertion/replacement validates cycles,
parent constraints and document shape before detaching anything. Insertions
adopt entire subtrees; fragment insertion transfers its children.

Native `template` elements expose a stable, separate `Content` fragment. The
fragment and its descendants use the document's inert template-contents owner
document; adoption and deep cloning include nested template contents. HTML
document parsing supports templates in head/body with ordinary supported
in-body content and nested templates inserted into their separate `Content`
fragments. Template content is inert. Template content using table or select
insertion contexts uses Engine.Html's bounded table and select subsets; templates
opened inside table, table-body or row content use the supported template rules.
Templates opened inside select content, foreign content and broader template
algorithms remain unsupported. Engine.Html supports bounded inline SVG/MathML
tree construction and context fragments outside table/template integration;
it is not full HTML fragment parsing. Parser-created foreign elements and
XLink/XML/XMLNS parser attributes retain native namespace identity through
cloning, equality and mutation records. General DOM namespace APIs and
foreign-element behavior remain deferred.

Child/attribute collections have read-only public views. HTML attribute names
and HTML node names fold ASCII only; foreign parser names retain the required
case and namespace metadata. Text content, sibling links, connection status,
ID lookup, HTML document title and explicit adoption are available.
`DomFormControls` normalizes the `input` and `button` type keywords and computes
the current owner of built-in listed form-associated elements from the tree.
Parser-inserted form-owner state, custom elements, form state, value and
constraint-validation APIs remain unsupported. DOM factory validation is
distinct from the internal HTML parser's recovered attribute path.
Checked ToggleAttribute supports optional forced presence without replacing
existing values. Ordered storage preserves replacement position and appends
attributes after removal/readdition, consistently across native mutation paths.
CharacterData Length/SubstringData/ReplaceData operate on UTF-16 code units,
clamp counts and reject invalid offsets before mutation.
`DomAttributeObserver` is a native-only, direct-element attribute queue, not
the DOM `MutationObserver` API. `Observe` registers an element with optional
old-value snapshots; re-observing updates that option. `TakeRecords` drains
an ordered read-only snapshot and `Disconnect` unregisters and discards queued
records. Insertions, same-value replacements and removals each produce a
record; absent removals and no-op forced toggles do not. Names use the stored
HTML/parser name (ASCII-lowercased by checked HTML setters), including colons;
foreign parser-attribute records retain their local name and namespace. Parser
recovery names are retained.
All setter, removal, toggle, parser and script-reflection paths use the same
preflight. A failure or cancellation publishes neither the attribute change
nor records; there are no callbacks or microtasks. Each observer has at most
64 registered targets, 256 queued records and 65,536 retained UTF-16 code
units of record names and requested old values; constructors can lower these
limits. Each target has at most 64 live registrations, bounding fanout.
Registrations on targets weakly reference observers; observers retain their
registered targets and queued records until disconnected or collected.
Native cancellable methods provide explicit cancellation. Script mutations
use the host token; observer-limit failure latches and invalidates the task.
No attribute filters, namespace-aware attributes, subtree observation,
callback delivery or script API is
provided. These limits and behavior are not a DOM conformance claim.
`DomCharacterDataObserver` separately queues direct Text, Comment and
ProcessingInstruction changes, with the same registration and queue count
limits and up to 65,536 UTF-16 units of requested old values per observer.
It supports re-registration, cancellation, drain and disconnect with the same
weak target-to-observer ownership. Checked replacement, script nodeValue and
textContent, splitting, normalization and Range edits share mutation-plan
preflight, including repeated projected edits and all observers. Records are
ordered by the underlying mutation algorithms; normalization queues even for
an unchanged nonempty singleton. Quota/work/cancellation failures publish no
tree, data, live cursor or queue changes. No JavaScript observer or delivery
is provided.

`DomChildListObserver` independently records direct child-list mutations on
registered nodes. Its ordered records preserve immutable added/removed arrays
and sibling snapshots, including algorithmic grouping for moves, fragments,
replace/self-replacement, replace-all, normalization and Range operations. The
transaction-local `DomMutationJournal` projects those logical records separately
from physical commit order, then preflights every observer under the existing
operation/task work budget and cancellation before tree, data, cursor or queue
writes. Native observer quota failures propagate through script mutation calls
and latch the task even if caught; no observer objects or records cross the
script bridge.
Insertion captures its previous sibling before adoption; removal records still
precede insertion records. The journal keeps tail additions lazy to avoid
scanning a wide parent's existing children on every append. Materialization and
every removal shift consume preflight work before the corresponding projection
write. Script mutation work is bounded even when no live cursor exists.
Range insertion journals its explicit removal before pre-insert, so its sibling
snapshot differs from an ordinary adoption move. Fragment journal drains use a
single linear charged clear with parent-map updates and one grouped record.
Physical projections support prefix removal without shifting the suffix.
Complete drains select potentially affected cursor states once and still run
their exact per-child repairs in original order, including active candidates;
unrelated states cannot become affected during this callback-free phase.
Destination fragment insertion uses one block copy/shift with the original
reference, adoption and grouped records. Prefix clearing, block copying/growth,
selection and cursor repair are all charged before publication.
Range extraction additionally journals recursive temporary subfragments and
their grouped insertion into partial ancestor clones while physically staging
children directly in the final clones. The logical-only fragment ancestry is
work-bounded and remains internal. Journal events now retain immutable
projected parent-to-root ancestry at each removal, insertion and record point,
including suppressed removals. Path scans and construction, cache registration
and invalidation, and event publication consume the same work budget; shared
paths and one-pass descendant invalidation preserve linear behavior.
Replacement adopts a non-fragment first, removes
the replaced child suppressed, drains a fragment at insertion, then records the
grouped insertion; replace-all and normalization use the same event stream.
Unified observer preflight traverses these events in logical order, including
suppressed removals and temporary Range fragments. Callback or microtask
delivery and script exposure remain unsupported.

Each observer retains at most 64 targets, 256 queued records and 65,536 node
references across record targets, added/removed nodes and sibling snapshots;
each target supports 64 live registrations. Lower constructor limits are
available. Targets weakly reference observers, while observers retain registered
targets and queued records. `TakeRecords` and `Disconnect` release queued
records; cancellation and quota failures leave every queue and the tree/live
cursors unchanged. This native facility has no filters, subtree observation,
callbacks, microtask delivery or script API and is not DOM conformance.

`DomMutationObserver` is the unified native option when attribute,
CharacterData and child-list order must be retained together. A registration
selects direct mutations or, with `Subtree`, descendants; it has no callback,
delivery, microtask or script API. Its transaction projection follows
`DomMutationJournal.Events`, including interleaved CharacterData/removal
records in normalization and Range operations, suppressed removals and
remove-before-insert ordering for moves and fragment transfers. Removed
subtrees receive transient registrations from every inclusive ancestor's
subtree registration, deduplicated by source on each removed root. Projected
ancestry and transients are used for later events within the same transaction.
Matching registrations for one observer produce one record, with the old
value if any matching registration requested it. Attribute setters use live
ancestry and reserve unified and typed records before storage changes. Attribute
and CharacterData old values are independently opt-in with `ObserveWithOptions`.
The legacy `Observe(target, includeOldValue)` still selects all three types and
both old values together. The options method requires at least one selected type,
rejects old values for disabled types and rejects filters when attributes are
disabled. It copies an optional array of at most 64 names and 4,096 total UTF-16
units per registration; null means all names, empty means none, and ordinal
matching uses the actual stored name without folding filter strings. HTML
setters ASCII-lowercase names; namespace-aware attributes and DOM Web IDL
option defaulting are unsupported. Re-observe replaces options atomically,
retaining queued records, and cancellation or validation failures leave the
registration and queue unchanged. Filter scans are bounded by 64 registrations
and 64 names / 4,096 units per registration and precede queue quota charges.
Observers are weakly referenced by targets; transient targets are weakly
referenced by observers. Regular targets remain strongly retained by observers.
The unified observer is bounded to 64 combined regular and live transient
registrations, 256 records and 65,536 retained units; the per-node limit is
also 64 combined registrations. Lower constructor limits apply to the combined
registration count. All registration, queue, tree, data and cursor quota checks
precede publication; scans and filter work consume the mutation work budget.
Typed observer instances retain their own per-type queue order and cannot
reconstruct cross-type order after separate drains.

`DomMutationObserverGroup` optionally retains up to 64 unified observers for
its lifetime and shares one 65,536-unit retention ceiling across their queues.
Each transaction checks the aggregate of all matching records before writing;
drain, checkpoint and disconnect release their respective units. Disposing the
group disconnects its observers, which cannot subsequently be re-registered.
This helper does not schedule notifications or add a script API.
The internal publication scope accepts the trusted host's pre-write scheduler
availability decision and collects primitive dirty observer indices. The host
enters JavaScript only after native scopes return. Managed-only payload preflight
charges native attribute/data and inserted-subtree text during planning. An
optional group hook stages bound-document native identities for the complete
mutation plan, validating record nodes against its projected document owners,
and commits them only after all remaining preflight succeeds,
before publication writes. Native quota hooks preserve trusted task failure even
when a managed action catches it; completed earlier operations are not rolled back.
None of these hooks enters JavaScript; they share the host task's budgets.
Before adoption, the active trusted group also checks every observer's queued
record candidates against projected ownership, including plans without matching
records. Queue scans share the synchronous mutation work/cancellation budget.
Direct library writes without these
scopes keep their existing behavior and do not autoqueue script delivery.
`SnapshotRecords` copies the current native queue without draining it or
removing transients, allowing a caller to preflight a subsequent transfer.

The unified observer exposes `NotificationCheckpoint` and
`NotificationCheckpointCancellable` as explicit per-observer notification
boundaries, returning and draining a stable snapshot even when empty. These do
not schedule work or call user code. `TakeRecords` is only a drain, not a
notification boundary. Checkpoints remove transients even with an empty queue,
but `TakeRecords` preserves them. Re-observing a target removes transients
sourced from that target before replacing its options. Cancellation before
publication leaves the queue and registrations unchanged. Checkpoints retain
regular registrations, while `Disconnect` clears both registrations and records;
checkpoint after disconnect is empty and re-registration works normally.

`DomDocument.CreateRange` creates a live native boundary range for the supported
node types: Document, DocumentFragment, Element, Text, Comment and
ProcessingInstruction; DocumentType is rejected as a boundary container.
Boundary offsets are validated against child counts or UTF-16 CharacterData
length; selection, inspection, cloning, collapse, tree-order comparison and
Text-only stringification, native `CloneContents`, `ExtractContents`, `DeleteContents`,
`InsertNode` and `SurroundContents` are implemented.
Cloning copies partial ancestor structure and selected CharacterData into a
detached fragment, rejects contained doctypes and preserves template cloning;
the original tree and live cursors are unchanged. Extraction moves fully contained
nodes, copies partial ancestors and CharacterData, rejects contained doctypes
and commits source changes and live cursor repairs atomically.
Deletion and insertion preflight selected nodes, CharacterData edits, live ranges and
NodeIterator repair in one mutation plan before any writes. Insertion supports
Text splitting, node moves and DocumentFragment insertion. Stringification follows live UTF-16
boundaries, excludes comments and processing instructions, and charges the
internal traversal scope when installed.
The internal mutation plan composes repeated CharacterData replacements and
Text splits against projected data, retaining atomic publication and cursor repair.
`SurroundContents` rejects partially contained non-Text nodes and invalid
parent types, moves selected nodes into the replacement parent, and selects it.
Extraction, clearing, insertion and live cursor repairs share one plan.
Unlike the standard's sequential algorithm, any later hierarchy failure also
leaves the original tree and live cursors unchanged. The bounded script facade
also exposes `surroundContents`.
Native `DomStaticRange` stores immutable node/unsigned-offset boundaries without
normalizing disconnected, reversed or out-of-bounds points. It rejects doctype
boundaries; `IsValid` checks current tree roots, lengths and order using the
shared cancellable traversal scope. The bounded script `StaticRange` exposes
immutable boundaries and collapsed state; the native validity check stays native.
Weak range registrations are repaired transactionally by the
existing internal bounded/cancellable mutation scope, when installed, for
insertion, removal, replacement, moves, adoption, CharacterData replacement,
splitText and normalize. A failed preflight publishes neither range repairs
nor tree/data/ownership writes.
Text SplitText/WholeText preserve UTF-16 data and concatenate contiguous Text
siblings; splitting inserts a fresh suffix immediately after an attached node.
Normalize removes empty descendant Text nodes and merges adjacent runs into
the first nonempty identity. An iterative whole-subtree plan checks cancellation
before any write; removed nodes retain data and ownership. A bounded internal
overload shared with Engine.Scripting preflights traversal/storage/text-work
budgets. Normalize repairs live ranges in the same commit plan.
IsEqualNode compares supported interface payloads, unordered attributes and
ordered child trees iteratively, with optional cancellation and no mutations.
Parent/identity/ownership/document mode are not structural equality criteria.
Engine.Scripting shares an internal bounded preflight overload.
Native NodeName/OwnerDocument and Element.LocalName/NamespaceUri also feed the
readonly script metadata surface. HTML names fold ASCII only; detached nodes
retain their owner, and adoption updates every descendant's owner.
The script attribute-inspection subset reads this ordered attribute view for
fresh name snapshots and presence checks, without exposing the CLR collection.
Comment/instruction native factories also back the bounded script creation
surface. Comments preserve raw UTF-16; instructions validate XML Name targets
(including empty-target InvalidCharacter) and reject `?>` in initial data.
Target remains immutable while raw data edits do not rerun construction checks.
ChildNode Remove delegates checked parent removal for Element, CharacterData
and DocumentType. Detached valid nodes are no-ops; unsupported receivers reject.
Removed nodes retain ownership, descendant links and data.
Document Doctype and immutable doctype Name/PublicId/SystemId feed the bounded
script metadata surface. Native values retain raw UTF-16 and case; removing or
adopting doctypes neither rewrites identifiers nor changes document mode.
CloneNode creates detached independent native node trees iteratively, preserving
node payloads, ordered element attributes and native Document mode. Deep clones
receive the cloned document as owner; parents and external script listeners
are not copied. Its bounded internal overload preflights traversal, attributes,
text work and cancellation before allocating copies.
Native TreeWalker provides live seven-direction traversal with node-type masks,
accept/skip/reject filters, reentrancy checks and retained root/current identity.
Internal navigation can share bounded work across calls and validate identity,
ownership and cancellation before publishing a result. Engine.Scripting also
supports callable NodeFilter values and objects with a dynamically read
`acceptNode` operation over its private primitive bridge; callback errors and
mutation are processed synchronously by the native traversal.

Native NodeIterator provides live previous/next traversal for the node types
represented by this subsystem, with the DOM `whatToShow` mask and optional
native accept/skip/reject filtering. A rejected or skipped node is omitted but
does not prune its descendants. Pre-removal pointer repair is integrated with
checked removal/replacement, moves/adoption, replace-all, text-content changes
and normalization; iterator registrations follow the root's current node
document. Internal traversal supports shared work limits and cancellation.
The native prerequisite adds operation-wide mutation preflight: an internal,
synchronous thread-owned `DomNodeIterator.BeginMutationPreflight` scope supplies
a per-operation maximum, the existing shared `TraversalWork`, and cancellation.
Registration/pruning, removal repairs (including active candidates), moves and
adoption are projected before any tree, data, ownership or cursor writes.
Insertion/replacement, fragment transfer, replace-all, textContent, title,
splitText and normalization use this projection. Normalization's existing
cancellation token also covers repair planning. Publication is a bounded,
callback-free commit after the final cancellation check; failure during
preflight leaves the original observable state intact.
Work charges include registry entries (even collected ones), pointer snapshots,
ancestry/child/sibling scans, projected list movement and publication. Tail
insertion avoids copying unchanged siblings; reverse normalization removals use
their already-known indices. Public native entry points retain their signatures
and do not acquire a new finite quota without the internal scope.
An additional internal traversal validator receives both the returned node and
the prospective reference node/before-pointer after filter mutation. It runs
before cursor publication; changing that prospective position during validation
is rejected. Existing native one-node precommit hooks remain compatible.
Bounded consumers must install the scope around callbacks as well as mutation
entry points, sharing the work object with traversal. Engine.Scripting now
installs this scope for iterator-aware script DOM calls and shares native work
with TreeWalker through its internal work adapter.
TreeWalker and NodeIterator are native APIs; Engine.Scripting exposes the
bounded TreeWalker and NodeIterator subsets, including shared callable/object
filters and prospective result/reference validation. Attribute,
CDATA, entity and notation node types have no native node representation here.

Mutable DOM objects are neither thread-safe nor IPC payloads. Events,
script MutationObserver and other observation kinds, remaining Range content mutation methods, shadow DOM,
namespace APIs, custom elements and generated Web IDL are deferred.
See the [HTML/DOM guide](../../../docs/html-dom.md).
The optional [scripting foundation](../../../docs/scripting.md) wraps a finite
title/ID/textContent subset without importing these nodes as CLR objects.

Official source: <https://dom.spec.whatwg.org/> (ID `dom`); HTML defines
additional element behavior. See the [standards workflow](../../../docs/standards.md).
