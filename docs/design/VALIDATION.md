# Provera dizajnerskih resursa

Datum: 2026-11-14. Obuhvat je dokumentacija i asset-i; runtime interfejs nije
menjan. Ovaj zapis ne označava funkcionalnosti iz backlog-a kao implementirane.

Provereno pre komita:

- `python3 scripts/generate_icons.py --check`: 92 ikone, identični regenerisani
  SVG/XAML/sprite i oba pregleda; bez duplih ID-jeva ili resource ključeva.
- XML parsiranje svih 96 generisanih fajlova; pojedinačne putanje dodatno
  parsirane kao SVG geometrija i proverene u okviru 24 × 24 sa rezervom za stroke.
- Svetli i tamni contact sheet renderovani i vizuelno pregledani. Geometrija je
  zajednička; razlikuju se samo boje iz `themes.json`.
- Normal/muted/accent/success/danger/warning tokeni imaju kontrast najmanje
  4.5:1 na podlozi odgovarajućeg pregleda. To ne zamenjuje proveru stvarnih
  kontrola i drugih podloga posle integracije. Disabled token nije tekst statusa.
- Devet PNG slika provereno dekoderom i sačuvano bez izmena generisanog sadržaja.
- Lokalni linkovi u korenom README-u, katalogu, feature set-u i icon README-u
  imaju postojeće ciljeve.
- Backlog sadrži 188 nezavršenih TODO stavki sa jedinstvenim stabilnim ID-jevima.
- `git diff --check`: nema whitespace grešaka.

.NET SDK nije dostupan u ovoj sesiji, pa Avalonia build i runtime test nisu
pokrenuti. XAML je proveren kao XML; njegovo kompajliranje i povezivanje sa
dinamičkim brush-evima ostaje deo integracije ikonica (THEME-06–10). Aplikacijska
tema i funkcije prikazane mokapovima nisu implementirane ovim asset commit-om.

Osnovna provera generisanih resursa nema dodatne zavisnosti. Za jednokratnu
proveru geometrije i renderovanje pregleda korišćeni su `svgpathtools` i
`CairoSVG` iz radnog direktorijuma, bez dodavanja runtime/build zavisnosti projektu.
