# Element and document language

Review → Proofing → Language exposes two explicit scopes:

- Selected element language changes the chosen revision XHTML element and its descendants.
- Current HTML document language changes the active file's XHTML root. Whole-EPUB view does not expand this operation to other files.

The same commands are available in command search and the Code context menu.
Code targets the smallest enclosing XHTML element of the caret/selection. Design
targets the selected paragraph/heading/list/table-text block; wrap a smaller
inline source range first when a distinct inline language is needed. The dialog
identifies the actual element, ID when present, file and source line/column.
Read-only originals, non-XHTML resources and invalid active drafts are excluded.

## Language values

The dialog offers a BCP 47 tag, inheritance by removing this target's `lang` and
`xml:lang`, or explicit unknown language through empty attributes. Unknown and
inheritance are distinct. Quick choices provide `sr-Latn` and `sr-Cyrl`; other
well-formed tags can be entered, such as `en-GB`, `zh-Hant-TW`, `es-419`,
`sl-rozaj-biske-1994`, and `en-US-u-ca-gregory-x-proof`.

Offline RFC 5646 syntax validation checks ASCII subtag shapes, duplicate variants
and extension singletons, private use and registered grandfathered spellings.
Casing becomes conventional language/script/region casing. This is a syntax
check, not an online/current IANA registration lookup. The input limit is 255
characters. Deprecated grandfathered spellings retain their meaning/spelling;
preferred-language replacements are not applied automatically.

Setting a tag updates both XHTML compatibility attributes consistently. Existing
conflicts are identified in the dialog. Inheritance removes only these target
attributes. Active profile rules must allow the element and both language
attributes when setting a tag/unknown value; removing attributes remains
available under an otherwise valid configuration.

## Draft and scope guarantees

Language operations patch exact source attribute ranges. IDs, links, notes, page
markers, character data, comments, namespaces, unknown attributes and all other
source bytes remain intact. EPUB package language and every other HTML/resource
file remain unchanged. The application UI culture and book character spelling
are unchanged.

Only the active buffer becomes a draft edit, with the normal shared Undo/Redo.
Valid or invalid sibling drafts are retained and are not applied by this action.
Reverse Code selections map through the attribute edits. Committed book bytes
remain unchanged until the regular Apply/Save workflow.

Worker snapshots include source, buffer revision, session/book, profile and
selection context. Changed source, profile, caret, resource or selected Design
block invalidates the pending operation. Cancel writes nothing. Dialog actions
remain reachable in a scrollable form, and invalid tags/profile restrictions
keep the dialog open with a readable error.

## Verification

Core cases cover scripts/regions/extensions/private use/grandfathered tags,
invalid/duplicate/oversized forms, culture invariance, exact namespaced source
patches, inherited/unknown language, Unicode ranges, profile and stale-source
checks, self-closing elements and omission of raw source from target JSON.
Native cases cover Code reverse selections, Design and whole-book scope,
unrelated invalid drafts, shared Undo/Redo, profile restrictions, cancellation,
stale contexts, original protection and real dialog validation.

[Native language dialog capture](design/implementation/element-language.png).
