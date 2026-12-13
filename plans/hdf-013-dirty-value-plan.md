## Plan: Bounded Text Control Dirty Values

Implement a renderer-local dirty-value relationship for the already supported
text-like controls. Pristine text-like inputs follow their `value` content
attribute; a pristine textarea follows its descendant text content. After a
script assigns `.value`, later default-source changes must not replace the live
value. Preserve browser-owned edit reconciliation and avoid expanding supported
input types or setter semantics.

**Phases 3**

1. **Phase 1: Verify standard behavior and specify regressions**
   - **Objective:** Confirm the precise HTML value-mode and dirty-value rules
     for text-like inputs and textarea, then add focused failing tests.
   - **Files/Functions to Modify/Create:** `tests/Engine.Scripting.Tests/DomBindingTests.cs`;
     relevant existing script form-state and attribute-mutation bindings.
   - **Tests to Write:** Pristine input attribute change updates `.value`;
     script `.value` assignment makes later attribute changes leave live value
     unchanged; textarea default/live relationship while preserving newline
     normalization.
   - **Steps:** Check the repository manifest/cache and official standard;
     record exact clauses. Add tests only for the selected supported types and
     confirm they fail against current behavior.
   - **Standards basis:** HTML Standard input [`value` content
     attribute](https://html.spec.whatwg.org/multipage/input.html#attr-input-value)
     and [value IDL attribute and dirty value
     flag](https://html.spec.whatwg.org/multipage/input.html#dom-input-value);
     textarea [API value and dirty value
     flag](https://html.spec.whatwg.org/multipage/form-elements.html#dom-textarea-value).
     For input, a pristine live value follows the `value` content attribute and
     changing that attribute updates the live value while the dirty flag is
     false; setting the IDL `value` sets the dirty flag. For textarea, the
     default comes from descendant text content (not a `value` attribute), the
     API value normalizes line breaks to LF, and setting the IDL `value` sets
     the dirty flag. The local SpecCache refresh was attempted but DNS
     resolution failed; official-standard search results provided these
     normative excerpts, while direct page retrieval remained unavailable.
2. **Phase 2: Implement renderer-local dirty-value tracking**
   - **Objective:** Make the approved tests pass without changing browser edit
     ownership, IPC, or unrelated control kinds.
   - **Files/Functions to Modify/Create:** `src/Engine/Engine.Scripting/DomBindings.cs`
     and narrowly required script binding tests.
   - **Tests to Write:** Extend focused tests only for a proven edge case of
     attribute mutation before/after a `.value` assignment.
   - **Steps:** Track pristine/dirty live value state for `text`, `search`,
     `tel`, `url`, `password`, and `textarea`; preserve existing conversions,
     bounds, and textarea line-ending normalization; reject no unrelated cases
     by silent fallback.
3. **Phase 3: Validate, document, and review**
   - **Objective:** Verify renderer behavior and document the exact bounded
     support and remaining exclusions.
   - **Files/Functions to Modify/Create:** `plans/html-dom-deferred.md`,
     `docs/scripting.md`, `docs/standards.md`, and project continuity records.
   - **Tests to Write:** No new tests unless phase 2 exposes a narrowly scoped
     regression; run the Engine.Scripting test project and solution build.
   - **Steps:** Verify relevant script tests, browser form reconciliation tests,
     build, and formatting; update the HDF-013 boundary and continuity notes;
     request Atlas code review and address findings before presenting the
     phase completion and commit message.

**Scope boundaries**

- In scope: dirty-value/default relationship for text/search/tel/url/password
  inputs and textarea, triggered by script `.value` assignment and relevant
  `value` attribute changes for inputs or descendant text-content changes for
  textarea.
- Preserve existing value conversion, per-field limits, text CR/LF stripping,
  textarea LF normalization, shell-owned edits, and transactional repaint.
- Out of scope: other input types or sanitizers, a new `.defaultValue` API,
  checked/selected dirty state, reset/submission, event changes, new IPC fields,
  and MutationRecords.
- Stop and return for approval if implementation requires changing browser-owned
  edit reconciliation, adding an API outside the boundary, or altering other
  input-type semantics.

**Open Questions**

1. None for this approved boundary; implementation must stop if standards or
   existing ownership rules contradict it.
