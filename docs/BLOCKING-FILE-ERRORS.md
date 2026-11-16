# Navigate blocking Save and Export errors

Invalid XHTML drafts remain pending and never replace the committed revision.
Save/Export controls explain their disabled state through accessible help and
tooltips. Invoking Save with Ctrl/Cmd+S, invoking the file commands directly, or
using **Go to blocking Save or Export error** in command search opens Validation
and selects the exact syntax range in the affected draft's Code editor.

The action can open an inactive resource. It retains every other draft and makes
no file write, Apply transaction, Save acknowledgement, or review decision.
Committed validation offsets are never used to navigate an edited draft. The
existing exact-draft diagnostic guard rejects changed text instead of guessing.

When Export is blocked by committed semantic errors, the action selects the
Errors filter and opens a source-bearing problem, falling back to a book-wide
finding when no exact source exists. A failed profile check opens Validation
without fabricating a source location. Missing inputs and busy file operations
retain their existing explanations. Disabling export gating explicitly in the
active profile also removes that semantic block from the navigation command.

File pickers/writers are not called for a preflight block. Low-level Save/Export
entry points retain their transactional draft-application guards, so bypassing the
UI cannot partially commit a valid sibling draft before an invalid draft fails.
