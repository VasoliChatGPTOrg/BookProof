# Interface localization

The shared text catalogs are `UiText` (src/BookProof.App/Localization) and `ErrorText` (src/BookProof.Core/Localization).
The Lexicon package owns both the lookup interface (`DictionaryUiText`) and dictionary diagnostics (`StarDictText`)
([#653](https://github.com/VasoliChatGPTOrg/BookProof/issues/653)). Both catalogs are omitted from editions built with
`-p:BookProofIncludeLexicon=false`. Each catalog has a neutral English resource and satellites for the supported locales.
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
entry therefore has one owner: `tests/ci/test_localization.py` fails when a key is in the application's catalog
and a module's, or in two modules'. Text that several features use (for example *Duplicate*) stays in `UiText`,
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

## Locales

| Locale | Catalog | Command | Culture | Name shown in every interface language |
| --- | --- | --- | --- | --- |
| English | neutral `*.resx` | `interface-language-english` | `en` | English |
| Serbian (Latin) | `*.sr-Latn.resx`, translated | `interface-language-serbian` | `sr-Latn-RS` | Srpski (latinica) |
| Serbian (Cyrillic) | `*.sr-Cyrl.resx`, generated | `interface-language-serbian-cyrillic` | `sr-Cyrl-RS` | Српски (ћирилица) |

`InterfaceLanguage` persists the choice; its members keep their saved numbers, so new locales are appended. *System* follows
the operating system's interface language and shows Serbian in the script the system culture states (`sr-Cyrl-*`,
`sr-Latn-*`), otherwise in the script of the culture's own name (ICU names `sr` and `sr-RS` in Cyrillic, Windows' NLS in
Latin), and Latin when neither tells. Satellite catalogs are ordinary embedded resources, so the desktop, single-view and
fully trimmed browser builds ([#576](https://github.com/VasoliChatGPTOrg/BookProof/issues/576)) carry them without a
culture list of their own.

`InterfaceLanguage` and `InterfaceLanguageSetting` live in the Shell package (src/BookProof.Shell/Preferences), which owns
the interface-language preference. The selector's captions are in `ShellText`, and the commands that choose a language are
in the application's command catalog.

## Adding an interface locale (#521)

A satellite catalog is found by its file name (`Catalog.<culture>.resx`), so the source checks in
`tests/ci/test_localization.py` (`SatelliteCultureTests`, `CompositeFormatTests`) check every culture by the same rules as
Serbian, without a list of their own:

- **All or nothing.** `ResourceManager` reads a satellite whenever the interface culture matches it, including when *System*
  follows the operating system. A culture that only some catalogs ship would show a window in two languages, so a culture
  is shipped by all of the catalogs listed in the test (26 today: about 5,000 entries and 33,000 English words) or by none.
  That includes the application's `UiText` and Shell's `ShellText`.
- **One key schema.** Each satellite has exactly the neutral keys, and has text wherever English has text.
- **Same arguments.** Every entry of every culture parses as a .NET composite format and takes the same arguments as English
  ([#626](https://github.com/VasoliChatGPTOrg/BookProof/issues/626)). Literal braces, such as the page map's `{{page}}`, are
  doubled.
- **Translated, not copied.** At most 12% of a translated culture's entries may equal English. A generated culture (Serbian
  Cyrillic) is checked through its source, and a culture is either generated in every catalog or translated in every one.
- **Well-formed tags.** A culture name is a BCP 47 language tag with an optional script, region and private-use part, such as
  `zh-Hans`, `pnb-Arab` or `la-x-classic`. Neither Serbian culture may be removed.

A new locale also needs an `InterfaceLanguage` member, appended so that saved numbers keep their meaning, together with its
culture in `InterfaceLanguageSetting.Culture`, its caption in `ShellText` and its command. The runtime checks of the five
package hosts (`SerbianCatalogChecks`) still name the two Serbian cultures.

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
