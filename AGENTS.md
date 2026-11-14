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
