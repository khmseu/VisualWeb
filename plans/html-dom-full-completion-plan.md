# HTML/DOM Full Completion Plan

## Plan: HTML/DOM and Adjacent Browser Support

Extend the previously completed bounded roadmap to cover all categories in the
[deferred register](html-dom-deferred.md), including adjacent browser and
platform systems. The user approved this scope and the ten-phase ordering on
2026-11-25. The order is a rough estimate of implementation ease, not measured
effort; prerequisites take precedence, and later design decisions are not
preapproved by this roadmap.

The register is not exhaustive. Finishing its entries is not by itself proof
of HTML/DOM conformance or of a complete browser. Phase 10 audits a pinned
standards baseline and records further gaps and evidence. The earlier
[common-support roadmap](whatwg-html-dom-completion-roadmap.md) remains the
record of its completed, bounded scope.

### Execution rules

- Within each phase, deliver small, independently testable increments in the
  stated order. For each increment: write focused failing tests, run them,
  implement the smallest correct change, and rerun them and affected suites.
  Do not leave a red/green cycle spanning phases.
- Before standards-dependent implementation, use the local spec cache and
  refresh missing or stale sources according to [standards guidance](../docs/standards.md);
  add manifest entries when new standards are directly used. Tests stay offline.
- Preserve explicit unsupported failures, resource and cancellation limits,
  script opt-in, renderer ownership, confinement, and existing trust boundaries.
  Do not weaken security policy to unblock a phase.
- Update the relevant guides, support inventory and deferred register with
  exact implemented scope and test evidence. Preserve pinned fixture families.
- Build the solution, run touched subsystem suites and verify formatting for
  code changes; before proposing a commit also run the solution test suite.
  Run applicable native smoke checks and record target-platform evidence and
  gaps; do not infer Windows or arm64 results from Linux x64.
- These are workstreams, not single commits. Before large cross-cutting changes,
  specify and review their ownership, scheduling, security and failure model.

### Phases

1. **Phase 1: Remaining parser recovery** — HDF-011; lower estimated effort.
   - **Objective:** Remove remaining non-foreign-content tree-construction
     failures one algorithm at a time, retaining correct recovery and limits.
   - **Status:** In progress. Table-text foster insertion into a later open
     template and into the preceding open-stack element after a parser callback
     detaches the open table have been implemented. Fostered text under a
     document parent is discarded. In-body table-structure starts inside
     selects and select fragments are ignored with a parse error; unmatched
     structure ends use generic in-body recovery there. Early document modes
     now process table-structure starts and ends through their existing
     mode-specific rules, including head-noscript recovery with scripting
     disabled. After-body and after-after-body table tokens reenter in-body
     processing. In frameset, after-frameset and after-after-frameset modes,
     table and structure tokens, and `svg`/`math` starts, are diagnosed and
     ignored without constructing foreign content. Column-group fragments also
     ignore `svg`/`math` starts when the current node is not a `colgroup`.
     In-body select and input starts respect scope boundaries and the select
     fragment context, retaining the separate in-table hidden-input rule.
     Select ends use scope-based in-body recovery with implied end tags;
     non-boundary special elements do not block closure.
     In-body option starts use scoped implied-end recovery and formatting
     reconstruction, including fragments and fostered selects.
     Optgroup starts use their distinct scoped implied-end and diagnostic rule,
     preserving open groups when no select is in scope.
     In-body `hr` starts close paragraphs before scope-sensitive select
     recovery, including fragment and foster-parented paths.
     Option and optgroup ends use generic in-body recovery, including implied
     ends, special-element barriers and select fragments.
     The generic end-tag path generates implied ends for other matching
     ordinary elements before its misnesting check.
     Non-heading block and button ends also generate implied ends before the
     misnesting check. Heading ends close the nearest in-scope heading after
     implied ends, diagnosing name mismatches or remaining descendants.
     `li`, `dd` and `dt` ends generate implied ends except for their target
     before checking remaining descendants.
     `body` and `html` ends diagnose open-stack elements outside the allowed
     set before changing insertion modes.
     In-body `base`, `basefont`, `bgsound`, `link` and `meta` starts use
     in-head insertion without active-formatting reconstruction.
     Other unsupported paths remain. Source audits on 2026-12-13 found no
     reachable supported HTML-only input for the explicit table-mode,
     foster-parent or active-form-pointer adoption fallbacks under the current
     token-mode and open-stack invariants. HDF-011 remains open for broader
     inventory or a representative regression.
     On 2026-12-07 the user approved a narrow exception for `frame` fragment
     contexts only; the [detail plan](frame-fragment-context-plan.md) covers
     native parsing, recovery/limits and existing Range fragment integration.
     [Native context Phase 1](frame-fragment-context-phase-1-complete.md) is
     implemented and validated, as is
     [recovery/limits Phase 2](frame-fragment-context-phase-2-complete.md).
     [Explicit Range integration Phase 3](frame-fragment-context-phase-3-complete.md)
     is also reviewed and validated; the bounded
     [frame-fragment plan is complete](frame-fragment-context-complete.md).
     No frame browsing/rendering is added.
   - **Files:** [Engine.Html](../src/Engine/Engine.Html/),
     [Engine.Dom](../src/Engine/Engine.Dom/),
     [HTML tests](../tests/Engine.Html.Tests/) and
     [DOM tests](../tests/Engine.Dom.Tests/).
   - **Tests:** Table foster-parent starts and insertion locations, fragment
     contexts, exact limits and cancellation; applicable whole pinned fixture
     families.
   - **Steps:** Inventory the remaining explicit failures and relevant fixture
     cases; implement each supported HTML recovery path with the shared TDD
     cycle. Keep foreign-content and frameset contexts for their later phases;
     only the separately approved `frame` fragment context is promoted here.

2. **Phase 2: Parent-context markup** — HDF-015; lower estimated effort.
   - **Objective:** Add `outerHTML` and `insertAdjacentHTML()` with correct
     parent/context selection, fragment parsing and checked multi-node mutation.
   - **Status:** Bounded `outerHTML` and `insertAdjacentHTML()` are implemented
     for the supported HTML-only parser/serializer subset. DOMException brands,
     Trusted Types, sanitization, custom-element reactions and unsupported
     parser contexts remain deferred; this is not full API conformance.
   - **Files:** Engine.Html, Engine.Dom,
     [Engine.Scripting](../src/Engine/Engine.Scripting/), their test projects,
     and the HTML/DOM and scripting guides.
   - **Tests:** Detached, document and fragment parents; all insertion
     positions; conversion/receiver errors, context-sensitive serialization,
     inert inserted scripts, limits, cancellation and atomic failure.
   - **Steps:** Test and add shared checked insertion/replacement primitives;
     expose each API separately with the shared TDD cycle. Preserve the
     existing `innerHTML` behavior and explicitly reject unsupported contexts.

3. **Phase 3: Live DOM inspection and mutation** — HDF-002; medium to high.
   - **Objective:** Implement traversal interfaces first, then ranges and
     mutation observers, including their live mutation semantics.
   - **Status:** Implemented bounded script-facing TreeWalker over
     native DomTreeWalker, with all seven navigation methods, readonly
     root/whatToShow/filter and settable currentNode. Filters accept null,
     callable functions and callback-interface objects with dynamically read
     `acceptNode`; callback invocation, unsigned-short return conversion,
     skip/reject behavior, mutation, reentrancy, exception propagation and
     identity are bounded through the private primitive-only bridge. Limits are
     1,024 retained walkers/host, 8,192 native traversal work/call, 65,536
     shared work/task, 4,096 shared DOM bridge/callback operations/task and
     1,024 node-wrapper identities/host. Ownership, cancellation, timeout,
     failure latching and atomic cursor publication apply. Native
     DomNodeIterator supports filtered previous/next traversal and live
     pre-removal pointer repair for supported node types. The native prerequisite
     now stages operation-wide registration/pruning, adoption and mutation
     repairs before any writes, including normalization, replace-all, fragment
     transfer, nested template contents, title/textContent and splitText.
     An internal synchronous thread-owned scope supplies per-operation and
     shared traversal work/cancellation. The current increment adds the
     script-facing NodeIterator: readonly root/referenceNode/pointerBeforeReferenceNode/
     whatToShow/filter, nextNode/previousNode and no-op detach. Both skip/reject
     omit candidates without pruning descendants. It reuses the private filter
     invoker and installs native mutation scopes through nested script callbacks.
     Prospective validation reserves result/reference identities before cursor
     publication. Limits are 1,024 iterators/host separately from walkers,
     8,192 units/navigation and per native mutation/registration operation,
     65,536 task-shared units across both traversals, registry work and
     iterator-aware mutations, plus existing callback/text/identity budgets.
     Creation charges registration work; caught failures inside callbacks
     prevent publication and latch task failure. Disposal clears host retention.
     The native live Range foundation now also supports atomic node/content
     selection, before/after boundaries, cloning, common-ancestor lookup and
     point/intersection queries, Text-only stringification and transactional
     native `DeleteContents`, `InsertNode`, `CloneContents`, `ExtractContents`
     and `SurroundContents` over represented node types.
     Cloning returns detached partial-ancestor and contained-subtree copies,
     including template contents; contained doctypes are rejected. Extraction
     moves fully contained nodes, copies partial boundary structure and repairs
     live ranges and iterators transactionally.
     Insertion preflights Text splits, node moves, fragments and live repairs
     together before publishing. The bounded
     script binding exposes the `Range()` constructor and `document.createRange`,
     live endpoint/collapsed/common-ancestor properties, supported boundary
     setters/selection, collapse/comparison, clone/no-op detach, point/
     intersection queries, `toString`, `deleteContents`, `insertNode`, `cloneContents`, `extractContents`, `surroundContents`, `createContextualFragment` and constants. Deletion
     reserves its resulting identity and checks edited CharacterData storage
     before native commit. Insertion checks source/destination capacity, Text
     split storage and projected endpoint identity before native commit. Content
     cloning checks copied payload, work and result identity before publication.
     Extraction reserves the fragment and projected boundaries together and
     checks partial-copy payloads before the native commit.
     Contextual fragments use bounded context-sensitive HTML parsing with inert
     inserted scripts; Trusted Types and custom-element reactions stay deferred.
     Native `SurroundContents` composes extraction, wrapper replacement,
     insertion and selection in one mutation plan, rejecting partial non-Text
     containment. Unlike sequential standard steps, later hierarchy failures
     leave the original tree and cursors unchanged. Script surrounding checks
     copied payloads, source and projected destination capacity, Text split
     storage and boundary identity before commit.
     Stringification uses the
     shared traversal/text budgets and a 65,536 UTF-16-unit output limit. It shares operation-wide cancellable
     mutation preflight and wrapper identity/ownership guards. Other Range
     operations and DOMException objects remain deferred; the bounded observer
     increment is described below.
     See the cached DOM Standard
     [Traversal](../specs/cache/dom.html#traversal),
     [NodeFilter](../specs/cache/dom.html#interface-nodefilter),
     [TreeWalker](../specs/cache/dom.html#interface-treewalker) and
     [NodeIterator](../specs/cache/dom.html#interface-nodeiterator), and
     [Range](../specs/cache/dom.html#interface-range).
   - **Files:** Engine.Dom, Engine.Scripting, their test projects and guides.
   - **Tests:** Traversal filtering and mutation; live-range boundary repair;
     observer ordering, microtask delivery and disconnection; wrapper identity,
     ownership, cancellation and exact work/queue limits. The bounded
     TreeWalker increment covers callable/object callback invocation and
     conversion, mask/skip/reject behavior, live mutation, caught exceptions,
     reentrancy, ownership, identity, work/callback and retention limits,
     cancellation, timeout, failure latching and atomic cursor publication.
     Native NodeIterator tests cover filtering, mutation repair, reentrancy,
     work limits and cancellation. Native prerequisite tests exercise every
     work-failure boundary across applicable mutation paths, registry pruning/
     membership and ownership atomicity, cancellation, shared/per-operation
     budgets and prospective cursor validation in both directions.
     Script NodeIterator regressions cover supported nodes/masks, callable/
     object filters and conversion mutation, live removal/replacement/moves/
     normalization, adoption, exact exceptions/reentrancy, brands/privacy,
     shared exact registration/traversal/mutation/callback quotas, atomic
     failure, cancellation/deadline, identity publication and cleanup.
     Native Range tests cover boundary validation/order, selection and
     before/after offsets, detached roots and doctype cases, UTF-16 point
     queries, common ancestors/intersections, independent live clones and
     Text stringification, native content cloning and extraction, content deletion and insertion, live repair and atomic work failures,
     exact work failure boundaries, cancellation and atomicity. Script Range
     tests cover constructor/defaults, Web IDL conversion/branding, selection,
     point/intersection/root semantics, clone independence/live repair,
     endpoint identity/ownership, stringifier brands, UTF-16 and output limits,
     deletion/insertion/content cloning and extraction, iterator/range repair, atomic identity/storage/work failures,
     exact shared Range/NodeIterator work,
     cancellation, atomic failure, retention and disposal.
   - **Steps:** The bounded TreeWalker filter increment, native NodeIterator
     repair prerequisite and bounded script NodeIterator are implemented.
     The native and bounded script Range foundations—including boundary/
     selection/point inspection, clone/detach, stringification and live mutation repair—are
     implemented with shared mutation preflight. Native and bounded script
     `deleteContents`, `insertNode`, `cloneContents`, `extractContents`,
     `surroundContents` and script `createContextualFragment` are implemented.
     Native `DomStaticRange` stores immutable points and checks current validity;
     the bounded script `StaticRange` exposes immutable points and collapsed
     state with separate retention and ownership limits. Native validity and
     full prototype inheritance are not exposed. The native-only
     `DomAttributeObserver`, `DomCharacterDataObserver` and
     `DomChildListObserver` support bounded native direct-target attribute,
     CharacterData and child-list records, respectively. Child-list records use
     the transaction-local journal to preserve grouping/order and are atomically
     preflighted with tree, data and cursor changes. Script mutation work is
     bounded independently of live cursor existence; journal appends are lazy,
     and scans/removal shifts are charged before projected writes. Fragment
     journal drains are linear; physical drains consume a prefix and select
     affected cursor states once while preserving per-removal repair order.
     Fragment destination insertion is block-based. Range insertion journals
     its explicit removal before pre-insert snapshots.
     The new native `DomMutationObserver` prerequisite registers once per
     direct target and projects attribute, CharacterData and child-list records
     into one ordered queue. Transaction publication follows interleaved
     logical journal entries through normalization, Range, fragment and move
     operations; per-type observer queues remain independent. Old values are
     opt-in, publication remains all-or-nothing, and existing work, cancellation,
     ownership and caught-quota failure behavior is preserved. This native
     prerequisite alone does not schedule script delivery. Other Range content operations,
     remaining Range members and full observer integration require separate
     increments; no full Range or DOM conformance is claimed.
     Native direct-target registrations now optionally select record kinds,
     exact stored attribute names and independent attribute/CharacterData old
     values. Filters are copied and bounded; invalid or cancelled replacement
     preserves options and queued records. Legacy registration remains unchanged.
     Namespaces and full observer conformance remain deferred.
     The unified native observer now has an explicit per-observer notification
     checkpoint, separate from `TakeRecords`, with a cancellable, atomic queue
     snapshot/drain even when empty. The mutation journal now
     exposes chronological projected parent-to-root ancestry at removal,
     insertion and record points, including suppressed removals; observer
     preflight consumes events in that stream. Replacement,
     fragment drain, replace-all and normalization use this representation, as
     does the prior Range extraction increment. The unified observer supports
     bounded native subtree matching and transactional transient
     registration projection from removal events, with source-deduplication,
     per-observer record deduplication and independent old-value/filter
     selection. `TakeRecords` preserves transients; checkpoint, disconnect
     and reobserve perform the appropriate cleanup. Attributes use the same
     matching outside mutation plans.
     The [approved script-observer increment](script-mutation-observer-plan.md)
     adds branded MutationObserver/MutationRecord facades only for document
     hosts with microtasks. Script-originated bridge mutations queue private
     Promise-FIFO notifications, with creation-order pending snapshots and
     per-observer record/transient drains. Native groups enforce 64 lifetime
     observers and 65,536 aggregate retained units; pre-write scheduling
     guards and existing task budgets apply. Callback failures invalidate the
     task instead of implementing report-and-continue. The reviewed lifecycle
     increment adds trusted native tasks and real parser continuation intervals:
     notifications run after native publication and before later script/readiness
     checkpoints under the same deadline and task budgets. Whole-plan identities,
     linked caller cancellation and projected ownership of new and queued records
     are checked before publication. Retained event-listener cycles drain before
     repaint; browser-owned form state does not fabricate DOM records.
     Native form-state/input semantics remain in Phase 4. Unscoped native
     mutations retain records but do not automatically enqueue script delivery;
     no full conformance is claimed.
     Range extraction now journals recursive temporary subfragments and their
     insertion into partial ancestor clones in logical order, independently of
     physical staging. The bounded set above does not claim complete chronology
     for all DOM algorithms.

4. **Phase 4: Reveal and form interaction** — HDF-014 and HDF-013; high.
   - **Objective:** Add hidden-until-found ancestor reveal and `beforematch`,
     then consistent script-visible form state and activation events/defaults.
   - **Files:** [Browser](../src/Apps/VisualWeb.Browser/),
     [PageRendering](../src/Apps/VisualWeb.PageRendering/), Engine.Scripting,
     [Engine.Layout](../src/Engine/Engine.Layout/),
     [IPC](../src/Ipc/), and relevant test projects.
   - **Tests:** Reveal ordering, cancellation, fragment/find triggers and
     retained repaint; edited values and control identity across mutations;
     click/submit/reset/input/change ordering, prevention, stale or removed
     controls, and local/process parity.
   - **Steps:** Define a bounded reveal trigger and event/render sequence; add
     stable control identities and value reconciliation; implement event and
     default actions incrementally. Never use stale control snapshots.

5. **Phase 5: Namespaces and foreign content** — HDF-005; high.
   - **Objective:** Deliver namespace-preserving DOM nodes/attributes and
     bounded HTML foreign-content parsing; separately scope SVG/MathML styling,
     layout and rendering.
   - **Status:** The bounded inline SVG/MathML parser and native namespace
     identity slice is implemented for ordinary in-body content and SVG/MathML
     context fragments. Table/foster-parent and template integration, general
     DOM namespace APIs, CSS namespace selectors, foreign-element layout and
     rendering remain unsupported; layout fails explicitly for foreign
     namespaces.
   - **Files:** Engine.Dom, Engine.Html,
     [Engine.Css](../src/Engine/Engine.Css/), Engine.Layout,
     [Engine.Paint](../src/Engine/Engine.Paint/) and their tests/guides.
   - **Tests:** Namespace identity, attribute/name adjustment, integration
     points and breakout, fragment contexts and complete pinned tree families;
     separate rendering and unsupported-feature tests.
   - **Steps:** Design and test namespace-aware DOM storage first; implement
     parser algorithms and bindings; then scope and implement rendering without
     treating successful parsing as rendering support.

6. **Phase 6: Web IDL and web components** — HDF-003 and HDF-001; high.
   - **Objective:** Establish reusable Web IDL binding machinery and complete
     the planned shadow-tree, slotting and custom-element lifecycle work.
   - **Files:** Engine.Scripting, Engine.Dom, Engine.Css, their test projects
     and scripting/HTML/DOM guides.
   - **Tests:** Conversion and exception ordering, prototype/brand/identity
     behavior, shadow ownership, slot assignment, event retargeting, style
     scoping and custom-element reaction ordering.
   - **Steps:** Inventory interfaces and specify binding generation or shared
     handwritten infrastructure; migrate/add interfaces incrementally. Then
     implement shadow roots, slots and reactions with integrated tree, event and
     style tests. No CLR DOM objects cross the script boundary.

7. **Phase 7: Resource policy and script scheduling** — HDF-008 and HDF-010; very high.
   - **Objective:** Extend resource loading through reviewed Fetch/CSP and
     cross-origin policy, then support external async/defer and module graphs.
   - **Files:** [Engine.Net](../src/Engine/Engine.Net/), Browser,
     PageRendering, Engine.Scripting, IPC and corresponding tests/guides.
   - **Tests:** Redirect and origin policy, CSP and credentials, concurrent
     fetching, async completion order, deferred/module document order,
     imports, cancellation, deadlines and failed-navigation publication.
   - **Steps:** Agree a broker/security design and implement policy in bounded
     increments; introduce concurrent source requests and an event-loop/task
     model sufficient for scheduling; add classic and module loading without
     weakening current confinement or resource checks.

8. **Phase 8: Frames, workers and storage** — HDF-004 and HDF-009; very high.
   - **Objective:** Add nested browsing contexts, then isolated workers,
     service-worker lifecycle and storage with explicit persistence policy.
   - **Files:** Browser, PageRendering, Engine.Net, Engine.Scripting, IPC,
     [Platform](../src/Platform/) and relevant test projects.
   - **Tests:** Frame origin/isolation and navigation lifecycle, process
     failures and cleanup; worker isolation/cancellation; service-worker
     lifecycle and storage origin partitioning, quotas and persistence.
   - **Steps:** Review frame ownership and process/isolation design; implement
     frame loading and navigation using Phase 7 policy. Define worker execution
     and storage guarantees before adding dedicated workers, service workers
     and persistence in independently tested increments. Plugin behavior
     requires its own safety and support decision.

9. **Phase 9: Graphics and media** — HDF-006 and HDF-007; very high.
   - **Objective:** Add bounded Canvas APIs, followed by media playback and
     resource lifecycle; separately decide WebGL/WebGPU scope and guarantees.
   - **Files:** Engine.Paint, Engine.Scripting, Engine.Net, PageRendering,
     Platform backends, relevant tests and platform guides.
   - **Tests:** Pixel/serialization semantics, graphics resource limits and
     disposal, media loading and state transitions, cancellation, backend
     failure and native target behavior.
   - **Steps:** Specify canvas ownership and raster budgets, then implement
     and test bounded interfaces; choose supported media backends/codecs and
     security/resource policies before playback increments. Assess advanced
     graphics separately rather than implying it from Canvas support.

10. **Phase 10: Accessibility and completion audit** — HDF-012; very high.
    - **Objective:** Deliver platform accessibility integration and establish
      what remains before claiming conformance against a pinned baseline.
    - **Files:** Platform backends, Browser, PageRendering, engine semantic
      mapping, relevant test projects, [standards inventory](../docs/standards.md)
      and the deferred register.
    - **Tests:** Accessible tree/name/state mappings, updates and actions,
      process ownership and native platform integrations; offline conformance
      suites and regression cases for gaps found by the audit.
    - **Steps:** Specify platform APIs and semantic mappings; implement and
      validate supported targets incrementally. Pin relevant HTML/DOM and
      adjacent standards revisions, inventory normative requirements against
      implementation and test evidence, add uncovered work to the register,
      and address or explicitly report all remaining gaps. Full conformance
      must not be claimed without evidence.

### Open questions and assumptions

- Exact budgets, compatibility targets, and completion baseline require
  phase-specific decisions; the roadmap does not approve security changes.
- Order is approximate: shared event-loop, broker, namespace, native backend,
  or accessibility prerequisites may require independently approved
  reordering. Independent increments can be tackled earlier when truly easier.
- Broad standards and platform coverage may reveal additional work not listed
  in the original 15 entries; record and prioritize it rather than silently
  calling the browser complete.
- Native Windows, Linux x64/arm64 and target accessibility/media validation
  require suitable environments and separately recorded evidence.
