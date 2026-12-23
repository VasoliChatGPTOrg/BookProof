# Paged-layout engine evaluation for print output

Issue [#417](https://github.com/VasoliChatGPTOrg/BookProof/issues/417) (epic
[#411](https://github.com/VasoliChatGPTOrg/BookProof/issues/411)) asks for one pagination and typesetting engine
whose page layout drives the print preview, PDF export and printer output, chosen on measured EPUB tests rather than
assumption. This document is the evidence for the owner's choice. It adds no dependency and changes no product code;
the prototypes were throwaway programs outside the repository. Measured on 2026-12-04 with the .NET 11.0.100 SDK and
the library versions the product already pins.

**Outcome:** the owner chose a fork of PeachPDF. What the print does today, and its limits, are in
[PRINT-CAPABILITIES.md](PRINT-CAPABILITIES.md); the text below is the evaluation as it was written.

## Recommendation

Build the engine in BookProof (a `Vipl.BookProof.Print` typesetting module, independent of the UI) on parts the
product already ships: AngleSharp 1.11.0 and AngleSharp.Css 1.6.0 for the DOM and cascade, HarfBuzzSharp 8.3.1.3 for
shaping and SkiaSharp 3.119.4 for drawing. The engine produces an immutable page-layout model with source anchors;
the preview, the PDF writer and the printer path only paint that model. Use PeachPDF only as an external point of
comparison, not as a dependency. The owner makes the final choice; the questions that need a decision are listed
below.

The reasons, from the measurements in this document:

- **Nothing dropped, every character traceable.** The prototype printed every source character exactly once in all
  samples (534,013 characters on the 383-page book) and each glyph run carries the text node and offset it came from.
  PeachBrackets, the layout layer of PeachPDF, exposed an element id on 4 of 258 text runs, and its text runs covered
  8,199 of 9,054 letters of the structured sample.
- **Shaping is right for the books BookProof edits.** HarfBuzz applied the Serbian `locl` forms (italic б г д п т,
  upright б), ligatures, kerning, Arabic joining, Hebrew direction and combining accents. Missing glyphs are
  reported, not printed silently as boxes. PeachPDF printed Serbian Cyrillic italics with the Russian letterforms and
  Arabic unjoined.
- **Footnotes and Serbian hyphenation work.** Notes stay on the page of their call and continue on the next page when
  needed; Serbian Latin and Cyrillic patterns cut the lines with more than twice the normal word space from 418 to 27
  in the novel sample. PeachPDF 0.10.1 does not support `float: footnote` and does not hyphenate text tagged `sr` or
  `sr-Latn`, although it ships the Serbo-Croatian patterns.
- **Fast enough for a cancellable background render.** The 383-page book took 1.4 s CPU to lay out when warm and
  0.7 s CPU to write the PDF; PeachPDF needed 6.8 s CPU for 388 pages. The prototype does less than PeachPDF (no
  SVG, no floats), so the ratio is an upper bound of the advantage, not a promise.
- **No new licence or native ABI.** All of them are MIT, already in the product and follow Avalonia's Skia pin.
  QuestPDF's Community License is incompatible with AGPL-3.0; iText pdfHTML is AGPL but needs the commercial
  pdfCalligraph add-on for complex scripts.
- **Known gaps of the Skia PDF backend.** SkiaSharp 3.119 embeds complete fonts (no subsetting), cannot write an
  outline and has no tagged-PDF API. It is good enough for the first slices; a BookProof PDF writer is a planned
  follow-up. The HarfBuzz native library the product ships exports the `hb-subset` API that such a writer can use.

## Decisions for the owner

1. **Engine:** own engine (recommended) or PeachPDF/PeachBrackets 0.10.1 with upstream work on footnotes, Serbian
   `locl` and hyphenation language mapping, and character-level layout anchors. PeachPDF is pre-1.0 (0.10.1);
   depending on it means depending on one small project, with a fork under BSD-3-Clause as the fallback.
2. **Hyphenation patterns:** `hyph-sh-latn.tex` (Serbo-Croatian Latin, Dejan Muhamedagić, 2008) names the LPPL,
   version 1; the FSF lists the LPPL versions it reviewed as free but incompatible with the GPL. `hyph-sr-cyrl.tex`
   (Serbian Cyrillic, 2003) names the GPL without a version, which allows GPLv3 and therefore combination with
   AGPL-3.0. Choose between shipping the LPPL file as separate data, deriving Latin patterns from the Cyrillic file
   by transliteration (needs care for lj, nj and dž), asking the author to relicense, or shipping no Latin patterns.
3. **PDF writer:** keep Skia's PDF backend for the first slices, then write a BookProof PDF writer (font subsetting,
   outline, tagged PDF, PDF/A), or use PDFsharp 6.5.0 (AGPL-3.0-only since 6.5.0) as the low-level writer.
4. **PDF/A and validation:** which PDF/A part and level to promise, and whether CI may run a validator such as
   veraPDF (a Java tool).
5. **Fonts and fallback:** which fallback fonts the print workflow bundles (DejaVu Serif covers Latin, Cyrillic and
   Greek only), whether system fonts may be embedded, and how colour emoji print (one bitmap emoji made the PeachPDF
   sample 10 MiB).
6. **Browser head:** whether print preview and PDF export are required in the WebAssembly head. The engine uses Skia
   and HarfBuzz, which the Avalonia browser head already loads; Skia's PDF backend in the WebAssembly build was not
   verified.

## Requirements from #417 and what was measured

| #417 requirement | PeachPDF 0.10.1 | BookProof prototype | Notes |
|---|---|---|---|
| One layout artifact for preview, PDF and printer | Partly: PeachBrackets pages paint to a raster canvas; PDF output uses a separate generator API | Yes: one immutable page model painted by the PDF and raster canvases; the preview matched poppler's rendering of the PDF to 1 px at 110 dpi | Printer output was not tried |
| Independent service, not UI code | Yes | Yes, no Avalonia types | |
| AGPL-compatible licence | BSD-3-Clause | MIT (AngleSharp, SkiaSharp, HarfBuzzSharp) | Pattern licences are an owner decision |
| Native and WebAssembly constraints | Managed only; WebAssembly not tried | Uses the Skia and HarfBuzz natives every Avalonia head ships; Skia PDF in WebAssembly not tried | |
| Author styles with print-only overrides | Yes, print media and author CSS | Yes, AngleSharp.Css cascade; `@page` margin boxes and `string-set` need a BookProof parser | See [CSS support](#css-support-in-anglesharpcss) |
| Physical units, page size, mirrored margins | Yes; `:left` and `:right` margins observed | Yes | |
| Page, chapter and recto breaks, blank pages | Not checked | Yes: 6 intentional blank versos in the book sample | |
| Columns | Not checked | No | |
| Justified text | Yes, but loose without hyphenation | Yes, greedy first-fit | |
| Hyphenation per language | 73 pattern sets bundled, including `hr`, `sh-latn` and `sh-cyrl`; used for `hr` and `sh`, not for `sr` or `sr-Latn` | Liang's algorithm with Serbian Latin and Cyrillic patterns chosen by language and script; URLs are never hyphenated | |
| Widows, orphans, keep-with-next | Not checked in detail | Yes; defects on note-heavy pages, see below | |
| Tables, images, vector art | Tables, images and inline SVG drawn | Tables with repeated headers and images; inline SVG is a reported placeholder | Svg.Skia 4.9.1 already ships with the product |
| Footnotes and endnotes | `float: footnote` unsupported: notes collect at the end of the chapter, overlapping, with the calls `12345` in the flow | Footnotes on the call page with separator and continuation; no endnotes | |
| Headers, footers, page numbers | Yes: margin boxes, `string(chapter)`, `counter(page)` | Yes for the sample's heads and folios, chapter openings without heads; mapping hard-coded | |
| Generated contents or index with output pages | Not checked | Outline entries with output pages computed; no printed contents | |
| Multilingual and RTL text, fonts | Greek, Chinese and Hebrew correct; Serbian Cyrillic italics with Russian letterforms; Arabic unjoined with the fallback font it chose; missing glyph printed without diagnostic | Arabic joined, Hebrew RTL, Serbian `locl`, combining marks; simplified bidi reordering | |
| Never drop content silently | A clip report exists | Model coverage check, diagnostics for missing glyphs, placeholders, deferred notes and relaxed break rules | |
| Immutable page layout with source anchors, glyph and graphics data | Text runs with sparse element ids, not character offsets | Glyphs, positions, clusters, text and a text-node anchor per character | |
| Long-book performance | 388 pages: 6.8 s CPU warm, 12.3 s cold | 383 pages: 1.4 s CPU warm layout plus 0.7 s PDF; 3.0 s cold layout | Shared, heavily loaded machine |
| Searchable PDF text | All letters extracted on novel and book | All letters extracted when text and clusters accompany the glyphs | |
| Font embedding | Subset fonts; the whole colour emoji font (10.3 MiB) for one emoji | Complete fonts embedded (Skia does not subset) | |
| Outline, links, destinations | Outline written; no link annotations seen | Links and named destinations written; outline computed but not writable | |
| PDF/A | Not checked | Skia has a PDF/A flag; not validated | |
| Snapshot, deterministic, incremental, cancellable rendering | Not checked | Not in the prototype; design points of the follow-up slices | |

## Candidates

Versions and dates come from the nuget.org registration API on 2026-12-04; licence texts were read from the packages.

| Candidate | Latest release | Licence and AGPL-3.0 compatibility | What it is | Verdict |
|---|---|---|---|---|
| BookProof engine on AngleSharp, HarfBuzzSharp, SkiaSharp | AngleSharp 1.11.0, AngleSharp.Css 1.6.0 (2026-11-24), HarfBuzzSharp 8.3.1.3, SkiaSharp 3.119.4 (pinned by Avalonia 12.2.1) | MIT, compatible | DOM and cascade, OpenType shaping, PDF and raster canvases; pagination is BookProof code | **Recommended**; prototyped |
| PeachPDF, PeachBrackets, PeachDrawing | 0.10.1 (2026-11-21) | BSD-3-Clause, compatible | Managed HTML/CSS paged layout and PDF writer; PeachBrackets.Avalonia 0.10.1 needs Avalonia 12.1.6 or later and, through PeachDrawing.Skia, SkiaSharp 3.119.4 or later | Best existing library; prototyped |
| QuestPDF | 2026.9.2 (2026-11-12) | QuestPDF Community License: source-available, not OSI-approved; modification for internal use and redistribution only as a compiled component; incompatible | Code-first document layout, no HTML/CSS; natives for Windows, Linux and macOS only | Rejected on licence and platforms |
| iText Core and pdfHTML | itext 9.8.1.1 (2026-11-17), itext.pdfhtml 6.3.4 (2026-09-30) | AGPL-3.0, compatible; commercial dual licence | Documented CSS paged-media support and PDF/UA output; Arabic, Hebrew and Indic shaping need the commercial pdfCalligraph add-on | Not prototyped; only if the owner prefers a vendor engine and accepts that limit |
| PDFsharp and MigraDoc | 6.5.0 (2026-10-14) | AGPL-3.0-only from 6.5.0 (MIT before it; 7.0.0-preview-2 is AGPL as well), compatible | PDF object writer and a document model without HTML, CSS or complex shaping | Possible low-level PDF writer only |
| HtmlRenderer.Core and HtmlRenderer.PdfSharp | 1.6.1 (2026-07-29) | BSD-3-Clause, compatible | HTML 4 and CSS 2 renderer on PDFsharp 6.2.4 and System.Drawing.Common | Rejected: no paged media, Windows-only drawing |
| Scryber.Core | 9.12.0 (2026-11-30) | LGPL-3.0, compatible; depends on SixLabors.ImageSharp 3.1.12 under the Six Labors Split License | HTML templates with data binding to PDF, own OpenType reader | Not prototyped: template engine, ImageSharp licence needs review |
| VectSharp and VectSharp.PDF | 2.6.1 and 3.2.0 (2024-12-26) | LGPL-3.0-only, compatible | Vector graphics with PDF output, no layout engine | Rejected: no release for two years, not a layout engine |
| Topten.RichTextKit | 0.7.176 (2026-12-03) | Apache-2.0, compatible | Rich-text paragraphs on Skia | Blocked: needs SkiaSharp 4.153 and HarfBuzzSharp 14 |
| SkiaSharp.HarfBuzz | 4.159.0 (2026-12-02) | MIT | Skia shaping helpers | Blocked by the Skia pin; HarfBuzzSharp 8.3.1.3 is used directly |
| NHyphenator | 2.0.0 (2020-08-22) | No licence in the package metadata | Liang hyphenation | Rejected: unmaintained; Liang's algorithm is short |
| Typography.OpenFont (LayoutFarm) | 1.0.0, unlisted | Licence file in the repository only | Managed OpenType reader and glyph layout | Rejected: no maintained release |
| ICU4N | 60.1.0-alpha.440 (2026-06-16), prerelease builds only | No licence expression in the package metadata | Port of ICU4J | Not prototyped: alpha builds only |
| WeasyPrint, Paged.js, Vivliostyle, Prince, Antenna House, PDFreactor | | Various | Paged-media engines | Rejected: need a Python or browser runtime, or a commercial licence |

### Reusable BookProof parts

- `Core/Rendering`: `DesignDocument` and `CssEnvironment` already load EPUB XHTML with linked style sheets into
  AngleSharp and compute styles; `TextProjection` maps DOM text to source offsets, which turns the prototype's
  text-node anchors into source positions; `PrintedPageBreaks` finds the book's own page markers, which #417 asks to
  keep apart from new pagination; `FontFamilies` resolves families.
- `Core/Print`: print profiles, the 138 print settings and the paper and device catalogues (#415, #416) supply page
  size, margins and gutter.
- The App's design renderer (`DesignTextRenderer` and related) is Avalonia layout for continuous editing; it is not a
  paged engine and was not reused.
- Svg.Skia 4.9.1 (already pinned) can draw SVG into the same Skia canvases. PDFium (PDFtoImage) only reads PDFs and
  is absent from the browser head.

## Method

### Samples

A seeded generator produced EPUB-style XHTML content documents with an EPUB-style style sheet (DejaVu Serif, 1.4 line
height, justified, `hyphens: auto`, A5 with 16/20 mm top/bottom and mirrored 18/14 mm inner/outer margins):

| Sample | Counted characters | Content |
|---|---|---|
| mixed | 572 | One page of Greek, Arabic, Hebrew, Serbian Cyrillic with accents and italics, Russian italics, Chinese, emoji, a long URL, soft hyphens, no-break spaces, a hieroglyph no font covers, ligatures, kerning pairs and quotes |
| structured | 9,054 | Chapter with h1 to h3, five footnotes (one long, one Cyrillic), a 15-row table with a header, a figure with caption, a quotation, a poem with line breaks and inline SVG |
| novel | 81,916 | One chapter, 120 Latin and 120 Cyrillic paragraphs with emphasis and soft hyphens |
| book | 517,611 | 16 such chapters with 45 paragraphs per script |
| stress | 14,175 | The structured sample with the long note eight times and the table body four times |

Each sample has a print variant (running heads from `@page` margin boxes and `string-set`) and a coverage variant
without generated text. Counted characters are letters, marks, digits and other symbols after NFC.

### Measurements

- **Time and memory:** wall time, process CPU time, allocated bytes and peak working set per phase. Cold means the
  first run in a new process (including JIT), warm the second run in the same process. All runs used `nice -n 19` on
  a shared 4-core container whose load average stayed between 30 and 50, so wall times are inflated and single-run
  numbers are noisy; CPU time is the steadier figure.
- **Coverage in the model** (prototype only): every non-whitespace character of every body text node must appear in
  exactly one glyph run; table headers repeated on later pages are counted separately.
- **Coverage in the PDF:** the counted characters of the sample, compared as multisets with what `pdftotext`
  extracts. Generated text (heads, folios) is absent from the coverage variants.
- **Shaping:** glyph ids for Serbian and Russian Cyrillic italics, ligatures, kerning pairs, Arabic in isolated and
  joined forms, Hebrew and combining marks; rendered pages were inspected.
- **PDF features:** `pdfinfo`, `pdffonts`, font program sizes, outline and link annotations read with pypdf; pages
  rendered with poppler and compared with the prototype's own raster preview.

## Results

### Time, memory and output

| Engine and sample | Pages | Cold CPU (wall) | Warm CPU (wall) | Peak working set | PDF size |
|---|---|---|---|---|---|
| Prototype, structured | 8 | 0.68 s (1.12 s) layout, 0.25 s PDF | | | 700 KiB |
| Prototype, novel | 59 | 0.55 s (0.97 s) layout | 0.29 s (0.58 s) layout, 0.20 s (0.67 s) PDF | 270 MiB (two runs) | 860 KiB |
| Prototype, book | 383 (6 blank) | 2.95 s (4.72 s) layout | 1.39 s (2.07 s) layout, 0.70 s (1.18 s) PDF | 509 MiB (two runs) | 2.2 MiB |
| PeachPDF, structured print variant | 8 | 1.47 s (2.81 s) layout and PDF | | 130 MiB | 144 KiB |
| PeachPDF, novel | 60 | 4.04 s (9.20 s) | 1.12 s (1.86 s) | 203 MiB | 246 KiB |
| PeachPDF, book | 388 | 12.26 s (17.25 s) | 6.83 s (9.32 s) | 461 MiB | 1.3 MiB |

In the prototype, style computation and block building is the largest phase: 0.89 s of the 1.39 s warm book layout
for 2,482 computed styles (1.61 s cold), against 0.38 s for shaping and line breaking (2,323 distinct shaped pieces
and 142,492 shaping cache hits) and 0.10 s for pagination. A run allocated about 440 MiB for the book without any
tuning.

### Text coverage

| Sample | Prototype model | Prototype PDF, glyphs with text | Prototype PDF, glyphs only | PeachPDF PDF |
|---|---|---|---|---|
| mixed | 640 of 640 once | 572 of 572 | 31 missing, 13 extra | 572 of 572 |
| structured | 9,341 of 9,341 once | 9,054 of 9,054 | 1 missing | 207 missing, 2 extra |
| novel | 84,536 of 84,536 once | 81,916 of 81,916 | 567 missing | 81,916 of 81,916 |
| book | 534,013 of 534,013 once | 517,611 of 517,611 | 3,563 missing | 517,611 of 517,611 |
| stress | 14,570 of 14,570 once, 69 header characters repeated | | | |

Glyphs alone are not enough for a searchable PDF: without the text and clusters, PDF readers cannot map the Serbian
`locl` alternates back to б д г п т (3,563 letters in the book), read the fi and fl ligatures as the presentation
characters U+FB01 and U+FB02, and read Arabic as presentation forms. When the glyph runs carry text and clusters
(`SKTextBlobBuilder.AllocatePositionedTextRun`), Skia writes ActualText spans for such clusters (34 on the mixed
page, none without). PeachPDF's missing letters in the structured sample lie where its footnotes overlap.

### Hyphenation and justification

| Run (novel) | Hyphenated lines | Mean word space | 95th percentile | Lines over 2× | Lines over 3× | Pages |
|---|---|---|---|---|---|---|
| Prototype, Serbian patterns | 651 of 1,907 | 1.32× | 1.80× | 27 | 0 | 59 |
| Prototype, no patterns | 6 (soft hyphens) | 1.75× | 3.02× | 418 | 91 | 60 |

PeachPDF ended 298 of 1,930 lines with a hyphen (soft and explicit hyphens only) for `lang="sr-Latn"` and for `sr`,
and 555 and 564 lines for `hr` and `sh`. Its pattern data contains `hyph-hr`, `hyph-sh-latn` and `hyph-sh-cyrl` among
73 sets, so the gap is the language mapping. Greedy breaking hyphenated a third of the prototype's lines and has no
limit on consecutive hyphens; a total-fit (Knuth–Plass) breaker with hyphen penalties belongs in the follow-up.

### Shaping

HarfBuzz with the bundled DejaVu Serif selected Serbian italic forms for б г д п т and the Serbian upright б under
`sr-Cyrl` and the Russian forms under `ru`; formed the fi ligature; kerned AV by 0.61 pt at 12 pt; joined Arabic with
FreeSerif (every letter except the word-initial alef took a contextual form); returned Hebrew in visual order; and
positioned the combining double grave and acute accents on Cyrillic vowels. The hieroglyph U+13000 had no glyph in
any configured font: it printed as the .notdef box and produced a `missing-glyph` diagnostic. PeachPDF printed
Serbian Cyrillic italics with the Russian letterforms, printed the same box without a diagnostic and chose a fallback
font (Unifont) that printed the Arabic letters unjoined; it did draw the black nib in colour, honouring U+FE0F.

### PDF output

- **Fonts:** SkiaSharp 3.119.4 embedded complete font programs: DejaVu Serif 371 KiB, FreeSerif 3.5 MiB and WenQuanYi
  Zen Hei 16 MiB, which made the one-page mixed sample 11.4 MiB even without emoji. PeachPDF subset DejaVu Serif to
  47 KiB but embedded the whole Noto Color Emoji font (10.3 MiB) for one emoji. The `libHarfBuzzSharp.so` 8.3.1.3
  native exports 26 `hb_subset` functions that the managed binding does not wrap (Linux checked; other platforms not
  checked).
- **Navigation:** the prototype wrote 10 link annotations (five note calls and five returns) and 14 named
  destinations. SkiaSharp exposes only `DrawUrlAnnotation`, `DrawLinkDestinationAnnotation`,
  `DrawNamedDestinationAnnotation` and a generic `DrawAnnotation`, and `SKDocumentPdfMetadata` has only title,
  author, subject, keywords, creator, producer, dates, raster DPI, a PDF/A flag and encoding quality: no outline and
  no structure tree. PeachPDF wrote an outline (32 top-level entries for the book) and no link annotations.
- **Preview fidelity:** the prototype's Skia raster page and poppler's rendering of the PDF page had the same ink
  bounding box within 1 px at 110 dpi; the differences are rasterizer weight.

### CSS support in AngleSharp.Css

With default options AngleSharp.Css 1.6.0 kept the `@page` margins but dropped `size`, lost the `:left`, `:right` and
`:first` selectors (all became empty) and dropped every margin box (`@top-left` and the others). With
`IsIncludingUnknownDeclarations` and `IsIncludingUnknownRules`, `size` and the page selectors survived; margin boxes
did not, and `string-set` was absent from computed styles in both modes. `hyphens`, `widows`, `orphans`,
`break-before`, `page-break-before` and `page-break-after`, `float: footnote` and `vertical-align` were available.
BookProof therefore needs a small parser of its own for `@page` rules, margin boxes and `string-set`, which belongs
in `Core/Markup`.

## Sample observations

The rendered pages were inspected, not only counted.

- **Prototype, structured print variant:** chapter opening without running head; verso heads with the book title and
  recto heads with the chapter title; folios on the outer edge; footnotes with a separator on the pages of their
  calls, in call order, including the Cyrillic note; the table with borders on one page; the poem's forced line
  breaks; the figure scaled to the measure with its caption; Serbian Latin hyphenation including breaks at soft
  hyphens.
- **Prototype, stress variant:** the long note started on its call page and continued on the next one, and the table
  repeated its header three times. The page before the call was left nearly empty with the heading 1.1 at its foot,
  because keep-with-next did not count the footnote the next line calls, and the call paragraph kept a single line
  before the page-filling note (reported as `widows-orphans-relaxed`). Note-heavy pages need lookahead in the page
  breaker.
- **Prototype, mixed sample:** right-to-left words in the correct visual order, the URL broken after slashes and
  never hyphenated, the colour emoji drawn from Noto Color Emoji, but the black nib with U+FE0F drawn from a text
  font.
- **PeachPDF:** correct running heads, folios and mirrored margins in the print variant; loose justified lines
  without Serbian hyphenation, including a line stretched across the measure before an unbreakable URL; inline SVG
  drawn; footnotes collected at the end of the chapter with overlapping text.

## Limitations of this evaluation

- The prototype is about 2,300 nonblank lines of throwaway code. It lacks columns, floats, endnotes, a printed
  contents, SVG and MathML drawing, container margins (figure and quotation spacing), full UAX #9 bidi and UAX #14
  line breaking (Chinese text breaks only at spaces), emoji presentation and incremental or cancellable rendering.
  Its geometry for running heads is hard-coded to the sample's margin boxes.
- The samples are single XHTML content documents, not complete EPUB packages with a spine; real books with complex
  CSS were not measured.
- PeachPDF was driven through its public API with its defaults; some results (for example the text-run coverage of
  PeachBrackets and its one image failure with an inlined figure) may depend on how the probe used it.
- iText pdfHTML, Scryber.Core and Avalonia's own text layout were not prototyped. Printer output, PDF/A validation,
  WebAssembly and mobile heads, Windows and macOS were not tested. Times come from single runs on a heavily loaded
  machine.

## Proposed follow-up slices

Each slice is one issue with its own regression tests and a sub-issue of #411 or #417.

| Slice | Scope | Related issues |
|---|---|---|
| Page-layout model and service | Immutable page, item and diagnostic records; anchors mapped to source offsets through `TextProjection`; snapshot of the book revision and print profile; cancellation | #417 |
| Print style resolution | Computed styles with print-only overrides and an extra style sheet; BookProof parsing of `@page`, margin boxes and `string-set`; shared style cache | #450, #448 |
| Fonts and shaping | Script and font itemization, fallback chain with diagnostics, language tags for `locl`, emoji presentation, embedding permissions | #447 |
| Line breaking and hyphenation | UAX #14, full UAX #9, total-fit justification with hyphen penalties and limits, Liang patterns per language with approved licences | #449 |
| Block flow and breaks | Container margins, page, chapter and recto breaks with blank pages, keep-with-next and keep-together with note-aware lookahead, widows and orphans, columns | #449, #416 |
| Notes | Footnotes with continuation, endnotes, numbering and back links | #460 |
| Tables, images and vector art | Table layout and breaking, image sizing per CSS, SVG through Svg.Skia, documented MathML placeholder | #417 |
| Running heads, numbering and book matter | Margin boxes, page number styles for front matter, printed contents and index that use output pages, PDF outline data | #459, #458, #457 |
| PDF output | Writer with subsetting, text and clusters for search, outline, links, metadata, PDF/A, preflight report | #418, #461 |
| Preview | Raster pages from the same model in the Print workspace, incremental pagination from forced breaks, page cache | #446, #418 |
| Imposition | Sheets and signatures that place laid-out pages | #419, #462 |
| Conversion options | Calibre-level options mapped onto profiles and print styles | #427 |
| Golden tests | Pagination, page parity, overflow, notes, font fallback and source offsets on fixed fixtures | #417 |
