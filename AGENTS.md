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
- Verify the behavior before removing an item from the active list. Preserve its ID and verification evidence in `docs/design/COMPLETED.md`.
- Commit completed work and push after every commit. The active delivery branch is `main`.
- Preserve book content, read-only originals, valid drafts, and unrelated edits while changing views or adding features.

## CI pipeline

- After a feature's focused checks pass, commit and push it, then work on the next feature while GitHub Actions runs.
- While no GitHub runner is available, continue the feature loop with local verification. Run the complete local test suite after at most fifteen completed features and fix its failures before continuing. Keep the last full-suite checkpoint and remote CI unavailability explicit; do not claim remote verification.
- Record the last complete local checkpoint and the next mandatory threshold in `docs/design/LOOP-STATUS.md`.
- Track remote CI results by commit SHA. Inspect failed job logs, fix the cause, and push the fix; do not assume the newest push proves earlier checks passed.
- Keep local checks proportional to the change. If remote CI cannot be read, report the concrete access blocker and run relevant local checks without claiming GitHub verification.

## Build checkpoints

- After at most ten completed features, pause feature implementation until the pushed GitHub Actions test job passes; inspect platform publishing/packaging and fix code or packaging failures.
- The user's fifteen-feature local checkpoint rule above replaces the remote checkpoint requirement while runners are unavailable. Resume remote checkpoints when runners become available.
- Pause for code/build/test/packaging failures and fix them before proceeding. The user explicitly permits continuing features while GitHub artifact storage quota alone blocks upload; keep that delivery failure visible, require passing tests, and never treat unrelated upload failures as a quota exception.
- Use the GitHub connector's GET fetch for workflow runs and job logs when direct `gh` API access is blocked. The generic fetch supports push-run collections; the commit-workflow wrapper only lists pull-request runs.
- Maintain the generated full checkbox table, including every completed and remaining feature, in the active TODO document as well as CHECKLIST.md.
