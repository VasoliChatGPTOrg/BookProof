# Editing and search

## Source and Design

Code uses AvaloniaEdit; Design edits linked book paragraphs. Split shares one
draft and Undo history. Original sources and non-content resources are read-only;
writable revision XHTML can be edited. Invalid drafts retain exact source and the
last valid preview. Ctrl/Cmd+Enter applies valid drafts; view changes do not apply
them. Undo/Redo targets the active draft first; committed transactions require
pending drafts to be resolved. Cross-file Find replacement is one transaction.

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

## Word-style named styles

Home provides style previews, the full style selector, Modify and New. Select a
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
checkpoint; invalid/conflicting drafts block the transaction. Native Design renders
a supported CSS subset, not full browser layout. Export retains actual style CSS;
dark paper and diff decorations remain view state. Copying text, Save and EPUB
export never inject review marks into author markup.

## Find and replacement

Ctrl/Cmd+F opens Find; Code context also offers current-source Find/Replace.
Targets are Current document, Revision EPUB and Changes. Representations distinguish
literal raw source from rendered text. Options include case, whole-word and bounded
regex matching. Search includes relevant drafts and skips invalid/unmappable
rendered resources explicitly. Results carry file/range/context; navigation retains
source ownership, focus, drafts and directional selections.

Changes search respects the visible review filter. Source results navigate exact
UTF-16 ranges in Code; rendered results use semantic locations and map only exact
supported source ranges. Replacement previews captured matches, validates XHTML
and rejects stale contexts; read-only originals are never replacement targets.
Replace all remains bounded, atomic and undoable. Hidden/floating Find refreshes
on source changes and project replacement, including identical paths/version counts.

Resource encoding and archive byte guarantees are defined in [project preservation](PROJECT-FORMAT.md).
