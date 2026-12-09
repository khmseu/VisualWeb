# Fostered Element with Document Parent

## Plan: Keep Unsupported Fostered Elements Detached

Approved on 2026-12-09 as a bounded HDF-011 parser increment. If a parser
callback moves an open table under the Document, a newly created element later
fostered relative to that table must not be appended to the stale open-stack
parent. The refreshed HTML algorithm returns without insertion when the
adjusted target is a Document that already has an element child, but creates
the detached element using that target Document's node document.

### Phase 1: Regression, narrow fix and validation

- **Objective:** Reproduce the stale-parent insertion, then preserve detached
  state for newly created fostered elements without changing reparenting of
  existing nodes in adoption-agency recovery.
- **Files:** [HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs),
  [TreeTests](../tests/Engine.Html.Tests/TreeTests.cs), the HTML README and
  [HTML/DOM guide](../docs/html-dom.md); refreshed
  [spec manifest](../specs/manifest.json).
- **Tests:** Parser callback moves the table to the Document, then fostered
  element plus descendants remain detached and table/document/old parent state
  is exact. Repeat with a different destination Document and verify detached
  fostered nodes have the destination owner document. Preserve text discard,
  normal foster placement and existing adoption-agency reparenting tests.
  Retain parser node/error/depth/cancellation behavior.
- **Steps:** Cached HTML Standard was refreshed on 2026-12-09. Confirm the
  insertion-location and new-element algorithms; add a focused failing test;
  implement the smallest new-element-only distinction; run focused and full
  HTML fixtures; update only the directly owning docs; build and verify format.
  Then review and validate the full solution before the commit gate.

### Boundaries

- Do not alter adoption-agency reparenting of existing nodes through the shared
  foster helper.
- Preserve parser stack changes and diagnostics when insertion is skipped.
- Do not add a generic DOM transaction, frame behavior, or unrelated parser
  recovery.
- Keep fixture families intact and tests offline.

### Completion

Phase 1 is complete. Same-document and cross-document callback regressions
pass; independent review approved the destination-document ownership fix.
Focused tests, all Engine.Html tests, solution build, full serial solution
tests, format verification and `git diff --check` passed. No commit or push
has been made; see the phase completion report for the validation details.
