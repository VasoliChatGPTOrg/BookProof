# View continuity

The workspace stores selection/caret and reading viewport separately. Scrolling
does not move the text selection. Each book source remembers its reading resource
and a semantic block/ID with a fractional position inside that block; Code also
retains its source-line position and horizontal offset.

Code/Design/Split switching maps supported semantic text locations back to source
through inline markup and entities. It preserves directional selections, drafts
and the active file. Design restores an editable caret for a supported revision
paragraph; originals retain read-only text selections. Invalid source remains a
draft with a last-valid preview, rather than being applied during a view change.

Pages/Continuous reflow restores the approximate reading anchor. Current HTML
selects the resource at the source's reading location; Entire EPUB returns to
that location across spine files. Explicit Edit mode activates the revision when
the original was previously active. Replacing one input resets that input's view
locations while retaining its peer's state.

The footer zoom controls the active book source or PDF. Book zoom changes source
font rendering and Design text/line height without changing styles or exports.
The sources retain independent zoom values. Reset zoom is in the slider's context
menu. Explicit source font size remains separate from the zoom multiplier.

PDF preferences retain physical page, manual zoom or Fit width/Fit page, and the
viewport's normalized position on that page. Hiding/recreating its pane or opening
the saved project restores those preferences; changing the physical page resets
the previous page's panning position. PDF data remains unchanged.

These optional workspace fields are copied and bounded during project save/load.
Unsupported semantic targets remain unresolved rather than gaining invented
coordinates. Configurable synchronization groups and Locked/Manual linkage build
on this state and remain tracked in the navigation/synchronization priority plan.
