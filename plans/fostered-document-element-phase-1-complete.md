# Fostered Element with Document Parent Phase 1 Completion Report

## Phase 1 Complete: Regression, narrow fix and validation

When a parser callback moves an open table under a Document, newly created
fostered elements now remain detached rather than being inserted under a stale
open-stack parent. When the destination is another Document, the detached
element and its descendants use that Document's ownership; existing-node
adoption-agency reparenting remains unchanged.

**Files created/changed:**

- `src/Engine/Engine.Html/HtmlParser.cs`
- `tests/Engine.Html.Tests/TreeTests.cs`
- `src/Engine/Engine.Html/README.md`
- `docs/html-dom.md`
- `specs/manifest.json` (successful SpecCache refresh)
- `plans/fostered-document-element-plan.md`

**Functions created/changed:**

- `HtmlParser.ParseContext.Insert`
- `HtmlParser.ParseContext.InsertAtFosterParent`
- `HtmlParser.ParseContext.CreateElementFromToken`

**Tests created/changed:**

- Same-document callback leaves newly fostered element detached and continues parsing.
- Cross-document callback verifies detached element and descendant owner documents.

**Review Status:** APPROVED

**Validation:**

- Focused fostered-element regressions: 2 passed.
- Engine.Html suite: 7,925 passed.
- Solution build: passed, zero warnings and errors.
- Full serial solution tests: 18,465 passed; two browser skip notices appeared although the aggregate reported zero skipped.
- Format verification and `git diff --check`: passed.

**Git Commit Message:**
`fix(html): detach fostered elements in documents`

When a parser callback moves an open table directly under a Document, the
fostered-element insertion algorithm must not reuse a stale open-stack parent.
Create the detached element in the destination Document, while preserving
the existing-node adoption-agency path and parser diagnostics/continuation.

Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
