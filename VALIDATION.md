# Verification · 13 November 2026

- Release solution build: .NET SDK 10.0.404, zero warnings, zero errors.
- Core regression suite: 26 passed, zero failed. Includes randomized edits and the supplied Kant EPUB.
- Supplied EPUB: 18 spine documents, 80 footnote references, 80 note bodies, 393 page-start markers. No-edit round-trip preserved every resource byte-for-byte.
- GUI exercised on a Linux desktop: three-pane import/demo, highlighted text changes, source-word restoration, independent footnote diff, page-marker driven PDF navigation, structure/style inventory, review marking, project save and EPUB export.
- The exported GUI-test EPUB was parsed as XML and checked for the restored negation. The project archive was inspected for the PDF, selected comparison options and reviewed-change state.
- Portable distribution launched from its actual staging folder with the included native libraries and fonts. Windows and macOS binaries were not executed in this environment. The included CI workflow has not been run.
- The reader uses neutral native typography rather than full browser CSS layout. Complex math, SVG, tables and generated CSS content require separate visual inspection. This app's profile checks are not a replacement for EPUBCheck.
