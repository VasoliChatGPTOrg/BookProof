---
name: bookproof-coding-style
description: Apply the project-specific coding style and delivery workflow for BookProof, the Avalonia EPUB editor and comparison tool. Use when changing its Studio UI, source editors, document model, technical debt, tests, or feature and CI ledgers.
---

# BookProof coding style

Use this skill for `VasoliChatGPTOrg/BookProof`. Apply the general, C#, and Avalonia skills when available. Read the checkout's `AGENTS.md` and any instructions for the files you change. On continuation, read `docs/RUNNER-HANDOFF.md` and `docs/design/LOOP-STATUS.md`. Follow the current request and live repository records for the scope, checkpoints, runner state, and verification evidence.

## Architecture and conventions

- Use the pinned .NET 11 SDK and C# 15. Keep the `net11.0` target and shared nullable and warnings-as-errors policies. Apply `.editorconfig` and the repository style command as prescribed by `AGENTS.md`.
- Trace startup from `src/BookProof.App/Program.cs` through `App.axaml.cs` and the composition in `Startup/StudioRuntime.cs`. Keep `StudioWindow` as the sole production shell for normal startup and `--demo`. Keep `--mockup` as a fixture in that shell.
- Keep document-domain behavior in `src/BookProof.Core`. Group desktop files by responsibility. Keep `StudioWindow` partials in their shared namespace and place other desktop components in their owning modules. Use `src/BookProof.App/GlobalUsings.cs` for common UI imports and retain the explicit alias that distinguishes AvaloniaEdit from the Core editor.
- Put shared HTML, CSS, and XML vocabulary and structural groups in `src/BookProof.Core/Markup`. Preserve the distinct editing, rendering, completion, and validation boundaries, including offset units and tolerant versus exact parsing where callers depend on them. Keep serialized keys and format vocabulary stable.
- Compose defaults and application services in `Startup/StudioRuntime.cs`, the composition root for one workspace, and inject them into `StudioWindow` and its extracted owners. Route dialogs, pickers, file writers and appearance through injected services instead of new `*Override` delegates or static state, and let tests register substitutes there. When a window responsibility gets its own owner, let that owner register its command family instead of adding closures to the window. Record any new bypass as a `technical-debt` issue in the code quality epic.
- Declare Avalonia styled properties as `[ StyledProperty ]` partial properties; `src/BookProof.Generators` emits the registration field and the `GetValue`/`SetValue` accessors at build time. Pass the registering type, as in `[ StyledProperty( typeof( TextBlock ) ) ]`, to share a property identity, and `DefaultMember` naming a static property or constant for a typed default. Keep change handlers and invalidation in the control.
- Keep dialog and shared-control geometry in `src/BookProof.App/Themes/StudioLayout.axaml` and main-window startup geometry in typed options. Preserve explicit and saved size overrides.
- Use the owning localization catalog, including `UiText.resx` and `ErrorText.resx`, for visible labels and errors. The build generates their typed accessors; do not commit generated accessor files. Keep code, comments, Markdown, and commits in English. Reply in Serbian and preserve the actual language of book, localization, and test data.

## Editor behavior

- Preserve Original and PDF bytes, valid and invalid Revision drafts, unrelated edits, selections, and reading positions across editing and navigation. Keep external exports and saved project compatibility intact when changing internal behavior.
- Follow `docs/design/README.md` for Studio UI decisions. Group related ribbon commands close together. Keep one global status bar driven by the active document/pane, with its document context, Design/Code/Split choices and synchronization controls (#216). Keep rulers off by default and preserve Light, Dark, and System themes with shared icon geometry.
- Trace the affected Edit or Compare workflow. Where relevant, check single documents and Original/Revision/PDF layouts, paged and continuous views, and manual and locked sync for the chosen pair or group. Preserve the scope distinction between the current HTML resource and the entire EPUB. For Word-style editing, produce clean CSS rules for each style.

## Delivery and technical debt

- Take one feature ID from the [GitHub design issues](https://github.com/VasoliChatGPTOrg/BookProof/issues?q=is%3Aissue+is%3Aopen+label%3Adesign), add regression coverage, commit and push it to main. Keep its area label, epic and completion evidence on the issue. Record verification against the GitHub test job and reconcile evidence at the ten-feature checkpoint.
- Track technical debt as GitHub issues labeled `technical-debt` with a `TD-NN` ID in the [code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200), one finding per issue from the Technical debt template. For debt work, take one of them and read the relevant parts of `docs/ARCHITECTURE-REVIEW.md`, whose established owners section lists the owner of each recurring pattern. Record the fixing SHA and the passing test job on the issue and close it. The monthly `code-quality-review` issue holds the checklist for reviewing the whole code base; each finding from it becomes its own issue. Read syntax tokens, nonblank lines, and token density from the CI measurement as a signal for repetition, as the repetition-measurement skill explains. The CI clone check rejects new duplicated blocks in `src`; consolidate them instead of extending `scripts/clone-allowlist.json`, and record shrinkage with `dotnet run --project tools/BookProof.CodeMetrics -c Release -- clones --write`. During test-only refactors leave `src` unchanged.
- Use GitHub builds and tests for routine verification. Work on the next independent task while a run is queued or executing. Read the relevant failed step, fix the failure and push; use the tested SHA or a verified descendant for batched pushes. Track successful builds through the final release job and its download page. Run a local build or suite only on explicit user request.
- Keep self-hosted mode gated on both VMware guest runners being ready. For packaging changes, preserve the Windows single-file EXE and the four-part version in its filename.
