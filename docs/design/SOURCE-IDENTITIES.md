# Source identities in comparison

Each live book pane retains its Original/Revision title and shows the current
resource path beside it. A persistent Read-only or Editable label remains visible
even when that pane is inactive. The lock/pencil icon follows the actual buffer
permission: revision CSS, package metadata and other unsupported textual resources
remain read-only. PDF has its own permanent Read-only label.

The full book name, resource path, source side and permission are available from
the header tooltip and accessible name. Header help explains revision drafts or
selection/copy-only access. Long resource paths truncate without expanding the
workspace. Switching Code/Design/Split, moving between files, rebuilding panes or
loading PDF 3-way updates identities without applying drafts or modifying inputs.

Two native checks cover independent source paths, all three renderers, revision
CSS/metadata permissions, repeated pane replacement, retained drafts and unchanged
original/PDF bytes. Light/Dark captures at the 980-pixel minimum width were visually
inspected; the PDF renderer uses a synthetic raster fixture in these captures.
The existing long-name regression also checks text truncation and accessible full
paths across both themes.

- [Light capture](captures/source-identities/light.png)
- [Dark capture](captures/source-identities/dark.png)
