# Frame Fragment Context Phase 3 Completion Report

## Phase 3 Complete: Existing Script Integration

Two focused Range.createContextualFragment tests verify frame-context recovery,
document ownership, detached/transfer identity and unchanged context nodes.
Inline and external script elements remain inert after insertion into the
connected document. Frameset, SVG and MathML contexts still fail explicitly.

**Files created/changed:**

- [Range tests](../tests/Engine.Scripting.Tests/DomRangeBindingTests.cs),
  [scripting guide](../docs/scripting.md),
  [scripting README](../src/Engine/Engine.Scripting/README.md),
  [standards](../docs/standards.md).
- [Detail plan](frame-fragment-context-plan.md),
  [overall plan](html-dom-full-completion-plan.md),
  [deferred register](html-dom-deferred.md), this report,
  [completion report](frame-fragment-context-complete.md),
  [current knowledge](../Kontext/Wissensstand.md) and
  [context history](../Kontext/Kontextprotokoll.md).

**Functions created/changed:** No production functions changed. The existing
Range bridge and Phase 1/2 parser behavior already satisfy this bounded scope.

**Tests created:**

- ContextualFragmentUsesFrameContextAndPreservesOwnershipAndTreeIdentity.
- ContextualFragmentFrameScriptsStayInertAfterInsertionAndForeignContextsStayUnsupported.

**Validation:**

- Test-first integration was already green; no artificial red/green production
  cycle or new bridge shape. Tests use supported navigation properties.
- Both focused tests and all 607 scripting tests passed.
- Solution build passed with zero warnings/errors according to the report.
- Local and required-confined V8 smokes passed according to the report.
- Initial broad formatting reported 133 unrelated vendored diagnostics;
  the required direct `dotnet format VisualWeb.slnx --verify-no-changes --no-restore --exclude third_party`
  passed. Vendored files were not changed.
- Direct final serial solution: **18,463 reported passes** in all 14 projects,
  including 7,923 HTML, 607 scripting and 1,459 browser cases.
- Command: `dotnet test VisualWeb.slnx --no-build --no-restore -m:1 -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`.
- Two browser skip notices still disagree with aggregate zero skips.
- SpecCache reported HTML, DOM and Web IDL Fresh.
- No new native Windows/arm64 target evidence.

**Review Status:** APPROVED by direct review of the small connected test/doc diff.

**Git Commit:** `b91bd609` (`test(scripting): verify frame contextual fragments`),
pushed to `main`.

**Remaining scope:** No outstanding phases in this bounded plan. Frameset/
foreign contexts, frame loading/rendering and browsing contexts remain outside
the approved exception; this is not full HTML/DOM or Range conformance.

**Git Commit Message:**

test(scripting): verify frame contextual fragments

Verify Range frame-context recovery, document ownership, detached transfer
identity and unchanged context nodes through the existing bridge.
Confirm inline/external scripts stay inert after insertion and unsupported
frameset/foreign contexts still fail.

Document the completed bounded frame-fragment scope and validation.

Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
