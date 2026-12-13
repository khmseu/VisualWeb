## Plan: Adoption Recovery with Active Form Pointer

Implement the two bounded adoption-agency recovery paths that currently fail
when the active form pointer's element is removed from the open-element stack.
The approved HTML/DOM completion plan keeps HDF-011 Phase 1 active; this is a
narrow parser increment and does not change form ownership or DOM behavior.

**Phases 3**

1. **Phase 1: Preserve the pointer in the no-furthest-block path**
   - **Objective:** Replace the explicit unsupported failure when the no-furthest-block path removes the active form pointer from the open-element stack, preserving the parser's independent form-pointer state.
   - **Files/Functions to Modify/Create:** `src/Engine/Engine.Html/HtmlParser.cs`, `tests/Engine.Html.Tests/TreeTests.cs`.
   - **Tests to Write:** A focused regression that reaches the no-furthest-block branch, verifies the expected tree and stack outcome, and proves subsequent form-start handling remains governed by the active pointer until the applicable form-end token.
   - **Steps:**
     1. Refresh or verify the local HTML Standard source and confirm the exact adoption-agency and form-pointer algorithms before coding. If the source cannot be validated, stop and report the blocker.
     2. Add the focused regression and run it to confirm the current explicit failure.
     3. Implement the smallest standards-backed change, then rerun the regression and affected HTML tests.
2. **Phase 2: Preserve the pointer during inner-loop stack removal**
   - **Objective:** Replace the explicit unsupported failure when the adoption-agency inner loop removes the active form pointer's element from the open-element stack, without clearing the independent pointer.
   - **Files/Functions to Modify/Create:** `src/Engine/Engine.Html/HtmlParser.cs`, `tests/Engine.Html.Tests/TreeTests.cs`.
   - **Tests to Write:** A focused malformed-markup regression that reaches the inner-loop removal, verifies tree and formatting-list behavior, and checks later form-start/end handling.
   - **Steps:**
     1. Confirm this branch's behavior against the refreshed source and choose a minimal input that reaches it.
     2. Add and run the regression to establish the current unsupported failure.
     3. Implement the smallest change and rerun the regression plus Phase 1 coverage.
3. **Phase 3: Integration, documentation, and review**
   - **Objective:** Verify both recovery paths together, document the exact supported subset, and complete independent review before the commit gate.
   - **Files/Functions to Modify/Create:** `src/Engine/Engine.Html/README.md`, `docs/html-dom.md`, `plans/html-dom-deferred.md`, `plans/html-dom-full-completion-plan.md`, and project continuity records, only where the verified behavior changes their current descriptions.
   - **Tests to Write:** Add a focused interaction case only if existing regressions do not cover the shared form-pointer lifecycle; run the full Engine.Html test project, solution build, serial solution tests, and formatting checks.
   - **Steps:**
     1. Verify both regression cases and the applicable pinned parser fixture family without removing or narrowing fixtures.
     2. Update support documentation with exact limits and remaining unsupported behavior.
     3. Request read-only code review, address findings, and present phase completion plus a commit message; wait for commit and explicit continuation before any further phase.

**Boundaries**

- Only address the two active-form-pointer failures in the adoption-agency algorithm.
- Keep the form pointer independent from the open-element stack; preserve the existing form-end behavior and all node/formatting identity rules unless the confirmed algorithm requires a narrowly scoped adjustment.
- Do not broaden parser recovery, table foster-parenting, fragment contexts, form state, or browser behavior.
- Preserve cancellation, parser budgets, diagnostics, and existing fixture families.
- The local HTML cache was absent from the mirrored checkout and the official page fetch failed on DNS during planning. Refresh/reconfirm the normative source before implementation; do not infer standards behavior from that failure.

**Open Questions**

1. None for the approved boundary; stop if the normative source or a minimal branch-reaching regression cannot be confirmed.
