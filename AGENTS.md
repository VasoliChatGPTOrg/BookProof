# Repository instructions

## Language

- Write source identifiers, comments, docstrings, commit messages, and every Markdown file in English.
- The conversation with the user may be in Serbian; do not infer the repository's language from the conversation.
- Preserve the actual language of books, Unicode test inputs, and explicitly localized resources. Keep localized prose in data/resources rather than identifiers, comments, or documentation.

## Application UI

- `StudioWindow` is the application UI. The retired `MainWindow` UI must not return or be shipped as an alternative production interface.
- Normal startup and `--demo` use the new workspace. Incomplete features are implemented incrementally in this same UI.
- `--mockup` is a development fixture using the same new UI, never a requirement for seeing the new interface.

## Feature workflow

- Implement requirements from `docs/design/FEATURES.md` one feature at a time.
- Implement one feature and write its tests before moving to the next. Preserve its ID in `docs/design/COMPLETED.md`; explicitly mark verification pending until the batch checkpoint passes.
- Commit completed work and push after every commit. The active delivery branch is `main`.
- Preserve book content, read-only originals, valid drafts, and unrelated edits while changing views or adding features.

## CI pipeline

- Per the user's latest instruction, commit and push each implemented feature without running per-feature builds, tests, or verification. Add meaningful tests with the implementation.
- After every ten implemented features, run the complete local build/test/check suite and fix all failures before beginning the next batch. Continue independently of unavailable GitHub runners; do not claim remote verification.
- Record the last complete local checkpoint and the next mandatory threshold in `docs/design/LOOP-STATUS.md`.
- Track remote CI results by commit SHA. Inspect failed job logs, fix the cause, and push the fix; do not assume the newest push proves earlier checks passed.
- Record each batch's feature IDs and pending verification in `docs/design/LOOP-STATUS.md`. Update their evidence after the ten-feature checkpoint. If remote CI cannot be read, report the concrete access blocker.

## Build checkpoints

- The user's latest ten-feature local batch rule replaces the earlier per-feature checks and fifteen-feature fallback. Do not stop between features for a build or test run.
- Pause for code/build/test/packaging failures and fix them before proceeding. The user explicitly permits continuing features while GitHub artifact storage quota alone blocks upload; keep that delivery failure visible, require passing tests, and never treat unrelated upload failures as a quota exception.
- Use the GitHub connector's GET fetch for workflow runs and job logs when direct `gh` API access is blocked. The generic fetch supports push-run collections; the commit-workflow wrapper only lists pull-request runs.
- Maintain the generated full checkbox table, including every completed and remaining feature, in the active TODO document as well as CHECKLIST.md.
