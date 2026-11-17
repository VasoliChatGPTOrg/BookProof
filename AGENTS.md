# Repository instructions

- Write code, comments, commit messages and Markdown in English; speak Serbian to
  the user. Preserve the actual language of book/localization/test data.
- StudioWindow is the only production UI. Normal startup and --demo use it;
  --mockup is a fixture in the same UI, never a separate production requirement.
  The retired MainWindow and its styles must not return.
- Preserve originals/PDF bytes, valid and invalid drafts, unrelated edits,
  selections and reading positions while changing features or views.
- Read docs/RUNNER-HANDOFF.md and docs/design/LOOP-STATUS.md on continuation.
  Finish the requested application/docs cleanup and separate test-only refactor
  before taking another feature. Measure actual reduction without minification.

## Feature delivery

Implement docs/design/FEATURES.md one item at a time and write meaningful tests.
Commit and push each implementation to main without per-feature builds/tests/checks.
Preserve its ID in COMPLETED.md with verification explicitly pending until the
checkpoint. Keep both generated full checkbox tables, including completed items.
After ten features run the complete local build/test/check suite, fix all failures
and update LOOP-STATUS.md/evidence before another batch. This replaces older
per-feature and fifteen-feature rules. Push after every commit.

Track GitHub CI by SHA; use connector GET fetch for runs/jobs/logs when gh is blocked.
Do not claim remote verification without results. Continue local work when runners
are unavailable. Artifact storage quota alone may block uploads after passing tests;
keep that delivery failure visible. Fix code/build/test/packaging failures before
continuing. Enable self-hosted mode only after the user's VMware guest runners are ready.
