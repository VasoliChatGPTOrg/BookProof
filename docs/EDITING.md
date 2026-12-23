# Editing and search

## Source and Design

Compare presents each loaded book as one source in spine order, across internal
XHTML boundaries. Its tabs select whole books; the status line identifies the
underlying resource. Edit retains resource tabs and the Current HTML / Entire
EPUB choice. Compare preserves that Edit preference while displaying the whole
book. Explicitly selecting a stylesheet or other non-content resource still opens
its Code editor. These views never merge or rewrite the EPUB's files.

Code uses AvaloniaEdit; Design edits linked book paragraphs. Split shares one
draft and Undo history. Revision XHTML, CSS and textual EPUB resources can be
edited. Original sources and binary resources remain read-only. XML requires
well-formed syntax, CSS reports parser diagnostics, and applying package edits
must successfully reload the EPUB. Applying resource drafts refreshes linked
styles and package metadata in one Undo transaction. Invalid drafts retain exact
source and the last valid preview. Ctrl/Cmd+Enter applies valid drafts; view changes do not apply
them. Undo/Redo targets the active draft first; committed transactions require
pending drafts to be resolved. A highlight, a note or an ink stroke that is newer
than the last edit of the draft is taken back before it. Cross-file Find
replacement is one transaction.

Double-click text in Design to place the editing caret. Press F2 to edit a
selection in the rendered paragraph. Clipboard actions operate on text, while
XHTML inline elements and line-break markup stay in the draft.

The Home ribbon toggles bold, italic, underline and strikethrough in selected
Revision text. Ctrl/Cmd+B, I and U also invoke the first three commands. A mixed
selection gains the mark throughout; a fully marked selection loses it. The
commands preserve other marks, links, IDs and author attributes, retain reverse
selections, and use the same draft Undo history in Design, Code and Split.
Visual commands generate `b`, `i`, `u` and `s` and retain book CSS.
Existing author `strong`/`em` semantics remain intact; semantic wrapping commands
remain separate. See [direct formatting below](#direct-formatting-and-planned-style-workflows).
Source selections must contain body text and complete XML character references.

The paragraph Inspector shows computed author alignment, left/right and first-line
indents, space before/after and line spacing. It reports common values across the
selection and marks differing values as Mixed, including reverse selections in
Code and Split. Ending a selection at the next paragraph's first character leaves
that paragraph out. Values follow valid XHTML drafts and remain independent of
screen zoom and reading font preferences. Original formatting can be inspected.

Home and the paragraph Inspector provide bulleted and numbered lists and list
indent/outdent. A paragraph becomes an item without losing its inline markup or
ID. Type changes and removal affect the selected items; untouched ordered groups
retain their counters. Indent nests items under their preceding sibling. Outdent
retains following nested siblings under the final lifted item. Existing nested
lists and author identities remain in the draft, with shared Undo/Redo and Apply.
Unsupported children or content after a nested list require review in Code.

After typing pauses, the validation and Changes status show analysis of the
current valid drafts. The analysis uses a private snapshot and cancels superseded
work. Invalid drafts retain their syntax diagnostics until corrected. Apply
records the shared draft as a book transaction with Undo history.

Large Design views create paragraph controls around the viewport and retire them
after scrolling away. The workspace retains source drafts and semantic selections.
Navigation realizes the requested paragraph before moving the viewport. Measured
paragraph heights and the current reading anchor are retained while controls are
recycled. The same loading applies to pages, continuous flow and whole-book scope.

Code preferences include wrap, indentation, tabs/spaces, folding, guides, matching
XML/CSS delimiters, line overview, font/scale and horizontal/stacked Split. These
are view/editor settings, not serialization transformations. Navigation provides
line/column, matching tags/brackets and loaded-book references. It rejects network,
filesystem and ambiguous/base-URI assumptions. Completion uses the active book's
names, classes, IDs, links and resources; stale source/profile/editor results cannot
insert into a different context.

Format source changes tag-attribute layout only, preserving text whitespace and
opaque XML sections. Clean HTML previews exact opt-in ranges for empty/repeated
classes and b/i-to-strong/em; CSS matching/semantics may change. Wrap/unwrap/rename
conservatively preserve supported XHTML structure, IDs and attributes. Language
editing sets/removes lang and xml:lang on a selected element or HTML root, validates
BCP 47/profile permissions and retains unrelated source bytes. All these changes
remain draft edits with Undo and stale-context guards.

Insert > Link edits a selected range or the link containing the caret in Design,
Code and Split. The dialog offers existing unique IDs from current XML drafts,
including other EPUB resources. Local resource and fragment references must
resolve in the loaded book; invalid or duplicate target IDs are rejected. External
links require explicit `http`, `https`, `mailto` or `tel` URLs. Executable, data,
filesystem and other URL schemes are blocked. The active profile must permit
`a` and `href` to insert or change links. Removal remains available and preserves
author IDs, language, classes and inline formatting, using a neutral span when
attributes need to remain. Link edits share the draft Undo history. Partial XML,
nested or overlapping anchors and sources declaring base URIs are rejected.
Changing the source, selection, target drafts or profile while the dialog is open
discards its result.

Insert > Image inserts at a body-text caret or edits the selected image in Code,
Design or Split. Selecting a native image also selects its source target. The
editor sets explicit alternative text (empty for decorative images), optional
positive pixel dimensions and a title description, retaining author IDs, classes
and unrelated attributes. Existing registered image edits use the shared draft
history. Imported PNG, JPEG, GIF and WebP files receive safe unique archive paths
and manifest IDs without overwriting existing resources. Imports and registration
apply valid pending drafts as a separate Undo checkpoint, then commit source,
resource bytes and manifest together. Invalid drafts, profile refusal, cancellation
and stale dialog contexts retain the current book and drafts. Undo restores the
preceding checkpoint, and EPUB export includes the exact imported bytes.

Insert > Table creates a semantic XHTML table after the current paragraph or
heading. The dialog, command palette and paragraph Inspector provide row/column
insertion and deletion, header-row/header-column toggles and caption editing.
Commands operate on one current cell and share source draft Undo/Redo in Code,
Design and Split. Scoped `th` cells retain author IDs and inline content. Row and
column changes adjust spanning cells and optional `col`/`colgroup` metadata;
removing a row moves any cell whose rowspan continues into the next row instead
of discarding its shared content. Removed header IDs are removed from affected
`headers` lists, and unrelated associations remain. Caption edits retain inline
markup and IDs through the existing text-edit owner. A table retains at least
one row and column. Incomplete, unsupported or excessive grids remain available
in Code without automatic repair. Source outside the affected table and other
EPUB resources remains unchanged.

Insert > Footnote creates a note reference at a paragraph caret and a semantic
footnote body with a reciprocal backlink at the end of that XHTML body. IDs avoid
collisions across content resources. Selecting an existing reference, note body
or backlink opens the same editor for its label, text and backlink labels. Notes
in other local XHTML resources and notes shared by several references are edited
atomically; missing reference IDs and reciprocal backlinks are added together.
Existing inline formatting, IDs, author attributes and source outside the affected
fragments remain intact. Valid pending drafts form a separate Undo checkpoint
before the footnote transaction. Invalid drafts, ambiguous targets, incompatible
structures, profile restrictions and stale dialog contexts leave the book intact.
Code, Design and Split share the command and the committed Undo/Redo history.

Insert > Page marker inserts an empty semantic `span` at the text caret. Its
printed page label lives in `aria-label`; the marker adds no visible text or
spaces, including inside a word or an emphasized run. Selecting an existing
marker edits its label and unique XML ID while retaining its children and author
attributes. Renaming an ID updates local fragment links in XHTML and XML
navigation resources atomically, retaining URL paths, queries and external links.
Valid drafts remain a separate Undo checkpoint. Duplicate IDs, invalid XML names,
partial character references, invalid drafts, profile restrictions and ambiguous
base URIs are refused without changing the book. Original stays read-only.

Home > Paste offers plain text, supported formatting or matching the target's
current inline style. The same options open from Design's Paste context action
and native paste shortcut, or explicitly from the Code context menu. Normal
native Code paste remains a raw source operation. The preview is text only.
Clipboard HTML is parsed without script execution; only supported semantic inline
marks, line breaks and safe absolute external links survive. Imported IDs, CSS,
event attributes, scripts and embedded objects are removed. Plain text uses the
paragraph defaults; matching the target retains its existing inline context.
Paste replaces text inside one paragraph, handles reverse selections across
partial inline owners, preserves surviving IDs once and uses the shared draft
history. Page markers, note links and complete ID owners are protected from being
removed by a replacement. Invalid or stale contexts leave current drafts intact.

The Font group also clears direct inline formatting and provides the format
painter's Copy inline formatting and Apply copied inline formatting actions.
Copy reads bold, italic, underline and strikethrough from the first selected text
character or caret, including valid Original XHTML. Apply replaces those marks
on the selected Revision text; copying plain text supplies an explicit empty set.
Clear removes visual `b`/`i`/`u`/`s` marks from the selection, preserving existing
`strong`/`em` semantics. Both operations retain
links, footnote semantics, author attributes and IDs, along with formatting
outside the selection. Paragraph styles and their CSS remain the shared style
catalog's responsibility. Code, Design and Split share draft Undo/Redo; repeating
an unchanged operation preserves selection and avoids a new history entry.

Home > Typography provides explicit author-text corrections for a selection or
the current HTML resource. Choose a BCP 47 language and enable the corrections
you want, then inspect the before/after rows before applying them. Smart quotes
offer English, low/high or guillemet conventions; language defaults cover English,
Serbian, German and French. Word binding uses the configured comma-separated
words. NFC normalizes combining diacritics, literal `old => new` rules correct
OCR text, and soft-hyphen removal is a separate choice. Each changed option
invalidates the preview. Saved project preferences never apply edits automatically.

Corrections preserve inline owners, IDs, attributes, comments and unrelated
source bytes. Explicitly different languages, unknown-language spans, code,
preformatted content and note/page labels stay outside the correction range.
Untagged author text uses the selected language. Code, Design and Split share
the same draft Undo/Redo and stale-result guards. The adjacent Insert nonbreaking
space and Insert soft hyphen commands insert the corresponding author character
at the caret without rewriting the surrounding markup. Original remains read-only.

View > Presentation offers separate Formatting marks and Whitespace toggles.
Both are off by default and apply to Code, Design and Split, including Original
reading. Design draws space dots, tab arrows and nonbreaking-space circles over
the existing text, with soft-hyphen, line-break and paragraph-end guides. The
native paragraph editor uses the same drawing and includes IME composition.
Code uses its native whitespace, end-of-line and control-character guides.
These options do not replace the editors or change their selection, caret,
draft history, copied text or EPUB bytes. Deferred paragraphs use the current
settings when opened. The two choices and the existing optional ruler persist
with the project; the ruler remains off by default.

Home > History shows the next Undo/Redo targets, retained Revision transaction
counts and memory, and the syntax/draft status of open Revision sources. Toolbar,
editor context menus and the overview use `EditingSession`'s same scope policy:
step the active source's draft history first, shared by Code and Design. Once
all drafts are resolved, step one committed Revision transaction. Unresolved
drafts in inactive tabs or CSS resources also block committed history.

Source context menus explicitly name committed Revision steps and keep Original
read-only. The overview rechecks its source and session version before stepping;
cancelled or stale answers change nothing. Applying valid drafts together with
a structural operation keeps the preceding draft commit as its own checkpoint.
Corrections, replacement, styles and structural transactions retain atomic
Undo/Redo snapshots; a new committed branch clears Redo.

EPUB > Pending drafts lists every unapplied Revision buffer, including CSS and
inactive resources. Each row reports syntax status and its diagnostic location;
Open selected draft navigates to the current error in Code or restores that
source's Code view. Apply all uses the same validation and transaction as the
existing Apply command. A changed list must be reopened before an action runs.

The draft dot and the pane's Draft/Invalid draft label describe edits that have
not reached the committed Revision. Applying them clears those markers and
creates a shared history checkpoint. The project remains Unsaved until Save
writes its current version; Export writes a Revision copy separately. The save
indicator's accessible help reports pending and invalid counts. The history
overview calls a clean buffer "no pending draft", which does not claim that
the project has been saved. Source-state snapshots are shared by both overviews.

### CSS in Design

Document view preferences provides EPUB typography and Neutral proofing. Neutral
proofing uses consistent text sizing, alignment and screen colors while retaining
semantic emphasis and heading weight. Reading font selects a serif, sans-serif
or monospace override independently. These choices and zoom are saved with the
workspace and apply to the active book source.

Design reads inline and embedded styles and linked stylesheets stored with the
book. Its native preview applies these computed CSS properties to text blocks.

| Properties | Preview behavior |
| --- | --- |
| `font-family`, `font-size` | Serif, sans-serif or monospace, with supported sizes in `px`, `pt`, `em`, `rem` and `%`. |
| `font-weight`, `font-style` | Normal and bold weights, plus normal and italic slants. Oblique uses the italic slant. |
| `line-height`, `text-align` | Normal, multiplier or length-based line height. Left, center, right and justified alignment. |
| `color`, `background-color` | Book foreground and background colors. Dark paper supplies its own screen colors. |
| `text-decoration` | Underline and line-through, separately or together. |
| `display`, `visibility` | `display: none`, `visibility: hidden` and `visibility: collapse` can hide a rendered text block or image. |

Design uses BookProof's page geometry and wrapping. A value outside the subset
uses the preview default. Use Code or Split to work with the exact XHTML and CSS,
including positioning, floats, CSS grid, flex layout and generated content.
Book scripts remain inert in Design and are available in Code. Design text edits
and EPUB export retain the book's style declarations and scripts.

Design labels unsupported elements and provides Open in Code at their source
location. The location follows earlier text edits in the same draft. The Code
editor and Structure commands retain the element's original markup.

## Word-style named styles

The Styles ribbon provides previews for built-in and imported styles, the full
style selector and a compact management menu. Select a
revision paragraph in Design or Code. Typography, colors, highlight, alignment,
indentation and spacing have visual/CSS previews. Cancel leaves the book intact.
A saved style has a stable class and one deterministic reusable CSS rule in a
manifest-registered generated sheet; edits update that rule rather than adding
inline styles or new classes. Imported stylesheets and unrelated resources remain.

Existing styles retain semantic tags; new styles may choose tags. Paragraph/heading
styles preserve IDs, classes, links and emphasis. List/table/caption containers
retain their structure. Inline and more-specific/important CSS still participate
in the cascade. Unsupported declarations or externally modified generated sheets
are reported instead of silently overwritten. Version-2 style metadata retains
names/tags; version 1 migrates without losing identities or imported CSS.

Styles are validated transactions. Valid pending text drafts form a separate Undo
checkpoint; invalid/conflicting drafts block the transaction. Export retains
actual style CSS. Dark paper and diff decorations remain view state. Copying text,
Save and EPUB export never inject review marks into author markup.

## Direct formatting and style workflows

The isolated direct-formatting layer and visual b/i policy are implemented.
Named-style promotion is implemented with an explicit property preview. Ribbon
reorganization, book theme management and conservative style optimization are
implemented. See [ribbon
reorganization](https://github.com/VasoliChatGPTOrg/BookProof/issues/217),
[generated direct formatting](https://github.com/VasoliChatGPTOrg/BookProof/issues/218),
[update style from selection](https://github.com/VasoliChatGPTOrg/BookProof/issues/219)
and [style optimization](https://github.com/VasoliChatGPTOrg/BookProof/issues/220).

### Separation of author styles and direct formatting

Selected text fonts/sizes and paragraph alignment use a persistent, generated
`Styles/bookproof-overrides.css` layer. The Paragraph formatting dialog applies
only checked properties, including spacing and indentation. Core transactions
also accept validated character or paragraph property sets, such as color.
These operations leave imported CSS and the reusable named-style stylesheet
unchanged. Only edited XHTML gains an override link, placed last in its head;
unrelated resource bytes remain unchanged. Export/reopen retains both the
manifest registration and the effective formatting in every edited resource.

Rules use a collision-checked `bp-d-<id>` scope class plus a stable value class,
for example `.bp-d-12ab34cd.bp-d-12ab34cd-1`. Two class selectors override normal
named paragraph rules without depending on the element tag. Equivalent property
sets reuse a rule. Replacing one property keeps other local properties and author
classes, IDs, language, links, notes and permitted markup. Character selections
use spans; paragraph changes add classes to existing elements. No new inline
style attributes or persistent `!important` declarations are added.

A private Design model checks the computed values and winning declaration before
adopting the edit. Stronger ID selectors, inline author styles, important rules
and values the CSS engine cannot resolve produce a localized refusal and leave
the book/history unchanged. Inherited important values do not block an explicit
child declaration. Edited generated metadata/CSS is preserved and refused rather
than overwritten. The validation profile can approve intact generated classes
whose properties it allows, or disable that approval; an arbitrary class prefix
never grants approval. Reading, theme and diff decoration remain view state.

Local changes share the validated draft checkpoint and atomic Undo/Redo policy.
Local normalization and generated-rule collection share that same user transaction.

### Visual bold/italic versus semantic emphasis

New visual Bold/Italic operations author `<b>`/`<i>`. Toggle and Clear operate on
visual marks while retaining existing `<strong>`/`<em>` semantics and their IDs,
attributes and links. Copy formatting can read the appearance of semantic marks;
painting authors visual marks. Explicit semantic wrapping commands remain
available for importance and emphasis. Mixed and reverse selections retain text,
semantic boundaries and the shared draft history.

### Update named style from selection

Right-click a named style tile or the gallery's current choice and select
**Update [Style] to Match Selection**. The Styles tab and command search also
expose this operation separately from Apply and Modify. Selected paragraphs must
already use the target style. A caret uses the current paragraph; a text range
limits the initiating local edits and cleanup. The preview identifies the style,
selector, selected paragraph count and book-wide consumer count.

Only properties contributed by generated local edits are offered. Every property
starts unchecked; mixed or missing local values are listed and require an explicit
value. The chosen delta updates the deterministic named-style rule. Author CSS
remains intact; stronger conflicting author rules refuse the transaction. Other
consumers inherit the new definition while retaining their independent local edits.

Cleanup examines only completely selected local owners and only the approved
property keys. It retains residual properties such as color when promoting a font.
Before removing a declaration, it compares the supported computed appearance of
all elements in that XHTML. A relative value or selector dependency that would
change appearance stays local, even when the declaration text matches the named
rule. Unsupported computed appearance refuses adoption. The separate Optimize
Styles command can preview broader wrapper and unused-rule cleanup.

The update and its necessary cleanup form one atomic Undo/Redo transaction. Valid
pending drafts retain a separate preceding checkpoint. Cancel and stale previews
preserve the book and newer drafts. All live views refresh, and EPUB export/reopen
retains both shared styles and independent local changes.

### Lazy local normalization and explicit Optimize Styles

Direct formatting normalizes the affected paragraph range on its transaction's
worker. Draft changes also schedule delayed background analysis, configured by
`Studio:Timing:StyleOptimizationMilliseconds` (750 ms by default). Code adopts a
current result without replacing its editor; the cleanup folds into the latest
source Undo step. Design keeps its active DOM nodes while typing and adopts its
pending cleanup with Apply. Apply prepares both the captured sources and an
optional normalized candidate. Newer drafts select the captured version with
its rules intact, retaining the newer draft instead of adopting stale cleanup.

Only generated declarations and wrappers are candidates. Class and tag changes
are lexical patches; text, IDs, language, comments, links, notes, page markers and
unrelated source bytes remain intact. Local analysis examines affected paragraphs,
and immutable class-reference facts survive snapshots so later collection reparses
only changed XML resources. An initial liveness scan also includes foreign SVG/XML;
scripts or unreadable resources prevent unused-rule deletion. Georgia → Arial →
Georgia retires unused overrides within the same formatting transactions.

Canonical classes share declarations only after a computed-appearance proof in
their actual context. Adjacent compatible generated spans merge and redundant
nesting flattens without crossing author boundaries. A pure generated text span
may share an existing base plus visual `<b>`/`<i>` for ordinary bold/700 or italic
differences. Semantic ancestors, meaningful attributes, oblique or other weight
semantics remain intact. New visual wrappers must also retain neutral inline boxes.

An explicit **Styles → Optimize Styles** command offers a preview, change
counts, cancel, a single undoable transaction and Selection / Current XHTML /
Entire EPUB scopes:

1. **Conservative**: remove redundant or unused *generated* wrappers/classes
   and equivalent local rules without altering effective styles or semantics.
2. **Consolidate**: share generated formatting combinations across compatible
   locations where cascade and semantics remain equivalent.
3. **Refactor (suggestions)**: propose complete paragraph patterns occurring at
   least twice, preserving their saved named-style basis and local deltas.
   Choose one offered pattern and approve its new name before committing it.
   Imported classes remain attached and imported CSS is never rewritten.

The dry run shows exact source changes, counts and skipped cases. Conditional or
pseudo selectors, unresolved external/missing stylesheets and unsupported CSS are
conservatively reported rather than guessed. Supported inline and important rules
remain part of the actual cascade proof. Cancel and stale source/profile/session
approvals preserve the book. Explicit optimization is one reversible transaction;
valid pending drafts retain their preceding checkpoint. Exact XHTML mappings and
bounded CSS diff mappings preserve selections, carets and reading anchors, including
an inactive CSS editor. Regressions cover multi-spine books, Unicode, comparison,
export/reopen, stale workers and draft/committed Undo.

### Styles ribbon and immediate formatting

Home keeps immediate selection-level editing, a primary Paste with compact
Cut/Copy actions, a themed 210-DIP font-family choice and a compact font-size
choice. Document Find is in View and remains available through Ctrl/Cmd+F;
top-row command search remains a distinct action.

Styles owns the full gallery and selector. Every built-in and imported style
has a specimen, with scrolling and the full dropdown available at narrow
widths. Its management menu provides New, Modify, Duplicate, Delete, Update
from selection and CSS inspection. Each style's context menu targets that
style for Apply, Modify, Duplicate, Delete and Update. Duplicate starts
a new independent identity in the style editor. Delete removes only unused
BookProof user styles; reassign existing paragraphs before deleting a used
style. Built-in and imported definitions remain protected.

Book Themes offers Classic and Modern typography/palettes, plus named sets
captured from the book's owned styles. Applying a set updates shared property
definitions while retaining current style names, tags and classes. Imported
author CSS and direct overrides remain. Saving stores an immutable set in a
manifest-registered theme library; deleting a library entry leaves applied CSS
intact. These are explicit undoable EPUB transactions, separate from the
Light/Dark/System application theme and reading preferences. Dialog approval
is refused after a book or draft changes. All actions remain searchable, and
gallery context actions retain the chosen style identity.

## Find and replacement

Ctrl/Cmd+F opens Find; Code context also offers current-source Find/Replace.
Targets are Current document, Revision EPUB and Changes. Representations distinguish
literal raw source from rendered text. Options include case, whole-word and bounded
regex matching. Search includes relevant drafts and skips invalid/unmappable
rendered resources explicitly. Results carry file/range/context; navigation retains
source ownership, focus, drafts and directional selections.

Changes search respects the visible review filter. Source results navigate exact
UTF-16 ranges in Code; rendered results use semantic locations and map only exact
supported source ranges. Replacement previews captured matches, validates resource syntax
and rejects stale contexts; read-only originals are never replacement targets.
Replace all remains bounded, atomic and undoable. Hidden/floating Find refreshes
on source changes and project replacement, including identical paths/version counts.

Resource encoding and archive byte guarantees are defined in [project preservation](PROJECT-FORMAT.md).
