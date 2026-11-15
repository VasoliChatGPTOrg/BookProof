# Document view preferences

View → Presentation → Document view preferences configures the active book source.
Paper width/height and four margins use view pixels; they do not describe a printed
EPUB label, physical PDF page, or print-ready page setup. Reflow paper to pane width
wraps paragraphs to the available reading pane, capped at the chosen nominal width.
Fixed width retains that width and enables horizontal scrolling. Both Pages and
Continuous use the same text width and margins; Pages additionally use the chosen
height ratio. Oversized nonbreaking blocks remain visible rather than truncated.

Reading zoom remains independent per book source; PDF retains its own controls.
The existing status slider and the dialog set the same zoom preference. Reset paper
and zoom restores the default geometry/reflow and 100% for that source only. Cancel
leaves the workspace unchanged. Dialog margins are validated, restored values are
sanitized, and narrow panes clamp effective margins to retain a usable text area.

Preferences persist in the project's optional per-source Presentations dictionary.
Older projects use the previous 740-pixel responsive paper and 25-pixel margins.
They do not apply drafts, write EPUB CSS or alter original/PDF bytes. Source files,
semantic reading anchors and pending edits survive reflow and project reopening.
These are reading preferences; named paragraph styles remain the content/CSS editor.
