---
name: bookproof-gui-workflow
description: Follow BookProof's build–render–inspect–correct loop for any change to its Avalonia GUI. Use when adding or changing AXAML, controls, ribbons, panels, dialogs, themes or layout in BookProof, and before declaring such a change complete.
---

# BookProof GUI workflow

Apply the general, C#, Avalonia and BookProof coding-style skills first. This skill adds the loop that makes a GUI change verifiable without a person at the screen. A GUI change is not complete because the code compiles.

## Before the first change

- Run `node scripts/preflight.cjs --task gui` in every new workspace, worktree, container or runner session, and again when the environment changes. Ask the user for each item it lists under USER ACTION REQUIRED, with the request text it prints. Report optional missing capabilities; request them only when the assigned work needs them. Never claim a capability that the report marks unverified or unavailable.
- Read the current design reference in `docs/design/README.md` and the issue's own reference. The latest accepted reference is the authority; do not introduce a competing design.
- Read `docs/AGENT-TOOLING.md` for the tools that exist, their cost and what each can and cannot verify.

## Conventions

- `StudioWindow` is the only production UI. Reach it through `App.CreateMainWindow`; `--demo` and `--mockup` use the same shell.
- Reuse the shared ribbon components in `src/BookProof.App/Shell/Ribbon` and the command catalog in `src/BookProof.App/Commands/StudioCommandCatalog.cs`. A command has one catalog definition: stable ID, label, icon, tone and shortcut. Ribbon buttons, menus and command search are placements of that definition, never copies of its logic.
- Take colors, brushes, spacing, typography and control metrics from the theme dictionaries in `src/BookProof.UI/Themes` (`StudioLayout.axaml` for geometry) and in the `Themes` folder of the owning module through `DynamicResource`. Add a named resource instead of a literal value.
- The project sets `AvaloniaUseCompiledBindingsByDefault` to false and builds most of the shell in C#. Where a view binds in AXAML, declare `x:DataType` and use compiled bindings so that a wrong path fails the build.
- Put visible text in `Localization/UiText.resx`. Give every interactive control an accessible name; icon-only commands also need a tooltip.
- Declare styled properties as `[ StyledProperty ]` partial properties.

## The loop

1. Make a localized AXAML or C# change.
2. Build with warnings as errors: `dotnet build BookProof.slnx -c Release` and `dotnet build tests/BookProof.SingleView.Tests -c Release`, because the single-view build compiles the same sources outside the solution.
3. Run the GUI checks that cover the change: `dotnet test tests/BookProof.App.Tests -c Release --no-build --filter "DisplayName~<part of a title>"`. Add or extend a regression in `tests/BookProof.App.Tests` for the changed behavior.
4. Render the real window: `dotnet run --project tests/BookProof.App.Tests -c Release --no-build -- --capture-gui`. It writes `artifacts/gui-captures/` with one PNG and one `.tree.json` per capture and a `manifest.json`.
5. Inspect the result yourself. Open the PNGs of the surfaces you changed in every theme and at the narrow, normal and wide widths. Read the control report: `clipped` marks a control cut off by an ancestor that does not scroll, `scrolledOut` one that a scroll viewport hides on purpose, and `unnamed` an interactive control without an accessible name.
6. Compare with the design reference and with the previous capture of the same name. Correct the defects and repeat from step 2.
7. Attach the final captures and the test result to the issue or pull request. State which checks ran, which were skipped and which capabilities were unavailable.

GitHub Actions runs the whole suite and publishes the same captures as the `gui-captures` artifact of the test job; use it as the completion evidence.

## Limits to state honestly

- The headless renderer draws the real controls with Skia but has no native window chrome, native file dialogs, operating-system input methods or separate floating windows on a real desktop. Report those as unverified unless a native session was used.
- A person approves subjective design changes. Captures support that decision; they do not replace it.
- New capture surfaces belong in `tests/BookProof.App.Tests`, in the checks of their area: a method that takes the `GuiCaptureReport`, listed in `GuiCaptures.cs`. Captures use the bundled demo book and synthetic fixtures only.
