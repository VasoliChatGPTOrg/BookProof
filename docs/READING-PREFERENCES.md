
## Export isolation acceptance

SAVE-07 is verified through native export/reopen rather than checking only an
in-memory dirty flag. The regression exports before and after changing application
appearance, dark document paper, ruler visibility, Code font/scale, stacked Split,
canvas size/margins/zoom, scope and flow. Every resource in both reopened EPUBs
matches the baseline bytes, including author CSS. Saving/reopening the project
retains the presentation state separately while its book resources remain equal.

Intentional author styles remain book content and are handled by style editing;
view-only typography and geometry must not become CSS. Future reading preferences
must preserve this export-isolation contract.
