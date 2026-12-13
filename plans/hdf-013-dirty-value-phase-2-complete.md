## Phase 2 Complete: Track Renderer-Local Dirty Values

Implemented dirty-value/default tracking for text/search/tel/url/password inputs
and textarea. Pristine controls follow their standard default source; script
assignments and shell edits retain dirty ownership, including edits equal to
the default. Existing reset IDs clear renderer-local dirty state only after
whole-list validation and preflight. Atlas review approved the implementation.

**Files created/changed:**

- `plans/hdf-013-dirty-value-plan.md`
- `src/Engine/Engine.Scripting/DomBindings.cs`
- `src/Engine/Engine.Scripting/V8ScriptHost.cs`
- `tests/Engine.Scripting.Tests/DomBindingTests.cs`

**Functions created/changed:**

- `hydrateFormControlState`
- `resetFormControlValues`
- `refreshPristineTextControlValue`
- `DispatchTrustedClick`

**Tests created/changed:**

- Pristine input attribute-following and script-assignment cases
- Textarea descendant-text default and LF-normalization case
- Browser-edited values, including values equal to the default
- Reset dirty-state clearing for input and textarea
- Invalid reset-ID list preflight without partial mutation; production reset
  IDs are collected completely from the current renderer-local form owner

**Review Status:** APPROVED

**Verification:**

- `Engine.Scripting.Tests`: 632/632
- Browser form/reset and button event tests: 546/546
- Solution build: passed, 0 warnings/errors
- Touched-file format verification and `git diff --check`: passed

**Git Commit Message:**

feat(forms): track dirty text control values

- Follow input attributes and textarea text while values are pristine
- Preserve dirty ownership across script and shell edits
- Clear reset values after validated reset identities
