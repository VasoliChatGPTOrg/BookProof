# Verification

## 15 November 2026 — new workspace, version 0.3.0

Verified locally using .NET SDK 10.0.404:

- Fresh Release solution build: zero warnings/errors.
- Core regression suite: 93 passing checks, including semantic styles, clean CSS,
  export/reimport, draft safety, and transactional Undo.
- Native GUI suite: 142 passing checks, including an assembly/resource check that
  the retired MainWindow GUI is absent and normal/demo startup uses StudioWindow.
- Crash reporting: five isolated child-process checks cover startup, UI, managed
  thread, unobserved task, and blocked application-folder fallback.
- Packaging suite: two passing tests covering all seven archive layouts and
  startup instructions for the new default UI.
- Icon generator: 92 icons and all 96 generated assets match their manifests.
- Source changes are pushed to main after each feature. Local checks and a
  successful push do not establish that a GitHub Actions artifact has completed.
- The latest complete GUI run covers REVIEW-02 grouping, DIFF-13 incremental
  comparison/selection, PDF-09 rectangles, PDF-10/REVIEW-11 context-bound proof,
  CODE-05/06/07 source transformations, UI-08 status and THEME-07/09 icon roles.
- The full run also includes DESIGN-07 original reading/copy across all twelve
  view/scope/flow combinations, SAVE-07 export isolation and CODE-03 local XHTML
  completion with native popup/prefix/Escape/Undo and stale-context guards.
- The full run also covers CODE-04 exact syntax diagnostics and FIND-02 rendered
  versus raw source search, including the shared CR-only source mapping fix.
- FIND-03 passes the focused native options/minimum-size check and core Unicode,
  whole-word, regex syntax/timeout and zero-length match regressions.
- VALID-08 additionally passes the focused native internal-check scope regression.
  The external EPUBCheck workflow is documented; EPUBCheck itself was not run.
- Remote Actions results for these pushes could not be read: this environment
  blocks `api.github.com`. Release build, core, GUI and packaging results above
  are local evidence; GitHub CI completion remains unverified.
- Native Skia captures are recorded in [the implementation gallery](docs/design/implementation/README.md).
  They show the actual new UI; remaining capabilities are tracked in the backlog.

The notes below describe the earlier baseline and must not be mistaken for
current cross-platform execution or current feature completion evidence.

## Historical baseline — 13 November 2026

Verified in this cloud Linux workspace using .NET SDK 10.0.404:

- Release solution build: zero warnings, zero errors.
- Core regression suite: **30 passed**, zero failed. Includes source editing, strict XHTML rejection, no partial changes on errors, source offsets with duplicate headings/CRLF, auxiliary-document editing, project persistence and unchanged-resource preservation. The optional external Kant EPUB from the imported documentation was not supplied or rerun in this session.
- GUI regression suite: **6 passed**, zero failed. Runs Avalonia Headless with the real Skia text renderer and embedded fonts. Covers compact ribbon, EPUB-to-source navigation, multiple file tabs/drafts, apply/undo snapshots, rejection of a batch containing invalid XHTML, read-only originals/resources, docking, floating/redocking with content preservation, and shortcuts from a floating window.
- Packaging suite: **2 passed**, zero failed. Exercises all seven runtime archive layouts, executable permissions, macOS bundle metadata, checksums and incomplete-publish rejection.
- All seven self-contained runtimes were cross-published and packaged on Linux: Windows x64/ARM64/x86; Linux x64/ARM64; macOS x64/ARM64. Packages include native PDFium and Skia libraries, .NET runtime, samples, licenses and launchers.
- The extracted Linux x64 distribution was launched without a system .NET installation. The desktop was exercised for reading/diff display, ribbon collapse, EPUB archive tree, opening the HTML editor, creating/applying a draft, dragging the editor into a separate native window, closing it to redock, and dragging it into the right tab group. PDF sample rendering completed during demo import.
- Windows, macOS and ARM64 binaries were compiled/packaged but not executed here. macOS packages are unsigned and not notarized. Linux requires the usual X11/XWayland/fontconfig desktop libraries.
- GitHub Actions execution and tag-triggered release publication require the workflow to be present in the remote repository. Local packaging checks do not establish that a remote Actions run or release has completed.

The reader still uses neutral native typography. Complex math, SVG, tables and generated CSS content need separate visual inspection. HTML source editing is plain-text editing, with XHTML validation for EPUB content; it is not a WYSIWYG browser. Profile checks do not replace EPUBCheck.

## GitHub delivery failure investigation

On 15 November 2026, connected GitHub run/job reads established that commit
`9a41013` passed the test job and all seven runtime publish/package steps. All
seven uploads failed because GitHub Actions artifact storage quota was exhausted.
See [CI artifact rotation](docs/CI-ARTIFACTS.md) for the scoped recovery policy.
The current fix must pass remote distribution before the feature loop resumes.
Direct CLI API access remains blocked; the GitHub connector's generic GET fetch
can read push workflow runs and job logs and is now the verification path.
