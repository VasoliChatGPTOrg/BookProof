# Portable docking layouts and reachable floating windows

Projects and saved Edit/Compare/PDF 3-way layout slots now contain versioned docking
state: region, logical order, hidden/floating/pinned flags, selected group tabs and
floating placement. Existing tool-layout settings retain group sizes and bottom
visibility. Default/Reset layouts restore factory groups without deleting saved
slots or changing document content.

Logical order includes hidden and floating panes, so returning multiple windows
in different orders does not scramble the group. Live control instances survive
restoration. Document reading is restored after final panel sizes/positions; source
preferences and selections stay independent of docking metadata.

Floating bounds store pixel origins, DIP dimensions and recorded scaling. Restore
selects an intersecting current work area or a safe fallback, fits dimensions and
clamps the position onto it. A bounded UI timer notices screen-topology/DPI changes
and makes detached tools reachable again; it stops on owner close and defers while
writing a snapshot. Unsupported docking versions or unknown pane IDs explain
recovery and protect the original project through compatibility-copy handling.

Added three core tests for normalization/cloning, monitor removal/negative origins/
DPI and future-version input protection; two native tests cover project/layout-slot
round trips, exact control retention, multi-window return order and offscreen
recovery with retained drafts. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
