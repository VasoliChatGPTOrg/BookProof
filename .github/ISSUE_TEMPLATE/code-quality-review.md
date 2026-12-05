---
name: Code quality review
about: Periodic review of the whole code base for new technical debt
title: "Code quality review · "
labels: code-quality-review
---

Review the whole code base at the newest `main` SHA whose test job passed, not
only the recent changes. Record that SHA and its run first. Every finding
becomes its own issue from the
[Technical debt template](https://github.com/VasoliChatGPTOrg/BookProof/issues/new?template=technical-debt.yml)
in the [code quality epic](https://github.com/VasoliChatGPTOrg/BookProof/issues/200);
link it in a comment here. A finding needs evidence at the reviewed SHA. A
suspicion without evidence belongs in a comment, not in an issue.

**Reviewed SHA:** · **Test run:** · **Previous review:**

## Measurements

- [ ] Read the **Measure application syntax tokens** report of the reviewed run and compare `syntax_tokens`, `nonblank_lines` and `p95_tokens_per_line` with the previous review. Growth needs new behavior or a new owner to explain it; otherwise it is a repetition finding.
- [ ] Read both scopes in **Check duplicated code blocks**. Entries in `scripts/clone-allowlist.json` and `scripts/test-clone-allowlist.json` retain their recorded reasons. Both lists may shrink; the test list cannot accept new entries. A listed clone that could now get an owner is a finding.
- [ ] Find silenced diagnostics: `#pragma warning disable`, `NoWarn`, `SuppressMessage`, and `!` used to quiet nullable analysis instead of stating an invariant.

## Repetition and ownership

- [ ] A pattern written a second or third time instead of reusing its owner: factories, guards, availability checks, dialog structure, revalidation, test setup. Check the [established owners](https://github.com/VasoliChatGPTOrg/BookProof/blob/main/docs/ARCHITECTURE-REVIEW.md#established-owners) first.
- [ ] Committed code derived from another source that should be generated at build time.
- [ ] Ladders of near-identical statements that should be a table or data definition, and tables or flags that hide different behavior behind one wrapper.
- [ ] Responsibilities growing back into `StudioWindow` or another coordinator: methods above about 60 nonblank lines, partials that own unrelated state, window closures for a responsibility that already has an owner.
- [ ] Folders that collect unrelated files, and types outside the namespace of their owning module.

## Boundaries and dependencies

- [ ] Core referencing UI, Avalonia, Skia or PDF rendering, and App code reimplementing domain behavior that belongs in Core.
- [ ] Services constructed directly or reached through static state, `*Override` delegates or service lookups instead of the composition root in `StudioRuntime`.
- [ ] HTML, CSS or XML vocabulary outside `Core/Markup`, and protocol names that are not invariant.

- [ ] Command independence and agent context locality (AGENTS.md, #527): inspect horizontal coupling between handlers, implicit ordering and shared state, and vertical dependencies on cohesive domain contracts. For representative changes, assess the necessary implementation context, affected invariants, regression scope and parallel-work conflicts. Record concrete evidence of accidental coupling; do not optimize file/token counts alone or introduce speculative abstractions.

## State, concurrency and data safety

- [ ] Shared mutable state without one owner, mutable data crossing a thread or task boundary, or a document tree changed outside `ContentDocument.Edit` or a session transaction.
- [ ] Asynchronous work without cancellation, or a stale result that can overwrite newer work; compare captures with `SourceSnapshot`, `LatestOperation` and the session version.
- [ ] Blocking work on the UI thread, and UI access from a worker.
- [ ] Any path that can change original or PDF bytes or lose a valid or invalid draft, an unrelated edit, a selection or a reading position without a regression test.
- [ ] File writes that are not atomic or bypass the shared write lock and completion handling.

## Types, contracts and policies

- [ ] Magic strings or numbers that stand for identities, modes or choices and should be typed, and string-key lookups that drop compile-time checks.
- [ ] Unnamed limits, budgets and timings, defaults with more than one owner, and adjustable policies that are not typed options.
- [ ] Saved project, workspace and export formats: compatibility, version upgrades and recovery remain tested and serialized keys are unchanged.

## User interface and text

- [ ] Visible text outside `UiText.resx` or `ErrorText.resx`, sentences assembled from fragments, and messages merged by parameter that break Serbian agreement.
- [ ] Colors, sizes and margins set in code instead of theme resources and `StudioLayout.axaml`, and resource defaults that override explicit or saved sizes.
- [ ] Commands without one catalog definition or an owning module for their handler, and entries in `PendingPlacements` whose feature now exists.
- [ ] Keyboard access, focus order, automation names and contrast of new controls in Light, Dark and System.

## Errors and diagnostics

- [ ] Swallowed or overly broad exceptions, errors shown without a localized message, and failures that bypass the crash report.
- [ ] Diagnostics that guess a location instead of reporting the exact range or saying that it is unknown.

## Tests

- [ ] Features and fixes without a regression test, and tests that only show that code runs.
- [ ] Flaky, slow or order-dependent tests, reflection into private members where a seam exists, and repeated setup that needs a helper.
- [ ] Test-only refactors that changed `src`.

## Build, dependencies and delivery

- [ ] Outdated packages and pins without their reason, such as PDFtoImage 5.2.1 for SkiaSharp 3.119, and an SDK pin, runtime target or C# version that differs from `AGENTS.md`.
- [ ] Obsolete APIs, platform-specific calls without a guard, and analyzer or nullable settings that differ from `Directory.Build.props`.
- [ ] Failed or flaky jobs since the previous review, runner health, releases that did not publish, and build retention.
- [ ] Repetition in workflows and scripts, and CI policy tests that no longer match the workflow.

## Performance and resources

- [ ] Work that grows with book size on every keystroke, scroll or render, caches without a bound, and native resources or event subscriptions without disposal.
- [ ] Loading, pagination, PDF rendering, comparison and validation of a large book stay responsive and cancellable.

## Privacy and local operation

- [ ] Network access in book operations, preview, search, icons or validation, and personal data or local paths in logs, reports or exported files.

## Documentation and skills

- [ ] `AGENTS.md`, `docs/RUNNER-HANDOFF.md`, `docs/design/LOOP-STATUS.md` and the architecture review describe the current code, SHAs and test counts.
- [ ] The coding skills in `.agents/skills` match the code and their packages in `docs/downloads/coding-skills`.
- [ ] Dead code, unused resources, unreferenced vocabulary and stale comments.

## Closing

- [ ] Every finding has its own issue in the epic, and each resolved `technical-debt` issue is closed with the SHA and passing test job that fixed it.
- [ ] A summary comment records the reviewed SHA, the measurements against the previous review and the findings opened and closed. Then close this review.
