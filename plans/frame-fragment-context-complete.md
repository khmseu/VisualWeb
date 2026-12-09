# Completing Frame Fragment Context Support

## Plan Complete: Bounded Frame Fragment Parsing

The three approved phases are implemented, reviewed and validated. HTML `frame`
elements can be fragment contexts, using bounded Data/InBody rules and existing
Range integration. Fragment recovery ignores frame starts, ownership and exact
parser limits are preserved, and inserted scripts remain inert.

### Phases Completed: 3 of 3

1. [Native parser context](frame-fragment-context-phase-1-complete.md),
   committed and pushed as `3c2953ee`.
2. [Recovery and limits](frame-fragment-context-phase-2-complete.md),
   committed and pushed as `e6388617`.
3. [Existing script integration](frame-fragment-context-phase-3-complete.md),
   reviewed and validated; awaiting commit.

### All Files Created/Modified

- [HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs),
  [HTML README](../src/Engine/Engine.Html/README.md),
  [scripting README](../src/Engine/Engine.Scripting/README.md).
- [FragmentTests](../tests/Engine.Html.Tests/FragmentTests.cs),
  [DomRangeBindingTests](../tests/Engine.Scripting.Tests/DomRangeBindingTests.cs),
  [InnerHtmlTests](../tests/Engine.Scripting.Tests/InnerHtmlTests.cs).
- [HTML/DOM guide](../docs/html-dom.md), [scripting guide](../docs/scripting.md),
  [standards](../docs/standards.md), [deferred register](html-dom-deferred.md),
  [overall plan](html-dom-full-completion-plan.md),
  [detail plan](frame-fragment-context-plan.md),
  [Phase 1 report](frame-fragment-context-phase-1-complete.md),
  [Phase 2 report](frame-fragment-context-phase-2-complete.md),
  [Phase 3 report](frame-fragment-context-phase-3-complete.md), this report.
- [Observer completion status](script-mutation-observer-complete.md) was
  reconciled with the prior push;
  [current knowledge](../Kontext/Wissensstand.md) and
  [context history](../Kontext/Kontextprotokoll.md) preserve approvals,
  validation and commit status.

### Key Changes

- Remove only `frame` from the unsupported fragment-context gate.
- Ignore InBody frame starts during fragments, preserving document-mode behavior.
- Reuse existing Range context selection, primitive bridge and inert-script policy.

### Test Coverage

- Six new focused cases: two native context, two recovery/limit/cancellation
  and two Range integration cases.
- Exact node boundaries: success at 6/failure at 5 for formatting recovery;
  success at 2/failure at 1 for ignored-start recovery. Error boundary: 2/1.
- Existing unsupported-context fixtures moved to still-unsupported `frameset`.
- Final direct serial solution: 18,463 reported passes in all 14 projects.
- Build, required formatting and both local/required-confined V8 smokes passed.
- Earlier coupled negative fixtures, overbroad document-mode correction and
  vendored formatting diagnostics are documented in the phase reports.
- Two browser skip notices remain inconsistent with aggregate zero skips;
  no new Windows/arm64 target guarantees.

### Next Steps and Boundaries

- Commit the final integration increment before proceeding.
- Continue the approved overall completion plan through another separately
  scoped increment.
- Frameset, SVG and MathML fragment contexts remain unsupported. No frame
  loading, rendering, browsing contexts, new script scheduling or resource
  loading was added. This exception does not complete HDF-011 or HTML/DOM.
