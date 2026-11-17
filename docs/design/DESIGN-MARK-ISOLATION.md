# Design review marks are display state

The existing Avalonia-run decoration path does not write marks into the Design
DOM, source buffers or CSS. Reviewed fingerprints are project metadata. Modified
and invalid source panes do not reuse committed diff positions when rebuilding the
last-valid preview. Author markup remains separate; see DECORATION-ISOLATION.md.

A native end-to-end test now covers copying decorated Original text as plain text,
review metadata, invalid-draft last-valid preview without committed Revision marks,
unchanged original/revision resources and exact resource bytes after project
Save/reopen and EPUB export. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
not a second decoration implementation.
