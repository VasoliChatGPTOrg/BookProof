# PeachPDF patches waiting for the fork

These patches for the PeachPDF fork (`external/PeachPDF`, branch `bookproof`) have been written and tested but
are not yet in the fork. Each one waits for an owner to push it to the fork. The submodule pointer on main is
then moved to that commit. Until then, BookProof does not depend on them.

## 0001-read-a-leader-as-the-space-between-words.patch

- **What it fixes:** the engine's text runs (`HtmlDocument.TextRuns`, `GetTextRuns`) skip a `leader()` box without
  leaving a separator. The words on either side of a leader therefore run together: a line styled as
  `content: leader(dotted) " " target-counter(attr(href), page)` reads as "Chapter2", although the page shows
  "Chapter ...... 2". With the patch, a word that follows a leader on its line is separated by one space in the
  run. Painting, layout and the leader fill do not change. The patch adds one engine test,
  `TextGeometryTests.ALeaderBetweenTwoWords_ReadsAsTheSpaceThatSeparatesThem`. With it, PeachBrackets.Tests
  passed 5254 tests, and the Leader, TextRun and TargetCounter engine tests passed 120.
- **What it enables:** the leader dots in the printed contents (#589) can then sit in the same link element as
  the entry label. Without the patch, `PrintContentsPages` puts the page number in its own unlinked `span` behind
  the link. The run changes there, so the layout reads the label and the page as two texts. Once the patch is in
  the fork, that workaround can stay as it is, or the page can move back into the link.
- **Apply:** `git -C external/PeachPDF am ../../docs/design/peachpdf-patches/0001-read-a-leader-as-the-space-between-words.patch`
  on the fork's `bookproof` branch. Push it, then update the submodule pointer.
