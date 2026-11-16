# Production tool docking

StudioWindow now connects its live Changes, Book, Inspector (including Text /
Structure / CSS), Correction, Validation, Find and PDF alignment controls to the
existing DockWorkspace engine. The engine accepts existing region tab controls and
stable TabItems instead of replacing the production document layout. The document
strip and discreet renderer/status controls stay in the central workspace.

Tool-tab context menus support left/right/bottom docking, floating, hiding and
pinning. View → Dock tools provides the same actions without dragging; title
handles use the shared drag engine. Panels and Search commands reveal the actual
pane by identity, including floating tools. Default Inspector avoids an extra
outer tab strip. Content instances and named controls survive reparenting.

The production integration uses the portable project's layout infrastructure;
the standalone component's older global layout file is not loaded for Studio.
Detailed project docking persistence follows WORK-08. Layout mutations and detached
tool input are blocked during file writes. A selected closed document is not
silently reopened by moving its tools.

Two production native regression tests were added for live source drafts and
selection, content identity, focus, relocation, hiding/revealing, pinning and
floating. **Verification is pending batch checkpoint 131; no per-feature build,
test or verification was run.** Connection/command continuity and monitor-safe
persistence remain tracked by their separate workspace requirements.
