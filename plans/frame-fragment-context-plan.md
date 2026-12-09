# Frame Fragment Context Plan

## Plan: Bounded Frame Fragment Parsing

Approved on 2026-12-07 as a narrow exception to frame-context deferral in
[HTML/DOM completion Phase 1](html-dom-full-completion-plan.md).
Allow only an HTML `frame` element as a fragment parsing context, reusing the
existing Data tokenizer and InBody rules after verifying the cached algorithm.
This does not implement frame loading, rendering or browsing contexts.

Phase 1 is committed and pushed as `3c2953ee`; see its
[completion report](frame-fragment-context-phase-1-complete.md).
Phase 2 recovery/limits is committed and pushed as `e6388617`; see its
[completion report](frame-fragment-context-phase-2-complete.md).
Phase 3 explicit Range fragment and inert-script integration is reviewed and
validated. All three bounded phases are complete; see the
[completion report](frame-fragment-context-complete.md) for commit status
and remaining boundaries.

### Phases

1. **Phase 1: Native parser context**
   - **Objective:** Parse ordinary text and simple markup with a `frame` context
     and preserve fragment ownership without mutating the context.
   - **Files:** [HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs),
     [FragmentTests](../tests/Engine.Html.Tests/FragmentTests.cs),
     [HTML README](../src/Engine/Engine.Html/README.md),
     [HTML/DOM guide](../docs/html-dom.md) and [standards](../docs/standards.md).
   - **Tests:** Text/entity and simple element fragments, owner-document identity
     and unchanged context; preserve existing explicit unsupported-context tests.
   - **Steps:** Verify cached fragment/reset-mode rules and source freshness;
     write failing focused tests; remove only the unsupported frame-context gate;
     run focused and HTML suites, build and formatting; review and run full
     solution tests before returning to the commit gate.

2. **Phase 2: Recovery and limits**
   - **Objective:** Verify supported InBody recovery and existing exact parser
     resource/cancellation boundaries for the newly accepted context.
   - **Files:** Existing [fragment tests](../tests/Engine.Html.Tests/FragmentTests.cs),
     parser only if a directly coupled defect is exposed, and owning guides.
   - **Tests:** Misnested supported markup, ignored frame/frameset input where
     required by InBody rules, exact node/error limits and cancellation.
   - **Steps:** Add focused edge-case regressions using existing test patterns;
     confirm missing coverage or expose a defect; apply only required corrections;
     validate and review before the commit gate. Do not modify document-mode
     frameset algorithms or broaden unsupported contexts.

3. **Phase 3: Existing script integration**
   - **Objective:** Verify Range.createContextualFragment through the existing
     primitive bridge with a `frame` context and inert scripts.
   - **Files:** Existing [Range binding tests](../tests/Engine.Scripting.Tests/DomRangeBindingTests.cs),
     owning scripting/HTML guides, [deferred register](html-dom-deferred.md)
     and [overall plan](html-dom-full-completion-plan.md).
   - **Tests:** Correct context/result ownership, detached fragment identity,
     inert script content and preserved unsupported frameset/foreign contexts.
   - **Steps:** Add focused integration regressions without a new bridge shape;
     implement only directly coupled fixes if needed; validate touched suites,
     build, formatting, full solution and applicable V8 smoke checks; review,
     document the completed bounded scope and return to the commit gate.

### Assumptions and boundaries

- Only HTML `frame` contexts are promoted; `frameset`, SVG and MathML remain
  explicit unsupported failures.
- Existing ownership, parser limits, cancellation and inert-script policy apply.
- No resources, browsing contexts, rendering, form state or observer behavior
  are added or changed.
- Each phase is independently validated and committed before the next begins.
- Tests remain offline; stale/missing standards are refreshed before implementation.

### Open questions

- None blocking the approved scope. Any incompatible cached algorithm evidence
  or wider prerequisite must be reported rather than silently broadening support.
