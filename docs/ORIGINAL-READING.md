# Read-only original reading

The original is a reference source in Code, Design and Split. Code uses a native
read-only editor; Design uses selectable text without paragraph-editing textboxes.
Both offer Copy and Select through context menus and native keyboard shortcuts.
Accessible help identifies the read-only source and explains copying. Structural
and formatting transformations remain revision-only. The editing session rejects
an attempted original draft update before content changes.

This applies to current-resource and whole-EPUB presentations in Pages/Continuous.
Selection and reading state can change; original resources cannot. Comparison,
correction, restore and style transactions target the revision. Reading/copying
also leaves unrelated revision drafts untouched.

Native regression exercises all twelve view/scope/flow combinations with an EPUB
original, real clipboard copies from source and Design selections, native text,
Backspace and paste attempts, and direct session-write rejection. It compares
every original resource byte and the unrelated pending revision draft. Existing
HTML-original, linked selection and correction/style tests cover the other input
and editing paths. Cross-paragraph Design selection is separate DESIGN-05 work.
