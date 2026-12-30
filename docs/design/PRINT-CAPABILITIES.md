# What the print engine can set, and its limits

Issue [#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417) asks for one pagination engine for the preview,
the PDF and the printer, with documented capabilities, and for nothing to be dropped without a message. The engine is
the PeachPDF fork the owner chose ([evaluation and decision](PRINT-ENGINE-EVALUATION.md)). This page states what a print
does today. The checks are in `tests/BookProof.Print.Tests` (`CoreSuite.*`) and `tests/BookProof.Print.Contracts`.

## One layout

| Property | Check |
| --- | --- |
| The preview's pages, the exported PDF, a part of it and the sheets hold the same pages | `PrintArtifactSuite.OneLayoutForEveryOutput` |
| A print shows the revision and profile it was asked for, whatever changes afterwards | `PrintArtifactSuite.ExactRevisionAndProfile` |
| An invalid draft blocks the print of the drafts; the committed revision prints when it is asked for | `PrintArtifactSuite.InvalidDraftBlocks` |
| Every line names its page, its source element and, through its text, its offset in it | `PrintGolden.GoldenPagination` |
| The side of a page follows its physical position, blank pages included | `PrintGolden.ParityBehindBlank` |
| The same input gives the same pages and the same PDF bytes | `PrintLayout.PdfDrawing` |
| A print canceled while the engine works ends as canceled | `PrintWork.CancelledAtWork` |
| Printing never changes the book | `PrintLayout.FontFallback` |

The Print command sends the PDF that Export PDF writes ([#418](https://github.com/VasoliChatGPTOrg/BookProof/issues/418)).

## Content

| Content | What the print does | Check |
| --- | --- | --- |
| Right-to-left and mixed text | Reading order, joined letters, marks, binding on the right edge | `PrintTextPlacement`, `PrintPageDirection` |
| Characters no font has | An empty box and a finding with the code point and the page | `PrintLayout.UncoveredCharacter` |
| Presentation MathML: fractions, roots, scripts, matrices, accents | Text and lines of the PDF. A font with a `MATH` table gives the best shapes; without one the engine derives the measures | `PrintCapabilities.SupportedContent`, `PrintMathText.StretchedSigns` |
| `mfenced` and `mlabeledtr`, which browsers set without their signs and number | Fences, separators and the number of the equation in a column beside it | `PrintMathText.FencesAndLabels` |
| SVG, inline or as an image, with text and `foreignObject` | Vector drawing with text | `PrintCapabilities.SupportedContent` |
| Vertical writing, ruby | Set as text | `PrintCapabilities.SupportedContent` |
| Stylesheets of the book | Each applies to the documents that link or hold it, in the order each states them. Rules for a document's root (`html.vrtl`), body (`body.cover`, `body > p`) and IDs apply to that document. Pages the print adds take the styles most documents share | `PrintDocumentStyles`, `PrintModelSuite.DocumentSelectors` |
| Text or a table cell wider than the page | Cut off, with a finding that names the lost words | `PrintCapabilities.OverflowingContent` |
| A row, box or float taller than a page | Everything behind it still prints | `PrintCapabilities.TallContent` |
| A missing, remote or damaged picture | Its alternate text and a finding; nothing is loaded from a network | `PrintCapabilities.PictureNotDrawn` |
| Text hidden by the book's own CSS (`overflow`, a place off the page) | Hidden, as the author states, without a finding | `PrintCapabilities.PageModelLimits` |

## Limits

- **Reported, not set.** The print names the document and the element in a finding (`PrintUnsupported.UnsupportedContent`):
  - `iframe`, `canvas`, and `video` or `audio` without fallback text or a poster print nothing;
  - `object` and `embed` print nothing where they hold neither a picture nor fallback text, and so does an `input` picture;
  - a `select` that shows several choices, groups or labels them prints one choice or none;
  - `menclose` loses its enclosure; content MathML prints nothing; `mstack` and `mlongdiv` run together on one line;
  - `epub:switch` prints its case and its default.

  The finding follows from the source. An element that the book hides with `display: none` is therefore reported too: the
  layout gives lost media and a hidden element the same empty bounds, so it cannot tell them apart.
- **`@page` rules** name no document, so those of a stylesheet apply to the whole print when most documents use it, and not at all
  otherwise. Selectors nested in a style rule, and `html` or `body` inside a pseudo-class, are not adapted to the joined documents.
- **A formula that runs past the edge of its page** is cut off, with a finding (`PrintUnsupported.WideFormula`).
- **No line in the page model** for formulas and drawings (`PrintCapabilities.PageModelLimits`). They have
  no source anchor, and a page with nothing else counts as a page without text, so it carries no header or footer. The
  page model has no geometry of pictures either; the PDF holds them.
- **Offsets.** The engine reports the element of a line, not a character offset. The offset follows from the text of the
  line, because the lines of an element continue its text.
- **Cancellation** takes effect between the steps of the engine and between pages. One layout pass runs to its end.
- **Long books.** The preview of a long book shows the asked-for chapter first and the whole print after it; the engine
  has no incremental layout of its own.
- **SVG** scripts, `cursor`, `view` and SVG glyph fonts are not supported by the engine.
