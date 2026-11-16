# Local book operations

BookProof's basic book workflow runs from local data. Command search filters
in-memory command/style definitions; action icons use embedded native geometry;
UI/reading fonts are bundled; document preview uses native controls over the
loaded model. Validation, comparison, source analysis and serialization run in
the application process. Save, EPUB export and JSON reports write local files.
No account, model endpoint or network service is required for these operations.

Book parsing creates an AngleSharp context with CSS support and no resource
loader. Remote HTML stylesheet/image references are excluded from standalone
asset loading and stylesheet attachment. XML source folding/navigation use
`DtdProcessing.Ignore` and a null resolver. F12 reference navigation resolves
only resources already present in the loaded book. Source URLs remain book data.

Build-time package restore, GitHub Actions, and downloading VMware runner images
are separate development/provisioning workflows. They are not application
runtime dependencies.

## Native acceptance check

A file-backed baseline references a local recording endpoint for its external
DTD, stylesheet, CSS import, font, background image, script and image, and carries
an event-handler marker. The probe returns a bounded response if contacted, so
this check does not depend on an unavailable public service.

The native test loads the file and revision, awaits XML source analysis, switches
Code/Design/Split and whole-book scope, renders a real frame, searches commands
and book text, creates a native icon, edits/Applies/Undo/Redoes revision text,
validates, saves the project, exports EPUB and exports a JSON report. It requires
zero resource connections, unchanged baseline bytes and an unexecuted DOM marker.
The intentionally different comparison baseline can produce semantic findings;
the test explicitly permits those findings for its output-path check. This is
not a claim that the fixture passes EPUB acceptance validation.

This check covers the native workflows above. Preview security, the supported
CSS subset, richer renderers and cross-platform UI verification retain their
separate backlog items.
