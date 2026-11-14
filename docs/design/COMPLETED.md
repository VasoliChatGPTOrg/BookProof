# Završene funkcionalnosti

Stavke su uklonjene iz [aktivne TODO liste](FEATURES.md) tek posle provere.

- [x] MODE-01 Odvojiti modele stanja: rad Edit/Compare, EPUB editor Code/Split/Design, layout Pages/Continuous, scope Current HTML/Entire EPUB.
  - Provera: Workspace axes and source locations stay independent; core test suite passes.

- [x] THEME-01 Uvesti Light, Dark i System izbor; System prati promenu OS teme bez restarta i uz lokalno pamćenje preference.
  - Provera: Appearance persists and native System restores OS tracking: headless GUI test passes; clean solution build.

- [x] MODE-02 Omogućiti Edit sa jednom knjigom, bez obaveznog originala i bez praznog compare panela.
  - Provera: Edit-only workspace opens a single revision without a baseline: GUI check; atomic draft/Undo/Redo and markup preservation core checks (33 core, 13 GUI passing).

- [x] MODE-03 Omogućiti Compare originala i revizije; prelazak iz Edit čuva sadržaj, dirty stanje, undo i lokaciju.
  - Provera: Edit and Compare switches retain the same pending revision draft: real two-book GUI test passes; original applied source remains unchanged.

- [x] MODE-04 Kontrole menjaju aktivni EPUB pane; original ostaje read-only; PDF nema Code/Design niti HTML scope.
  - Provera: Contextual editor switch changes one source and original stays read only: GUI check. PDF is excluded from BookSide/editor state and has no HTML editor controls.

- [x] FLOW-01 Prikazati jedan HTML/XHTML fajl kao stranice sa prelomima ili kao neprekidni dokument.
  - Provera: Pages and Continuous are view-only layouts of the same document: GUI regression passes; custom paper panel preserves source and handles oversized nonbreaking blocks without clipping.

- [x] FLOW-02 Prikazati ceo EPUB u spine redosledu kao kontinuirani tok preko fajlova bez ručnog otvaranja sledećeg HTML-a.
  - Provera: Entire EPUB renders two spine documents and retains separate source buffers: headless GUI test passes in Continuous and Pages; 17 GUI checks passing.

- [x] CODE-01 Zameniti obični source TextBox editorom sa XHTML/CSS syntax highlighting-om i brojevima redova.
  - Provera: Native code editor highlights XHTML, numbers lines and updates the shared draft: 18 GUI checks pass; AvaloniaEdit 12.0.0 is pinned and licensed.

- [x] DIFF-04 Renderovani diff naglašava promenjene reči i pasuse bez bojenja celih dokumenata ili zaglavlja u crveno/zeleno.
  - Provera: Visual differences decorate precise text without serializing review markup: GUI assertions for eror/error strikethrough/underline; 19 GUI checks pass, no draft or source changes.

- [x] REVIEW-04 Correction prikazuje original read-only i uređivu reviziju; oba odgovaraju istoj selektovanoj promeni.
  - Provera: Correction fields always refer to the same selected change: GUI loops through actual diff results and checks original/read-only and revision/editable correspondence; 20 GUI checks pass.

- [x] REVIEW-06 Mark reviewed menja samo review stanje, ne sadržaj; dozvoliti povratak na Pending.
  - Provera: Reviewed toggles back to pending without editing either book: GUI checks identical original/revision source, shared draft state, and review progress; 21 GUI checks pass.

- [x] REVIEW-07 Apply & next atomarno proverava i primenjuje korekciju pa bira sledeću relevantnu pending izmenu; neuspeh ostaje na istoj promeni.
  - Provera: Apply and next is atomic and a blocked draft keeps the current change: GUI check; invalid XML correction leaves revision and history unchanged: core check. 34 core and 22 GUI checks pass.

- [x] FLOW-03 Obezbediti i paginirani prikaz celog EPUB-a, uz prelazak između spine dokumenata.
  - Provera: Two-chapter GUI test measures a real DocumentFlowPanel in Pages mode, verifies ordered file boundaries and unchanged buffers; 22 GUI checks pass.

- [x] FLOW-04 U Entire EPUB prikazu diskretno označiti putanju i granicu fajla; te oznake su UI, nisu sadržaj knjige.
  - Provera: Two-chapter GUI test asserts ordered book.xhtml/second.xhtml boundary labels and checks separate source stays unchanged and parseable.

- [x] FLOW-05 Code Entire EPUB prikazuje odvojene source dokumente sa zaglavljima i lokalnim redovima; ne spaja više XML korenova u jedan sačuvani fajl.
  - Provera: Two-chapter GUI test checks two distinct native TextDocuments, parses each XHTML root, and verifies no neighboring document or UI boundary label enters source.

- [x] FLOW-09 Prelom stranice u view-u ne menja izvorni tekst, spine, pagebreak markere ili CSS.
  - Provera: Pages/Continuous and whole-book scope tests assert original document source and unchanged draft state across layout switches.

- [x] REVIEW-03 Brojači i reviewed progress računaju se iz stvarnog skupa i jasno razlikuju filtrirani i ukupan broj.
  - Provera: Reviewed/Pending GUI test asserts actual filtered/total change counts, a single reviewed item, and exact review progress without modifying either book.

- [x] CODE-15 Validan nacrt osvežava preview bez vraćanja kursora/scroll-a; koalescirati promene i obeležiti jednu logičku undo radnju.
  - Provera: Focused Split GUI test updates a valid source draft, observes new rendered text, retains the same code control and caret offset, and keeps applied EPUB unchanged. Core suite: 34 passing checks.

- [x] UI-01 Zameniti teško tamno zaglavlje mirnim title bar-om sa naslovom knjige, statusom čuvanja i komandama prozora za svaku platformu.
  - Provera: Normal startup selects StudioWindow (not preview); --demo populates that same UI with both books and PDF. Dirty close Cancel/Discard checks pass. Clean build and 25 GUI checks pass.

- [x] MODE-07 Code koristi prirodni kontinualni source prikaz; Pages i lenjir su nedostupni/neskriveno objašnjeni kada ne važe za aktivni renderer.
  - Provera: Code-context GUI check disables Pages and Ruler with an explanation, keeps source layout unchanged on direct invocation, and restores controls for Design without creating a draft.

- [x] PDF-01 Ponuditi 2-way i 3-way raspored; 3-way istovremeno prikazuje PDF / originalni EPUB / revidirani EPUB.
  - Provera: Real three-way GUI check renders a PDF bitmap and original/revised book panes, verifies all three headers, independent PDF controls, unchanged PDF bytes and contextual editor guards. Full suite: 27 GUI checks; focused PDF check repeated after visual corrections.

