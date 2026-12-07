# Frame Fragment Context Phase 2 Completion Report

## Phase 2 Complete: Recovery and Limits

Frame-context fragments now ignore InBody `frame` starts with a parse error
instead of inserting frame nodes. Tests verify formatting recovery, ignored
frame/frameset starts, exact parser limits, cancellation and ownership.
Document-mode behavior remains unchanged.

**Files created/changed:**

- [HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs),
  [FragmentTests](../tests/Engine.Html.Tests/FragmentTests.cs),
  [HTML README](../src/Engine/Engine.Html/README.md).
- [HTML/DOM guide](../docs/html-dom.md), [standards](../docs/standards.md),
  [detail plan](frame-fragment-context-plan.md), [overall plan](html-dom-full-completion-plan.md),
  this report, [current knowledge](../Kontext/Wissensstand.md) and
  [context history](../Kontext/Kontextprotokoll.md).

**Functions created/changed:** The InBody start-tag path ignores `frame` when
parsing fragments. Existing document-mode frame/frameset handling is preserved.

**Tests created:**

- ParseFragment_frameContextRecoversMisnestedFormattingWithinNodeLimit:
  correct partial formatting recovery at MaxNodes=6; failure at 5.
- ParseFragment_frameContextIgnoresFrameAndFramesetStartsWithinExactLimits:
  no frame/frameset nodes; success at MaxNodes=2 and MaxErrors=2,
  failure at 1 for either limit; cancellation and context-document ownership.

**Validation:**

- The ignored-start regression exposed incorrect frame insertion before the fix.
- A first broader correction failed two existing document-mode tests; narrowing
  it to fragment parsing preserved those tests and the approved scope.
- Implementation report: 115 fragment tests, all 7,923 HTML tests, solution
  build with zero warnings/errors and full format verification passed.
- Direct final serial solution run: **18,461 reported passes** in all 14 projects,
  including 7,923 HTML, 605 scripting and 1,459 browser cases.
- Command: `dotnet test VisualWeb.slnx --no-build --no-restore -m:1 -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`.
- Two browser skip notices still disagree with aggregate zero skips.
- SpecCache reported the HTML source Fresh; no refresh was required.
- No V8 production changes or new V8 smokes; no new Windows/arm64 evidence.

**Review Status:** APPROVED by direct review of the small connected diff.

**Remaining scope:** Phase 3 explicit Range fragment acceptance and inert-script
integration. Frameset/foreign contexts, frame loading/rendering and browsing
contexts remain unsupported.

**Git Commit Message:**

fix(html): ignore frame starts in fragments

Apply the InBody ignore rule to frame starts during fragment parsing while
preserving document-mode behavior. Verify formatting recovery, ignored starts,
exact node/error limits, cancellation and ownership.

Document the bounded recovery and remaining script integration scope.

Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
