# Accessible command names

Code, Split and Design commands expose explicit view names through automation
peers, with `(active)` on the displayed view. Help describes the renderer and
retained drafts. An empty workspace or active PDF never reports an HTML view as
active. The visible controls remain compact; this does not add another toolbar.

Code editor and focused text-area peers identify Original/Revision, the full
resource path and read-only versus editable-draft ownership. Inspector alignment
icons use the same explicit Align left/Align center names as the ribbon.

All application icon commands already receive independent names from `Cmd`;
changing their content to a vector glyph retains those names. Native acceptance
removes tooltips before asking actual automation peers for names, across every
non-File ribbon tab, mounted panels, live PDF controls and both themes. It audits
application commands rather than implementation buttons inside composite widgets.
A second check verifies active view names, renderer help, source owner names and
PDF/empty-workspace behavior. Existing accessible long-path and retry-state checks
also pass. No book or project data is changed by these descriptions.
