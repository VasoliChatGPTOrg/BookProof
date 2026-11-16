# Collapsible PDF reference preview

Inspector includes an initially collapsed **PDF source** section in Edit,
two-source Compare, and three-source Compare. Expand it for a compact read-only
reference; **3-way** opens the existing full PDF column. Previous/next controls
operate on the same physical PDF page. In Edit or two-source Compare they retain
the EPUB editing context. In three-source Compare the existing PDF navigation and
synchronization rules apply.

The preview borrows the current display bitmap from the main PDF renderer. It
does not create a second renderer, raster cache, or color-conversion pipeline.
Collapsing releases its image binding; expanding reuses the current page without
rerendering. Switching Code/Design/Split or work modes retains expansion in the
current window. Expansion is a presentation choice and does not dirty the project.

The compact and full views share physical page selection, display-only night
colors, and the current source-bound reference rectangle. The preview uses a
uniformly scaled view box so the rectangle stays aligned with the scan. Reading
the preview does not mark changes reviewed or verified, and does not edit the PDF
or EPUB. Filename/page/appearance labels have full accessible names and tooltips.

While loading or after a render failure, the preview hides the previous page and
shows the current status. Retry uses the existing page-specific retry command.
Clearing/replacing a project and closing the window detach image bindings before
owned bitmaps are disposed. The renderer's generation/source guards continue to
reject late results. Preview controls wrap inside the Inspector's available width;
the Inspector remains scrollable when the section is expanded.
