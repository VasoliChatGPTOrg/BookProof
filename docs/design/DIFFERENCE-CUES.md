# Difference cues without color dependence

Design comparison already uses strike-through for removed Original text and
underline for inserted Revision text, with separate theme palette ink/background
roles. Changes entries name their Added/Removed/Changed kind. Existing native
coverage checks both shapes and at least 4.5:1 rendered difference text contrast
in Light/Dark themes.

The document status now exposes the legend through accessible help. It distinguishes
raw Code, which uses the Changes list for semantic results, from Design/Split
marks. An edited pane explains that it shows a draft/last valid preview without
committed marks; comparison remains based on committed sources. No extra toolbar
row is introduced and no mark is serialized into book markup.

A native test was added for the shape/legend distinction across both themes,
Code and edited Design, with unchanged committed resource bytes. Existing contrast
and export-isolation tests remain part of the batch suite. **Verified at checkpoint 131: clean Release build, 127 core and 218 GUI checks passed.**
