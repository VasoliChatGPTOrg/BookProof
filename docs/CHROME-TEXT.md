# Bounded titles and resource names

The title bar reserves fixed space for the brand, save state, command search and
settings. The project title receives the remaining width. Long or multiline
metadata cannot push those commands outside the supported window width.

Project titles, source filenames, document-tab captions, resource boundaries and
global messages use a single visually trimmed line. Their underlying strings are
unchanged. Tooltips and accessible names retain complete text, with document tabs
exposing both the source side and full archive path. Global-message descriptions
update when the message changes.

Document tabs cap caption width while keeping their original document-location
tags. Book explorer headers retain their full data and accessible descriptions;
their visual width follows the sidebar width and hierarchy depth. Resizing a
sidebar updates that limit without rebuilding or renaming resources. The tree
clips its drawing to its own viewport.

Native verification uses a multiline title exceeding 2,000 characters, a
220-character book name, a long nested XHTML path, and a long PDF filename. It
checks Light/Dark at 980 and 1480 pixels, bounded title/search/save geometry,
document tabs and explorer headers, three-source headers, full accessible text,
and retained draft/resource bytes. Existing resource-navigation and compact-ribbon
checks also pass. These presentation limits do not change EPUB paths, IDs,
metadata or exported content.
