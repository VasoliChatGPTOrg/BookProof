# Glossary of the interface (#521)

The terms a translator chooses once and then uses everywhere. The *Entry* names the text of the interface that shows the
term; the translation of that entry is the term of the language. `InterfaceCatalogTests.GlossaryNamesEntriesOfTheInterface`
checks that every entry exists with the English text given here. The [translation guide](translation-guide.md) has the other rules.

Four words mean something else here than in everyday English:

- **Draft** is what was typed in one document and not yet applied, not an early version of the whole book.
- **Side** is one of the two books, Original or Revision. Only in the texts about printing is it a side of the paper.
- **Spine** is the reading order inside an EPUB, not the back of a bound book.
- **Resource** is a file inside the book, not a source of information. **Source** is the HTML text of a document, or in the texts
  about citation a cited work.

## Editing and review

| English text | Meaning | Entry |
| --- | --- | --- |
| Original | The text the work started from. BookProof never changes it. | `ControlsText.Original` |
| Revision | The edited text, which becomes the finished book. | `ControlsText.Revision` |
| Draft | Typed text of a document that is not yet applied to the Revision. | `ControlsText.Draft` |
| Comparison | Original and Revision side by side, with their differences marked. | `CompareWorkspaceText.Comparison` |
| Changes | The differences between Original and Revision, not the act of editing. | `ControlsText.Changes` |
| Correction | The replacement a reviewer writes for one change. | `ReviewText.Correction` |
| Reviewed | A change somebody has looked at and decided. | `ReviewText.Reviewed` |
| Synchronization | Keeping the panes at the same place of the text while one of them moves. | `SynchronizationText.Synchronization` |
| Code | The view of a document as HTML source. | `DocumentSurfacesText.Code` |
| Design | The view of a document as laid-out text that can be edited. Not the look of the book. | `DocumentSurfacesText.Design` |
| Split | Code and Design beside each other. | `DocumentSurfacesText.Split` |
| Workspace | A named arrangement of panels and ribbon pages for one kind of work. | `ShellText.Workspace` |
| Panels | The tool areas around the document. | `ShellText.Panels` |
| Inspector | The panel with the properties of what is selected. | `UiText.Inspector` |
| Recovery versions | Copies of unsaved work, kept in case the program ends unexpectedly. | `ShellText.RecoveryVersions` |
| Annotations | A reader's own notes and highlights, which are not part of the book. | `ReadingText.RibbonAnnotations` |
| Highlight | Colour laid over a passage by a reader. | `DictionaryUiText.DictionaryPopupHighlight` |
| Bookmarks | Places a reader marked in order to return to them. | `ReadingText.RibbonBookmarks` |
| Ink | Handwriting and drawing over the page with a pen or a finger. | `ReadingText.RibbonInk` |

## Scans and OCR

| English text | Meaning | Entry |
| --- | --- | --- |
| OCR | Optical character recognition: reading text from the picture of a page. The abbreviation is usual in most languages. | `RibbonText.RibbonOcr` |
| Scan | The picture of a printed page. | `ReferenceUiText.EditionComparisonScan` |
| Source coordinates | Places in an edition by its own page and line numbers, such as A19. | `UiText.SourceCoordinatesTitle` |
| Rules | Instructions that change many places of the text in the same way. | `AutomationText.TransformRuleList` |
| Dry run | A run that shows what the rules would change and changes nothing. | `AutomationText.TransformDryRun` |
| Accept | Take over a proposed change. | `AutomationText.TransformAccept` |
| Reject | Leave out a proposed change. | `AutomationText.TransformReject` |
| Soft hyphen | A hidden place where a word may be divided. It shows only at the end of a line. | `FormattingText.DashSoftHyphen` |

## EPUB and structure

| English text | Meaning | Entry |
| --- | --- | --- |
| Contents | The list of chapters with links to them; the table of contents. | `ControlsText.Contents` |
| Index | The alphabetical list of terms with their pages, at the end of a book. | `RichContentText.IndexPane` |
| Manifest | The list of every file in an EPUB. A term of the EPUB standard. | `EpubStructureText.RibbonManifest` |
| Reading order (spine) | The order in which the documents of an EPUB are read. The standard calls it the spine. | `EpubStructureText.StructureOverviewSpine` |
| Page list | The list that ties the pages of the printed edition to places in the EPUB. | `EpubStructureText.RibbonPageList` |
| Page marker | The place in the text where a page of the printed edition begins. | `EditWorkspaceText.PageMarker` |
| Page break | A place where a new page starts in print or in a reader. | `FormattingText.RibbonPageBreak` |
| Metadata | Data about the book: title, author, language, identifier. | `EpubStructureText.Metadata` |
| Resources | The files of the book: documents, styles, images and fonts. | `NavigationText.RibbonResources` |
| Anchor | A named place in a document that a link can lead to. | `RichContentText.RibbonAnchor` |
| Footnote | A note at the foot of the page. | `RibbonText.Footnote` |
| Endnote | A note at the end of a chapter or of the book. | `RichContentText.RibbonEndnote` |
| Caption | The line of text that names a table or an image. | `RichContentText.TableCaption` |
| Heading | The title of a chapter or a section inside the text. | `FormattingText.Heading` |
| Styles | Named sets of formatting, applied to paragraphs or characters. | `FormattingText.Styles` |
| Theme | The colours of the program, not those of the book. | `ShellText.Theme` |

## Proofing and validation

| English text | Meaning | Entry |
| --- | --- | --- |
| Proofing | Checking the language of the text: spelling, grammar and typography. | `RibbonText.Proofing` |
| Spelling | Whether words are written correctly. | `ProofingText.RibbonSpelling` |
| Grammar | Whether sentences are built correctly. | `ProofingText.RibbonGrammar` |
| Dictionary | A reference work with the meaning of words. | `DictionaryUiText.DictionaryPopupTitle` |
| Suggestion | A proposed improvement, weaker than a warning. | `FindingsText.SuggestionLabel` |
| Validation | Checking the files of the book against the rules of EPUB, HTML and CSS. | `ControlsText.Validation` |
| Findings | Single results of a check, whether errors, warnings or suggestions. | `RibbonText.RibbonFindings` |
| Problems | The panel that lists findings. | `RibbonText.RibbonProblems` |

## Citation

| English text | Meaning | Entry |
| --- | --- | --- |
| Citations | Short references in the text to a source, such as (Kant, 1790, p. 12). | `RibbonText.RibbonCitations` |
| Bibliography | The list of the cited sources. | `ReferenceUiText.BibliographyLabel` |
| References | The records of sources that citations name. | `RibbonText.RibbonReferences` |
| Locator | The exact place in a source: a page, a chapter, a paragraph. | `ReferenceUiText.CitationLocatorType` |
| Citation style | The rules for writing citations, such as APA or Chicago. | `RibbonText.RibbonCitationStyle` |
| edition | Which printing of a work is meant, first or revised. | `ZoteroUiText.ZoteroFieldEdition` |

## Printing

| English text | Meaning | Entry |
| --- | --- | --- |
| Print profile | A saved set of print settings. | `PrintSetupText.PrintCommandProfile` |
| Preflight | The check of a print file before it goes to the printer. | `UiText.PrintGroupPreflight` |
| Imposition | The arrangement of pages on large sheets, so that they stand in order after folding. | `PrintSetupText.PrintCommandImposition` |
| Signature 16 | A folded sheet of sixteen pages, one of the bundles a book is bound from. Not a handwritten name. | `PrintSetupText.PrintChoiceSignature16` |
| Bleed | The strip that is printed beyond the edge of the page and cut off. | `PrintSetupText.PrintSettingBleed` |
| Crop marks | Lines that show where the paper is cut. | `PrintSetupText.PrintCommandCropMarks` |
| Gutter | The extra space at the inner edge, which the binding takes. | `PrintSetupText.PrintCommandGutter` |
| Creep per sheet | The shift of the inner pages of a folded bundle, caused by the thickness of the paper. | `PrintSetupText.PrintSettingCreep` |
| Running header | The line above the text that repeats a title or a chapter on each page. | `PrintSetupText.PrintCommandHeader` |
| Duplex | Printing on both sides of the paper. | `PrintSetupText.PrintCommandDuplex` |
| Booklet | Two pages on each side of a sheet, folded once in the middle. | `PrintSetupText.PrintChoiceBooklet` |
| Hyphenation | Dividing words at the end of a line. | `PrintSetupText.PrintCommandHyphenation` |
| Minimum widow lines | The last lines of a paragraph alone at the top of a page. Many languages have an image of their own for it. | `PrintSetupText.PrintSettingWidows` |
| Minimum orphan lines | The first lines of a paragraph alone at the bottom of a page. | `PrintSetupText.PrintSettingOrphans` |
| PDF outline / bookmarks | The clickable contents that a PDF reader shows beside the pages. | `PrintSetupText.PrintSettingPdfOutline` |
| Transliteration | Writing the same words in another script. Not a translation. | `PrintSetupText.PrintCommandTransliterate` |

## Accessibility

| English text | Meaning | Entry |
| --- | --- | --- |
| Accessibility | That people with a disability can read the book, also with a screen reader. | `UiText.WorkspaceAccessibilityTitle` |
| Image without alternative text | Alternative text: the words a screen reader says in place of an image. | `FindingsText.AccessibilityImageWithoutAlternative` |
| Text with too little contrast | Contrast: the difference in brightness between text and its background. | `FindingsText.AccessibilityLowContrast` |
| Language | The language of a passage, from which a screen reader takes its voice and hyphenation its rules. | `ControlsText.Language` |
