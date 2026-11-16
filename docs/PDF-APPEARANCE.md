# Original PDF colors and optional night display

The PDF uses its original rendered scan colors by default, independently of the
application theme and EPUB paper preference. Right-click the PDF and select
**Night colors (display only)**, or use the same command in command search. The
menu check, PDF zoom caption, source status and accessible image description identify
night display explicitly. Reference-rectangle help remains available alongside it.
Turn night colors off when verifying the scan's original colors or illustrations.

Night display maps white paper to #1b242b and black ink to #d9e3ea while retaining
antialiased contrast. It transforms an image copy after page rendering; it never
rewrites PDF bytes, cached original PNG data, EPUB content, CSS, reference rectangles,
calibration or proof records. Switching back decodes the original cached raster.
Changing application theme or EPUB paper never enables night colors implicitly.

Page size, zoom, page number and reading position remain intact. The choice belongs
to the PDF view state and survives page/view changes and portable project reopen.
Older projects default to original colors. Opening a new PDF resets the preference
to faithful original colors; reopening a saved project's same PDF restores it.
Capturing a PDF reading position preserves this appearance preference.

There is one displayed bitmap; replaced or stale bitmaps are disposed. Display
conversion is serialized per window, queued obsolete requests do not start, and
existing generation/source guards prevent a late original-color request from
replacing a newer night page or repopulating a closed workspace. The original page
cache retains its existing page/byte limits without a second night-raster cache.
Night toggling can reuse a cached page without running PDFium again.

Dynamic PDF context commands are connected to the live command dispatcher and
removed from its registry when their view retires. The reference-rectangle commands
therefore remain functional after view rebuilds as well as through command search.

Core persistence checks retain original EPUB/PDF bytes, preserve the preference
and cover legacy/no-PDF fallback. Native pixel checks verify original/night/restored
colors and unchanged dimensions/input arrays. Integration checks cover app/paper
independence, source draft/focus retention, unchanged renderer cache, real context
menu toggling, project reopen, new-PDF reset, reference-menu operation and late
workers. Release compilation has zero warnings/errors; all 103 core checks and all
29 focused PDF GUI checks pass.
