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
pending drafts to be resolved. Cross-file Find replacement is one transaction.

Double-click text in Design to place the editing caret. Press F2 to edit a
selection in the rendered paragraph. Clipboard actions operate on text, while
XHTML inline elements and line-break markup stay in the draft.

The Home ribbon toggles bold, italic, underline and strikethrough in selected
Revision text. Ctrl/Cmd+B, I and U also invoke the first three commands. A mixed
selection gains the mark throughout; a fully marked selection loses it. The
commands preserve other marks, links, IDs and author attributes, retain reverse
selections, and use the same draft Undo history in Design, Code and Split.
Current implementation generates semantic `strong`, `em`, `u` and `s` marks and retains book CSS.
The planned visual Bold/Italic default is `b`/`i` for more readable XHTML, while
preserving author `strong`/`em` semantics; see [direct formatting below](#planned-direct-formatting-named-style-updates-and-optimization).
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
Clear removes those direct marks from the selection. Both operations retain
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

The current Home ribbon provides style previews, the full style selector, Modify
and New. Select a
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

## Planned direct formatting, named-style updates and optimization

This section records the desired authoring model and UI follow-ups; it is a
**specification, not a claim of existing implementation**. See [ribbon
reorganization](https://github.com/VasoliChatGPTOrg/BookProof/issues/217),
[generated direct formatting](https://github.com/VasoliChatGPTOrg/BookProof/issues/218),
[update style from selection](https://github.com/VasoliChatGPTOrg/BookProof/issues/219)
and [style optimization](https://github.com/VasoliChatGPTOrg/BookProof/issues/220).

### Separation of author styles and direct formatting

Changing a selected font, size, line spacing, indentation, color, alignment,
etc. in Design, Code or Split creates a **local override**. This must never
change a shared named style until an explicit named-style update is invoked.
Preserve three ownership domains: imported author CSS, reusable BookProof named
styles and BookProof-generated direct-formatting overrides. The existing
manifest-registered named-style sheet continues to own reusable style rules.
Direct-formatting differences belong to a separate generated and
manifest-registered override sheet (for example `bookproof-overrides.css`),
created when needed. The ownership separation matters more than any particular
physical filename, provided exported EPUBs retain the authoring semantics.

Apply local character-range differences using generated `span` classes and
paragraph-level differences using generated classes on paragraphs, headings
and other supported elements. Avoid uncontrolled inline `style` attributes,
new CSS classes for every click, and rewriting imported CSS. For example:

```html
<p class="body">Ovo je <span class="bp-d1">primer</span> teksta.</p>
<p class="body bp-d2">Drugi pasus.</p>
```

```css
.bp-d1 { font-family: Georgia, serif; font-size: 14pt; }
.bp-d2 { text-align: justify; line-height: 1.5; }
```

The shared `.body` definition remains unchanged. Generated rule identities
must be stable where possible and must not collide with imported names. Update
EPUB manifest registrations and resource stylesheet links in every affected
spine item; exports and reopened books must retain the same formatting.

The author CSS cascade is not a simple three-layer priority stack. Generated
direct overrides must account for selector specificity, order, inheritance,
important declarations and pre-existing inline author styles. Do not
indiscriminately attach `!important` to force results. Unsupported conflicts
must remain diagnosable, and selection-level changes that cannot be expressed
safely must not pretend to have applied. Author IDs, language, links, notes,
page markers, arbitrary permitted attributes and unaffected source bytes
remain intact. Review/diff decoration and reading/neutral display preferences
remain non-author view state and must not enter the EPUB.

### Visual bold/italic versus semantic emphasis

Prefer short `<b>` and `<i>` elements for **newly authored visual** Bold and
Italic operations in readable XHTML. `<strong>` and `<em>` have different
semantic meanings and are not merely verbose synonyms. Retain existing
semantic tags and provide separate operations where semantic importance or
emphasis is actually intended; never silently normalize existing book markup
from one form into the other. The previous Home Bold/Italic policy generated
`strong`/`em`; its implementation and regressions must be revised explicitly,
without changing other unrelated inline marks. Preserve correct mixed and
reverse selections, existing links, IDs and shared draft Undo.

### Update named style from selection

The Styles ribbon and a named-style gallery item's context menu provide
**Update [Style] to Match Selection**. The user may directly format a passage
first, leaving other consumers of that style unaffected, and then explicitly
promote chosen changes to a named style. This is distinct from **Apply Style**
(apply the current definition) and **Modify Style** (edit its definition).

Show the named-style target and the supported properties to be promoted,
especially for mixed selections; do not copy every incidental computed CSS
value into the shared definition. Apply the chosen delta to the reusable
style rule, allowing all its consumers to inherit the change. Remove only
those initiating selection overrides now made truly redundant, retaining
unrelated local changes. Preserve the imported author rules, specificity,
semantic element tags and styling of unaffected elements. This operation,
including necessary cleanup, forms one atomic Undo/Redo transaction under
existing draft validation/checkpoint rules, refreshes open views and persists
through export/reopen.

### Lazy local normalization and explicit Optimize Styles

After a local edit or relevant draft commit, normalize only the affected
generated markup/rules: reuse an equivalent safe class instead of minting a
new one; remove stale/redundant generated overrides and empty wrappers; merge
adjacent compatible spans where this does not cross semantic, link, language,
ID, footnote or page-marker boundaries. Repeated changes such as
Georgia → Arial → Georgia should not leave multiple unused generated rules.
Do not scan or rewrite the whole EPUB on every selection-level operation.
Declaration-text equality is not sufficient to prove effective CSS equivalence
under inheritance and specificity.

An explicit **Styles → Optimize Styles** command offers a preview, change
counts, cancel, a single undoable transaction and Selection / Current XHTML /
Entire EPUB scopes:

1. **Conservative**: remove redundant or unused *generated* wrappers/classes
   and equivalent local rules without altering effective styles or semantics.
2. **Consolidate**: share generated formatting combinations across compatible
   locations where cascade and semantics remain equivalent.
3. **Refactor (suggestions)**: propose promoting common local patterns to
   named styles, but only commit that restructuring after user approval.

Skip and report cases whose visual and semantic equivalence cannot be
established safely. Preserve unsupported author declarations and untouched
resource bytes; verify large multi-spine books, high specificity, `!important`,
inline author styles, Unicode, selection identity and Code/Design round-trips.

### Styles ribbon and immediate formatting

Keep Home focused on immediate selection-level editing, including compact
Cut/Copy/Paste and a wider font-family selector (roughly 190–220 px where
layout permits). Remove the redundant Home Find button while preserving
Ctrl/Cmd+F for **document text search** and keeping top-row **command search**
as a distinct action. Move the full style gallery, selector and named-style
management into a dedicated **Styles** ribbon, with groups for Apply Style,
Manage Styles (New, Modify, Duplicate, Delete, Update from selection and CSS
editing) and **Book Themes** (collections of book typography/styles/palettes).
Book themes affect authored EPUB content only when intentionally applied and
are not the Light/Dark/System *application* theme or paper/reading preferences.
Styles remain accessible through their gallery context menu and command search.
Avoid interpreting a conceptual control sketch as a pixel-accurate layout.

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
