# M08 workspace hierarchy

StudioWindow is the only production workspace. Document tabs lead directly into
source headers and document content. Work mode, editor, flow and scope are
independent state axes; they are not a permanent row of Mode/Editor/Layout/Scope
selectors above the content.

The active document's understated Code/Split/Design actions stay beneath its
content. View → Mode and View → Presentation expose less frequent work-mode,
flow/scope and view-preference choices. Context menus and command search provide
alternatives. Task ribbon commands such as two-/three-way comparison remain within
their relevant ribbon task, rather than an always-visible axis switchboard.
PDF retains its independent page/zoom controls and read-only role.

Existing native acceptance covers the editor actions' actual geometry beneath
content and above bottom tools, compact task ribbon behavior, Edit/Compare state
retention and three full sources at the 980-pixel minimum window width. The latest
140-check GUI run includes these scenarios and the new persistent global status.
This verifies UI-05's hierarchy contract; flexible docking, complete command
integration and the rest of the backlog remain separate work.
