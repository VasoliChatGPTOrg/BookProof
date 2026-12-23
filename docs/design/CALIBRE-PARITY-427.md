# Calibre EPUB→PDF parity matrix (#427)

#427 asks for a versioned coverage matrix of Calibre's EPUB→PDF options against BookProof's print settings, with
exact defaults, source anchors and a class for every option. This document is that matrix. It records where each
option lives in BookProof; it does not claim that a setting reproduces Calibre's output.

## Audited versions

- **Calibre 9.19.0**, read from its source in the Ubuntu package `calibre_9.19.0+ds+~1.1.3-3_all.deb`
  (`archive.ubuntu.com/ubuntu/pool/universe/c/calibre/`). Options were read without running Calibre, from every
  `OptionRecommendation` in:
  - `calibre/ebooks/conversion/plumber.py`: the conversion pipeline (Look and feel, Heuristic processing, Search and
    replace, Structure detection, Table of contents, Metadata, Debug);
  - `calibre/customize/conversion.py`: the options every input and output plugin shares;
  - `calibre/ebooks/conversion/plugins/pdf_output.py`: PDF output;
  - `calibre/ebooks/conversion/plugins/epub_input.py`: EPUB input. It declares no options of its own; it only
    recommends `page_breaks_before = /` at medium priority.
- **BookProof** print settings registry `src/BookProof.PrintModel/PrintSettings.json` (151 settings) and its ribbon
  commands in `src/BookProof.PrintModel/PrintRibbons.cs`, as of 22 December 2026. Every setting is also reachable by
  its key in the searchable print settings inspector, so a setting without a ribbon command is not hidden.
- The "Line" column is the line of the option's `OptionRecommendation` in the Calibre 9.19.0 file of its section.

## Classes

| Class | Meaning | Options |
| --- | --- | --- |
| Direct | A BookProof setting has the same meaning, possibly with another default or unit. | 75 |
| Adapted | The capability exists in another form: a named choice, a safe token, a declarative map, a one-time command or points instead of pixels. | 24 |
| Superseded | A broader BookProof feature replaces the option. | 13 |
| Not applicable | The option has no effect in EPUB→PDF conversion. | 1 |
| Gap | No BookProof setting or feature covers the option. | 0 |

**Not applied in BookProof.** `copies` is registered but marked not applied; #418 owns it. No Calibre EPUB→PDF
option maps to it.

## Matrix

### Conversion pipeline (`ebooks/conversion/plumber.py`)

| Calibre option | Line | Calibre default | BookProof setting (default) | Ribbon command | Class | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `--verbose` | 164 | `0` | `verbose` (`normal`) | — | Adapted | Named levels (normal, detailed, trace) instead of a repeat count. |
| `--debug-pipeline` | 175 | — | `debugStages` (`false`) | — | Adapted | Stage diagnostics in the print workspace instead of a directory dump of every stage. |
| `--input-profile` | 187 | `default` | `inputProfile` (`default`) | — | Direct | Device catalog `Paper/DeviceProfiles.json`. |
| `--output-profile` | 202 | `default` | `outputProfile` (`default`) | — | Direct | Device catalog; the page size follows it only with `profileSize`, as in Calibre's PDF output. |
| `--base-font-size` | 216 | `0` | `size` (`11`) | print-font-grow<br>print-font-shrink<br>print-font-size | Adapted | Calibre's 0 derives the size from the output profile; BookProof states 11 pt and the book can supply its own. |
| `--font-size-mapping` | 228 | — | `sizeMap` (`8, 9, 10, 11, 14, 18, 24, 32`) | — | Direct | A comma-separated size list in both; unset, Calibre takes it from the output profile. |
| `--disable-font-rescaling` | 242 | `false` | `preserveSize` (`false`) | — | Direct |  |
| `--minimum-line-height` | 248 | `120.0` | `minLeading` (`120`) | — | Direct | Percent of the font size, 120 by default in both. |
| `--line-height` | 263 | `0` | `exactLine` (`0`) | — | Direct | Points; 0 leaves line heights alone in both. |
| `--embed-font-family` | 275 | — | `embedFamily` (`""`) | — | Direct |  |
| `--embed-all-fonts` | 288 | `false` | `embedAll` (`true`) | — | Direct | On by default, and only where the font's OS/2 rights permit embedding (#592); restricted fonts are reported. |
| `--subset-embedded-fonts` | 301 | `false` | `subsetFonts` (`true`) | — | Direct | On by default; a font whose rights forbid subsetting is reported. |
| `--linearize-tables` | 312 | `false` | `linearizeTables` (`false`) | — | Direct |  |
| `--level1-toc` | 324 | — | `tocLevel1` (`//h1`) | — | Direct |  |
| `--level2-toc` | 336 | — | `tocLevel2` (`//h2`) | — | Direct |  |
| `--level3-toc` | 347 | — | `tocLevel3` (`//h3`) | — | Direct |  |
| `--use-auto-toc` | 358 | `false` | `tocMode` (`use-existing`) | print-toc-detection | Adapted | `tocMode = generate-from-headings`; `force-xpath-rules` uses the three level expressions. |
| `--no-chapters-in-toc` | 368 | `false` | `tocAutoChapters` (`true`) | — | Direct | Inverted: `tocAutoChapters = false` is Calibre's option set. |
| `--toc-threshold` | 374 | `6` | `tocThreshold` (`6`) | — | Direct |  |
| `--max-toc-links` | 380 | `50` | `tocMaxLinks` (`50`) | — | Direct |  |
| `--toc-filter` | 390 | — | `tocFilter` (`""`) | — | Direct |  |
| `--duplicate-links-in-toc` | 400 | `false` | `tocDuplicate` (`false`) | — | Direct |  |
| `--chapter` | 411 | h1/h2 naming a chapter (see note) | `chapterXpath` (`//h1 | //h2`) | print-detect-chapters | Direct | The default differs: BookProof takes every h1 and h2; Calibre only those whose text names a chapter, book, section, part, prologue or epilogue, or that have class chapter. |
| `--chapter-mark` | 428 | `pagebreak` | `chapterMark` (`none`) | print-sections | Direct | Adds recto and verso starts. BookProof's default is `none`; Calibre's inserts page breaks. |
| `--start-reading-at` | 442 | — | `startXpath` (`""`) | — | Direct | Written as the PDF's open action (PeachPDF `SetOpenDestination`, #690). |
| `--extra-css` | 455 | — | `extraCss` (`""`) | print-css | Direct |  |
| `--transform-css-rules` | 466 | — | — | — | Superseded | The shared Text/CSS/HTML rule editor of Preparation and Automation (#585, #598) replaces the rules file. |
| `--transform-html-rules` | 472 | — | — | — | Superseded | As `transform_css_rules`. |
| `--filter-css` | 478 | — | `filterFonts` (`false`)<br>`filterMargins` (`false`)<br>`filterPadding` (`false`)<br>`filterFloats` (`false`)<br>`filterColors` (`false`)<br>`otherCss` (`""`) | print-filter-styles | Adapted | Property groups as toggles plus `otherCss` for any further properties. |
| `--expand-css` | 491 | `false` | `expandCss` (`false`) | — | Direct |  |
| `--page-breaks-before` | 504 | `//*[name()='h1' or name()='…` | `breakXpath` (`""`) | print-page-break-rules | Direct | Empty by default. Calibre's EPUB input also recommends `/` (no breaks) at medium priority (`epub_input.py`). |
| `--remove-fake-margins` | 510 | `true` | `fakeMargins` (`false`) | print-fake-margins | Direct | Off by default in BookProof, on in Calibre. |
| `--add-alt-text-to-img` | 523 | `false` | `altFromMetadata` (`false`) | — | Direct | Reads only what the image file states (#690). |
| `--margin-top` | 533 | `5.0` | — | — | Superseded | Calibre's PDF output ignores the common margins and uses `pdf_page_margin_*`; see those rows. |
| `--margin-bottom` | 545 | `5.0` | — | — | Superseded | As `margin_top`. |
| `--margin-left` | 557 | `5.0` | — | — | Superseded | As `margin_top`. |
| `--margin-right` | 569 | `5.0` | — | — | Superseded | As `margin_top`. |
| `--change-justification` | 581 | `original` | `align` (`left`) | print-align-center<br>print-align-justify<br>print-align-left<br>print-align-right | Adapted | Calibre's default `original` corresponds to the book supplying its alignment (`documentCanSupply`); BookProof adds center and right. |
| `--remove-paragraph-spacing` | 596 | `false` | `noParaSpace` (`false`) | — | Direct | Excludes `blankLine`, as in Calibre's GUI. |
| `--remove-paragraph-spacing-indent-size` | 606 | `1.5` | `indent` (`0`) | print-first-line-indent | Adapted | BookProof states the indent in px (default 0, the book can supply its own); Calibre states em (1.5). |
| `--prefer-metadata-cover` | 618 | `false` | `preferSourceCover` (`true`) | — | Direct | Same meaning, on by default in BookProof. |
| `--insert-blank-line` | 624 | `false` | `blankLine` (`false`) | — | Direct |  |
| `--insert-blank-line-size` | 630 | `0.5` | `blankLineSize` (`0.5`) | — | Direct | Applies only with `blankLine`. |
| `--remove-first-image` | 636 | `false` | `removeFirstImage` (`false`) | print-first-image | Direct |  |
| `--insert-metadata` | 647 | `false` | `metaPage` (`false`) | print-metadata-page | Direct |  |
| `--smarten-punctuation` | 657 | `false` | `punctuation` (`preserve`) | print-punctuation | Adapted | `punctuation = smart-punctuation`. |
| `--unsmarten-punctuation` | 665 | `false` | `punctuation` (`preserve`) | print-punctuation | Adapted | `punctuation = plain-punctuation`; one choice, so the two cannot conflict. |
| `--read-metadata-from-opf` | 671 | — | the `meta*` settings below | print-profile | Adapted | "Import metadata from OPF file…" in the menu of the command states the fields of the file in the profile once (#701), where Calibre reads the file in every conversion. As in Calibre, they win over the book's and a value typed afterwards wins over them. [Field mapping and precedence](workspaces-v17/command-coverage.md#output-metadata). |
| `--asciiize` | 678 | `false` | `transliterate` (`none`) | print-transliterate | Adapted | `transliterate = ascii-lossy`, marked lossy; Serbian Cyrillic to Latin is a separate, lossless choice. |
| `--keep-ligatures` | 695 | `false` | `keepLigatures` (`true`) | — | Direct | On by default. `fontLigatures` separately controls the font's own ligature shaping. |
| `--title` | 712 | — | `metaTitle` (`""`) | print-metadata-overrides | Direct | Output-only override; the book's metadata is edited in Publishing. |
| `--authors` | 713 | — | `metaAuthor` (`""`) | — | Direct | As `title`. |
| `--title-sort` | 719 | — | `metaTitleSort` (`""`) | — | Direct | As `title`. |
| `--author-sort` | 725 | — | `metaAuthorSort` (`""`) | — | Direct | As `title`. |
| `--cover` | 731 | — | `coverFile` (`""`) | — | Direct | With `coverMode` and `preferSourceCover`. |
| `--comments` | 737 | — | `metaDescription` (`""`) | — | Direct | As `title`. |
| `--publisher` | 743 | — | `metaPublisher` (`""`) | — | Direct | As `title`. |
| `--series` | 749 | — | `metaSeries` (`""`) | — | Direct | As `title`. |
| `--series-index` | 755 | — | `metaSeriesIndex` (`""`) | — | Direct | As `title`. |
| `--rating` | 761 | — | `metaRating` (`""`) | — | Direct | As `title`. |
| `--isbn` | 767 | — | `metaISBN` (`""`) | — | Direct | As `title`. |
| `--tags` | 768 | — | `metaTags` (`""`) | — | Direct | As `title`. |
| `--book-producer` | 774 | — | `metaProducer` (`""`) | — | Direct | As `title`. |
| `--language` | 780 | — | `metaLanguage` (`""`) | — | Direct | Also selects the output language of generated headings and labels (#689). |
| `--pubdate` | 781 | — | `metaPublicationDate` (`""`) | — | Direct | As `title`. |
| `--timestamp` | 787 | — | — | — | Not applicable | Calibre's own help says the timestamp is no longer used anywhere. |
| `--enable-heuristics` | 793 | `false` | `heuristics` (`false`) | print-heuristics-enable | Direct | Off by default in both. |
| `--markup-chapter-headings` | 799 | `true` | `detectHeadings` (`true`) | print-detect-headings | Direct |  |
| `--italicize-common-cases` | 810 | `true` | `italicize` (`true`) | — | Direct | Opt-in on its own toggle, listed in the heuristics review (#690). |
| `--fix-indents` | 816 | `true` | `entityIndent` (`true`) | — | Direct | Applied as direct formatting, never an inline style (owner decision of 2026-12-10, #690). |
| `--html-unwrap-factor` | 822 | `0.4` | `unwrapFactor` (`0.4`) | — | Direct |  |
| `--unwrap-lines` | 834 | `true` | `unwrap` (`true`) | print-unwrap-lines | Direct |  |
| `--delete-blank-paragraphs` | 840 | `true` | `blankParas` (`true`) | — | Direct |  |
| `--format-scene-breaks` | 846 | `true` | `sceneBreaks` (`true`) | — | Direct |  |
| `--replace-scene-breaks` | 852 | `""` | `sceneReplacement` (`""`) | — | Direct |  |
| `--dehyphenate` | 858 | `true` | `dehyphenate` (`true`) | print-dehyphenate | Direct |  |
| `--renumber-headings` | 868 | `true` | `renumberHeadings` (`true`) | — | Direct | Opt-in on its own toggle (#690). |
| `--sr1-search` | 876 | `""` | — | — | Superseded | Ordered, unlimited regular-expression rules in the shared rule editor (#585) replace the three fixed pairs. |
| `--sr1-replace` | 882 | `""` | — | — | Superseded | As `sr1_search`. |
| `--sr2-search` | 888 | `""` | — | — | Superseded | As `sr1_search`. |
| `--sr2-replace` | 894 | `""` | — | — | Superseded | As `sr1_search`. |
| `--sr3-search` | 900 | `""` | — | — | Superseded | As `sr1_search`. |
| `--sr3-replace` | 906 | `""` | — | — | Superseded | As `sr1_search`. |
| `--search-replace` | 912 | — | — | — | Superseded | As `sr1_search`; rules import and export in the rule editor. |

### Input (`customize/conversion.py`, EPUB input)

| Calibre option | Line | Calibre default | BookProof setting (default) | Ribbon command | Class | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `--input-encoding` | 213 | — | `encoding` (`declared-automatic`) | print-input-encoding | Direct | Applied before every other preparation step (#690). Choices: UTF-8, UTF-16, Windows-1250/1251/1252 and ISO-8859-2/5. |
| `--pretty-print` | 352 | `false` | `pdfPretty` (`false`) | — | Direct | Applies only with stage diagnostics. |

### PDF output (`ebooks/conversion/plugins/pdf_output.py`)

| Calibre option | Line | Calibre default | BookProof setting (default) | Ribbon command | Class | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `--use-profile-size` | 34 | `false` | `profileSize` (`false`) | — | Direct | Read through the paper row's `yieldsToDeviceWhen`. |
| `--unit` | 43 | `inch` | `unit` (`mm`) | — | Adapted | Interface only: sizes are stored in micrometres and shown in the chosen unit. |
| `--paper-size` | 53 | `letter` | `paper` (`A5`) | print-paper | Direct | Versioned paper catalog (`Paper/PaperFormats.json`, #415). Default A5, Calibre letter. |
| `--custom-size` | 62 | — | `paper` (`A5`) | print-paper | Direct | `paper = custom:WIDTHxHEIGHT` in micrometres. |
| `--preserve-cover-aspect-ratio` | 71 | `false` | `coverAspect` (`true`) | — | Direct | On by default in BookProof. |
| `--pdf-serif-family` | 76 | `Times` | `serif` (`Georgia`) | — | Direct | A family the book brings can be chosen (#592). |
| `--pdf-sans-family` | 81 | `Helvetica` | `sans` (`Arial`) | — | Direct | As `pdf_serif_family`. |
| `--pdf-mono-family` | 86 | `Courier` | `mono` (`monospace`) | — | Direct | As `pdf_serif_family`. |
| `--pdf-standard-font` | 91 | `serif` | `fallback` (`serif`) | — | Direct |  |
| `--pdf-default-font-size` | 97 | `20` | `size` (`11`) | print-font-grow<br>print-font-shrink<br>print-font-size | Adapted | Points (11) instead of pixels (20). |
| `--pdf-mono-font-size` | 98 | `16` | `monoSize` (`10`) | — | Adapted | Points (10) instead of pixels (16). |
| `--pdf-hyphenate` | 103 | `false` | `hyphenation` (`false`) | print-hyphenation | Direct | Language-aware patterns, including Serbian, Bosnian and Montenegrin in both scripts (#522). |
| `--pdf-mark-links` | 111 | `false` | `debugLinks` (`false`) | print-mark-links | Direct |  |
| `--pdf-page-numbers` | 116 | `false` | `footer` (`page-number`) | print-footer | Adapted | `footer = page-number`, the default. |
| `--pdf-footer-template` | 125 | — | `footer` (`page-number`)<br>`footerText` (`{page} / {pages}`) | print-footer | Adapted | Safe tokens such as `{page}` and `{pages}` instead of an HTML template with script. |
| `--pdf-header-template` | 134 | — | `header` (`book-title`)<br>`headerText` (`{title} · {section}`) | print-header<br>print-running-templates | Adapted | As `pdf_footer_template`, with `{title}` and `{section}`. |
| `--pdf-add-toc` | 143 | `false` | `tocPlacement` (`none`) | print-toc-placement | Adapted | Beginning or end of the book, with the final page labels (#589); Calibre adds it only at the end. |
| `--toc-title` | 151 | — | `tocTitle` (`Contents`) | — | Direct | Unstated, the heading follows the output language (#689). |
| `--pdf-page-margin-left` | 152 | `72.0` | `margin` (`mirrored-book`)<br>`gutter` (`4`) | print-gutter<br>print-margins | Adapted | Named presets or `custom:` margins in micrometres, mirrored by page parity with a binding gutter (#416). |
| `--pdf-page-margin-top` | 158 | `72.0` | `margin` (`mirrored-book`) | print-margins | Adapted | As `pdf_page_margin_left`. |
| `--pdf-page-margin-right` | 164 | `72.0` | `margin` (`mirrored-book`)<br>`gutter` (`4`) | print-gutter<br>print-margins | Adapted | As `pdf_page_margin_left`. |
| `--pdf-page-margin-bottom` | 170 | `72.0` | `margin` (`mirrored-book`) | print-margins | Adapted | As `pdf_page_margin_left`. |
| `--pdf-use-document-margins` | 176 | `false` | `docMargins` (`false`) | — | Direct |  |
| `--pdf-page-number-map` | 185 | — | `pageMap` (`""`) | — | Adapted | A declarative page map instead of a JavaScript function. |
| `--uncompressed-pdf` | 193 | `false` | `pdfCompress` (`true`)<br>`debugUncompressed` (`false`) | — | Direct | Inverted: `pdfCompress = false`. |
| `--pdf-odd-even-offset` | 198 | `0.0` | `oddEven` (`0`) | print-page-offsets | Direct | Millimetres instead of points. |
| `--pdf-no-cover` | 211 | `false` | `coverMode` (`source-existing`) | print-cover-mode | Adapted | `coverMode = omit`. |

## Acceptance audit

The matrix above answers the first acceptance point of #427. This part goes through the others, as of 23 December 2026.
"Print", "PrintModel", "PrintSetup", "Preparation" and "Automation" are the test projects of these modules; "GUI" is
`tests/BookProof.App.Tests`, and a name in quotation marks is the start of a test's display name. The captures are those
of `--capture-gui`.

### The workspace

| Requirement | Where it is | Checked by |
| --- | --- | --- |
| Six ribbons with every command placed, no placeholder-only control | `PrintRibbons` (five print ribbons from the setting groups) and the shared View ribbon | PrintModel "The print ribbons are one per setting group…"; GUI "The Print workspace shows the five print ribbons…" at 480 to 1440 DIP; captures `ribbon-printoutput-*` |
| Fast common controls | Fields and commands of the ribbons, each bound to one registry setting | GUI "Each print ribbon's fields and commands edit the inspector's profile in one undoable step each…"; GUI and PrintSetup checks of the Size and Margins menus |
| Inspector: categories, search over all settings, changed-only filter, reset of a category | `PrintSettingsPanel` | GUI "…lists every setting by category, searches, filters and resets them, mirrors the ribbon commands…" |
| Applied, default and inherited status, dependencies, units, help and errors at the field | `PrintSettingStatus`, `PrintSettingText` | PrintModel "Each print setting's status says whether…"; GUI "…resolves each field with the book's CSS…", "…switches off the excluded spacing mode…", "…shows the print's computed line height…" |
| Named presets, import and export | `PrintProfileLibrary`, `PrintProfileFile` and the profile menu | PrintModel "Kept print profiles replace or keep both…", "A print profile file round-trips every category, rules and settings of a newer application exactly…"; captures `print-profile-findings-*` |
| Narrow windows and touch devices | Ribbon groups move to More groups; a phone shows one tool panel, below the document when it is held upright | GUI "Ribbon groups stay inside the fixed band from 480 to 1440 DIP"; SingleView "A phone held upright shows a side panel under the document…"; `*-narrow` captures |
| View state is no part of the profile | `PrintPreviewView` | PrintModel "A print profile holds no view state…" |

### Output-only preparation

| Requirement | Where it is | Checked by |
| --- | --- | --- |
| One rule engine for print, Automation, Structure and Styles | `BookProof.Preparation`; a print runs the rules of its profile on a copy | Print "Imported print rules transform chapter text, tags and styles in order without editing the EPUB", "Refused print rules are reported and do not block later compatible rules" |
| Ordered, unlimited text, CSS and HTML rules with scope, test, import and export | The rule editors of the Automation workspace (#585, #598) | Preparation "An ordered rule set adds, inserts, moves, enables…" and the round trips of the three kinds of rules files |
| Bounded, cancellable patterns and no script | `TextRuleMatcher`, `StructureXPathContext`, `PrintExtraCss` | Preparation "A catastrophic pattern runs in linear time or is stopped and refused…", "A structure XPath evaluation stops at the per-document time limit…"; Print "Print-only CSS is used as written without the parts that would load or run something…" |
| Encoding applied when the text is read | `PrintInputEncoding` | Print "Print reads legacy documents in the profile's input encoding and never reinterprets a Unicode document" |
| Heuristics off by default, with findings of what was left for review | `heuristics` and its toggles | Print "Print applies the profile's normalizations and confident heuristics to the output copy only and reports what it left for review" |
| Before and after with source anchors | "Compare changes" below the preview pages, "Inspect changes" as a dialog | Print "The changes of a print pair each reworded block…", "Each change of a print leads to its block in the book's source…"; PrintSetup "The preview lists the changes of its print below the pages…"; GUI `PrintChecks.PrintPreparationChanges`; captures `print-preparation-changes-*`, `print-changes-dialog-*` |
| Reject single changes | **Adapted.** The reviews of the Automation workspace, which change the Revision, accept and reject single changes. A print changes no book, so there a rule or a toggle is switched off instead | Automation "Rejecting one change of the shown dry run reconsiders the plan…"; Preparation "Accepting a subset writes exactly the accepted changes…" |
| The book is never changed | Every stage works on the output copy | Print "Laying out a book for print leaves its original EPUB bytes and its export unchanged"; the GUI print checks compare the bytes of both books |

### Typography, book matter and output

| Requirement | Checked by |
| --- | --- |
| Values stated in the profile hold against the book, and inherited ones are the book's | Print `CoreSuite.PrintPrecedence`, `PrintParagraphs`, `PrintLineHeights`; PrintModel "A print setting resolves from the profile, then the book's CSS…" |
| Fonts, embedding by license, subsets, ligatures, hyphenation, widows and keeps, layout tables | Print `CoreSuite.PrintFonts`, `PrintFontRights`, `PrintBreaks`, and "Hyphenation breaks Serbian Latin, Serbian Cyrillic and English words by their language…" |
| Filters of the book's CSS, further properties, the profile's own CSS | Print "A filtered stylesheet loses exactly the filtered declarations…", "Print-only CSS applies after the book's stylesheets…" |
| Metadata overrides, OPF import, cover, title and metadata page | Print "The output metadata of a print inherits each field from the book…", "A print shows the book's cover page, a generated title page or neither…"; GUI `PrintChecks.PrintMetadata`, `PrintCover` |
| Contents from navigation, headings or XPath, with final page labels; outline; notes; index; running matter; page map | Print `CoreSuite.PrintContents`, `PrintNotes`, `PrintIndex`, `PrintRunning`; GUI `PrintChecks.PrintPageMap` |
| Metadata and conformance read back from the written file | Print "The preflight reads the actual page boxes and fonts of the written PDF…", "A file that only claims PDF/A and PDF/UA in its metadata is contradicted…"; `docs/RUNNER-HANDOFF.md` records the external validation with veraPDF |
| Compression, link marking, image quality, stage diagnostics | Print "A print writes uncompressed page contents on request…", "Marking links outlines every link…", "Images are resampled…", "Diagnostics keep the stages debugStages retains…" |
| Preview, PDF and sheets come from one prepared copy and one layout | Print "The print PDF is drawn from the layout's pages…", "An imposed PDF holds one sheet side per page with every book page drawn once…"; GUI "Export PDF writes the print the preview shows, with drafts…" |
| No setting claims an effect it does not have | Print "Every print setting is marked as applied exactly when an engine mapping applies it…" |

### Limits, and what other issues own

The print says these at the place where they matter; none of them is applied in silence.

- A CSS rule of the profile writes into style attributes. It takes effect while the print keeps the book's inline styles
  (`sourceCss`), and the print says when it was not applied.
- An `!important` in such a rule does not hold over a value the profile states with a setting. The profile's own CSS
  (`extraCss`) does.
- One trim holds for every page. A page size the book states only for its first or for named pages is not used.
- Cascade layers in the book's CSS have no effect on its `@page` rules.
- The number of copies and sending a print to a printer belong to #418, further typesetting fidelity to #689, PDF
  conformance to #688. #415, #416 and #419 own paper, margins and sheets.

## BookProof settings without a Calibre option

These settings have no counterpart among Calibre's EPUB→PDF options. They come from the physical-book, print and
accessibility requirements of #415–#419, #589–#597 and #688.

- **Page setup:** `orientation`, `gutterPosition`, `binding`, `columns`, `columnGap`.
- **Fonts and paragraphs:** `font` (body family), `fontLigatures`, `leading`, `spaceBefore`, `spaceAfter`,
  `longWords`, `widows`, `orphans`, `keepNext`, `keepTogether`, `sourceCss`.
- **Contents and index:** `pdfOutline` (Calibre always writes an outline), `printIndex`, `indexTitle`.
- **Running matter and notes:** `numberStart`, `skipNumber`, `frontRoman`, `headerOffset`, `footerOffset`,
  `footnotePlacement`, `footnoteNumbering`, `footnoteTitle`.
- **Sheets and binding:** `sheetPaper`, `sheetOrientation`, `sheetScale`, `bleed`, `hardMargin`, `duplex`,
  `imposition`, `gridColumns`, `gridRows`, `signaturePages`, `creep`, `frontOffsetX`, `frontOffsetY`,
  `backOffsetX`, `backOffsetY`, `cropMarks`, `range`, `rangeCustom`, `copies`.
- **PDF:** `pdfFormat` (PDF/A-2b, PDF/A-2u, PDF/UA-1), `pdfLinks`, `pdfTagged`, `pdfImageDpi`, `pdfImageQuality`.

## Re-auditing

When Calibre or the registry changes, read the `OptionRecommendation` calls of the four files above again, then
compare names, defaults and lines with this matrix. A new Calibre option needs a row. A new BookProof setting either
answers a row or joins the list above. Do not change a class without saying which behavior changed.
