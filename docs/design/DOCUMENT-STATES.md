# Active, focus and document states

Active source headers have an accent bottom line independent of which toolbar or
tool currently owns keyboard focus. Switching to Original, Revision or PDF moves
that line without changing document content. Existing lock/edit icons and visible
Read-only/Editable labels retain their permission meanings.

Document tabs show a dot and italic text for unapplied drafts. Accessible help
separates clean editable text, unapplied drafts, invalid unapplied drafts and
read-only sources, and identifies the selected document. The dot clears when the
draft returns to its baseline or is applied. It does not mean the whole project
has been saved: the title bar continues to report project Save state separately.
Full-path accessible names and tooltips remain available. State refresh builds
buffer/path lookup tables once, avoiding nested scans for every open tab on each
keystroke.

Keyboard focus has a two-pixel outline on custom tab templates and buttons.
Selected tabs keep their separate bottom line when focus moves elsewhere. Hover
uses the existing surface highlight and does not select a tab. All artwork uses
the shared theme palette and leaves document styling independent.

Native checks exercise actual focus transitions between read-only Original,
Revision and PDF; active borders; valid and invalid sibling drafts; exact source
selection and shared Undo; keyboard focus versus selection versus pointer hover;
and live Light/Dark changes. They verify unchanged original bytes and retained
unrelated invalid drafts. Existing source-permission and long-path checks cover
read-only CSS/metadata, minimum widths and full accessible resource paths.

Light/Dark captures were visually inspected after forcing a complete headless
repaint; incremental capture frames can omit unchanged text after theme changes.
The native test separately checks that unmarked inline text retains its paragraph
ink. This capture refresh affects tests only.

- [Light capture](captures/document-states/light.png)
- [Dark capture](captures/document-states/dark.png)
