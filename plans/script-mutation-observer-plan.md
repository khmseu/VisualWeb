# Script Mutation Observer Plan

## Plan: Bounded Script Observer Delivery

Approved on 2026-12-06 as an increment of
[HTML/DOM completion Phase 3](html-dom-full-completion-plan.md).
Reuse native mutation observers and the private primitive bridge, with native
Promise FIFO notifications in existing finite host tasks. This does not add a
persistent HTML event loop or full Web IDL conformance.

All three bounded phases are complete and reviewed; see the
[completion report](script-mutation-observer-complete.md) for validation,
commit status and remaining boundaries.

### Phases

1. **Phase 1: Private notification scheduling**
   - **Objective:** Reserve shared microtask capacity before native writes,
     then commit a private callback or cancel an uncommitted reservation.
   - **Files:** [MicrotaskBindings](../src/Engine/Engine.Scripting/MicrotaskBindings.cs),
     [scheduler tests](../tests/Engine.Scripting.Tests/PrivateMicrotaskSchedulerTests.cs),
     [scripting guide](../docs/scripting.md) and subsystem README.
   - **Tests:** FIFO and intrinsic tampering; shared pending/total thresholds;
     cancellation, stale tokens, failure latching and task lifecycle.
   - **Steps:** Write failing contract tests; implement the shared private
     reservation facility; rerun focused and subsystem tests; validate and
     review before the commit gate. No page-facing observer API in this phase.

2. **Phase 2: Observer and record bindings**
   - **Objective:** Add branded script observers, options conversion and
     safe record snapshots using the existing native observer implementation.
   - **Files:** Engine.Scripting DOM bindings, host initialization, scripting
     tests and owning documentation; native observer integration as required.
   - **Tests:** Constructor and receiver errors, conversion order/defaulting,
     record fields and static NodeLists, node identity, callback ordering
     against Promise jobs, takeRecords/disconnect and private bridge safety.
   - **Steps:** Write focused failing cases; wire the private scheduler at
     mutation time with pre-write capacity checks; implement primitive-only
     facade and record transfer; validate and review before the commit gate.
     Do not publish an API with placeholder delivery semantics.

3. **Phase 3: Reentrancy and lifecycle integration**
   - **Objective:** Complete bounded callback reentrancy, transient cleanup,
     shared quotas and page task integration.
   - **Files:** Engine.Scripting and affected native DOM integration/tests;
     support inventory, deferred register and subsystem guides.
   - **Tests:** Creation-order notification snapshots, per-observer queue
     draining, callback mutations and later notification cycles, detached
     subtree observation, exact aggregate retention limits, cancellation,
     callback errors and transactional page publication.
   - **Steps:** Write missing behavior tests first; implement the smallest
     shared integration; rerun affected suites and native smoke checks;
     review and return to the commit gate.

### Approved bounds and assumptions

- Enable the API only for document hosts with microtasks enabled.
- At most 64 retained observers per host and 65,536 aggregate native record
  retention units; preflight these limits before native publication.
- Notification jobs share the existing 1,024 pending and 4,096 total
  microtask limits. DOM operations and callbacks share existing task budgets.
- Callback errors invalidate the task rather than implementing the standard's
  report-and-continue behavior; document this bounded deviation.
- Follow the cached DOM algorithm: sort the pending notification snapshot by
  observer creation index, but drain records and remove transients immediately
  before each observer's callback. TakeRecords does not clear transients.
- Never expose CLR callbacks/records or use a separate FIFO queue.

### Open questions

- Aggregate retention accounting and reservation integration were verified in
  [Phase 2](script-mutation-observer-phase-2-complete.md).
- Native Windows/arm64 evidence still requires the corresponding environments.
