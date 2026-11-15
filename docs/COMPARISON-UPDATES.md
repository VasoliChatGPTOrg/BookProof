# Comparison updates and selection continuity

The review queue describes committed book content. Pending revision drafts are
explicitly labeled in the queue counter and accessible help; they never silently
replace committed review ranges. Applying a draft or another revision transaction
updates that comparison. Live draft preview comparison remains separate DESIGN-09
work; malformed drafts remain intact.

The engine rebuilds source projections against the current DOM to keep file,
segment and UTF-16 endpoints accurate. It reuses unchanged token hunks when the
revision's token keys have not changed, including view-only refreshes. For a local
edit it can diff only the middle region bounded by unchanged matched contexts.
Both boundaries require a unique 16-token window in original and revision; old
hunks outside that interval are remapped to fresh source offsets. Missing/ambiguous
anchors, different original text or different comparison options trigger a full
diff. It does not partition semantic comparison by filenames or assume chapter
splits are equal. This optimizes token-diff work, not HTML parsing/pagination.

Selection first retains an exact fingerprint. If the selected revision text changed,
a unique identical original start/length/text anchor can retain the current hunk.
A resolved or ambiguous original range clears the selection and asks the user to
choose a current change, rather than selecting an unrelated ordinal. Explicit
correction/restore commands can then select the next surviving original location.
Changed text receives a new fingerprint and does not inherit an old review flag.

Core regression compares incremental output with fresh full comparisons through
localized edits, inserted Unicode text, repeated contexts and option changes. It
also verifies smaller recomputed regions, stable outer fingerprints and cancellation.
Native regression covers pending-draft labeling, Apply, changed-anchor retention,
review invalidation, resolution and original-resource preservation.
