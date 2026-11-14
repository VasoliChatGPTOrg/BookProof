# Document synchronization

The discreet Sync menu in the document status line selects a persistent source
group. Command search also exposes all four groups:

- Original + Revision
- PDF + Original
- PDF + Revision
- PDF + Original + Revision

Selecting a group retains the existing editors, selections, focus, drafts and PDF
page. Excluded sources cannot initiate PDF following or become its target. Hidden
or unloaded sources retain their membership preference; a missing source does not
cause automatic substitution. The legacy PDF-follow checkbox updates membership
through the same configuration. New optional workspace data migrates older
projects with PDF following disabled to the two-book group.

Continuous semantic linkage and explicit manual alignment are tracked separately
as SYNC-02 in the navigation priority plan. Selecting a group alone does not imply
that all scroll/caret navigation has been implemented.
