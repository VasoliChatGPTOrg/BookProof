# Interface localization

The shared text catalogs are `UiText` (src/BookProof.App/Localization) and `ErrorText` (src/BookProof.Core/Localization).
The Lexicon package owns both the lookup interface (`DictionaryUiText`) and dictionary diagnostics (`StarDictText`)
([#653](https://github.com/VasoliChatGPTOrg/BookProof/issues/653)). Both catalogs are omitted from editions built with
`-p:BookProofIncludeLexicon=false`. Each catalog has a neutral English resource and satellites for both Serbian scripts; every other language is a file in `languages/`
(see *Where the text of a language is*).
References owns `ReferenceUiText`, including offline import and citation dialogs. Zotero owns
`ZoteroUiText` and its connection messages ([#659](https://github.com/VasoliChatGPTOrg/BookProof/issues/659)).
The respective packages generate their accessors and ship both Serbian satellite assemblies.
An offline edition includes the first catalog and omits the provider catalog. An edition without
reference tools omits both.

Formatting owns `FormattingText` (src/BookProof.Formatting/Localization): the text of its commands, their
refusals and ribbon captions, and of the style, typography and paragraph dialogs and workflows
([#649](https://github.com/VasoliChatGPTOrg/BookProof/issues/649),
[#677](https://github.com/VasoliChatGPTOrg/BookProof/issues/677)). It holds the 407 entries that only the
formatting domain reads, including the refusals and the built-in design names that the book design domain and the
style library operations brought from `ErrorText` when they left Core. The style library workflows and the style, paragraph-property and design choice dialogs read them inside the
package; the style editor, the palette and design definition dialogs and the remaining window workflows are still
compiled in the application and move in later steps of #677. Text that another feature also reads stays in `UiText`.

The print engine owns `PrintText` (src/BookProof.Print/Localization): the 49 messages that only the engine and its
output preparation raise, such as the index, contents, note, font-embedding and output-encoding findings
([#658](https://github.com/VasoliChatGPTOrg/BookProof/issues/658)). They came from `ErrorText` with the code that
raises them. Messages that the print settings model in Core also reads stay in `ErrorText`.

Source editing owns `SourceEditingText` (src/BookProof.SourceEditing/Localization): the 25 captions of source
completion (the kinds and help texts of elements, attributes, values, CSS properties, selectors and resources) and the
label of a CSS fold ([#644](https://github.com/VasoliChatGPTOrg/BookProof/issues/644)). They came from `ErrorText`
with the completion and layout code.

The reference tools own `ReferenceUiText` (src/BookProof.References) and the provider owns `ZoteroUiText`
(src/BookProof.Zotero). Their dialogs live in the packages too
([#659](https://github.com/VasoliChatGPTOrg/BookProof/issues/659)). A dialog that is titled as its command receives the
title from the host: the titles of the reference and Zotero commands stay in `UiText`, because the host names those
commands in the editions without the packages as well. `ControlsText` holds the captions several features share, such
as `TwoPartDetail` and `RibbonImport`.

Automation owns `AutomationText` (src/BookProof.Automation/Localization, 114 entries): the text of the transform
rule editors, the dry-run review and the element move dialog. Proofing owns `ProofingText`
(src/BookProof.Proofing/Localization, 74 entries): the text of its run, results, dictionary, language, rule and
finding dialogs, and the captions those dialogs share with its commands and with two categories of the host's
command catalog (*Dictionaries*, *Typography*). Both came from `UiText` with the dialogs
([#649](https://github.com/VasoliChatGPTOrg/BookProof/issues/649)), and both modules give the host their catalog
through `ILocalizedModule`. Thirteen captions that dialogs of several modules show moved to `ControlsText`
(*Apply*, *Insert*, *Language*, *Export*, *Current HTML* and the rows of a proposed change among them).
`ControlsText.Format` fills a template in the current culture for every module; a module catalog has no formatter of
its own.

The preparation domain owns `PreparationText` (src/BookProof.Preparation/Localization): the 106 messages that only its
rules, rule files, heuristics, structure detection and automation plans raise. They moved from `ErrorText` with the
domain (#649); the package is headless, so the catalog is public and has no module class of its own.

The print model owns `PrintModelText` (src/BookProof.PrintModel/Localization): the 83 messages of print profiles,
settings, paper, print styles, the page map and PDF inspection. They moved from `ErrorText` with the model (#649); the
package is headless, so the catalog is public. The labels of a printed title page are read in the book's language
through `PrintModelText.Lookup`.

EpubStructure owns `EpubStructureText` (103 entries: file names, manifest, metadata, contents, page list, cover,
structure overview and publication readiness), RichContent owns `RichContentText` (72 entries: images, tables,
captions, footnotes, page markers, anchors, cross references, index entries and generated lists, with the twelve
table action titles) and Reading owns `ReadingText` (17 entries: annotation notes, bookmarks and source pages).
`SourceEditingText` grew by 66 entries (attributes, source cleanup and formatting, content languages). All came from
`UiText` with the dialogs (#649). Eight more shared captions moved to `ControlsText` from `UiText` (*Validation*,
*Export EPUB*, the three alignments, *Rename* among them) and two from `FormattingText` (*Alignment*, the affected
files of an optimization). A dialog of these modules fills a template with `ControlsText.Format`; its arguments are
text and numbers, so it does not need the domain presentation of `UiText.Format`.

DocumentSurfaces owns `DocumentSurfacesText` (35 entries: the source headers, help and pane resizing of the Code
and Design views, the ruler, image and font previews, the three captions of an invalid document and the three font
choices that came from `FormattingText` with the font catalog) and PdfEvidence owns `PdfEvidenceText` (3 errors of
the scan display). `SourceEditingText` grew by 28 entries with the source editor (folding, the captions of the
source menu, the overview and the analysis messages). Nine shared captions moved to `ControlsText` (*Original*,
*Revision*, *Draft*, *Read only*, *Editable*, the two accessibility severities, the italic slant and *Paste with
options*); the host's `UiText.Caption( BookSide )` reads them there.

Review owns `ReviewText` (122 entries: the Changes and correction panels, the change overview, the captions of a
change, its type and its scope, the comparison dialogs), Findings owns `FindingsText` (86 entries: the Problems
panel, the findings table, the validation status, the accessibility rules and validation families, the two findings
dialogs) and Navigation owns `NavigationText` (44 entries: Find, its result summaries and Search everywhere). All
came from `UiText` with the panels (#649). `PdfEvidenceText` grew by 12 entries (the alignment and inspector
panels), `ProofingText` by 18 (the dictionaries and issues panels) and `ReadingText` by two (bookmarks). Seven
captions that several modules show moved to `ControlsText` (*Footnotes*, *Text*, *Changes*, the three and four part
detail patterns among them). The host's `UiText.Format` still presents a change kind and a validation family; it
reads the captions from their owners (`ChangeTypeText.Caption`, `FindingCaptions.Caption`).

## A module owns its text (#649)

A module that has interface text keeps it in its own catalog, generates its accessors with
`BookProof.Module.Generators` and ships both Serbian satellites in its package. Inside the module, code reads
`FormattingText.Key`. A command table names a title as `nameof( FormattingText.Key )`, so the compiler rejects a
missing entry.

The host still receives keys by name: a command table gives a title key, and a ribbon in another module places a
command under a caption key. A module that implements `ILocalizedModule` gives the host its `ResourceManager`,
and `UiText.Lookup` reads the application's catalog first and then the catalogs of the installed modules. An
entry therefore has one owner: `CatalogTests.InterfaceKeysHaveExactlyOneOwner` (tests/BookProof.Build.Tests) fails when a key is in the
application's catalog and a module's, or in two modules'. Text that several features use (for example *Duplicate*) stays in `UiText`,
and the module names it by its key. A reason that belongs to the shell, such as a file write in progress, is
passed to the module by the window instead of being looked up there.

The shared UI package owns `ControlsText` (src/BookProof.UI/Localization): the text its dialog builders and layout
metrics show, *Cancel* and the refusal of an invalid layout metric, and the dialog words that module dialogs and
the application's dialogs both show (*Close*, *Preview*, *Save*, *Inherited*, *Go to*, *Locations*; eight entries,
[#677](https://github.com/VasoliChatGPTOrg/BookProof/issues/677)). It is not a module contribution, so
`UiText.Lookup` reads it directly, after the application's catalog and before the module catalogs: the validation
ribbon names `Cancel` by key.

`dotnet run --project tools/BookProof.CodeMetrics -c Release -- move-catalog [--source <catalog>] <catalog> <namespace> KEY...` moves entries from `UiText` and its Serbian Latin
satellite into a module catalog and rewrites the typed accessors. Run the catalog tool afterwards to regenerate
the Cyrillic satellites.

The Lexicon, References, Zotero, Formatting and shared UI test hosts each check their own interface catalog
([#667](https://github.com/VasoliChatGPTOrg/BookProof/issues/667)). They request the Latin and Cyrillic
resource sets without fallback and verify every English key, nonblank translation, composite format
and placeholder index. The shared check lives in `tests/BookProof.Catalog.TestFixtures`. Its inputs
affect those five packages only. Desktop tests still exercise live language changes and the
interface and error catalogs used by the shell.

[#60](https://github.com/VasoliChatGPTOrg/BookProof/issues/60)
centralized the strings, [#212](https://github.com/VasoliChatGPTOrg/BookProof/issues/212) made a language change apply to
the open workspace at once, and [#521](https://github.com/VasoliChatGPTOrg/BookProof/issues/521) extends the interface to
further locales. The interface language never changes a book's language, metadata or bytes.

## Interface languages (#521)

`InterfaceLocales` (src/BookProof.Preferences) registers the 73 languages of #521 in the order of that issue. A row states
the tag, the name the language gives itself, its English name, its script and the culture of its number and date formats. It
reads nothing from the operating system. A language is data: its row, and its file in `languages/`.

- **Catalog culture.** The file of a language is named after the tag, `languages/de.txt`, except where .NET would lose a part of it. A
  .NET culture drops a private-use subtag, so `la-x-classic` and `la-x-vulgar` would both load `la`. The registry gives
  these catalogs a variant that .NET keeps: `la-CLASSIC`, `la-ECCLES`, `la-NEOLATIN`, `la-VULGAR` and `bo-CLASSIC`.
- **Offered languages.** The selector lists the languages whose text this edition ships
  (`InterfaceLanguageSetting.Available`). A language ships in every catalog or in none, which the build checks, so the
  shell's own catalog speaks for the others. Saving a language without text is refused.
- **The choice** is saved as its tag. A file from before #521 holds a number from 0 to 3 and still means the same choice.
- **Meaning of a tag.** `la` is Classical Latin. Serbian without a script (`sr`, `sr-RS`) is Cyrillic and `sr-ME` is Latin, as
  the Unicode CLDR states, on every system; until #521 the answer came from the name the system's culture data used. `zh` is
  `zh-Hans`, `no` is `nb`, `fil` is `tl`. Traditional Chinese (`zh-TW`, `zh-HK`) is no registered language and falls back to
  English.
- **System** follows the operating system's interface language and shows English when no catalog serves it.
- **Italian** is an alias of Vulgar Latin at the owner's request, not a translation. The selector says so next to its name,
  lists it only together with Vulgar Latin and saves `la-x-vulgar`. An Italian operating system has chosen nothing, so System
  does not turn it into Vulgar Latin.
- **Formats.** A chosen language brings its number and date formats with it. The system's own culture stays in force when it
  has the same language and script, so a reader in Austria keeps Austrian formats in German. Until #521 the system's formats
  applied in every language, which put Serbian month names into an English sentence. System leaves the formats alone.
- **Alphabetical order.** A list of captions stands in the order of the interface language (`InterfaceOrder.Captions`): command
  search, the command list of the workspace designer and the styles of a design. Paths, CSS classes, identifiers, fonts,
  printers and the words of a proofing dictionary are data and keep the order they had.
- **Reasons of failures.** `FailureReason` (src/BookProof.BookModel) words what .NET reports about files, archives, XML and
  patterns. .NET states these reasons in English on every system. The English entry repeats that wording and so recognizes it;
  a translator therefore must not correct the English text of these entries. A reason no entry recognizes is shown as the
  system states it, after words that say so. A dialog or a status line shows `FailureReason.Of( error )`, never `error.Message`
  of a foreign exception.
- **Live change.** The language becomes the default culture of the process. A culture set on the current thread ends with the
  command that set it, and the next click would read the previous language again.

The commands `interface-language-english`, `-serbian`, `-serbian-cyrillic` and `-system` stay for command search. Every other
language is chosen in the selector (`interface-language`, in the settings menu), so a new one needs no command.

### Formats of languages without culture data

| Languages | Formats |
| --- | --- |
| Egyptian Arabic, Western Punjabi, Nigerian Pidgin | `ar-EG`, `ur-PK`, `en-NG` |
| Wu, Cantonese, Classical Chinese | `zh-CN`, `zh-HK`, `zh-TW` |
| Ancient Greek, Biblical Hebrew, Sanskrit and Prakrit | `el-GR`, `he-IL`, `hi-IN` |
| Latin, Pali, Tibetan, Syriac, Aramaic, Old Church Slavonic, Coptic, Akkadian, Sumerian, Avestan, Ido, Interlingua, Lojban, Toki Pona, Klingon | `en-GB` |

### Script and orthography of the historical languages

These are the choices the registry makes for the first translation. No expert has reviewed them.

| Language | Primary script |
| --- | --- |
| Pali | scholarly Latin transliteration |
| Akkadian, Sumerian, Avestan | scholarly Latin transliteration, because no interface font draws cuneiform or Avestan everywhere |
| Sanskrit | Devanagari |
| Prakrit | Maharashtri Prakrit (`pmh`) in Devanagari, the literary variety of the lyric and of the grammarians |
| Biblical Hebrew, Imperial Aramaic | Hebrew square script |
| Classical Syriac, Coptic, Classical Tibetan | their own scripts |
| Old Church Slavonic | Cyrillic |
| Classical Chinese, Cantonese | Traditional characters |
| Wu | Simplified characters |

Avestan and Sumerian have no attested name for themselves in this form; their rows use `Avesta` and `Emegir`.

## Right-to-left interface (#521)

`InterfacePresentation` sets the direction as the resource `Studio.Interface.Direction`. The shared theme gives it to every
window and pop-up, so panels, ribbon, menus and dialogs mirror. These keep a direction of their own:

- the book, its ruler and guides, previews, scans, printed sheets and the paper and margin sketches;
- source code, the source overview, and fields that hold code, a selector or a regular expression;
- icons, except the ones that point along the reading direction (`StudioControls.ReadingDirectionIcons`);
- shortcuts in menus and in command search.

In a right-to-left sentence a file name, a path or a number would take the punctuation beside it to its other end. Every
argument in a right-to-left catalog therefore stands between directional isolates (U+2068 and U+2069). `import` adds them and
`problems` reports a missing one.

## Fonts of the interface (#521)

The application carries a font for every script of its languages, so no language depends on the fonts of a device, a browser
included. `InterfaceFonts` composes the interface font of a language: the bundled Inter first, so that Latin, Cyrillic and Greek
look alike everywhere, then the font of the script, then a supplement for what Inter lacks.

| Script | Font | Where |
| --- | --- | --- |
| Latin, Cyrillic, Greek | Inter | Avalonia.Fonts.Inter |
| Old Church Slavonic letters, Vietnamese letters, capital sharp s | Noto Sans, reduced to those letters | `BookProof.UI/Assets/Fonts/Interface` |
| Lines and arrows in the texts | DejaVu Sans Mono | `BookProof.UI/Assets/Fonts` |
| Arabic, Bengali, Devanagari, Gujarati, Kannada, Tamil, Telugu, Thai | Noto Sans … UI | `BookProof.UI/Assets/Fonts/Interface` |
| Armenian, Coptic, Ethiopic, Georgian, Hebrew, Syriac | Noto Sans … | `BookProof.UI/Assets/Fonts/Interface` |
| Tibetan | Noto Serif Tibetan | `BookProof.UI/Assets/Fonts/Interface` |
| Chinese (simplified, traditional), Japanese, Korean | the interface font of the system, else Noto Sans CJK | `BookProof.App/Assets/Fonts` |

The Chinese, Japanese and Korean fonts are large even when reduced to the everyday characters of each national character set and
the characters of the translations. Such a language uses the interface font that Windows, macOS, iOS, Android or Linux installs,
and the host reads its own file only where the system has none, when the language is shown. The selector writes the name of each
of these languages with a font of a few letters (`Assets/Fonts/LanguageNames`), which is there before the large one is.

`node scripts/interface-fonts.cjs <unpacked Noto packages> [language texts]` makes the files with `hb-subset` of HarfBuzz from
the Noto releases; each file keeps the version, copyright and licence of its source in its name table, and
`Assets/Fonts/LICENSE.txt` holds the SIL Open Font License. Run it again when a translation uses a Chinese, Japanese or Korean
character that the fonts lack: the GUI check "A font of the interface draws every character of every interface language" names it.

## Where the text of a language is (#521)

English and both Serbian scripts are resources of the module that owns the catalog. Every other language is one text file,
`languages/<catalog culture>.txt`, with the line `Catalog.Key<tab>text` for each entry. A satellite in each module would have meant
about 3,600 further resource assemblies, and a new package of nearly every module for each corrected language.

- **Build.** The two hosts (`BookProof.App`, `BookProof.SingleView`) import `build/Languages.targets`, which puts the files into one ZIP
  resource. It leaves out the lines of catalogs whose module the edition does not reference. No module package depends on the
  files, so a new or corrected language rebuilds the hosts alone. A language adds about 130 kB to an application.
- **Reading.** `InterfaceLanguageFiles` (src/BookProof.Preferences) reads a language when its first text is needed and offers the texts
  as application data. The `ResourceManager` of a catalog, `PackedTexts`, which `BookProof.Module.Generators` emits into each
  catalog class, asks there first and then its own resources. The entry falls back to the parent culture and at last to English.
  A catalog declares `ResourceManager Resources { get; } = new PackedTexts( … )`; one made with `new( … )` would stay English.
- **Culture.** Text does not depend on whether the system knows the culture. Where a system rejects the name, as Windows rejects
  `la-CLASSIC`, the interface runs in `la` and `InterfaceLanguageFiles.Show` states which file that means.

## Adding an interface language (#521)

The [translation guide](translation-guide.md) has the rules for the text itself, and the [glossary](interface-glossary.md) its terms.

    dotnet run --project tools/BookProof.Catalogs -c Release -- status                what every language has and lacks
    dotnet run --project tools/BookProof.Catalogs -c Release -- export <tag> <file>   the missing entries as a numbered list
    dotnet run --project tools/BookProof.Catalogs -c Release -- import <tag> <file>   write a translated list into languages/
    dotnet run --project tools/BookProof.Catalogs -c Release -- import <tag> <file> <list>   the same for the answer to an earlier list
    dotnet run --project tools/BookProof.Catalogs -c Release -- changes <list>        the entries that are new, gone or changed since a list
    dotnet run --project tools/BookProof.Catalogs -c Release -- missing <tag>         the keys a language still lacks
    dotnet run --project tools/BookProof.Catalogs -c Release -- problems <tag>        what is wrong with its text

On success, `import` prints just the number of entries written as an invariant decimal integer. A header-only answer prints `0`.

The list holds a number, the key and the English text in each line. The answer keeps the first line, which identifies the
list, and then needs only the number, a tab and the translation. An answer with a problem is refused as a whole. A list can be
translated in parts: the next export holds what is still missing. An answer to an earlier list, by number or by `Catalog.Key`, is
imported together with that list; a translation whose English text has changed since is left out and asked for again.

CatalogTests and InterfaceCatalogTests hold every culture to the same rules, without a list of their own:

- **All or nothing.** A culture is shipped by every catalog or by none, because a window would otherwise mix two languages.
- **Nothing untranslated.** Everything that has text is translated in every language (owner, 2026-12-25): a new or changed
  English entry comes with its translation into each language of `languages/` in the same change, and the tests fail otherwise.
  `status` and `missing` list what a language lacks. After removing an English entry or changing its arguments run the catalog
  program with `prune`, which drops the lines that no longer fit.
- **One key schema.** Apart from that, each language has exactly the neutral keys, and has text wherever English has text.
- **Same arguments.** Every entry parses as a .NET composite format and takes the same arguments as English
  ([#626](https://github.com/VasoliChatGPTOrg/BookProof/issues/626)). Literal braces, such as the page map's `{{page}}`, are
  doubled.
- **Translated, not copied.** At most 12% of a translated culture's entries may equal English, and at most 40% of one catalog's.
  Nigerian Pidgin, a creole that keeps the English technical terms, may have 25%. A generated culture (Serbian
  Cyrillic) is checked through its source.
- **Registered.** Every culture on disk is the catalog culture of a registered language. Neither Serbian culture may be removed.

The macOS launcher shows its messages in every language whose name a POSIX locale can state. A locale
such as `sr_RS` names no script and keeps the Latin messages; `sr_RS@cyrillic` selects the Cyrillic ones.

`dotnet run --project tests/BookProof.App.Tests -c Release -- --language <tag> --capture-gui <folder>` renders the pictures in a
language. The GUI suites contain a pseudo-language for this: complete satellites of Hebrew and Vulgar Latin with longer texts,
made inside the test process (`PseudoLanguage`). They check the mirrored layout, long texts and the alias before a translation
exists, and never ship.

On 26 December 2026 the main window, its menus and galleries and three dialogs were rendered in all 70 languages and in both
Serbian scripts, 16 pictures each. No layout report named a clipped, unnamed, overlapping or empty control after these corrections: a
long label of the Inspector wraps beside its value (`InspectorRow`), a long caption of its buttons takes a second line, and no two
groups of a ribbon tab share a name, which a GUI check now holds for every language. An agent looked at the main window in every
language for missing characters, direction, joined letters and cut words. That is no review of the language: no native speaker or scholar has read any of the translations.

## Serbian Cyrillic is generated from Serbian Latin (#521)

Serbian has one spelling in two scripts with a one-to-one letter mapping, so the Cyrillic catalogs are a deterministic
transliteration of the Latin ones rather than a second translation.

The generated Cyrillic catalogs are checked in next to their Latin sources.
The `tools/BookProof.Catalogs` program uses the Serbian script rules in `BookProof.Typography` to generate and write them.

    dotnet run --project tools/BookProof.Catalogs -c Release             # rewrite the catalogs that differ
    dotnet run --project tools/BookProof.Catalogs -c Release -- --check  # exit 1 when one differs

The `BookProof.Tests` integration suite regenerates all catalogs in memory and compares them
with the checked-in files. It catches missing updates after a Latin entry changes. A runtime
transliterating `ResourceManager` was rejected: it would hide the Cyrillic text from review, from the catalog parity checks
and from the satellite-assembly packaging, and it would run on every lookup in every head, the trimmed browser included.
Checked-in files are reviewable, need no run-time code and load like any other satellite catalog.

A Serbian translator edits only the Latin catalog. A deliberate Cyrillic-only wording cannot exist; when one is needed, add a
documented exception to the generator instead of editing the generated file.

### Rules

1. **Format items stay exactly as written**: `{0}`, `{1:N0}`, `{2,-4:0.0}`, `{0:yyyy-MM-dd HH:mm}`, escaped `{{`, `}}` and
   template variables such as `{{page}}`.
2. **Technical tokens stay in Latin letters**: a run without spaces that holds `://`, `@`, or a dot, colon, equals, plus,
   underscore, number sign or backslash between letters or digits, or that starts with `.`, `#`, `@`, `!` or `$` — addresses,
   file names (`chapter.xhtml`, `.zip`), qualified names (`epub:type`, `xml:lang`), CSS at-rules (`@page`) and expressions.
3. **Words** (letters, marks, digits) are decided one by one; a hyphenated compound is decided part by part, so
   `PDF-a` → `PDF-а`, `ID-jevi` → `ID-јеви`, `BookProof-u` → `BookProof-у`:
   - a word with a digit or underscore stays (`h2`, `A51`, `WOFF2`);
   - a listed kept word stays, matched with its case: acronyms, paper sizes as their standards write them (`ARCH`, `CAN`, `DL`,
     `RA`, `SRA`), units (`mm`, `pt`, `px`, `ppi`, `dpi`, `MB`, `cicero`), keys (`Enter`, `Shift`), the English setting names of
     Zotero and the project file fields that the Latin text quotes, markup, CSS and EPUB vocabulary (`href`, `span`, `inline`,
     `spine`, `media type`), and product names with their case forms (`Zotero`, `Zoteru`, `Unicode`);
   - a word in capitals converts only when it is a listed Serbian capital word (`NAZIV`, `VREDNOST`, `IZVOR` …); an unlisted
     one is refused until it is classified, because it may be an acronym (`RTF`) or a Serbian word;
   - a word that mixes capitals with small letters stays (`BookProof`, `macOS`, `XPath`, `GitHub`, `KWallet`);
   - every other word converts as a whole through `SerbianScript`; a word with a letter outside the Serbian alphabet
     (`body`, `Windows`, `ß`) stays.
4. **Digraphs** follow `SerbianScript`, the same rules as the book transliteration of #451: lj → љ, nj → њ, dž → џ, đ → ђ
   (and dj stays two letters, `dj` → `дј`); a capital digraph is one capital letter (`Lj`, `LJ` → `Љ`). The documented exception
   list keeps a prefix and root apart: nad|živ-, od|živ-, pod|živ-, pred|živ-, pod|žanr, pod|žup-, pred|žel-, in|jekc-, in|jekt-,
   kon|jug-, kon|junk-, kon|jekt-, van|jezič-, pan|jugoslov-, Tan|jug, while konj, panj, inje, odža-, nadžak and vanjsk- stay
   joined. A digraph right after od-, nad-, pod-, pred-, in-, kon-, van- or pan- that no exception decides is refused; extend
   the exception list in `SerbianScript` rather than the catalog. The current Serbian Latin corpus has no such undecided word.
5. **Reviewed passages** (`KeptPhrases`) decide what the word rules cannot: bracketed parts stay Latin, the rest converts.
   They cover `PDF/A`, the macOS prompt answer `[d/N]`, the Roman numeral of `Poglavlje I`, page-number prefixes `(A, B)`,
   the letter of a paper series (`serija A`), the Chinese standard `GB/T`, element names that are also Serbian words
   (`elemente a, aside, p i span`, `href, src, poster ili data`, `b/i`), the English syntax of the HTML and CSS rule
   examples (`rename to`, `set NAZIV=VREDNOST`, the page-map example), the quoted Zotero setting, the ASCII folding example
   (`đ kao dj i ß kao ss`) and the Serbian letters of the font preview sample. A passage that no longer occurs in any catalog
   is refused, so a stale exception does not linger.
6. **Kept entries**: `SerbianLanguageName` stays `Srpski (latinica)`, the Latin autonym. `SerbianCyrillicLanguageName` is
   written in Cyrillic in every catalog, the Serbian Latin one included.

### Review

About 270 converted entries were read (two random samples of 100 and the entries that keep Latin words). Doubtful, kept as
generated and open for a linguistic review:

- A translation is a translation (owner decision of 2026-12-09 on #521): the Latin catalog names a command, view or workspace
  by the Serbian caption it carries in the interface (`Sačuvaj`, `Izvezi`, `Primeni`, `Opozovi`, `Kod i Dizajn`,
  `Dizajn ili Podeljeno`), and ordinary interface words use the catalog's Serbian term (`nacrt`, `oznaka`, `kartica`,
  `datoteka`, `veza`, `ostava`, `regularni izraz`, `završne napomene`, `Demonstracija`), so no English command name needs a
  Latin-keep entry. Zotero's own English setting names (`Settings`, `Advanced` and the quoted checkbox) and the project file
  fields named by an error (`Options`, `Profile`, `Mapping`, `Reviewed`) stay in Latin.
- `Ref.` becomes `Реф.`; the technical HTML and CSS term `inline` (inline elements, styles and tags) and `Unicode` stay in
  Latin (the ribbon's `Unikod…` becomes `Уникод…`).
- `kôd` keeps its circumflex as a combining mark over Cyrillic о (`ко̂д`), which depends on the font for its look.
- Font family captions `Sans`, `Serif` and `Monospace`, the font preview letters `AaBbCc`, the uniform typography mark `A=A`
  and the page-number prefix examples stay in Latin.

No native-speaker or expert review of the Cyrillic text has taken place.
