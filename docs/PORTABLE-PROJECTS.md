# Portable projects

A `.bookproof` project contains the loaded book payloads, local assets already
present in those books, optional original PDF, review state and workspace views.
Reopening it does not require the original input paths to exist. Moving the
project file to another directory keeps those payloads available.

| Session | Embedded content | Workspace |
|---|---|---|
| HTML baseline + EPUB revision | Original HTML and its loaded CSS/images; complete revision EPUB | Compare |
| EPUB baseline + EPUB revision | Both EPUB payloads and their resources | Compare |
| Either comparison with a scan | Both books plus original PDF bytes/name | Compare; optional third source |
| Single revision EPUB | Revision and its resources; no baseline payload | Edit |
| Single revision with a scan | Revision plus original PDF | Edit; Inspector PDF preview remains available |
| Baseline only | Original book and its loaded resources | Read-only source in Compare |

Unused payloads are absent rather than represented by fabricated empty books.
Book names and resource bytes are retained. PDF data remains independent of its
view settings. Loaded standalone HTML assets use `before-assets/` or
`after-assets/` entries; EPUB resources stay inside their embedded EPUB payloads.

This portability covers resources already loaded into the book catalog. It does
not turn remote links or unimported external dependencies into embedded assets.
Opening a project restores loaded local styles from its archive, without asking
for the previous input directory.

Save applies valid drafts under the existing shared draft policy. Editor/source
selection, single-book Edit mode and optional scan are restored on reopen. The
project container is distinct from a reviewed EPUB export.

See [project compatibility](PROJECT-COMPATIBILITY.md) for supported versions,
protected recovery copies, retained optional data and incompatible-file errors.

## Acceptance evidence

The core portability matrix writes seven session combinations, removes every
input file/directory, moves each project, then reopens it. It compares every
loaded resource byte, source role/type, PDF bytes/name, review state and payload
presence, including hidden original text whose local stylesheet must still work.

The native acceptance check uses real file-backed revision inputs, edits and
saves a noninitial resource, removes all inputs, moves the project, and reopens
in a fresh window. Both with/without a real PDF retain Edit mode, the exact
applied text and Code selection, unchanged resource bytes and no pending drafts.
