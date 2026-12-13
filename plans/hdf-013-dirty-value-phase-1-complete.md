## Phase 1 Complete: Verify Dirty-Value Rules

The approved HTML behavior was recorded with exact WHATWG section anchors,
including the input `value` attribute/IDL rules and textarea descendant-text
default and LF-normalized API value. Focused script-binding regressions were
added and compile; five pass and six fail as expected before implementation.
Atlas review approved the test scope and evidence, with the direct spec-fetch
DNS limitation recorded.

**Files created/changed:**

- `plans/hdf-013-dirty-value-plan.md`
- `tests/Engine.Scripting.Tests/DomBindingTests.cs`

**Functions created/changed:**

- `PristineInputValueFollowsValueAttribute`
- `ScriptAssignedInputValueIgnoresLaterAttributeChanges`
- `TextAreaValueTracksDefaultTextUntilAssignedAndNormalizesLineEndings`

**Tests created/changed:**

- 11 focused test cases across text/search/tel/url/password inputs and textarea
- 5 passed; 6 expected failures demonstrate missing pristine-default tracking

**Review Status:** APPROVED

**Git Commit Message:**

test(forms): cover dirty value defaults

- Verify pristine input values follow the value attribute
- Cover script-assigned input and textarea value behavior
- Record the standards-retrieval limitation
