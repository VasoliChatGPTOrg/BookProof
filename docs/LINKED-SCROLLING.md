# Optional Code/Design scrolling

The existing Sync menu exposes **Link Code and Design scrolling** when a book
source is in Split. Command search offers the same action. The preference belongs
to that source role: Original and Revision can differ, including when another
source is excluded from the cross-document synchronization group. Switching the
preference does not immediately jump either viewport.

Enabled linkage maps the visible Code line through source/semantic block locations
and rendered text geometry. Design maps the visible block and wrapped text line
back into its source location. File boundaries, differing wrapping, Pages and
Continuous are supported. The whole-book source viewer includes the document's
position inside its containing scroll surface. Horizontal source navigation keeps
unformatted long lines accessible without moving the caret.

This uses semantic anchors within a document, rather than a percentage of the
whole-book scrollbar. Approximate within-line fractions assist reflow; unsupported
or hidden blocks remain unresolved. Invalid Code pauses local following, retaining
the last-valid preview and the draft verbatim.

Scrolling retains selection, caret and keyboard focus. Target viewport callbacks
are suppressed. Input callbacks are coalesced after native scroll state settles,
and obsolete callbacks are removed on view replacement. Passive callbacks from an
inactive representation cannot become a new navigation leader. Explicit selection
navigation (CODE-12) remains available with continuous scrolling disabled.

Each representation records its own reading location and resource. With linkage
disabled, rebuilding Split or reopening the saved project restores those viewports
independently. Code/Design-only switching still follows the active logical reading
location. View capture before saving does not itself start linked navigation.

The project stores optional `CodeReading`, `DesignReading`, per-renderer reading
resources and per-source `SplitScrollLinks`. Older projects default to linked
scrolling and their existing shared reading anchor. Restore sanitizes locations,
fractions and resource paths; replacing a book clears its old reading positions
while retaining the source role's linkage preference.

AvaloniaEdit 12's public horizontal/vertical offset methods only apply its template.
BookProof adjusts the actual native ScrollViewer instead. Regression checks use
nonzero viewport positions so a no-op offset call cannot be mistaken for linkage.

## Preview validity (CODE-14)

Split reports an invalid Code draft immediately, before the debounced preview
rebuild. The notice names the affected resources and exposes validation details in
accessible help and a tooltip. Design continues showing the last valid XHTML;
its old controls cannot write over a newer source revision. A valid replacement
shows Updating Design preview until the matching preview revision is installed.
The notice then disappears. Fixing Code or explicitly discarding the draft are
user actions; switching views never silently repairs or applies malformed input.

## Code appearance and Split orientation (CODE-16)

View → Presentation → Code and Split preferences configures the active HTML
resource's Code font size and scale, independently of the reading geometry.
Code scale multiplies the active document zoom; changing it leaves the document
zoom and Design typography unchanged. Defaults preserve existing source sizing.
The same dialog selects Code beside Design or Code above Design for the active
book source. It does not switch the selected editor mode or modify either book.

The stacked divider supports Up/Down, while side-by-side supports Left/Right.
Both retain Home/double-click balance and the persisted split ratio. Source font
size/scale are per resource; orientation is per Original/Revision source role.
Projects restore these preferences with bounded numeric values and compatible
side-by-side/100% defaults. Reading anchors, selection and the shared draft remain
owned by the same session through orientation and font changes.
