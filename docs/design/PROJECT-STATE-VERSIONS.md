# Versioned project state

| Layer | Supported versions | Responsibility |
|---|---|---|
| Project manifest | 1 (legacy), 2 (current) | Embedded books/PDF, reviewed fingerprints, comparison options, validation profile, PDF calibration, reference regions and manual verification records |
| Workspace | 1 | Independent editor/rendering state, source locations and selections, reading positions, open document paths, synchronization and PDF view preferences |
| Saved layout preset | 1 | Project-specific Edit, Compare and PDF 3-way arrangements |

Project version 1 may omit workspace and newer optional review fields. Loading
uses safe view defaults while retaining its books and review data. Unknown root
versions and malformed core review fields are rejected before replacing the live
session. Unsupported or malformed workspace/layout settings use the existing
warning and compatibility-copy protection; the original project cannot be
silently overwritten. Changes to required core data or its interpretation require
an explicit project version/migration rather than treating a future format as the
current one.

Open document paths are now explicit per source. Their order survives Save and
reopen, including inactive auxiliary HTML and read-only CSS/metadata tabs.
Missing paths and duplicates are filtered; the current pane's resource stays
reachable. Older projects default to spine documents plus the active resource.
Replacing an input resets only that source's open list. Tab closing/reordering and
unrestricted docking remain separate backlog features.

Validation-profile collections and calibration entries are checked before book
loading or a live-session replacement prompt. Explicit null collections or a null
anchor or unknown numeric comparison scope produce a useful format error instead of a later editor/comparison crash.
Omitted legacy profile fields still receive their established defaults.

A combined core round trip verifies actual reviewed change fingerprints, PDF
bytes/hash/region/verification/calibration, profile rules, comparison scope,
independent source renderers, inactive documents, reverse selection, renderer
reading positions and PDF viewport together. It also checks both version markers
and unchanged book resources. Eight malformed-review fixtures retain their exact
input bytes. Native acceptance restores real HTML/CSS tabs and inactive selection,
resets only the replaced source, and rejects malformed candidates before any
Save/Discard prompt can touch the current draft.

Manual PDF verifications remain context-bound after restoration; storing a record
never implies that it matches subsequently changed source content or calibration.
