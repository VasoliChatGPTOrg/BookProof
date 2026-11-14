# Raniji interfejs i postojeća jezgrena logika

Izvorni `MainWindow` i njegovi stilovi uklonjeni su iz aplikacijskog projekta.
Ovaj dokument čuva istorijski opis ranijeg interfejsa i semantiku njegovih
postojećih tokova. Novi `StudioWindow` je podrazumevani UI. Dostupnost pojedinačnih
migriranih komandi prati se u [COMPLETED.md](design/COMPLETED.md), a preostali rad
u [FEATURES.md](design/FEATURES.md). Ovaj istorijski opis nije obećanje da je svaka
komanda već povezana u novom interfejsu.

## Radni prostor, ribon i tabovi

Otvaranje knjiga, PDF-a i projekta nalazi se na ribonu **File**. Poređenje i njegovi filteri su na **Review**, a **View** ponovo otvara svaki skriveni panel i vraća početni raspored. Dugme `⌃` ili `Ctrl+F1` sklapa ribon; klik na njegov tab ga ponovo otvara.

Paneli **Differences**, **EPUB files**, **Original**, **Revision**, **HTML editor**, **Inspection**, **PDF source** i **Corrections** imaju tabove. Prevlačenjem naslova taba panel se premešta u levu, srednju, desnu ili donju grupu; unutar grupe se menja redosled. Prevlačenje izvan radnog prostora otvara zaseban prozor. Meni `⋯` uz svaki tab nudi eksplicitne komande za pristajanje, odvajanje i skrivanje. Zasebni prozori mogu da se pomeraju i povećavaju; njihovo zatvaranje vraća panel u radni prostor. Razdelnici menjaju širinu i visinu grupa. Raspored se pamti lokalno; **View → Reset layout** vraća početni raspored. Original i revizija su početno prikazani jedan pored drugog, dok PDF deli desnu grupu kao poseban tab.

## HTML editovanje i struktura EPUB-a

**View → EPUB files** otvara stablo sa redosledom čitanja (*spine*), svim putanjama arhive i naslovima/identifikatorima unutar HTML/XHTML dokumenata. Mogu da se pretražuju fajlovi i naslovi. Izbor fajla otvara njegov source u posebnom tabu HTML editora; izbor naslova ili obeleženog elementa postavlja kursor na njegovu lokaciju. Mogu da budu otvoreni različiti fajlovi i sačuvani nezavršeni nacrti u više tabova. Original i ostali resursi, npr. OPF, CSS i slike, dostupni su za čitanje; HTML/XHTML sadržaj revizije može da se menja.

**Review → Edit change in HTML** vodi do dokumenta izabrane razlike. Inspektor ima **Edit selected HTML** za odlazak do lokacije elementa. `*` označava neprimenjeni nacrt. **Apply all HTML drafts** ili `Ctrl+Enter` / `Cmd+Enter` proverava sve nacrte i tek onda menja reviziju. Neispravan XHTML ostavlja knjigu neizmenjenu i prikazuje grešku uz naziv fajla. Promene ponovo računaju poređenje i validaciju, resetuju oznake pregleda i mogu da se vrate komandom **Undo**. **Discard current draft** odbacuje izmene samo aktivnog nacrta.

**Save project**, `Ctrl+S` / `Cmd+S` i **Export EPUB** prvo primenjuju sve HTML nacrte. Poređenje može da se pregleda i sa nacrtima, ali za tekstualnu korekciju ili Undo potrebno ih je prvo primeniti ili odbaciti. Pri zameni revizije, otvaranju drugog projekta ili zatvaranju aplikacije postoji izbor čuvanja/odbacivanja/odustajanja. Source editor koristi običan tekst bez browser izvršavanja; nije WYSIWYG editor. EPUB izvoz i dalje podleže aktivnom validacionom profilu.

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

Neizmenjeni EPUB resursi kopiraju se bez promene njihovih bajtova. Menjaju se samo XHTML fajlovi u kojima je ručno korigovan tekst ili primenjen HTML nacrt. Primenjeni HTML source čuva svoj raspored, uz UTF-8 deklaracije; naknadne tekstualne korekcije serijalizuju dokument kao UTF-8 XHTML, pa mogu da promene tehnički raspored atributa i XML zapisa. ZIP kompresija i kontejnerski bajtovi se ponovo generišu. Original se ne menja tokom pregleda.

