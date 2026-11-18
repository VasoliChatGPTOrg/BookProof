---
name: bookproof-coding-style
description: Apply the project-specific coding style and delivery workflow for BookProof, the Avalonia EPUB editor and comparison tool. Use when changing its Studio UI, source editors, document model, technical debt, tests, or feature and CI ledgers.
---

# BookProof coding style

Use this skill for `VasoliChatGPTOrg/BookProof`. Apply the general, C#, and Avalonia skills when available. Read the checkout's `AGENTS.md` and any instructions for the files you change. On continuation, read `docs/RUNNER-HANDOFF.md` and `docs/design/LOOP-STATUS.md`. Follow the current request and live repository records for the scope, checkpoints, runner state, and verification evidence.

## Architecture and conventions

- Use the pinned .NET 11 SDK and C# 15. Keep the `net10.0` target and shared nullable and warnings-as-errors policies. Apply `.editorconfig` and the repository style command as prescribed by `AGENTS.md`.
- Trace startup from `src/BookProof.App/Program.cs` through `App.axaml.cs` and the composition in `Startup/StudioRuntime.cs`. Keep `StudioWindow` as the sole production shell for normal startup and `--demo`. Keep `--mockup` as a fixture in that shell.
- Keep document-domain behavior in `src/BookProof.Core`. Group desktop files by responsibility. Keep `StudioWindow` partials in their shared namespace and place other desktop components in their owning modules. Use `src/BookProof.App/GlobalUsings.cs` for common UI imports and retain the explicit alias that distinguishes AvaloniaEdit from the Core editor.
- Put shared HTML, CSS, and XML vocabulary and structural groups in `src/BookProof.Core/Markup`. Preserve the distinct editing, rendering, completion, and validation boundaries, including offset units and tolerant versus exact parsing where callers depend on them. Keep serialized keys and format vocabulary stable.
- Use the existing .NET configuration and dependency injection for defaults and application services. Keep dialog and shared-control geometry in `src/BookProof.App/Themes/StudioLayout.axaml` and main-window startup geometry in typed options. Preserve explicit and saved size overrides.
- Use the owning localization catalog, including `UiText.resx` and `ErrorText.resx`, for visible labels and errors. Use `scripts/generate_ui_text.py` for the associated generated UI accessors. Keep code, comments, Markdown, and commits in English. Reply in Serbian and preserve the actual language of book, localization, and test data.

## Editor behavior

- Preserve Original and PDF bytes, valid and invalid Revision drafts, unrelated edits, selections, and reading positions across editing and navigation. Keep external exports and saved project compatibility intact when changing internal behavior.
- Follow `docs/design/README.md` for Studio UI decisions. Group related ribbon commands close together. Put Design, Code, and Split in the active EPUB pane's local status line below the text. Keep rulers off by default and preserve Light, Dark, and System themes with shared icon geometry.
- Trace the affected Edit or Compare workflow. Where relevant, check single documents and Original/Revision/PDF layouts, paged and continuous views, and manual and locked sync for the chosen pair or group. Preserve the scope distinction between the current HTML resource and the entire EPUB. For Word-style editing, produce clean CSS rules for each style.

## Delivery and technical debt

- For feature work, take one ID from `docs/design/FEATURES.md` at a time, add focused tests, and preserve the ID in `docs/design/COMPLETED.md` with verification pending until the checkpoint. Keep both generated checkbox tables current, including completed work. Commit and push each feature to `main`. Follow `AGENTS.md` for the ten-feature cadence and run the complete suite at each checkpoint. Fix failures before starting another batch and record evidence in `docs/design/LOOP-STATUS.md`.
- For debt work, read `TECHNICAL-DEBT.md` and the relevant parts of `docs/ARCHITECTURE-REVIEW.md`. Update the register with what was addressed and what was verified. Measure syntax tokens, nonblank lines, and token density against the agreed baseline. During test-only refactors leave `src` unchanged.
- Use the current handoff's build and verification commands. Run builds serially, including builds started by formatting and metrics tools. Push each completed commit and verify GitHub Actions by exact SHA. When `gh` is blocked, use the GitHub connector's GET endpoints if available. Report local checks, remote results, and delivery blockers from their respective evidence.
- Keep self-hosted mode gated on both VMware guest runners being ready. For packaging changes, preserve the Windows single-file EXE and the four-part version in its filename.
