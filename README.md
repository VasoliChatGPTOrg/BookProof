# BookProof

C#/.NET desktop aplikacija za proveru AI obradenih OCR knjiga. Avalonia interfejs za Windows, Linux i macOS. Obrada knjiga i PDF-a je lokalna. Aplikacija ne poziva LLM i ne šalje knjige na server.

## Ulazi

1. **Original:** EPUB ili HTML/XHTML iz FineReader-a.
2. **Revision:** obrađeni EPUB koji se proverava i koriguje.
3. **Source PDF:** opcioni PDF izvornog skena.

Ugrađeni primer nalazi se u `samples/`. `--demo` automatski učitava sva tri demonstraciona fajla. Korisnikova knjiga nije uključena u distributivni paket.

## Pokretanje

Izvorni projekat zahteva .NET 10 SDK. Otvoriti `BookProof.slnx` u Rider-u ili Visual Studio-u, ili izvršiti:

```sh
dotnet run --project src/BookProof.App
dotnet run --project src/BookProof.App -- --demo
```

Za paket sa već kompajliranom aplikacijom dovoljan je **.NET 10 Runtime** za odgovarajući sistem i arhitekturu; SDK nije potreban. Pokrenuti `BookProof.cmd` na Windowsu ili `sh BookProof.sh` na Linuxu/macOS-u. Može i direktno:

```sh
dotnet BookProof.dll
dotnet BookProof.dll --demo
```

Na Linuxu je potreban grafički desktop sa X11 ili XWayland i uobičajenim fontconfig/X11 sistemskim bibliotekama. macOS paket nije potpisan niti notarizovan. Za izdavanje samostalnih paketa bez .NET preduslova postoje `scripts/publish.sh` i `scripts/publish.ps1`, npr. `sh scripts/publish.sh osx-arm64` ili `./scripts/publish.ps1 -Runtime win-x64`. GitHub Actions workflow gradi Windows x64, Linux x64 i macOS ARM64 pakete; workflow nije pokrenut tokom izrade ovog projekta.

## Text comparison

Prikazuje se čitljiv tekst sa neutralnom tipografijom, naslovima, kurzivom i podebljavanjem. Prikaz nije browser i ne rekonstruiše sve CSS detalje izvornog izdanja. Razlike su označene crvenom bojom u originalu i zelenom u reviziji. Leva lista razlika, pretraga, prethodna/sledeća razlika i `Alt+Up` / `Alt+Down` vode do odgovarajućeg odlomka na obe strane.

Poređenje obuhvata ceo sadržaj knjige po EPUB spine redosledu. Nije vezano za isto ime, broj ili podelu XHTML fajlova. HTML oznake, CSS klase i tehničko formatiranje koda ne ulaze u leksički diff. Znakovi se porede u Unicode NFC obliku; č/ć, interpunkcija, brojevi i velika/mala slova ostaju različiti. Razmaci i soft hyphen mogu se uključiti u poređenje. Crtice na prelomu reči se ne uklanjaju automatski.

CSS `display:none`, skrivena vidljivost i `hidden` atribut uzimaju se u obzir pri tekstualnoj projekciji. `Include hidden` ih uključuje za dodatnu proveru. Skripte se ne izvršavaju. Generisani CSS sadržaj i brojači prijavljuju se u inspektoru, ali se ne računaju kao deo izvornog teksta. Složene tabele, formule, SVG i slike nisu potpuno vizuelno reprodukovani u čitalačkom prikazu; njihova struktura i atributi mogu da se pregledaju u inspektoru.

Donji panel prikazuje izabranu izmenu. `Mark reviewed` beleži pregled bez menjanja EPUB-a. `Restore source text` vraća tekst originala u toj izmeni. `Apply correction` upisuje ručnu korekciju u tekstualne čvorove revizije i ponovo računa razlike. Oznake oko teksta ostaju sačuvane; ne radi se konverzija celog EPUB-a u plain text. `Undo` vraća prethodno stanje revizije tokom te sesije. Korekcija koja bi prešla granicu između dva XHTML dokumenta odbija se sa objašnjenjem. Prazne oznake nastale brisanjem teksta ne uklanjaju se automatski.

## Fusnote

Prepoznaju se `epub:type="noteref"`, `footnote`, `endnote` i odgovarajuće ARIA uloge. Proveravaju se ciljevi referenci, povratni linkovi, dupli identifikatori i fusnote bez poziva.

Režim **Main text** izuzima tela fusnota i brojeve njihovih referenci. **Footnotes** poredi samo tela fusnota, bez oznaka povratnih linkova. **Main + footnotes** prvo poredi glavni tekst, pa tela fusnota u redosledu prvih poziva. Premeštanje tela fusnote na kraj poglavlja zato ne proizvodi masovno brisanje i dodavanje glavnog teksta. Fusnote se ne izbacuju iz provere: njihov sadržaj ima poseban režim, a promena oznaka, broja, veza, teksta i konteksta poziva prijavljuje se u **Semantic changes**.

Ako su identifikatori očuvani, služe kao prvi izbor pri proveri veza između izdanja. Kada ih nema ili su promenjeni, koristi se redosled referenci; to nije dokaz identiteta fusnota, pa izmene redosleda zahtevaju ručan pregled. Čipovi `Note …` ispod odlomka otvaraju tekst povezane fusnote. Neoznačene fusnote predstavljene običnim pasusima ne mogu pouzdano da se identifikuju automatski.

## Oznake stranica i PDF

Prepoznaju se `epub:type="pagebreak"` i `role="doc-pagebreak"`. Broj/naziv stranice čita se iz `aria-label`, zatim `title`, `data-page` ili sadržaja oznake. Identitet uključuje putanju dokumenta i `id`, pa isti broj na više mesta ne postaje isti marker.

Oznaka usred reči ne dodaje razmak niti deli reč u poređenju. U **Semantic changes** prijavljuju se uklonjene/dodate oznake, promenjene oznake brojeva i promena teksta oko markera. Promena okolnog teksta može biti legitimna OCR korekcija, pa ova poruka traži pregled i ne tvrdi automatski da je marker pomeren pogrešno.

Izbor razlike bira poslednju prethodnu oznaku stranice iz originala i pozicionira PDF. Početna mapa za numeričke oznake je **PDF indeks = štampana stranica + Offset**, pri čemu PDF indeks počinje od 1. Klik na čip `p. …` ili izbor stavke iz originalovog **Pages** inventara omogućava isto pozicioniranje.

Za korice i predlistove podesiti `Offset`. Za umetnute/izostavljene listove: izabrati EPUB oznaku, ručno otvoriti odgovarajuću PDF stranicu i kliknuti **Calibrate here**. Više kalibracionih tačaka određuje mapu po segmentima. Rimske i nenumeričke oznake zahtevaju kalibracionu tačku. **Reset anchors** uklanja te tačke, ali čuva globalni offset. Aplikacija ne izvodi OCR PDF-a i ne tvrdi da je automatski dokazala podudarnost stranica.

## Structure & styles

Original i revizija imaju zasebne inventare: struktura/naslovi, elementi, klase, atributi, CSS selektori i deklaracije, fusnote, oznake stranica i metapodaci. Izbor stavke prikazuje lokaciju i detalje. **Semantic changes** prikazuje promene stranica, fusnota i metapodataka između izdanja. Izveštaj se izvozi kao JSON.

Validacioni profil je JSON koji se uređuje unutar aplikacije. Sadrži dozvoljene elemente, atribute, klase, CSS svojstva i metapodatke. `Adopt original classes` dodaje klase originala u dozvoljeni skup, pa nove klase revizije ostaju označene. Inline stilovi se posebno prijavljuju. Skripte, izvršivi URL-ovi, event handleri, spoljni resursi i pokvarene veze fusnota prijavljuju se kao greške. Neodobrene klase i većina estetskih odluka prijavljuju se kao upozorenja.

`BlockExportOnErrors` podrazumevano blokira izvoz dok postoje greške revizije ili semantičke greške, uključujući uklonjene oznake stranica i promenjen broj fusnota. Profil se može eksplicitno promeniti. Ovo nije puna EPUBCheck implementacija; pre objave izdanja potreban je i EPUBCheck.

## Čuvanje

`Save project` čuva prenosivi `.bookproof` ZIP: obe knjige, opcioni PDF, pregledane izmene, aktivni profil i mapu stranica. HTML resursi uključeni su u projekat. `Ctrl+S` čuva trenutni projekat. `Export EPUB` čuva novu kopiju revizije; status pregleda ostaje u projektu.

Neizmenjeni EPUB resursi kopiraju se bez promene njihovih bajtova. Menjaju se samo XHTML fajlovi u kojima je ručno korigovan tekst; oni se serijalizuju kao UTF-8 XHTML, pa se tehnički raspored atributa i XML zapisa u izmenjenom fajlu može promeniti. ZIP kompresija i kontejnerski bajtovi se ponovo generišu. Original se ne menja tokom pregleda.

## Provere i arhitektura

```sh
dotnet build BookProof.slnx -m:1
dotnet run --project tests/BookProof.Tests
dotnet run --project tests/BookProof.Tests -- "/path/to/Kant.epub"
```

Test runner proverava razlike nezavisne od markup-a, Unicode, inline granice reči, crtice, fusnote i njihovo premeštanje, pokvarene veze, skrivene sadržaje, ručne korekcije, putanje arhive, projektni round-trip i kalibraciju PDF-a. Dodatni test sa dostavljenim Kantovim EPUB-om proverava 80 referenci, 80 tela fusnota i 393 oznake stranica, kao i očuvanje svih neizmenjenih resursa.

`BookProof.Core` sadrži parser, tekstualnu projekciju sa vezom do DOM čvorova, DiffPlex adapter, korekcije, inspektor, mapiranje stranica i projektni format. `BookProof.App` sadrži Avalonia GUI, nativni tekstualni prikaz i PDFium/Skia rasterizaciju. Interfejs i logika su u C# i XAML-u; nema Electron-a, web servera ni JavaScript aplikacije u omotaču.

## Zavisnosti

Avalonia 12.1.5, AngleSharp 1.10.0, AngleSharp.Css 1.4.0, DiffPlex 1.9.0, PDFtoImage 5.2.0, PDFium 152.0.7961 i tranzitivne SkiaSharp/HarfBuzz biblioteke. PDFtoImage 5.2 koristi SkiaSharp 3 ABI, kompatibilan sa ovom verzijom Avalonia-e; PDFium je zasebno pinovan na noviju verziju. Font za tekst knjige je ugrađeni DejaVu Serif. Pregled licenci je u `THIRD-PARTY-NOTICES.md`.
