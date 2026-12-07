# Script Mutation Observer Phase 3 Completion Report

## Phase 3 Complete: Reentrancy and Lifecycle Integration

Trusted native DOM actions and real parser continuation intervals now deliver
observer notifications after native publication, under the existing shared task
deadline and budgets. Retained event-listener cycles drain before repaint.
Browser-owned form state does not fabricate DOM mutations.

**Files created/changed:**

- [host](../src/Engine/Engine.Scripting/V8ScriptHost.cs),
  [DOM bindings](../src/Engine/Engine.Scripting/DomBindings.cs) and
  [scripting README](../src/Engine/Engine.Scripting/README.md).
- [mutation plan](../src/Engine/Engine.Dom/DomMutationPlan.cs),
  [observer group](../src/Engine/Engine.Dom/DomMutationObserverGroup.cs),
  [mutation budgets](../src/Engine/Engine.Dom/DomNodeIterator.cs),
  [elements](../src/Engine/Engine.Dom/DomElement.cs),
  [attribute observer](../src/Engine/Engine.Dom/DomAttributeObserver.cs),
  [CharacterData observer](../src/Engine/Engine.Dom/DomCharacterDataObserver.cs),
  [child-list observer](../src/Engine/Engine.Dom/DomChildListObserver.cs),
  [unified observer](../src/Engine/Engine.Dom/DomMutationObserver.cs) and
  [DOM README](../src/Engine/Engine.Dom/README.md).
- [parser](../src/Engine/Engine.Html/HtmlParser.cs),
  [HTML README](../src/Engine/Engine.Html/README.md),
  [inline page integration](../src/Apps/VisualWeb.PageRendering/InlinePageScripts.cs)
  and [PageRendering README](../src/Apps/VisualWeb.PageRendering/README.md).
- [script observer tests](../tests/Engine.Scripting.Tests/ScriptMutationObserverTests.cs),
  [parser tests](../tests/Engine.Html.Tests/TreeTests.cs),
  [inline page tests](../tests/VisualWeb.Browser.Tests/InlineScriptTests.cs) and
  [retained event tests](../tests/VisualWeb.Browser.Tests/ButtonClickEventTests.cs).
- [DOM guide](../docs/html-dom.md), [scripting guide](../docs/scripting.md),
  [browser guide](../docs/browser-shell.md), [standards](../docs/standards.md),
  [deferred register](html-dom-deferred.md), [overall plan](html-dom-full-completion-plan.md),
  [observer plan](script-mutation-observer-plan.md), this report,
  [completion report](script-mutation-observer-complete.md) and both
  [current knowledge](../Kontext/Wissensstand.md) /
  [history](../Kontext/Kontextprotokoll.md) records.

**Functions created/changed:**

- ExecuteTrustedNativeMutation and active-task/reentry guards.
- MutateNative, shared native checkpoints and private notification controller.
- Complete-plan record identity/storage staging and projected ownership checks
  for both new and already queued records, including record-free adoption.
- Native text/work/failure hooks, with distinct caller cancellation linked
  through native work and notification checkpoints.
- Parser native intervals separated from script callbacks.

**Tests created/changed:** 30 additional cases: 19 scripting, one HTML and ten
browser cases. They cover publication timing, FIFO, shared exact quotas,
identity atomicity, caught failures, reentry, nested cancellation, deadlines,
transient cleanup, parser/classic/module/readiness ordering, retained events
and transactional page preservation in local and process modes.

**Validation:**

- Failing-then-passing regressions cover partial identity consumption, ignored
  caller cancellation, caught native quota errors and both projected ownership
  cases. Earlier completed native operations remain preserved.
- Final implementation reports: solution build with zero warnings/errors,
  full format verification, local and required-confined V8 smokes passed.
- Direct final solution run passed all 14 projects: **18,457 reported passes**,
  including 337 DOM, 7,919 HTML, 605 scripting and 1,459 browser cases.
- Command: `dotnet test VisualWeb.slnx --no-build --no-restore -m:1 -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`.
  Projects and test collections were serialized; no production deadlines or
  confinement guarantees were weakened.
- Six earlier default-parallel browser deadline/load-wait failures remain
  recorded in the context history. The final serial solution run had no failures.
- Two browser skip notices still disagree with the aggregate zero skips.
- No native Windows/arm64 validation was obtained.

**Review Status:** APPROVED after fixing complete-plan reservation, linked
cancellation and projected ownership of both new and queued records.

**Remaining scope:** Full observer/Web IDL conformance, persistent HTML event
loop and native DOM-backed form/input semantics. Unscoped library writes retain
records without automatically scheduling JavaScript. Callback exceptions
intentionally invalidate the task; native actions do not provide whole-action
rollback.

**Git Commit Message:**

feat(scripting): integrate native observer tasks

Deliver bounded observer notifications after trusted native actions and parser
intervals, sharing the existing Promise FIFO, task deadline and resource budgets.
Keep native publication separate from script execution and preserve retained
event checkpoints and transactional page publication.

Preflight complete-plan identities and projected ownership of new and queued
records before writes. Link nested caller cancellation and latch caught native
quota failures. Add focused lifecycle and atomicity regressions and document
the remaining native form-state and full-conformance boundaries.

Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
