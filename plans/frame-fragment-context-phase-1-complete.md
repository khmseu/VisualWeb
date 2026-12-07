# Frame Fragment Context Phase 1 Completion Report

## Phase 1 Complete: Native Parser Context

HTML `frame` elements are now accepted as fragment parsing contexts, reusing
the existing Data tokenizer and bounded InBody rules. Fragment nodes retain
the context document as owner, and parsing does not modify the context element.
This does not add frame loading, rendering or browsing contexts.

**Files created/changed:**

- [HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs),
  [HTML README](../src/Engine/Engine.Html/README.md),
  [FragmentTests](../tests/Engine.Html.Tests/FragmentTests.cs).
- [Range negative fixture](../tests/Engine.Scripting.Tests/DomRangeBindingTests.cs)
  and [innerHTML negative fixture](../tests/Engine.Scripting.Tests/InnerHtmlTests.cs).
- [HTML/DOM guide](../docs/html-dom.md), [standards](../docs/standards.md),
  [deferred register](html-dom-deferred.md), [overall plan](html-dom-full-completion-plan.md),
  [detail plan](frame-fragment-context-plan.md) and this report.
- [Observer completion status](script-mutation-observer-complete.md),
  [current knowledge](../Kontext/Wissensstand.md) and
  [context history](../Kontext/Kontextprotokoll.md), including the prior push
  confirmation and this increment's approval and validation.

**Functions created/changed:**

- ParseFragment's unsupported-context gate no longer rejects `frame`.
  No tokenizer, insertion-mode, bridge or browser behavior was added.

**Tests created/changed:**

- ParseFragment_frameContextParsesTextIntoContextOwnedFragment.
- ParseFragment_frameContextParsesOrdinaryMarkupWithoutMutatingContext.
- Existing Range and innerHTML unsupported-context tests now use the still
  unsupported `frameset`, preserving their negative and atomicity assertions.

**Validation:**

- Both new native tests failed with UnsupportedHtmlException before the change.
- Focused tests and all 7,921 HTML tests passed.
- First serial solution run failed exactly two scripting tests whose fixtures
  still expected `frame` to be unsupported. These were corrected, not suppressed.
- Fresh solution build passed with zero warnings/errors; both corrected
  scripting regressions and full formatting verification passed directly.
- Final direct serial solution run passed all 14 projects:
  **18,459 reported passes**, including 7,921 HTML, 605 scripting and 1,459 browser.
- Command: `dotnet test VisualWeb.slnx --no-build --no-restore -m:1 -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1`.
- Two browser skip notices still disagree with aggregate zero skips.
- HTML cache was under 30 days old when implementation began.
- No V8 production changes; V8 smokes were not rerun for this native parser
  and test-fixture increment. No new Windows/arm64 target evidence.

**Review Status:** APPROVED by direct review of the small connected diff and
coupled fixture corrections.

**Remaining scope:** Phase 2 recovery/limits/cancellation regressions and
Phase 3 explicit Range fragment acceptance/inert-script integration tests.
`frameset`, SVG and MathML contexts remain unsupported.

**Git Commit Message:**

feat(html): support frame fragment contexts

Accept frame contexts through the existing Data tokenizer and bounded
in-body fragment rules without adding frame loading or rendering.
Verify text, markup, ownership and context nonmutation.

Keep frameset and foreign contexts unsupported, update coupled negative
script fixtures, and document the approved scope and validation.

Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
