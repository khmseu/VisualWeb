# Phase-5 HTML parsing and DOM

The user chose a first-party tokenizer and an explicit static-document
tree-construction subset rather than wrapping an existing managed HTML parser.
[Engine.Html](../src/Engine/Engine.Html/) references
[Engine.Dom](../src/Engine/Engine.Dom/), with no networking, native package,
browser-shell or scripting dependency.

## Entry points

```csharp
var result = HtmlParser.Parse(
    "<!doctype html><title>Example</title><p id=welcome>Hello &amp; welcome",
    cancellationToken: cancellationToken);
var paragraph = result.Document.GetElementById("welcome");
```

Callers supply **already-decoded text**. The parser has no encoding confidence
or "change the encoding" reparse, and no automatic resource loading. For bytes,
use Core.Encoding's `HtmlEncodingSniffer` (BOM, transport charset, prescan,
explicit default) first, as the browser shell does. Engine.Content will
coordinate that pipeline later.

`HtmlParseResult` contains the mutable renderer-local document and read-only
recoverable diagnostics. `HtmlParseError` records a code and a normalized UTF-16
input offset (not a byte offset or exact upstream line/column). Tokenizer codes
follow the HTML Standard; some tree diagnostics are subset-specific. Errors do
not execute scripts, fetch URLs or expose native capabilities.

Cancellation propagates as `OperationCanceledException`. `HtmlLimitException`
and `UnsupportedHtmlException` stop parsing without returning a success-shaped
partial tree. This is deliberate: rendering arbitrary approximate recovery
would hide missing standards algorithms.

## Tokenizer

[HtmlTokenizer](../src/Engine/Engine.Html/HtmlTokenizer.cs) is a pull tokenizer
with CR/CRLF input normalization and diagnostics for nulls, controls,
noncharacters and lone surrogates. It emits characters, start/end tags,
comments, doctypes, processing instructions and EOF. Tag/attribute names fold
ASCII only; the first duplicate attribute wins.

Named references use the complete official entity table, longest-match rules
and attribute ambiguity handling. Numeric references implement replacement,
C1 remapping and errors for invalid scalars/noncharacters/control references.
The tokenizer supports Data, RCDATA, RAWTEXT, ScriptData, PLAINTEXT and CDATA
initial modes. ScriptData includes escaped/double-escaped handling; it never
executes code. Appropriate end tags return the tokenizer to Data.

The tree builder, not the tokenizer, selects title/textarea RCDATA,
style/xmp/iframe/noembed/noframes RAWTEXT and script ScriptData modes.
The public CDATA initial mode supports standalone token tests. In foreign
content the tree builder enables CDATA sections; CDATA-like declarations in
ordinary HTML remain bogus comments.

The cached current HTML Standard includes processing-instruction tokenization.
Valid instructions produce ProcessingInstruction nodes; XML/xml-stylesheet
targets and invalid targets recover as comments according to that standard.
This intentionally follows the cached standard, not assumptions from older
browser/parser versions.

## Static document tree subset

[HtmlParser](../src/Engine/Engine.Html/HtmlParser.cs) implements initial,
before-html, before-head, in-head, in-head-noscript, after-head, in-body,
text, after-body, after-after-body, in-frameset, after-frameset and
after-after-frameset modes. Supported behavior includes:

- Explicit or implied html/head/body; first-value root/body attribute merging.
- Static document-mode framesets build nested `<frameset>` and `<frame>` nodes
  using after-head, in-body, in-frameset, after-frameset and after-after-frameset
  processing, including the frameset-ok flag and EOF diagnostics. This does not
  create browsing contexts, load frame resources or render frames. A `frame`
  element is accepted as a fragment context and uses the existing Data and
  in-body fragment behavior; in-body `frame` and `frameset` starts ignored by
  fragment recovery report errors without creating nodes. `frameset` fragment
  contexts remain unsupported.
- HTML5/legacy-compat and legacy public/system doctypes, preserving identifiers
  and selecting no-quirks, limited-quirks or quirks mode using the complete
  initial-mode identifier tables. Comparisons are ASCII-case-insensitive;
  force-quirks takes precedence. Nonconforming doctypes report
  `invalid-doctype` instead of aborting. DTD identifiers never cause fetching.
- Comments/processing instructions at the appropriate document/tree locations.
- Head metadata and title/style/script text; misplaced head content restoration.
  In-body `base`, `basefont`, `bgsound`, `link` and `meta` starts use the in-head
  insertion rule without reconstructing active formatting.
  Document `noscript` follows the parser scripting state: with scripting
  disabled, head content uses the dedicated in-head-noscript rules and body
  content uses ordinary in-body parsing; with scripting enabled, head and body
  `noscript` content uses RAWTEXT. `noscript` fragment contexts use the
  scripting-disabled Data state because the fragment API does not expose a
  scripting-enabled mode. This does not add script preparation.
- Ordinary HTML body elements, headings, paragraphs, block starts and scoped
  end tags. The active-formatting list retains token attribute snapshots,
  applies the three-equivalent-entry Noah's Ark rule (attribute order
  independent), reconstructs entries and observes template/caption/cell
  markers. Formatting end tags implement the no-furthest-block branch and a
  bounded furthest-block adoption-agency recovery: inner-loop formatting
  clones/removals, bookmark/list-index adjustment, block reparenting, and
  open-stack/list replacement are supported. Generated elements count toward
  `MaxNodes`; the outer loop is capped at eight iterations and the inner-loop
  removal rule applies after its third iteration. Cancellation checks and the
  existing open-stack `MaxDepth` limit remain in force. Adjusted insertion
  parents route through template contents and fragment roots. Nested `a`
  starts report a parse error, run adoption and remove the original anchor
  from the active-formatting list and open stack if still present before
  reconstruction. Nested `nobr` starts reconstruct before the scope check,
  report a parse error and run adoption if in scope, then reconstruct again.
  Scope checks include the `caption` boundary; this parser currently reaches
  captions only through table insertion, where table scope and the caption
  formatting marker constrain outer formatting entries.
- Bounded inline SVG and MathML in ordinary in-body content: parser-created
  elements retain their HTML/SVG/MathML namespace and local name; SVG tag and
  attribute adjustments and MathML `definitionURL` adjustment are applied.
  XLink, XML and XMLNS parser attributes retain namespace/local-name/prefix
  metadata. SVG `foreignObject`/`desc`/`title`, MathML text integration points
  and `annotation-xml` with the HTML encodings switch children to HTML; the
  standard breakout tags recover to HTML parsing. Foreign self-closing tags
  and CDATA are handled. SVG/MathML context fragments retain context-document
  ownership. This does not implement foreign element behavior, general DOM
  namespace APIs, CSS namespace selectors, rendering, or foreign content in
  table/foster-parent or template integration contexts; those excluded parser
  contexts fail closed.
- Bounded document `<template>` construction in head and body. Template
  contents use the native `Content` fragment and inert template-contents owner
  document; nested templates stay separate from ordinary children and the
  template insertion-mode stack resets to the surrounding head/body mode.
  Supported content uses the ordinary in-body subset. Each implicit content
  fragment counts toward `MaxNodes`; content descendants count toward the
  existing node/depth/error/cancellation limits. Template-content scripts are
  parsed as inert text and never invoke `scriptCompleted`. Template starts and
  matching ends in table, table-body and row modes use the same in-head/template
  processing and restore the table insertion mode on close. Template content
  also selects the bounded table modes for `caption`/`colgroup`/table sections,
  `col`, `tr` and `td`/`th`; nested tables use the existing bounded table subset.
  EOF in these modes closes open templates and reports template EOF diagnostics.
  A `select` start in template content uses the bounded in-body/select parser;
  templates started while processing a select use the bounded in-body/template
  rules, and closing the template resumes the enclosing select's token
  handling. Template content does not inherit select-only token handling from
  an enclosing select.
  Select-context fragments also retain the fragment-context rule that ignores
  in-body `select` and `input` starts, including inside template content. Foreign content and
  broader template algorithms remain explicitly unsupported.
- `HtmlParser.ParseFragment` returns a context-document-owned `DocumentFragment`.
  It selects the bounded insertion mode for supported in-body, table, select and
  template contexts plus the `html` context's before-head mode, and starts
  RCDATA, RAWTEXT, ScriptData or PLAINTEXT tokenization where applicable.
  A `frame` context uses the existing Data tokenizer and in-body insertion mode;
  this does not add frame loading, rendering or browsing contexts.
  `noscript` contexts use the fragment algorithm's scripting-disabled Data
  state; this API does not expose a scripting-enabled fragment mode.
  Text-mode fragments have no appropriate end tag, so matching-looking markup
  remains text through EOF. Synthetic parser-root
  nodes are not returned; the bounded form pointer comes from the context's
  ancestor chain, and fragment nodes are covered by parser limits and
  cancellation. SVG and MathML context fragments use the bounded foreign
  content rules; frameset and other unsupported contexts fail explicitly.
- List-item and definition-list implied closures, pre/listing/textarea first-LF
  handling, void elements (including `<wbr>`) and ignored self-closing flags on
  non-void HTML. Layout interprets `<wbr>` as an optional line-break opportunity
  within its bounded same-style text subset; it does not force a break.
- `listing` parses ordinary child markup; `xmp` uses RAWTEXT until its end tag,
  while `plaintext` consumes the rest of the input as literal text. Neither
  literal mode interprets apparent links, styles or scripts as elements.
- Merged text nodes, null removal in body and recovery diagnostics.
- Generic in-body end-tag recovery generates implied end tags except the
  matching name before checking misnesting. Special elements stop the search;
  document and fragment parsing share this bounded path.
- In-body non-heading block and `button` end tags require the matching element
  in scope and generate implied ends before diagnosing remaining descendants.
  The same applies to fostered and fragment paths. Heading ends instead require
  any heading in scope, generate implied ends and close the nearest heading;
  a different heading name or remaining descendant is diagnosed.
- In-body `li`, `dd` and `dt` ends require their respective scope and generate
  implied end tags except for the target before diagnosing remaining
  descendants.
- In-body `body` and `html` ends require body scope and diagnose when the open
  stack contains elements outside the standard's allowed end-tag set.
- Raw script/style content without executing it or interpreting its markup.
- Bounded ruby annotation tree construction for `rb`, `rtc`, `rp` and `rt`,
  including the in-body implied-end-tag rules. Ruby-specific styling and
  annotation layout are not implemented.
- A bounded `select` subset with direct `option`/`optgroup` handling and
  ordinary in-body processing for other supported tokens, including block
  children in options and optgroups. `textarea` uses the in-body RCDATA rules
  in the current select context; its initial LF is ignored. The in-body
  recovery rules close an in-scope paragraph before processing `hr`, then
  generate implied ends and diagnose remaining options/groups only when a
  select is in scope. Without an in-scope select, `hr` does not implicitly
  close options or groups. Other rules close an in-scope select before inserting an `input` start, and
  close-and-ignore a `select` start tag when a select is in scope. A scope
  boundary permits a separate inner select or input; a select-context fragment
  ignores in-body `select` and `input` starts regardless of scope. In-table
  hidden input handling remains separate. A `select` end requires a select in
  scope, generates implied ends and then closes it, diagnosing remaining
  descendants. Special elements that are not scope boundaries do not block
  closure. `option` and `optgroup` ends use generic in-body recovery, including
  in select fragments and outside selects. An in-body
  `option` start generates implied end tags except `optgroup` when a select is
  in scope, then diagnoses a remaining in-scope option. Otherwise it closes
  only a current option. An `optgroup` start generates implied end tags when
  a select is in scope and diagnoses a remaining in-scope option or optgroup;
  otherwise it also closes only a current option, not a current optgroup.
  Both start rules reconstruct formatting before insertion.
- Basic static table construction for `table`, `caption`, `colgroup`/`col`,
  `tbody`/`thead`/`tfoot`, `tr`, `td` and `th`, including implied
  `colgroup`/`tbody`/`tr`, scoped closure, whitespace and comments. Cell
  and caption contents use the existing in-body subset. Captions close and
  reprocess table tokens; a nested table start in table mode closes the current
  in-scope table and reprocesses the token, while nested tables in cells and
  captions remain descendants and restore the enclosing insertion mode when
  closed. An in-body table start closes an in-scope paragraph in no-quirks and
  limited-quirks documents, but leaves it open in quirks-mode documents. This
  includes supported template and caption-fragment contexts.
  In-table form starts follow the form-pointer
  exception: the form is inserted at the current table-mode location, then
  popped from the open-element stack; repeated starts are ignored while the
  pointer is set. In-table form end tags use in-body handling and cannot pop
  the already-popped form from the stack. An `html` start token in table,
  section or row mode uses the in-body root-attribute merge without inserting
  another element.
  Body/head starts and unmatched head ends in table, table-body and row modes
  also use fostered in-body handling: body attributes merge into the existing
  body, head starts retain the in-body ignore behavior, and head ends use
  ordinary unmatched-end recovery.
  In-table `script`/`style` start tags use the existing script-data/raw-text
  modes and return to the originating table insertion mode; script content
  remains inert. A `type=hidden` input is inserted as a void table child with
  a parse-error diagnostic. Non-hidden input start tags in table, table-body and
  row modes follow in-body handling with bounded foster-parent insertion at the
  table's adjusted insertion location and report a parse error. Inputs inside
  cells use ordinary in-body insertion. `br` and `hr` start and end tags in
  table, table-body and row modes also use in-body handling with bounded
  foster-parent insertion and a parse-error diagnostic. A `</br>` end tag is
  processed as a `br` start tag; an unmatched `</hr>` is ignored by in-body
  end-tag recovery. `img` and `wbr` starts and end tags in those modes also use
  in-body handling with bounded foster-parent insertion.
  `image` start and end tokens use the same path; the start-tag alias is
  recovered as `img`.
  Template starts and matching ends in table, table-body and row modes use
  in-head/template processing and restore the originating table mode on close.
  Template content selects in-table, in-column-group, in-table-body and in-row
  modes for supported start tags and uses the existing bounded table
  construction. Non-whitespace table text is fostered into the last open
  template's content when that template is later on the stack than any table,
  including when there is no open table; adjacent text is merged. If a
  parser-script callback detaches the last open table, non-whitespace table
  text is appended to the preceding open-stack element, merging adjacent text.
  If moved under a `Document`, the fostered text is discarded and a newly
  created fostered element remains detached while its descendants are parsed
  normally. Existing-node adoption reparenting is unchanged. Another parent
  receives fostered content immediately before the table. A `select`
  start uses bounded in-body/select parsing; templates
  started inside select content use in-body/template processing and restore
  the enclosing select's token handling on close, including in select-context
  fragments. Foreign content and other unsupported
  table/template algorithms remain explicit failures.
  In the in-body insertion mode, table-structure start tags (`caption`, `col`,
  `colgroup`, `tbody`, `thead`, `tfoot`, `tr`, `td` and `th`) inside a select
  report a parse error and are ignored, including in select-context fragments.
  Unmatched end tags for those names use the in-body generic end-tag recovery
  inside selects and select-context fragments; table-cell insertion mode retains
  its own cell-closing rules.
  In initial, before-html, before-head, in-head and after-head document modes,
  these start tags follow the existing mode transitions into in-body recovery;
  unmatched end tags are ignored with a parse error in the early modes.
  In head-noscript mode with scripting disabled, table and table-structure
  starts close `noscript` and are reprocessed; end tags are ignored with a
  parse error. With scripting enabled, the same markup remains raw text.
  Table and table-structure tokens after `body` or `html` report a parse error
  and reenter in-body processing, including after-body HTML fragments.
  In frameset, after-frameset and after-after-frameset modes, these tokens
  instead report a parse error and are ignored.
  `svg` and `math` start tags in those three frameset modes are also diagnosed
  and ignored.
  The column-group fragment mode similarly ignores those starts with a
  diagnostic when the current node is not a `colgroup`; a real open `colgroup`
  still retains the explicit foreign-content table-subset failure.
  `textarea` starts and unmatched end tags use the same fostered in-body path;
  starts enter RCDATA with initial-line-feed suppression, and the matching end
  tag restores the originating table insertion mode.
  `title` starts and unmatched end tags follow the same path; starts enter
  RCDATA without `textarea`'s initial-line-feed suppression.
  `iframe`, `noembed` and `noframes` starts and unmatched end tags also follow
  the same path, with RAWTEXT tokenization; their content is text, not an
  embedded browsing context or resource load.
  `noscript` starts in table, column-group, table-body and row modes use
  fostered in-body insertion. With scripting disabled, end tags use the same
  path and markup is parsed normally; with scripting enabled, the start enters
  RAWTEXT and the matching end restores the originating table mode.
  `frame` and `frameset` starts use the generic fostered in-body fallback in
  table, table-body and row modes; this does not add browsing contexts,
  frame loading or rendering. Column-group mode closes `colgroup` and
  reprocesses these starts through table mode.
  `xmp` starts and unmatched end tags use the same path and preserve the
  existing in-body paragraph/formatting handling before entering RAWTEXT.
  `area`, `base`, `basefont`, `bgsound`, `embed`, `keygen`, `link`, `meta`,
  `param`, `source` and `track` starts and end tags use the same bounded path;
  this does not add resource loading.
  `div`, `p`, `pre`, `listing`,
  `h1`-`h6`, `li`, `dd`, `dt`, `button` and the other supported in-body block
  elements (`address`, `article`, `aside`, `blockquote`, `center`, `details`,
  `dialog`, `dir`, `dl`, `fieldset`, `figcaption`, `figure`, `footer`, `header`,
  `hgroup`, `main`, `menu`, `nav`, `ol`, `search`, `section`, `summary` and
  `ul`) in those modes use in-body handling with bounded foster-parent
  insertion. Formatting-element start/end tags, including `a`, and `span`
  start/end tags
  in table, column-group, table-body and row modes use the same bounded in-body
  foster-parent path. This includes the existing bounded nested-anchor and
  nested-`nobr` recovery. `option`, `optgroup` and `label` starts and ends use
  that path in the same modes. Column-group fallback closes the open `colgroup`
  before reprocessing `label` in table mode; an unmatched `label` end tag
  reports the fostered-table and in-body unexpected-end diagnostics. Bounded
  adoption selects the first special element below the formatting element and
  uses the foster insertion location for reparenting when required.
  `abbr`, `cite`, `data`, `dfn`, `kbd`, `mark`, `q`, `samp`, `sub`, `sup`,
  `time` and `var` starts and ends also use the bounded fostered in-body path;
  unmatched ends retain the in-body unexpected-end diagnostic.
  Other non-special element names, including unknown and custom element names,
  use the same path without adding custom-element reactions or scripting.
  `select` starts and unmatched end tags in
  those modes also use bounded fostered in-body handling; an open select uses
  the existing bounded select-token rules. `ruby`, `rb`, `rtc`, `rp` and `rt`
  start/end tags also use this path; ruby annotation recovery remains bounded.
  `plaintext` starts and
  unmatched end tags in those modes use the fostered in-body path; a start
  switches to PLAINTEXT so the rest of the input is literal text. Character
  tokens are buffered as table text only when the current
  node is `table`, `tbody`, `template`, `tfoot`, `thead` or `tr`; otherwise
  they use in-body handling, preserving text inside a fostered element.
  `pre` and `listing` retain the in-body initial-line-feed suppression.
  The table-mode default start-tag branch remains fail-closed for unhandled
  special tokens; the current source audit found no reachable supported
  HTML-only token for that fallback.
  `applet`, `marquee` and `object` start/end tags use their in-body
  active-formatting-marker rules and the same fostered path in table,
  table-body and row modes. This constructs static DOM elements only; plugin
  behavior and external resource loading are not added. Fragment parsing with
  these contexts uses the same bounded in-body handling.
  Other end tags not covered by table-specific rules use the generic fostered
  in-body fallback in table, table-body and row modes. Unhandled special
  start tokens fail explicitly rather than producing an approximate tree; no
  reachable supported HTML-only token for that fallback was found in the
  current source audit.
  Contiguous non-whitespace table-character runs (including their adjacent
  whitespace) are foster-parented before the nearest table when the current
  node is table-related. When active formatting needs reconstruction, its
  bounded clones are inserted at the foster location and the text is inserted
  into the reconstructed current node. Whitespace-only runs stay in the table
  without reconstruction. Rendering is separate:
  `Engine.Layout` supports a [bounded automatic table subset](text-layout.md#basic-automatic-tables);
  parser support for captions/columns does not imply layout support.

The existing block-start parsing of `<search>` closes an open `p` and retains
ordinary nested content; its block rendering is a separate UA CSS default.

Simple `form` elements use the form element pointer: `<form>` closes an open
`p`, and outside template contents a `<form>` reports `nested-form` and is
ignored while the pointer is set. Outside template contents, `</form>` clears
the pointer before the scope check, reporting `unexpected-form-end-tag` if the
pointed-to form is absent or out of scope. An out-of-scope form is not popped,
so a later form start can produce nested forms. A matching `</form>` generates
implied end tags, reports misnesting if the form is not current, and removes
only that form from the open stack. Its still-open descendants remain in the
tree. Other in-body end-tag closures (for example `</div>` or `</dl>`) may pop
an open form from the stack while leaving the form pointer set; new form starts
remain ignored until a later form end clears the pointer. Under the current
HTML-only stack, the adoption-agency guard paths for removing the pointed-to
form are unreachable: `form` is special, so it is the furthest block if
encountered before another special element, rather than a node removed by
either guarded branch. No separate parser behavior is required for those
guards. `input` stays a void
element and `button` an ordinary element, so control text never renders as raw
markup. The native DOM exposes `DomFormControls.FormOwner` for built-in listed
form-associated elements. It recomputes ownership from the current tree: a
connected element with a `form` attribute uses only the first matching ID in
tree order, and has no owner if that element is absent or not a form. Otherwise,
the nearest ancestor form is used. Parser-inserted associations and
form-associated custom elements remain unsupported. The browser's bounded form
ownership is described in the [shell guide](browser-shell.md).
Inside template contents, including template-context
fragment parsing, form starts ignore and do not change the outer form pointer;
in-body starts still close a `p`, and in-scope form ends close the innermost
form after implied end tags. In-table starts are inserted and popped without
changing the pointer. This adds no form state or script-facing form APIs.

In ordinary in-body parsing, `caption`, `col`, `colgroup`, `tbody`, `thead`,
`tfoot`, `tr`, `td` and `th` start tags report a parse error and are ignored.
Unimplemented start tags that require table foster parenting throw explicitly,
as do unsupported table tags outside the contexts covered above. Other end tags
follow the table-mode fostered in-body fallback. Template content
supports the bounded table and in-body/select paths described above; additional
table/select algorithms remain explicitly unsupported. The following remain
unsupported: table/foster-parent and template integration for foreign content;
SVG/MathML element behavior, CSS namespace selectors, rendering and scripting;
frame browsing contexts,
frame resource loading and rendering; plugin and embedded-resource behavior;
select contents that require unimplemented algorithms; and textarea-specific
form semantics beyond first-LF handling. Fragment contexts outside the
supported parser subset are rejected. The adoption agency remains a bounded subset, not
full HTML tree-construction conformance; this recovery does not implement full
anchor semantics.

Doctype classification follows the cached
[initial insertion mode](https://html.spec.whatwg.org/multipage/parsing.html#the-initial-insertion-mode)
(local ID `html`), including HTML 4.01 loose doctypes with missing/empty versus
nonempty system identifiers and XHTML 1.0 loose doctypes. Later doctypes cannot
replace the original doctype or mode. This document-only parser does not expose
srcdoc/parser-mode-lock flags. Mode selection does not add legacy CSS sizing,
table/image-baseline quirks or other unsupported rendering algorithms.

`DomFormControls` exposes `input type`/`button type` keyword normalization and
the bounded native form-owner query described above. Apart from the bounded
native template element described below, there are no specialized HTML element
classes, custom-element reactions, DOM form state, form-associated custom
elements, constraint-validation APIs, stylesheet application, navigation or
V8 integration.
Well-formed unsupported tags are still unsupported; this is a finite static
subset, not general browser HTML tree-construction conformance.
Native DOM creation of a template element is supported independently: it has a
stable, fragment-backed `Content` property whose children are separate from
the element's ordinary child list. Template contents use the document's inert
template-contents owner document, including nested templates, and adoption and
deep cloning preserve that separation. The parser constructs ordinary document
templates within the bounded subset above.

## DOM boundary and invariants

Nodes include Document, DocumentFragment, HTML Element, Text, Comment,
ProcessingInstruction and DocumentType. Public operations include append,
insert-before, replace-child, remove-child, explicit adoption, attributes,
textContent, sibling/parent links, connection status and first matching ID.

Insertion/replacement validates the final shape **before** detaching nodes:
no cycles, no children on leaves, one document element, at most one doctype
before the element, no direct document text, and no doctype outside Document.
Moving a node adopts every descendant into the destination document.
Fragments transfer their children and become empty. Removal preserves ownership
but clears parent/sibling connectivity.

`DomDocument.CreateTreeWalker` creates a live native traversal cursor with node
type masks and optional accept/skip/reject filtering. All seven navigation
methods use current tree links, including changes made by filters. The root
and current identities are retained; removing a node does not relocate the
current node. Recursive filtering of the same walker reports InvalidState.
Internal bounded navigation counts traversal and sibling-search work and
supports cancellation before publishing a new current node.

`DomDocument.CreateNodeIterator` creates a live native previous/next
cursor, initially positioned before its root. It supports the current native
node types, `whatToShow`, and an optional native filter. `FILTER_SKIP` and
`FILTER_REJECT` both omit only the candidate; neither prunes descendants.
Filtering is non-reentrant. Removal adjusts both the reference and in-progress
candidate pointers using DOM pre-removal steps, including fallback to the
previous tree-order node and the before-reference next-node case. Checked
removal paths cover replacement, moves/adoption, replace-all, text-content
replacement and normalization; iterator tracking follows an adopted root's
current node document. Internal traversal counts tree and sibling-search work
and supports cancellation without publishing an incomplete candidate.
Native NodeIterator does not imply script exposure.

The native prerequisite now provides operation-wide repair/registry preflight
through an internal synchronous, thread-owned
`DomNodeIterator.BeginMutationPreflight(maxWork, sharedWork, cancellation)` scope.
It reuses the iterator's `TraversalWork` and cancellation checks; bounded
callers must keep the scope active through filters and share that work with
traversal. Registration/pruning and all checked mutation paths project tree,
ownership, registry and reference/candidate changes before a callback-free
commit. This includes fragment transfer, nested template-content adoption,
replacement, replace-all, textContent/title, splitText and normalization.
Registry entries (including dead ones), pointer snapshots, tree/sibling scans,
list movement and publication are charged before writes. Work/cancellation
failure leaves data, links, ownership, registry membership and pointers intact.
Normalization also propagates its existing token through repair preflight.
The internal prospective-cursor validator sees the result and repaired reference
node/before-pointer after filtering, before publication; a cursor mutation
inside that validator rejects publication. Public native signatures and ordinary
unscoped behavior remain compatible. Engine.Scripting now installs this scope
around iterator- and range-aware script DOM calls and shares work with both traversal
interfaces and live Range repair, including nested filters.

The current increment exposes a bounded script-facing `TreeWalker` over this native cursor.
Its `root` must be a branded node owned by the bound document; detached nodes
and fragments are valid roots, while adopted wrappers remain with their
original owner. Returned nodes are live wrappers with normal identity, not a
snapshot. All seven navigation methods are available; `root`, `whatToShow`
and `filter` are readonly, while `currentNode` accepts only same-document
branded nodes.

The script filter accepts null/undefined, a callable function, or an object
whose `acceptNode` operation is dynamically read when a node is filtered.
Functions receive `undefined` as `this`; object operations receive the filter
object. Callback return values use Web IDL `unsigned short` conversion, with
the `NodeFilter` constants exposed on a frozen JavaScript object. The
`whatToShow` mask is checked before invoking the callback; `FILTER_SKIP`
searches descendants and `FILTER_REJECT` prunes them. Filter callbacks can
mutate the live tree. Recursive filtering of the same walker is rejected.
Thrown JavaScript values are rethrown unchanged, and caught callback errors
do not publish a partial traversal cursor. Native DOM errors still use the
bounded script bridge's existing error mapping; DOMException objects remain
deferred.

Script traversal
is bounded to 8,192 native work units per call and 65,536 shared per execution
task, with 1,024 retained walkers per host. Shared callback/identity quotas,
cancellation and failure latching apply (4,096 DOM bridge/callback operations
per task and 1,024 node-wrapper identities per host). Callback arguments cross
only as primitive wrapper identities; no native node, CLR object, delegate or
exception is exposed. Cursor updates are atomic: a failed or cancelled
traversal does not publish an intermediate current node.
The script-facing `NodeIterator` adds readonly root/reference/pointer/mask/filter,
next/previous traversal including the root, and no-op detach. It shares the
private callable/object filter bridge, but reject never prunes descendants.
Live pre-removal repair applies to both pointer directions and active candidates.
Result and prospective reference ownership/identity are checked before
publication. Caught resource failures invalidate the task and cannot publish
a traversal cursor, even when caught inside filters; completed callback
mutations are not rolled back. Limits are 1,024 iterators/host (separate from
walkers), 8,192 traversal units/navigation and preflight units/native mutation/
registration, and 65,536 task-shared units across traversals, registry work and
iterator-aware native mutation preflight. Registration may hit task work before
lifetime retention. The existing callback/text/identity/deadline limits apply.
See [NodeIterator scripting scope](scripting.md#bounded-live-nodeiterator).
Engine.Dom provides a native live `Range` foundation for supported
node types (Document, DocumentFragment, Element, Text, Comment and
ProcessingInstruction; DocumentType is explicitly rejected as a boundary
container): document creation, validated start/end boundaries, collapse,
boundary-point comparison, parent-relative selection, clone, common-ancestor
lookup, point/intersection queries, Text-only stringification and native
`DeleteContents`, `InsertNode`, `CloneContents`, `ExtractContents` and `SurroundContents`. Cloning returns a detached
fragment with partial ancestor copies, UTF-16 CharacterData slices and deep
copies of contained nodes, including template content; a contained doctype
is rejected. Insertion supports Text splitting, moves and
DocumentFragments. Deletion and insertion preflight tree and CharacterData edits,
live ranges and NodeIterator repair before committing. Extraction moves fully
contained nodes into a detached fragment, copies partial ancestors and UTF-16
CharacterData, rejects contained doctypes and atomically repairs live cursors.
Surrounding rejects partially contained non-Text nodes and invalid parent
types, clears and inserts the wrapper, moves selected content and selects the
wrapper in one transaction. Unlike the standard's sequential algorithm,
later hierarchy failures leave the original tree and cursors unchanged.
Live repair is preflighted across
checked insertion/removal/replacement/moves/adoption, CharacterData
replacement, `splitText` and `normalize`. Registered ranges share the existing
internal operation-wide mutation work and cancellation scope; repair and
tree/data/ownership writes commit together.

Native `DomStaticRange` stores immutable node and unsigned-offset boundary
points. Its constructor rejects doctype boundaries but permits disconnected,
reversed and out-of-bounds points. `IsValid` checks current roots, node lengths
and boundary order under the shared cancellable traversal scope; mutations
can change validity but never repair its endpoints. The bounded script
`StaticRange` constructor exposes the immutable boundaries and collapsed state,
with both-endpoint ownership checks and a separate 1,024-per-host retention
limit; it does not expose the native validity check. See the cached
[StaticRange](../specs/cache/dom.html#interface-staticrange).

The bounded script facade exposes the `Range()` constructor and
`document.createRange()`, live readonly endpoints/collapsed/common-ancestor
properties, boundary setters and selection (`setStart`, `setEnd`,
`setStartBefore`/`After`, `setEndBefore`/`After`, `selectNode`,
`selectNodeContents`), `collapse`, `compareBoundaryPoints`, `cloneRange`,
no-op `detach`, point/intersection queries (`isPointInRange`, `comparePoint`,
`intersectsNode`), `toString`, `deleteContents`, `insertNode`, `cloneContents`,
`extractContents`, `surroundContents`, `createContextualFragment` and the four Range constants. It uses the same supported-node
set, validates both endpoints, preflights prospective wrapper identities and
shares iterator traversal/registration/mutation budgets. Stringification is
limited to 65,536 UTF-16 output code units, with task-shared text and traversal
budgets; it excludes Comment and ProcessingInstruction data. Script deletion
preflights the resulting boundary identity, deadline and each edited
CharacterData storage value (65,536 UTF-16 units) before native commit. Script insertion
preflights subtree capacity, split storage and projected endpoint identities before
the same atomic native commit. Script cloning checks copied payloads, result
identity and the shared work/text/deadline limits before publishing its detached
fragment. Script extraction reserves the result and projected boundary identities
together and checks copied payloads before the transactional mutation. Script
surrounding also checks split storage, source and projected destination capacity
and resulting boundary identity before its atomic commit. The host retains
ranges strongly only for their bounded lifetime; native registry links are
weak. Contextual fragments use bounded context-sensitive HTML parsing;
inserted scripts remain inert and Trusted Types are unsupported. Other content
operations and unlisted Range operations remain deferred.
DOMException objects, generated Web IDL and unsupported node representations
are not implied. No conformance claim beyond the documented subset is made.
Attribute, CDATA, entity and notation nodes are not represented
by the native DOM subset. See the cached DOM Standard
[Traversal](../specs/cache/dom.html#traversal),
[NodeIterator](../specs/cache/dom.html#interface-nodeiterator),
[Range](../specs/cache/dom.html#interface-range),
[Range stringifier](../specs/cache/dom.html#dom-range-stringifier) and
[TreeWalker](../specs/cache/dom.html#interface-treewalker) sections.

`DomDocument.CreateElement("template")` returns a native
`DomTemplateElement`. Its stable `Content` fragment is not a child or descendant
of the template; its owner document is the document's inert template-contents
owner document. Adopting a template also rehomes its contents and any nested
template contents. Shallow clone creates a fresh empty content fragment; deep
clone copies that separate subtree, and bounded clone preflight includes each
template fragment and its contents.

HTML factories validate element/attribute local names with their distinct DOM
rules. Processing-instruction targets use XML Name validation. HTML parser
recovery can emit malformed attribute names that a public DOM setter rejects;
an internal friend-assembly path preserves those recovered names without
weakening the public API. Node/attribute case folding is ASCII-only.

Native `DomAttributeObserver` supports direct-element attribute changes only:
explicit registration with optional old values, ordered draining and
disconnect. Checked setters, removals, toggles, parser merges and script
attribute reflection share transactional record preflight. Records carry the
stored local name; HTML attributes have a null namespace, while parser-created
XLink/XML/XMLNS attributes retain their namespace in observer records.
Same-value setting queues a record, while absent removal and no-op toggling do
not. Adoption does not discard a
registration. Limits are 64 targets per observer, 64 observers per target,
256 queued records and 65,536 UTF-16 name/namespace/old-value units per
observer, with lower caller-selected limits. Targets weakly reference observers; the
observer retains registered targets and queued records. Cancellation and
quota failures leave the individual attribute and all queues unchanged;
script observer-limit failures latch the task. This native facility has no
script exposure, callback, microtask, namespace APIs/filters or subtree observation.
Use `DomMutationObserver` below when a single cross-type record order is required;
separate observer queues cannot be merged to recover ordering across types.
Focused coverage is in `AttributeObserverTests` (Engine.Dom) and
`NativeAttributeObserverTests` (Engine.Html and Engine.Scripting).

Native `DomCharacterDataObserver` independently observes direct Text, Comment
and ProcessingInstruction targets. Ordered records include optional old UTF-16
values, including same-value edits and normalization of nonempty singleton
Text nodes. Replacement, splitting, normalization and Range operations share
atomic mutation-plan preflight, including script paths and repeated projected
edits. Limits are 64 targets/observer, 64 observers/target, 256 records and
65,536 retained old-value units/observer, adjustable downward. Registrations
are weak from target to observer; observers retain targets and queued records.
Drain and disconnect release retained records; failures and cancellation leave
data, trees, live cursors and all queues unchanged. Observer-limit failures
latch script tasks. No callback, delivery, subtree or JavaScript API is added.
Focused coverage is in `CharacterDataObserverTests` (Engine.Dom) and
`NativeCharacterDataObserverTests` (Engine.Html and Engine.Scripting).

Native `DomChildListObserver` independently observes direct child-list mutations
on any node. Its immutable records expose ordered added/removed node snapshots
and previous/next siblings. Fragment insertion, replacement/self-replacement,
replace-all, normalization and composed Range operations are projected in
logical algorithm order through the transaction-local `DomMutationJournal`,
separate from physical tree, CharacterData and cursor update order. All
registered observers are preflighted together under the same operation/task work
budget and cancellation before tree, data, cursor or queue publication.
Insertion snapshots its previous sibling before adoption removes an incoming
node (so the snapshot can be that node), but queues the removal record before
the insertion record. Journal tail appends retain a lazy additions projection
without copying existing siblings; materialization and removal shifts are
charged before projected writes. Script mutations share 8,192 work units per
operation and 65,536 per task even without live cursors.
Range insertion explicitly removes an attached incoming node before pre-insert;
its insertion sibling snapshot therefore reflects that earlier removal.
Fragment journal drains clear the complete child projection in linear charged
work and retain one grouped removal record. Physical projections consume a
prefix without shifting the remaining siblings. Complete drains select
potentially affected Range/iterator states once, then retain each individual
repair in original child-removal order, including active filter candidates.
Unrelated cursors cannot become affected during the callback-free drain.
Fragment insertion projects the destination as one block rather than repeatedly
scanning/shifting before the reference. Prefix clearing, block copies/growth,
cursor selection and repairs all consume preflight work and cancellation.
Range extraction journals the recursively extracted temporary subfragments:
each partial ancestor clone is appended first, followed by its subfragment's
contents and grouped drain into that clone. The physical plan still stages
children directly in their final clones, preserving existing tree and cursor
repair behavior. Temporary fragments and their logical ancestry are internal,
bounded by the same work budget, and not script-exposed. This corrects this
Range slice only; complete DOM mutation chronology is not claimed.
The journal now also records chronological removal, insertion and record points
with immutable projected parent-to-root ancestry. Suppressed removals remain
visible in this internal stream, including replacement's adoption/removal,
fragment-drain, insertion and grouped-record sequence; replace-all and
normalization share the same representation. Unified observer preflight consumes
the event stream for subtree matching and transient registration projection.
The optional script facade uses these native queues for finite-task delivery.

Each child-list observer is limited to 64 targets, 256 queued records and 65,536
retained node references (record targets, added/removed nodes and sibling
references); each target allows 64 live registrations. Constructors can lower
these limits. Targets weakly reference observers, while observers retain their
registered targets and queued records. `TakeRecords` and `Disconnect` release
queued-node retention. Quota/work/cancellation failures leave trees, live
cursors and every observer queue unchanged; native resource failures propagate
through script mutations and latch the current task even when caught. This is
not the script `MutationObserver` API: filters, subtree observation, callbacks,
microtask delivery and script exposure remain deferred.
Focused coverage is in `ChildListObserverTests` (Engine.Dom) and
`NativeChildListObserverTests` (Engine.Scripting).

Native `DomMutationObserver` registers once per target and queues
attribute, CharacterData and child-list records together in one ordered
`TakeRecords` snapshot. Attribute and CharacterData old values are opt-in;
child-list payloads reuse the same immutable snapshots as the typed queues.
Mutation-plan publication walks logical journal events, preserving
algorithm order across CharacterData edits and removals in normalization and
Range operations, as well as fragment removals, moves, replacement and insertion.
Each point carries the projected target ancestry at that logical time.
Subtree registrations match descendants, and every logical removal projects
transient registrations onto the removed root, including suppressed removals.
Transients are deduplicated by source registration and match subsequent events
in the same transaction. Each observer receives at most one record per
mutation, retaining the old value if any matching registration requests it.
Attribute changes append synchronously at their mutation point. A
`DomMutationObserver`
does not mirror the three typed observers: its one registration and one queue
are necessary to retain cross-type order. It adds no script API, callback or
microtask delivery.

`ObserveWithOptions` selects any nonempty combination of record kinds per target;
`ObserveWithOptionsCancellable` adds cancellation. Attribute and CharacterData
old values are independently selectable. A null attribute filter matches every
name, an empty array matches none, and otherwise exact ordinal matching uses the
mutation's stored local name. HTML attribute setters ASCII-lowercase their names;
filter strings are not lowercased (so `ID` does not match `id`), as in DOM's
filter list membership. Namespace-aware filtering is not supported, although
parser-created foreign attribute namespace metadata is retained in records. The
legacy `Observe(target, includeOldValue)` still selects all kinds and sets both
old-value options. Unlike DOM's Web IDL dictionary defaulting, the native options
default all kinds to false and reject no selected kind, old-value options for a
disabled kind, or any filter with attributes disabled. These fail with native
exceptions, not DOM exceptions.

Filters are copied before registration and bounded per target to 64 entries and
4,096 total UTF-16 code units, including duplicates; null entries are invalid.
Only arrays are accepted, avoiding caller-defined enumeration during preflight.
At most 64 combined regular/transient registrations per observer and per node
bound retained filters and per-node matching. Ancestor and filter scans consume
the mutation work budget, including attribute changes outside mutation plans.
Selections are tested before queue allocation or quota charges. Re-observation
atomically replaces options without changing already queued records; invalid,
over-limit or cancelled updates preserve the previous registration and queue.
Cancellation is checked while copying and immediately before registration
publication. Targets still hold observers weakly; copied filters do not retain
the caller's mutable array. Objects remain renderer-local and not thread-safe.

The unified observer is bounded to 64 combined regular and live transient
registrations, 256 queued records and 65,536 retained units per observer, with
downward-adjustable limits and 64 combined live registrations per node.
Transient targets and target-to-observer links are weak; regular targets remain
strongly retained by the observer. Retained units account for record names and
requested old values, or child-list target/node/sibling references. Every
mutation-plan queue is preflighted before tree, data, cursor or queue writes;
attribute changes reserve unified and typed records before changing storage.
Cancellation and quota failures therefore publish neither mutation nor any
record. Script-side quota failures latch the task when caught. `Disconnect` and
`TakeRecords` release queued retention. This native facility is not DOM
`MutationObserver` conformance.

An optional native `DomMutationObserverGroup` retains at most 64 observers for
its lifetime and preflights a shared, downward-adjustable 65,536-unit limit
across their queues. Drains, checkpoints, disconnect and group disposal release
retention. It does not expose a script API or schedule delivery.

`NotificationCheckpoint` (or its cancellable variant) is an explicit,
per-observer native notification boundary. It returns a stable ordered queue
snapshot and releases queued retention even when the queue is empty, without
callbacks or microtasks. `TakeRecords` only drains the queue and is not a
notification boundary. Checkpointing removes transients even after an empty
drain; `TakeRecords` preserves them. A cancelled checkpoint changes nothing.
Checkpointing preserves regular registrations; re-observing removes transients
sourced from the replaced registration without discarding pending records.
`Disconnect` discards records and all registrations;
checkpointing a disconnected observer returns an empty snapshot, and subsequent
registration starts normally. No pending-list scheduling is implied.

Child and attribute collections have read-only public views; node/data/attribute
mutations remain explicit. These objects are **not thread-safe** and must not be
shared between tabs, passed over IPC or treated as security principals.
The optional script MutationObserver facade and its finite Promise-FIFO
notification semantics are documented in [scripting](scripting.md#bounded-mutationobserver);
the native group alone does not schedule callbacks.
Script-originated bridge mutations and explicit trusted host mutation tasks schedule
notifications. PageRendering wraps parser intervals ending at script completion
or EOF; script callbacks and notification delivery occur outside native publication
scopes. Native attribute/data and inserted-subtree payload preflight can charge
the host's shared text budget without entering JavaScript. Unscoped direct library writes retain records
without automatically scheduling script delivery. Retained trusted event listeners
share observer delivery with their existing event task. Browser-owned form state
does not produce DOM records; HDF-013 adds bounded trusted `input`/`change`
events for shell edits and opted-in submit-button `click`/`submit` activation
events. Complete native form-state integration remains deferred.
Full MutationObserver conformance, native event machinery, remaining Range content operations and other
unlisted Range script bindings, shadow DOM, namespace-aware APIs, most special
element behavior and full generated Web IDL are deferred. Additional
table/select template algorithms remain unsupported.

<!-- markdownlint-disable-line MD033 --><a id="bounded-element-innerhtml-and-outerhtml"></a>

## Bounded `Element.innerHTML`, `outerHTML` and `insertAdjacentHTML`

The script facade exposes branded `Element.innerHTML` and `outerHTML`
accessors through the existing primitive-only callback bridge. `innerHTML`
serializes children; `outerHTML` serializes the element and its contents.
Both use the local
[HTML fragment serialization algorithm](../specs/cache/html.html#html-fragment-serialisation-algorithm)
and their HTML `innerHTML`
[IDL/getter/setter](../specs/cache/html.html#the-innerhtml-property) and
[`outerHTML`](../specs/cache/html.html#the-outerhtml-property) algorithms.
Ordered attributes, text/attribute escaping, raw-text parents, void elements,
comments, processing instructions and template contents are covered. This is
raw HTML, **not sanitization**.

The setters perform Web IDL string conversion after checking the Element
receiver (`null` becomes empty). The `innerHTML` setter parses with the
receiver's fragment context, checks node/attribute/output/storage limits and
cancellation, then uses checked replace-all. Parse, unsupported-algorithm,
conversion, limit, cancellation or replacement failures preserve existing
children and their identity/ownership.
`outerHTML` parses using the parent element as context, or a body context when
the parent is a `DocumentFragment`, then replaces the target with the parsed
fragment in one checked mutation, after parser and storage preflight. It is a
no-op for a detached target after string conversion and rejects a `Document`
parent through the current generic script-error bridge; the required
`NoModificationAllowedError` DOMException brand is not exposed yet.
`innerHTML` template
replacements go into the stable `Content` fragment and are adopted into its
inert owner document. These paths do not invoke parser script callbacks,
execute inserted scripts, fetch resources or schedule dynamic scripts. SVG
and MathML contexts are supported by the native fragment parser, but the
HTML-only fragment serializer still rejects foreign elements. Frame/frameset,
unsupported select/table algorithms, namespace APIs and shadow roots remain
explicit failures or unsupported features.

The bounded `insertAdjacentHTML` method uses checked fragment insertion at the
four ASCII-case-insensitive positions. It parses with the parent for sibling
positions and the receiver for child positions, substituting a body context for
fragment and HTML `html` contexts. A template receiver inserts into its ordinary
children, not template content. Missing or Document parents reject sibling
positions; invalid positions report SyntaxError. These errors are not yet
DOMException objects. No inserted scripts run and markup is not sanitized.

The native replacement helper follows DOM's
[replace all](../specs/cache/dom.html#concept-node-replace-all) operation and
validates the full insertion before it removes existing children.
The native document title property follows first-title tree order and ASCII
whitespace normalization; its setter creates a title only with an existing head.
The optional [V8 binding foundation](scripting.md) exposes live title, ID lookup
and element textContent through private primitive-only callbacks, not CLR nodes.
With explicit page-script opt-in, PageRendering invokes a bounded callback
when the parser completes each eligible classic script element. Inline and
browser-brokered external classics execute in parser order before parsing
continues, so later input is not yet in the DOM. On eligible inline classics
without `src`, `async` and `defer` have no effect, following HTML
[script preparation](https://html.spec.whatwg.org/multipage/scripting.html#prepare-the-script-element)
(local spec ID `html`); external classic `async`/`defer` scheduling is rejected.
External scheduling remains tracked under the
[deferred scripting work](../plans/html-dom-deferred.md).
This is a finite subset, not
the complete HTML script preparation, render-blocking stylesheet, scheduling
or error-reporting algorithms; without opt-in, scripts remain inert.
Loaded-page script hosts also expose readonly `document.URL` and
`document.documentURI`, both serialized from the final page URL. This does not
implement the complete document-base URL model. In these hosts, `Node.baseURI`
is recomputed from the current first HTML `<base href>` in tree order, resolved
against the fallback base URL (the final page URL ordinarily, or the inherited
snapshot for a page-created `about:blank`), with the browser-approved base URL
policy applied.
The current value is recomputed on each access; a changed `href` that does not
match a browser-approved base falls back to the document fallback base URL.
Invalid base URLs and `data:`/`javascript:` bases also fall back to that URL,
consistently with stylesheet discovery.
The opted-in loaded-page facade also exposes `HTMLBaseElement.href`: it
resolves the content attribute against the document fallback base URL, returns the raw
attribute when parsing fails, and reflects USVString writes. Its URL parser uses
the document's fallback base URL, so an `about:blank` base element uses the
initiating document's inherited snapshot. This URL reflection does not implement
the frozen-base lifecycle.
See the [HTMLBaseElement href algorithm](https://html.spec.whatwg.org/multipage/semantics.html#dom-base-href).
The script facade also reflects `HTMLBaseElement.target` as a `DOMString`,
including when no page URL is associated with the host. This property binding
does not update the shell's already-collected hyperlink targeting metadata.
Page-created `about:blank` has a bounded inherited fallback-base snapshot;
browser-UI-created blank documents do not. `srcdoc` and the full frozen-base
lifecycle remain unsupported. In opted-in loaded-page script hosts, `<a>` and `<area>`
facades expose the `href` stringifier and the bounded `HyperlinkElementUtils`
URL components (`origin`, `protocol`, `username`, `password`, `host`,
`hostname`, `port`, `pathname`, `search`, and `hash`). URL getters reparse the
current content attribute against the bounded document base URL; a failed
`href` parse returns the raw attribute, while component getters return the
specified empty/default values. Document-bound hosts also reflect the
`target` content attribute as a `DOMString` on both elements, independently of
page URL binding; script mutations after shell link metadata collection do not
update that snapshot. Setters use Core URL component mutation and
write the serialized URL back to `href`; `origin` is readonly. `toString()`
returns the same value as `href`. Other link properties and complete Web IDL
behavior remain unsupported.
Phase 11w queues inline `type="module"` sources at the same parser boundary,
then executes them in source order after parsing and after the `interactive`
readiness transition, before `DOMContentLoaded`. Top-level `await` must settle
within the shared page-script deadline; unresolved or rejected module
evaluation fails the candidate. Static/dynamic imports, external modules and a
module loader remain unsupported. This scheduling remains in PageRendering;
Engine.Html still constructs a static tree without executing script.
Phase 11e also exposes bounded native attribute operations, element/text/fragment
factories and Node mutation/navigation through branded wrappers. It reuses these
native checked algorithms without adding events or dynamic script execution.
Phase 11g adds optional synchronous synthetic Node/document event dispatch
in native JavaScript facades, not in these C# nodes. Listener identities and
snapshotted ancestor paths stay in the owning V8 isolate; no automatic browser
events, persistent event loop or dynamic script execution is added.
Phase 11h opts page execution into finite readiness/DOMContentLoaded on the
script facade only; native C# nodes remain free of script lifecycle state.
Phase 11i exposes bounded querySelector/querySelectorAll, matches and closest
through the same hidden primitive bridge and existing CSS selector matcher.
Static NodeList facades retain live node identities without exposing CLR lists.
Phase 11j exposes className and a bounded live classList facade in native
JavaScript. Ordered token mutations reuse attribute preflight; the C# DOM
continues storing ordinary raw class attributes.
Phase 11k exposes bounded contains/isSameNode/getRootNode, parentElement,
hasChildNodes and element-only child/sibling navigation over these live trees.
No shadow DOM or live child collection is implied.
Phase 11l adds native checked ToggleAttribute, script id/toggleAttribute, and
the bounded `HTMLElement.hidden` reflection. Its getter reports hidden state
as `false`, `true`, or `"until-found"`; its nullable
`(boolean or unrestricted double or DOMString)` setter follows the cached
HTML conversion rules and reuses attribute limits.
The reflection alone does not provide lifecycle behavior. HDF-014 now adds a
deliberately bounded `content-visibility:hidden` layout subset and same-document
fragment reveal:
retained connected targets reveal still-hidden ancestors target-outward, with
trusted `beforematch` on opted-in pages and native removals in scriptless mode.
This does not add find-in-page, scroll-to-text, or general content visibility.
Ordered attributes retain replacement position and append on removal/readdition;
the bridge preserves existing storage preflight. See HTML
[`HTMLElement.hidden`](https://html.spec.whatwg.org/multipage/interaction.html#dom-hidden)
and [hidden attribute states](https://html.spec.whatwg.org/multipage/interaction.html#the-hidden-attribute)
(local ID `html`).
Phase 11m exposes CharacterData/nodeValue bindings using native UTF-16
substring/replacement primitives. Native ReplaceData and reflected Data setters
repair registered Range offsets in the same mutation plan; observers and
processing-instruction pseudoattribute reactions are not implied.
Phase 11n adds native/script Text splitting and contiguous wholeText reads.
The script bridge preflights result identities and subtree limits before
inserting a suffix; native splitText repairs registered Range boundaries.
Phase 11o adds native/script Node normalization: remove empty descendant Text
nodes and merge adjacent runs into the first nonempty identity, preserving
detached node data/ownership. The iterative native plan preflights the entire
subtree before mutation; the script bridge supplies finite traversal/storage
and shared text-work limits. Native Range endpoints are repaired during
normalization; the bounded script MutationObserver facade also observes these edits.
Phase 11p adds native/script structural equality: exact interface payloads,
unordered attributes and ordered child trees. Native comparisons can span
documents; script comparisons preserve single-document ownership and preflight
both complete trees/payloads. Parent, identity and document mode are not equality
criteria; no descendant wrappers are allocated.
Phase 11q exposes native NodeName/OwnerDocument and HTML Element names/namespace
through readonly script metadata getters. Names fold ASCII only; prefix is
null even when the local name contains a colon. Detached nodes retain their
owner; adopted wrappers reject rather than exposing another document.
Phase 11r exposes ordered native attribute names as bounded, fresh mutable
script arrays and constant-time presence. Recovered parser names are preserved;
values, Attr objects and live NamedNodeMap remain outside this API.
Phase 11s exposes native comment/instruction factories and readonly target to
scripts. XML Name/initial-data validation precedes identity registration;
empty targets explicitly use DomError.InvalidCharacter. Raw UTF-16 comments
and instruction data reuse CharacterData, with pseudoattributes/reactions deferred.
Phase 11t exposes checked ChildNode.remove for Element, CharacterData and
DocumentType with bounded parent-subtree preflight. Detached nodes keep
ownership, children, data and listeners; Document/Fragment receivers reject.
Checked removal also projects a direct-target native child-list record when
registered; custom-element reactions remain unsupported. It performs the
native live-Range repair described above.
Phase 11u exposes live document.doctype and native name/publicId/systemId as
readonly privately branded script getters. The lookup scans only document
children; detached metadata retains its values and adopted wrappers reject.
Parser mode selection is unchanged: public and non-legacy-compatible system
identifiers still fail explicitly in the static tree builder, while native
nodes can retain arbitrary raw identifier strings. Identifiers are not fetched.
Phase 11v adds checked native `cloneNode(deep)` for supported node kinds.
Clones preserve element attributes/order, CharacterData, PI and doctype
payloads, fragment children and document mode for native Document copies.
Parent links and synthetic listeners are never copied. Script-facing clone
preflights complete deep subtrees, per-element attributes and text/callback
budgets before allocation; Document wrappers are explicitly unsupported in
the one-bound-document bridge.

## Safety limits

`HtmlParserOptions` defaults:

| Limit                                                  | Default   |
| ------------------------------------------------------ | --------- |
| Input UTF-16 characters before newline normalization   | 16 Mi     |
| Created document/element/text/comment/PI/doctype nodes | 1,000,000 |
| Open element stack depth, including html/head/body     | 512       |
| Combined input/tokenizer/tree diagnostics              | 10,000    |

Limits are validated and configurable. The four-node implicit skeleton and
two-open-element depth are tested at exact boundaries. Whole-string parsing
buffers input/tokens/tree data; these limits are not a total memory budget.
Cancellation is checked in input/token scanning and tree processing.
Text coalescing uses a builder rather than repeated quadratic string appends.
Direct DOM construction has no parser limits; its owner controls resource use.

## Pinned data and conformance evidence

- The [prioritized support roadmap](../plans/whatwg-html-dom-completion-roadmap.md)
  records common HTML/DOM work; the [deferred register](../plans/html-dom-deferred.md)
  tracks larger or lower-priority gaps for later review.
- [Official entities](../src/Engine/Engine.Html/Data/README.md): unmodified
  WHATWG `entities.json`, pinned by SHA-256, with WHATWG CC BY/BSD license.
- [html5lib fixtures](../tests/Engine.Html.Tests/Data/README.md): MIT-licensed
  normal HTML tokenizer files at
  `c777c408b61078ea2eb4acefc2535f54dbc8b28a`, and four complete static tree
  families at `9329e64694e7835d0dcff9811e22856ef6ad16f9`.

All **7,048** tokenizer vector/state combinations across 12 files run with appropriate
last-start-tag/double-escape handling. Token output and error-code multisets
are compared; exact error coordinates are not claimed. Three older domjs
error names are translated to the current processing-instruction error name,
as documented in the fixture guide. No vectors/token outputs are dropped.
XML infoset-coercion tests have a different output contract and are excluded;
the pendingSpecChanges file is empty.

Tree tests compare the **121** complete cases in comments01, entities01,
entities02 and inbody01 without filtering. Focused tests cover the implemented
simple table subset; broader table/template/foreign/fragment/adoption corpora
are outside it. Additional tests verify mutations, unsupported failures,
cancellation and exact limits. This is finite evidence, not a claim to
implement all of HTML or DOM.

The browser suite also runs an offline local/process integration fixture that
combines table parsing, opt-in `DOMContentLoaded` DOM queries and `innerHTML`
mutation, form-control snapshot collection, and retained resize. It verifies
that script changes are reflected in the form snapshot without rerunning the
script. This is evidence for composition of the bounded subsets, not broader
form or HTML conformance.

```sh
dotnet test tests/Engine.Dom.Tests/Engine.Dom.Tests.csproj
dotnet test tests/Engine.Html.Tests/Engine.Html.Tests.csproj
dotnet build VisualWeb.slnx
dotnet test VisualWeb.slnx --no-build
dotnet format VisualWeb.slnx --verify-no-changes --no-restore --exclude third_party
```

Tests do not refresh/download standards or datasets. Continue using the
[independent cache workflow](standards.md) before standards-dependent changes.

### Phase-5 validation outcome

Validated on Linux x64: all **30 projects** build and all **11,286 tests** pass,
with no failed or skipped tests:

| Test project | Passed |
| ------------ | -----: |
| HTML         |  7,202 |
| DOM          |     17 |
| Core         |  3,815 |
| Networking   |    210 |
| Platform     |     19 |
| SpecCache    |     23 |

First-party formatting verification and editor diagnostics are clean. A
separate standards-cache check reports all **34 documents** fresh; it is not
part of the test run. These results do not certify Windows/arm64 execution or
full HTML/DOM conformance.
