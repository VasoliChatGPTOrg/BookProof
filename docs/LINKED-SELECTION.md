# Linked Code and Design element selection

In Split, the focused editor remains the input owner. A Code caret or selection
locates its supported Design block and corresponding decoded text. Inline element
context also highlights its text. A thin element outline is separate from the
selected review change's margin marker; neither decoration enters EPUB markup.

Design caret/selection maps back through inline tags and entities to source
boundaries. Both directions retain the anchor/active endpoint, including reverse
selections. Source navigation scrolls the other representation into view without
moving keyboard focus. Explicit element selection is distinct from optional
[continuous viewport linkage](LINKED-SCROLLING.md) (CODE-13).

The paragraph Inspector retains paragraph-style editing. Structure and CSS inspect
the actual innermost source element when a valid range is available, including its
ID, classes, ancestry and computed declarations. Unsupported/malformed original
markup can fall back to the enclosing supported block. The location/style model
is cached by buffer revision and reused for caret movement rather than reparsing
the entire source for every selection event.

Selection synchronization requires the preview revision to match the valid source
buffer. A delayed preview refresh reapplies the current input selection. Invalid
source remains verbatim and cannot receive invented offsets from a last-valid
preview. The original supports selection/navigation in both representations and
stays read-only.

Restoring/recreating Split reapplies the active resource's selection outline while
retaining the reading position restored by the workspace. Historical caret locations in
other spine files do not replace the active element. Feedback guards suppress
programmatic target callbacks, and all editor representations share the existing
buffer without applying it.

An explicit structural block index disambiguates duplicate block IDs. An ID-only
location with multiple matches is not guessed. Source navigation uses actual caret
geometry to reveal both axes in a whole-book source viewport.
