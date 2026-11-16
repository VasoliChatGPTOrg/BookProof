# Comparison decorations and book formatting

Semantic comparison marks are Avalonia `Run` background/foreground bindings and
strike/underline decorations. `MapProjectionPositions` maps committed source text
onto a separate Design DOM; `AddInlines` decorates controls without changing that
DOM or its source buffer. Modified drafts deliberately do not receive committed
diff positions. Review decisions live in project metadata.

Source formatting is an explicit draft transaction that adjusts tag attribute
layout while preserving text whitespace. Author styling belongs to XHTML/CSS and
must survive comparison, including real underlines, strike elements and emphasis.
Neither applying source formatting nor exporting a book should remove those
styles merely because their appearance resembles comparison marks.

The native acceptance check starts with real insertion/deletion decorations and
independent author underline/strike/emphasis markup. It changes themes, paper,
renderers, mode and review state, then checks every committed resource byte. It
formats source attributes with shared Undo/Redo, applies the intentional edit,
and snapshots the resulting resources. Save/reopen and EPUB export must preserve
that exact resource set and every byte, including author formatting; the original
must remain identical throughout. The fixture explicitly allows its author inline
style in the validation profile; export validation remains enabled.

This verifies the existing display-only decoration architecture through actual
persistence paths. It does not implement separate line-based source comparison.
