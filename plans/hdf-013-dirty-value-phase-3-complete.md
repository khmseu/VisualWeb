# Phase 3 Complete: Document Dirty-Value Tracking

## Summary

Updated the HDF-013 support inventory and related guides to describe the
implemented dirty/default relationship for `text`, `search`, `tel`, `url`,
`password`, and `textarea`. Pristine inputs follow their `value` attribute;
pristine textarea values follow descendant text. Script assignment and shell
edits establish dirty ownership, including edits equal to the default. Existing
validated reset identities clear this renderer-local dirty state when applying
reset defaults.

The documentation explicitly leaves other input types/sanitizers,
`.defaultValue`, checked/selected dirty state, reset semantics beyond clearing
this state, `beforeinput`, submit events/defaults, `requestSubmit`, and script
submission deferred. It makes no full-conformance claim and does not change
coverage estimates or APIs.

## Changed Files

- `plans/html-dom-deferred.md`
- `docs/scripting.md`
- `docs/standards.md`
- `src/Engine/Engine.Scripting/README.md`
- `docs/browser-shell.md`
- `Kontext/Wissensstand.md`
- `Kontext/Kontextprotokoll.md`

## Verification

- `git diff --check`: passed.
- Basic Markdown checks for all eight changed documents (trailing whitespace
  and fenced-block parity): passed.
- Markdown lint was unavailable: neither `trunk` nor a local markdownlint
  executable/package is installed. `npx --no-install` confirmed the package is
  absent; no dependency was installed.
- Runtime tests and solution build were not rerun because this phase changes
  documentation only. Phase 2 had already passed `Engine.Scripting.Tests`
  (632/632), browser form/reset/button-event tests (546/546), and the solution
  build (0 warnings/errors).
- The SpecCache refresh and direct standard-page retrieval failed due to DNS in
  Phase 1, as recorded in KP-787 and the plan; no network calls were made in
  Phase 3.

## Review Status

APPROVED. No commit was created at the time of this phase report.

## Suggested Commit Message

`docs(forms): document dirty value support`

- Document the bounded dirty/default subset and reset clearing
- Clarify remaining HDF-013 deferrals without claiming conformance
