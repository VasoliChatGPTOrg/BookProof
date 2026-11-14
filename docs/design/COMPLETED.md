# Završene funkcionalnosti

Stavke su uklonjene iz [aktivne TODO liste](FEATURES.md) tek posle provere.

- [x] MODE-01 Odvojiti modele stanja: rad Edit/Compare, EPUB editor Code/Split/Design, layout Pages/Continuous, scope Current HTML/Entire EPUB.
  - Provera: Workspace axes and source locations stay independent; core test suite passes.

- [x] THEME-01 Uvesti Light, Dark i System izbor; System prati promenu OS teme bez restarta i uz lokalno pamćenje preference.
  - Provera: Appearance persists and native System restores OS tracking: headless GUI test passes; clean solution build.

- [x] MODE-02 Omogućiti Edit sa jednom knjigom, bez obaveznog originala i bez praznog compare panela.
  - Provera: Edit-only workspace opens a single revision without a baseline: GUI check; atomic draft/Undo/Redo and markup preservation core checks (33 core, 13 GUI passing).

