# BookProof — katalog mokapova i smer dizajna

Datum: 2026-11-14. Ovo je specifikacija predloženog interfejsa, ne opis već
implementiranih funkcija. Glavni reper je savremeni Word UX; poređenje se oslanja
na WinMerge, radni prostor na Visual Studio/JetBrains, EPUB alati na Calibre, a
diskretni Code / Split / Design izbor na Dreamweaver.

## Aktuelni vizuelni reper

**M08 je poslednja verzija koju je korisnik ocenio kao bolju.** Njena hijerarhija
i položaj komandi imaju prednost nad ranijim prikazima. Ostali ekrani prikazuju
funkcionalni obuhvat; njihov gornji interfejs treba uskladiti sa M08 pri implementaciji.

![Aktuelni BookProof mokap: kontekstualni status dokumenta](mockups/08-compare-contextual-status.png)

## Lista mokapova

| ID | Slika | Sadržaj i status |
|---|---|---|
| M01 | [Prvi Word smer](mockups/01-initial-word-direction.png) | Istorijski početni koncept; zamenjen kasnijim iteracijama. |
| M02 | [Vizuelno poređenje po stranicama](mockups/02-visual-compare-pages.png) | Original / revision, pregled razlika, korekcije, inspektor. Funkcionalni primer; pretrpan red Mode/Editor/Layout/Scope je odbačen. |
| M03 | [WYSIWYG cele knjige u kontinuitetu](mockups/03-edit-entire-epub-continuous.png) | Edit bez poređenja, neprekidni tekst preko EPUB spine fajlova, bogato formatiranje. Gornje kontrole uskladiti sa M08. |
| M04 | [HTML i Design split editor](mockups/04-edit-code-design-split.png) | Jedan dokument, source i povezani uređivi vizuelni prikaz, CSS/DOM, validacija. Gornje kontrole uskladiti sa M08. |
| M05 | [Poređenje HTML koda](mockups/05-code-compare-entire-epub.png) | Source diff kroz više fajlova sa eksplicitnim granicama dokumenata. Gornje kontrole uskladiti sa M08. |
| M06 | [Trostruko poređenje sa PDF-om](mockups/06-three-way-pdf-compare.png) | Originalni PDF / originalni EPUB / revidirani EPUB; nezavisni zum, usidravanje i povezivanje. Gornje kontrole uskladiti sa M08. |
| M07 | [Kompaktniji ribbon i editor](mockups/07-compare-compact-ribbon.png) | Međukorak: bez velikog reda prekidača i bez lenjira. Code/Split/Design iznad teksta je zatim dodatno promenjen. |
| M08 | [Kontekstualna statusna linija](mockups/08-compare-contextual-status.png) | **Aktuelni smer:** Code/Split/Design diskretno ispod teksta, vezan za aktivni dokument; gornji red uklonjen. |

Sve slike su statični, generisani dizajnerski mokapovi. Tekst, brojevi promena,
stanja dugmadi, eventualni artefakti i poruke na slikama nisu dokaz implementacije.
U M05 diff dekoracije u source-u nisu predlog da se `<s>`/`<u>` upisuju u EPUB;
dekoracije poređenja moraju biti zaseban prikaz. Oznaka „Verified against PDF”
iz M06 zahteva eksplicitnu korisničku potvrdu, ne automatsku pretpostavku.

## Usvojene odluke iz povratnih informacija

1. Svetao, miran profesionalni desktop interfejs sa kompaktnim Word ribbonom.
   Ikone i povezane komande su blizu; nema razvlačenja preko cele širine.
2. Nema stalnog velikog reda `Mode / Editor / Layout / Scope`. Mogućnosti ostaju
   dostupne kroz kontekst dokumenta, menije i prečice.
3. **Code / Split / Design je tih tekstualni izbor u lokalnoj statusnoj liniji
   ispod dokumenta**, iznad donjeg tool window-a. Menja aktivni EPUB dokument;
   ne menja PDF. Globalna statusna linija ne duplira taj izbor.
4. Edit/Compare, Code/Split/Design, Pages/Continuous i Current HTML/Entire EPUB
   su nezavisne ose stanja, a ne četiri obavezne trake na ekranu. Nema gubitka
   nacrta, kursora ili lokacije pri promeni prikaza.
5. Lenjir je opcionalan i podrazumevano skriven. Kada je potreban, dostupan je
   kroz View; ne troši stalno prostor obe strane.
6. Centralni tekst ima prednost. Inspektor, razlike, PDF i korekcije su dokabilni;
   u trostrukom poređenju inspektor može biti sklopljen radi čitljivosti.
7. PDF je izvorni read-only referentni prikaz. Original i revidirani EPUB imaju
   svoje jasne uloge; tri strane su istovremeno vidljive, ne PDF thumbnail/tab.
8. **Light / Dark / System** su obavezan deo specifikacije, iako su mokapovi
   aplikacije trenutno svetli. Tema obuhvata i odvojene prozore i dokumente;
   boja papira može biti zasebna čitalačka preferencija, bez izmene EPUB CSS-a.
9. Ikone imaju zajedničku geometriju i dobijaju boju iz teme (`currentColor`,
   nativni Avalonia stroke ili maska). Ne održavati zasebne light/dark putanje.

## Ikone i plan implementacije

- [Ikonice: izvor, SVG i Avalonia resursi](../../src/BookProof.App/Assets/Icons/README.md)
- [Tačan svetli pregled seta](icons/contact-sheet-light.svg)
- [Tačan tamni pregled seta](icons/contact-sheet-dark.svg)
- [Generisani vizuelni reper za ikonice](icons/icon-style-reference.png)
- [Kompletan TODO feature set](FEATURES.md)

PNG ikonice na vizuelnom reperu su ilustracija smera, ne proizvodni sprite.
Autoritativne pojedinačne ikonice i oba pregleda dolaze iz istog vektorskog
manifesta. Ikonice u ovom commitu još nisu povezane sa komandama postojećeg UI-ja.
