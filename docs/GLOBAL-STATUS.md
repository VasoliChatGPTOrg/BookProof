# Global status line

The bottom status line separates persistent context from transient command
messages. It always shows **Local processing**, the current validation state,
source position when available, appearance, and active-source zoom. Code/Split/
Design switches remain in the local document status area.

Validation reports committed error/warning counts only when current. Pending
drafts say **Drafts unvalidated**; changed inputs/profile say **Validation stale**;
a failed check says **Validation failed**, never an invented zero-error result.
The keyboard-focusable status action opens Validation and reruns its committed
check without applying or discarding drafts. Accessible help and a tooltip retain
the full scope, version and pending/invalid draft counts. This reuses the same
validation state as Inspector and the Validation tool.

Transient messages cannot replace these indicators. Position text truncates within
a bounded cell and retains its complete accessible name/help. On narrow windows
it uses a smaller width budget so validation, local processing, zoom and a useful
message cell remain available. Theme resources supply text and focus styling.

Native regression covers message independence, pending invalid drafts, status
activation, stale profile detection, current counts, both themes and control bounds
at the 980 × 680 minimum window size. Existing validation failure and source-position
regressions cover unavailable results and physical-PDF versus EPUB numbering.
