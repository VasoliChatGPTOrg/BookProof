# BookProof — kompletan TODO feature set iz mokapova

Datum: 2026-11-14. Izvor zahteva: razgovor i [katalog M01–M08](README.md).
**M08 je reper za hijerarhiju interfejsa.** M02–M06 definišu dodatne radne tokove,
ne obavezu da se zadrži njihov pretrpan raspored komandi.

Ovo je backlog, ne tvrdnja da mokapovi predstavljaju gotovu aplikaciju. Sve
stavke ostaju `[ ]` dok implementacija i kriterijumi prihvatanja nisu provereni.
Postojeće osnove se proširuju i čuvaju; ne treba ih implementirati ponovo.

Prioriteti: **P0** = osnovni model/podaci/pouzdano čuvanje; **P1** = glavni prikazani
tokovi i pristupačnost/teme; **P2** = napredne prikazane ili implicirane mogućnosti.
ID oznake su stabilne radi issue-a, PR-ova i praćenja zavisnosti.

## Postojeća osnova koju treba sačuvati

Pregled izvornog koda i postojećeg README-a, bez tvrdnje o novom runtime testiranju:

| Oblast | Postojeća osnova | Šta nedostaje do mokapova |
|---|---|---|
| UI i docking | Avalonia, ribbon File/Review/View; pomeranje, floating i lokalno pamćenje panela (`DockWorkspace.cs`). | Nova hijerarhija M08, fleksibilni centralni dokumenti, tri istovremene strane, teme. |
| EPUB izvor | Stablo resursa i naslova, više source tabova, read-only original, nacrti, XHTML provera i primena (`MainWindow.Editor.cs`). | Pravi code editor, WYSIWYG, linked split, CSS i drugi resursi koji su sada read-only. |
| Tekst i diff | Projekcija knjige preko spine-a, diff, filteri, navigacija, ručna korekcija, restore, reviewed i Undo. | Objedinjeni režimi i dokument lokacije, paginacija, napredni merge i redo. |
| PDF | Renderovanje, navigacija/zum, offset i segmentna kalibracija sidrima. | Pun treći pane, usklađeno praćenje lokacije i upravljanje pouzdanošću mapiranja. |
| Provera | Struktura, CSS, fusnote, stranice, semantika i profil validacije. | Kontekstualni editor/inspektor i objedinjeni problems prikaz. |
| Čuvanje | Prenosivi projekat, primena nacrta, export revizije, očuvanje neizmenjenih resursa. | Edit-only projekat, novo UI stanje i sidra selekcije pri svim novim režimima. |
| Dizajn resursi | Ovaj commit dodaje katalog i 92 SVG/Avalonia geometrije sa light/dark pregledima. | Povezivanje sa aplikacijom i implementacija aplikacijske teme. |

## 1. Shell, ribbon i hijerarhija — P1 — M08

- [ ] UI-01 Zameniti teško tamno zaglavlje mirnim title bar-om sa naslovom knjige, statusom čuvanja i komandama prozora za svaku platformu.
- [ ] UI-02 Organizovati File, Home, Insert, Compare, Review, EPUB i View; sadržaj ribbona prati zadatak, ne prikazuje sve komande odjednom.
- [ ] UI-03 Napraviti kompaktan ribbon: bliske ikone i labele, jasne grupe Sources/Changes/Review, bez razvlačenja razmaka po celoj širini.
- [ ] UI-04 Zadržati sklapanje ribbona i tastaturnu prečicu; ne resetovati radni kontekst pri otvaranju taba.
- [ ] UI-05 Ne uvoditi trajni široki red Mode/Editor/Layout/Scope; izbori su u menijima, lokalnom kontekstu i prečicama.
- [ ] UI-06 Code/Split/Design prikazati kao diskretne tekstualne akcije u statusu aktivnog dokumenta ispod sadržaja, bez velikih pill dugmadi.
- [ ] UI-07 Lokalni status prikazuje aktivni izvor/fajl; promene fokusa menjaju kontekst, ali sam prikaz nikad ne menja drugi dokument nenamerno.
- [ ] UI-08 Globalni status prikazuje validaciju, lokalnu obradu, poziciju i zum bez dupliranja editor prekidača.
- [ ] UI-09 Save i Export EPUB imaju jasnu hijerarhiju; disabled/busy/error stanja odgovaraju stvarnom stanju projekta.
- [ ] UI-10 Uvesti command search sa pretragom naziva, prečicom i otvaranjem odgovarajuće komande/panela.
- [ ] UI-11 Aktivni, hover, fokus, dirty i read-only statusi moraju biti različiti i dostupni tastaturi/čitaču ekrana.
- [ ] UI-12 Lenjir ostaje isključen po početnom podešavanju; uključivanje kroz View je opciono i pamti se.

Prihvatanje: na podrazumevanoj veličini prozora ne postoje odbačeni redovi iz M02;
dokument počinje odmah ispod tabova i kratkih source zaglavlja. Pri minimalnoj
podržanoj veličini kontrole ne prekrivaju tekst, a komande ostaju dostupne.

## 2. Model režima i lokacije — P0 — svi ekrani

- [ ] MODE-01 Odvojiti modele stanja: rad Edit/Compare, EPUB editor Code/Split/Design, layout Pages/Continuous, scope Current HTML/Entire EPUB.
- [ ] MODE-02 Omogućiti Edit sa jednom knjigom, bez obaveznog originala i bez praznog compare panela.
- [ ] MODE-03 Omogućiti Compare originala i revizije; prelazak iz Edit čuva sadržaj, dirty stanje, undo i lokaciju.
- [ ] MODE-04 Kontrole menjaju aktivni EPUB pane; original ostaje read-only; PDF nema Code/Design niti HTML scope.
- [ ] MODE-05 Strukturna lokacija sadrži izvor, putanju resursa, element/tekstualni offset i smer selekcije; ne zavisi samo od broja reda ili piksela.
- [ ] MODE-06 Prebacivanje prikaza čuva aktivni tab, selekciju, kursor, zum gde je smislen i približnu lokaciju čitanja.
- [ ] MODE-07 Code koristi prirodni kontinualni source prikaz; Pages i lenjir su nedostupni/neskriveno objašnjeni kada ne važe za aktivni renderer.
- [ ] MODE-08 Split ima jednu zajedničku document sesiju, dva prikaza i jedan dirty/undo model, umesto dve divergentne kopije.
- [ ] MODE-09 Razlikovati view scope Current HTML/Entire EPUB od postojećeg compare sadržaja Main text/Footnotes/Main + footnotes.
- [ ] MODE-10 Sačuvati režime i fokus u projektu ili lokalnoj radnoj sesiji uz verzionisanje i razuman fallback za stare projekte.

Prihvatanje: isti izmenjeni pasus može se otvoriti kroz sva tri editora i oba
radna režima bez gubitka izmena. Nepodržane kombinacije ne proizvode lažni prikaz.

## 3. Dokument tabovi i radni prostor — P1 — M03/M04/M06/M08

- [ ] WORK-01 Centralni dokument tabovi su odvojeni od tool window tabova; prikazuju naziv, dirty oznaku, close i tooltip sa punom putanjom/izvorom.
- [ ] WORK-02 Više otvorenih HTML/CSS dokumenata zadržava nacrte, selekciju, scroll i kontekst čak i kad panel promeni dock region.
- [ ] WORK-03 Prevlačenje i redosled tabova, otvaranje dodatnog taba i zatvaranje poštuju postojeća save/discard/cancel pravila.
- [ ] WORK-04 Višestruke editor grupe i resizable splitteri podržavaju dva i tri istovremena izvora.
- [ ] WORK-05 Differences/Book, Inspector/Structure, Correction, Validation i Find in EPUB mogu se dockovati, sakriti, pinovati i izdvojiti.
- [ ] WORK-06 Povećati postojeći docking tako da hide/floating ne prekida aktivne komande, selekciju ili ažuriranje dokumenta.
- [ ] WORK-07 Uvesti sačuvane rasporede Edit, Compare i PDF 3-way uz Reset layout.
- [ ] WORK-08 Pamćenje rasporeda obuhvata grupe, veličine i vidljivost; floating prozori posle promene monitora ostaju dostupni.
- [ ] WORK-09 Zatvaranje floating prozora vraća panel; meniji i tastatura nude alternativu drag-and-drop radnjama.
- [ ] WORK-10 Sužavanje prostora sklapa manje važne panele; centralni tekst zadržava čitljivu minimalnu širinu.

## 4. WYSIWYG / Design i prikaz knjige — P0/P1 — M02/M03/M08

- [ ] DESIGN-01 Implementirati pravi uređivi rich-text prikaz revizije, ne samo read-only projekciju teksta.
- [ ] DESIGN-02 Čitati i upisivati semantički XHTML uz očuvanje ID-jeva, referenci, inline granica, fusnota, oznaka stranica i nepoznate dozvoljene strukture.
- [ ] DESIGN-03 Predstaviti naslove, pasuse, liste, citate, isticanja, slike, tabele i fusnote bez tihog odbacivanja nepodržanog sadržaja.
- [ ] DESIGN-04 Definisati podržani podskup CSS-a i jasan fallback; ne predstavljati ga kao proizvoljan browser sa potpunim CSS/JS izvršavanjem.
- [ ] DESIGN-05 Obezbediti kursor, selekciju preko inline elemenata, copy/cut/paste i IME/Unicode unos, uključujući srpsku latinicu i ćirilicu.
- [ ] DESIGN-06 Razdvojiti neutralnu proofing tipografiju, EPUB stilove i čitalačke preference; zum, tamni papir i display font ne menjaju izvoz.
- [ ] DESIGN-07 Original ima read-only pregled i selekciju/kopiranje bez koda koji može da upiše promenu u original.
- [ ] DESIGN-08 Diff i reviewed dekoracije su vizuelni sloj; ne smeju postati `<s>`, `<u>`, klase ili stilovi u serijalizovanom EPUB-u.
- [ ] DESIGN-09 Izmena u WYSIWYG ažurira isti source model, validaciju i diff, uz debouncing i pouzdanu transakciju.
- [ ] DESIGN-10 Nepodržani elementi ostaju sačuvani, prepoznatljivo prikazani i dostupni za Code/Structure uređivanje.

## 5. Pages, Continuous i obuhvat EPUB-a — P0/P1 — M02/M03/M05

- [ ] FLOW-01 Prikazati jedan HTML/XHTML fajl kao stranice sa prelomima ili kao neprekidni dokument.
- [ ] FLOW-02 Prikazati ceo EPUB u spine redosledu kao kontinuirani tok preko fajlova bez ručnog otvaranja sledećeg HTML-a.
- [ ] FLOW-03 Obezbediti i paginirani prikaz celog EPUB-a, uz prelazak između spine dokumenata.
- [ ] FLOW-04 U Entire EPUB prikazu diskretno označiti putanju i granicu fajla; te oznake su UI, nisu sadržaj knjige.
- [ ] FLOW-05 Code Entire EPUB prikazuje odvojene source dokumente sa zaglavljima i lokalnim redovima; ne spaja više XML korenova u jedan sačuvani fajl.
- [ ] FLOW-06 Prelazak na Current HTML bira fajl trenutne lokacije; povratak u Entire EPUB čuva tu lokaciju.
- [ ] FLOW-07 Razlikovati renderovanu editor stranicu, štampanu oznaku stranice EPUB-a i fizički PDF indeks u svim statusima i navigaciji.
- [ ] FLOW-08 Definisati veličinu stranice, margine, zum i ponašanje prelamanja kao view preference sa jasnim resetom.
- [ ] FLOW-09 Prelom stranice u view-u ne menja izvorni tekst, spine, pagebreak markere ili CSS.
- [ ] FLOW-10 Za velike knjige koristiti lenjo učitavanje/virtualizaciju i očuvati selekciju i tačne lokacije pri recikliranju vidljivih blokova.
- [ ] FLOW-11 Ne primenjivati nedozvoljeno uređivanje preko granice fajlova; ponuditi jasnu poruku ili eksplicitnu strukturnu komandu.
- [ ] FLOW-12 Navigacija po naslovu, ID-ju, strani ili razlici radi u oba layout-a i oba scope-a.

## 6. Napredni code editor i linked split — P1/P2 — M04

- [ ] CODE-01 Zameniti obični source TextBox editorom sa XHTML/CSS syntax highlighting-om i brojevima redova.
- [ ] CODE-02 Folding, indentation guides, uparivanje tagova/zagrada, uvlačenje/odvlačenje i word wrap imaju nezavisne preference.
- [ ] CODE-03 Autocomplete nudi važeće elemente, atribute, klase, ID-jeve, linkove i putanje resursa iz aktivnog EPUB-a.
- [ ] CODE-04 Dijagnostika daje stvarni fajl, red, kolonu i opseg greške; problems stavka vodi na source lokaciju.
- [ ] CODE-05 Format source je eksplicitna radnja sa undo; ne menja sadržaj teksta niti nestaje korisnički markup bez potvrđene transformacije.
- [ ] CODE-06 Clean HTML prikazuje preview transformacija i posledice po tekst/strukturu pre primene.
- [ ] CODE-07 Wrap/unwrap selection i rename tag proveravaju well-formedness i čuvaju selekciju i semantiku.
- [ ] CODE-08 Go to line, find/replace, matching tag i navigacija do referenciranog resursa rade kroz tabove.
- [ ] CODE-09 Omogućiti kontrolisano uređivanje CSS-a i potrebnih tekstualnih EPUB resursa koji su trenutno read-only, uz odgovarajuću validaciju.
- [ ] CODE-10 Prikazati caret line/column, encoding, source tip i read-only/draft stanje u lokalnom statusu.
- [ ] CODE-11 Split prikazuje source i uređivi Design istog dokumenta side-by-side, sa podesivim razdelnikom.
- [ ] CODE-12 Selekcija source elementa osvetljava odgovarajući Design element; Design selekcija vodi na source i CSS/DOM inspektor.
- [ ] CODE-13 Linked scrolling je opcion i semantički usidren; ručni scroll ostaje moguć bez rekurzivnog „skakanja”.
- [ ] CODE-14 Neispravan privremeni source ostaje nacrt: poslednji validni Design je jasno označen zastarelim i ne pregazi source.
- [ ] CODE-15 Validan nacrt osvežava preview bez vraćanja kursora/scroll-a; koalescirati promene i obeležiti jednu logičku undo radnju.
- [ ] CODE-16 Opcioni horizontalni/vertikalni raspored splita i nezavisni zum/veličina source fonta čuvaju se lokalno.

## 7. Napredno uređivanje sadržaja — P1/P2 — M03/M04

- [ ] EDIT-01 Stilovi Body, Heading 1–6, Quote, subtitle i postojeće klase knjige primenjuju se semantički.
- [ ] EDIT-02 Podebljavanje, kurziv, underline i strikethrough imaju konzistentno ponašanje za mešovitu selekciju.
- [ ] EDIT-03 Font, veličina, boja i highlight imaju politiku CSS klasa/pravila; izbeći nekontrolisano gomilanje inline stilova.
- [ ] EDIT-04 Alignment, indent, before/after spacing i line spacing prikazuju stvarne vrednosti izabrane selekcije.
- [ ] EDIT-05 Uređivanje numerisanih/nenumerisanih lista čuva odgovarajuću XHTML strukturu i ugnježđivanje.
- [ ] EDIT-06 Insert/edit/remove link nudi postojeće ID-jeve i proverava interne ciljeve; blokirati izvršive URL-ove prema profilu.
- [ ] EDIT-07 Insert image dodaje manifest resurs i uređuje alt tekst, dimenzije i opis uz bezbedne arhivske putanje.
- [ ] EDIT-08 Table komande pokrivaju red/kolonu, zaglavlja i caption; sačuvati semantiku, ne pretvarati tabelu u sliku.
- [ ] EDIT-09 Footnote komande kreiraju/menjaju noteref, telo i povratni link sa jedinstvenim ID-jevima.
- [ ] EDIT-10 Omogućiti uređivanje pagebreak oznaka, njihovih labela i ID-jeva bez unošenja razmaka usred reči.
- [ ] EDIT-11 Paste nudi plain text / retain supported formatting / match style i čisti nepodržani clipboard sadržaj bez izvršavanja skripti.
- [ ] EDIT-12 Clear formatting i format painter rade na selekciji, ne uklanjaju linkove, fusnote ili semantičke ID-jeve nenamerno.
- [ ] EDIT-13 Smart quotes, neraskidivi razmaci, soft hyphen i dijakritičke/OCR zamene su eksplicitne, jezički podesive i undo-able.
- [ ] EDIT-14 Jezik dokumenta/elementa podržava sr-Latn, sr-Cyrl i druge BCP 47 oznake; nema tihog prepisivanja jezika cele knjige.
- [ ] EDIT-15 Show formatting marks i opcioni ruler/whitespace view služe uređivanju, bez uticaja na izvoz.
- [ ] EDIT-16 Undo/redo je transakcioni i zajednički za source, Design, korekciju, replace i strukturne komande.
- [ ] EDIT-17 Dirty stanje, istorija i Apply draft ponašanje imaju dosledno značenje u svim editorima i tabovima.

## 8. Dvostruko vizuelno i code poređenje — P0/P1 — M02/M05/M08

- [ ] DIFF-01 Dva istovremena panela jasno označavaju original i reviziju, fajlove i read-only/editable status.
- [ ] DIFF-02 Semantic text compare ostaje nezavisan od podele fajlova/markup-a; ponuditi zasebni XHTML/CSS source compare.
- [ ] DIFF-03 Code diff podržava side-by-side i inline prikaz sa tačnim brojevima redova po strani.
- [ ] DIFF-04 Renderovani diff naglašava promenjene reči i pasuse bez bojenja celih dokumenata ili zaglavlja u crveno/zeleno.
- [ ] DIFF-05 Brisanje/dodavanje razlikuje se i oznakom/dekoracijom, ne samo bojom; tema menja kontrast oba sloja.
- [ ] DIFF-06 Povezati selected change, dva editora, correction i inspector; navigacija ne gubi fokus korisničkog unosa.
- [ ] DIFF-07 Sync scroll radi po tekstualnim/strukturnim sidrima, uz nezavisno isključivanje i različite širine/prelome.
- [ ] DIFF-08 Pregledna diff mapa/minimap označava hunks i lokaciju i omogućava skok tastaturom ili mišem.
- [ ] DIFF-09 Previous/Next change i postojeće prečice rade kroz fajlove, na oba scope-a i uz aktivne filtere.
- [ ] DIFF-10 Kontrole ignore spacing/soft hyphens/include hidden i footnote scope ostaju eksplicitne i objašnjene.
- [ ] DIFF-11 Moguće je razlikovati izmenu teksta, interpunkcije, nedostajuće reči, pasusa, stilova i semantike; ne obećavati nepouzdanu automatsku klasifikaciju kao činjenicu.
- [ ] DIFF-12 Source diff ima pregled po fajlovima i prelazak Next file; različita imena/spine podele ne smeju pokvariti semantic compare.
- [ ] DIFF-13 Izmena revizije osvežava samo potrebne diff delove i čuva izbor preko stabilnih sidara; jasno označiti zastarelo računanje.
- [ ] DIFF-14 Razlikovati vizuelne dekoracije, source formatiranje i stvarno semantičko formatiranje; nikada ih serijalizovati kao diff markup.

## 9. Trostruko poređenje i originalni PDF — P0/P1 — M06

- [ ] PDF-01 Ponuditi 2-way i 3-way raspored; 3-way istovremeno prikazuje PDF / originalni EPUB / revidirani EPUB.
- [ ] PDF-02 PDF ima pun centralni pane jednake početne važnosti, ne samo thumbnail ili sakriven tab.
- [ ] PDF-03 PDF ostaje read-only rasterizovan izvor, sa sopstvenim page input-om, previous/next, zoom-om, fit width/page i scroll-om.
- [ ] PDF-04 Svi izvori imaju nezavisni zum i mogu pratiti istu semantičku lokaciju uz različite prelome i geometriju.
- [ ] PDF-05 Iskoristiti postojeće pagebreak markere, offset i segmentna kalibraciona sidra; sačuvati rimske/nenumeričke labele.
- [ ] PDF-06 Set/adjust/remove anchor povezuje izabrani EPUB marker/lokaciju sa fizičkom PDF stranom; pokazati efektivnu mapu i poreklo.
- [ ] PDF-07 Jasno prikazati PDF indeks, štampanu stranu i aktivni EPUB dokument/pasus; ne izjednačavati različite numeracije.
- [ ] PDF-08 Match PDF to text je opcion; nenadmašena/nepouzdana lokacija prikazuje se kao takva umesto lažne preciznosti.
- [ ] PDF-09 Lokalno označavanje PDF regiona/pasusa moguće je tek uz postojeće koordinate ili korisnički izbor; page sidro samo po sebi ne daje bounding box reči.
- [ ] PDF-10 „Verified against PDF” je eksplicitna korisnička radnja vezana za izmenu i stranicu/sidro; samo otvaranje ili mapiranje PDF-a ne potvrđuje tačnost.
- [ ] PDF-11 PDF nema Code/Split/Design niti editable diff; boje izmena pripadaju EPUB poređenju, PDF referenca koristi zasebno neutralno označavanje.
- [ ] PDF-12 Promena režima ili skrivanje PDF-a ne gubi njegove sidra/poziciju; zamena PDF-a validira i resetuje/potvrđuje zastarela sidra.
- [ ] PDF-13 U tri kolone inspektor se može sklopiti; splitterima i keyboard rasporedom obezbediti upotrebljivu širinu svake strane.
- [ ] PDF-14 PDF render keširati i učitavati van UI niti; navigacija velikim skenom ne blokira uređivanje.

PDF OCR i automatsko dokazivanje tekstualne podudarnosti **nisu** obećani ovim
mokapovima. Ako se naknadno uvode, zahtevaju zasebnu specifikaciju, dokaz pouzdanosti
i odluku o lokalnoj obradi. PDF pane ne postaje treći merge-able XHTML izvor.

## 10. Pregled izmena i korekcije — P0/P1 — M02/M05/M06/M08

- [ ] REVIEW-01 Changes lista ima kompaktan excerpt, vrstu, putanju, pasus/liniju i stranicu kada je poznata.
- [ ] REVIEW-02 Pretraga/filter All/Pending/Reviewed i grupisanje po fajlu rade bez gubitka odabira kada je promena i dalje vidljiva.
- [ ] REVIEW-03 Brojači i reviewed progress računaju se iz stvarnog skupa i jasno razlikuju filtrirani i ukupan broj.
- [ ] REVIEW-04 Correction prikazuje original read-only i uređivu reviziju; oba odgovaraju istoj selektovanoj promeni.
- [ ] REVIEW-05 Accept zadržava revidirani tekst i beleži odluku; Reject/Restore original vraća baseline za precizan hunk. Semantiku imenovati dosledno u UI-ju.
- [ ] REVIEW-06 Mark reviewed menja samo review stanje, ne sadržaj; dozvoliti povratak na Pending.
- [ ] REVIEW-07 Apply & next atomarno proverava i primenjuje korekciju pa bira sledeću relevantnu pending izmenu; neuspeh ostaje na istoj promeni.
- [ ] REVIEW-08 Accept all in file/batch radnje imaju scope, preview broja izmena i transakcioni undo; ne smeju preći na nevidljive fajlove nenamerno.
- [ ] REVIEW-09 Merge dugme/gutter strelica ima jasan smer i dostupno ime; original se nikada ne prepisuje.
- [ ] REVIEW-10 Review odluke pratiti stabilnim identitetom/sadržajem, konzervativno invalidirati kada se odgovarajući tekst promeni.
- [ ] REVIEW-11 Čuvati ručne PDF provere uz identitet promene i sidro; pomerena/izmenjena promena ne nasleđuje automatski verifikaciju.
- [ ] REVIEW-12 Correction, source drafts i Undo imaju jedinstvenu politiku za nerešene nacrte i poruke o konfliktu.

## 11. EPUB explorer, DOM/CSS i metapodaci — P1/P2 — M03/M04/M08

- [ ] EPUB-01 Stablo pokazuje spine, sve resurse, grupe Text/Styles/Images/Fonts, naslove i ID-jeve, uz read-only status originala.
- [ ] EPUB-02 Izbor naslova/ID-ja vodi do aktivnog Code/Design prikaza i odgovarajuće lokacije.
- [ ] EPUB-03 Dodavanje/rename/remove/reorder fajlova je eksplicitna operacija koja atomarno ažurira manifest, spine i interne reference.
- [ ] EPUB-04 Inspektor Text prikazuje i menja stil, font, pasus, jezik i semantički tag za aktuelnu selekciju.
- [ ] EPUB-05 Structure prikazuje DOM i breadcrumb; selekcija DOM-a, source-a i Design-a međusobno se povezuje.
- [ ] EPUB-06 CSS inspektor razlikuje zadate i computed vrednosti, naslednost, selektor i source lokaciju pravila.
- [ ] EPUB-07 Bezbedno uređivati klasu, ID i dozvoljene atribute sa proverom pokvarenih referenci i jedinstvenosti.
- [ ] EPUB-08 TOC editor prikazuje hijerarhiju, ciljeve i spine redosled i proverava svaku promenu pre primene.
- [ ] EPUB-09 Metadata editor pokriva naslov, autora, jezik, identifikator i postojeće metapodatke; izmena ne briše nepoznata polja.
- [ ] EPUB-10 Slike, fontovi i ostali binarni resursi imaju inspect/preview i bezbednu zamenu; nije svaki fajl source editor.
- [ ] EPUB-11 PDF source u inspektoru može biti sklopljen/preview; puni treći pane ostaje zaseban workflow.

## 12. Pretraga i zamena — P1/P2 — M03/M04/M05

- [ ] FIND-01 Pretraga trenutnog dokumenta, cele revizije/EPUB-a i izmena ima jasno označen cilj.
- [ ] FIND-02 Odvojiti rendered-text i raw-source pretragu kako tagovi i skriveni sadržaj ne bi davali neočekivane rezultate.
- [ ] FIND-03 Match case, whole word, regex i Unicode ponašanje su eksplicitni; ne uklanjati srpske dijakritike prećutno.
- [ ] FIND-04 Rezultati sadrže fajl, excerpt i stvarnu source/semantic lokaciju; Next/Previous i otvaranje rezultata rade u svim editorima.
- [ ] FIND-05 Replace prikazuje selekciju i radi samo u uređivoj reviziji; Replace all ima preview i transakcioni undo.
- [ ] FIND-06 Tekstualna zamena preko inline oznaka čuva strukturu; granice fajlova i neprihvatljive regex transformacije daju razumljivu poruku.
- [ ] FIND-07 Zadržati pretragu kao kompaktan donji tool window; ne dodavati novi trajni gornji toolbar.

## 13. Validacija i bezbednost sadržaja — P0/P1 — svi ekrani

- [ ] VALID-01 Proveravati well-formed XHTML, arhivske putanje, interne veze, ID-jeve, footnote/backlink i pagebreak integritet pre primene.
- [ ] VALID-02 Postojeći profil elemenata/atributa/klasa/CSS/metapodataka radi i za WYSIWYG, source i batch izmene.
- [ ] VALID-03 Problems/Validation razlikuje error, warning i suggestion sa opisom, pravilom, lokacijom i source jump-om.
- [ ] VALID-04 „No issues” i brojači označavaju poslednju proverenu verziju i scope; ne ostavljati zeleno stanje tokom zastarele/neuspele provere.
- [ ] VALID-05 Skripte, event handleri, izvršivi URL-ovi i spoljni resursi se ne izvršavaju kroz preview; zadržati lokalnu obradu.
- [ ] VALID-06 Neispravni nacrti ne prepisuju validnu knjigu; Save/Export objašnjava i fokusira blokirajuću grešku.
- [ ] VALID-07 Export gate koristi aktivni profil i semantičke greške; promena profila je eksplicitna i sačuvana.
- [ ] VALID-08 EPUBCheck razlikovati od interne validacije; ponuditi integraciju ili dokumentovan spoljašnji korak bez lažne tvrdnje o punoj kompatibilnosti.
- [ ] VALID-09 Izvoz JSON izveštaja uključuje scope, verziju i lokacije; ne sadrži UI-only diff dekoracije.

## 14. Projekat, Save i Export — P0 — svi ekrani

- [ ] SAVE-01 Prenosivi projekat podržava original, reviziju i opcioni PDF, kao i Edit-only sesiju sa jednom knjigom.
- [ ] SAVE-02 Verzionisati novo stanje: review odluke, PDF sidra/provere, validacioni profil, otvoreni dokumenti i editor lokacije.
- [ ] SAVE-03 Apply/Save/Export tretiraju sve otvorene draftove dosledno i ne preskaču CSS ili dokument van aktivnog taba.
- [ ] SAVE-04 Save je atomaran, sa jasnim greškama i dirty statusom; neuspešan upis ne prikazuje „Saved”.
- [ ] SAVE-05 Export pravi novu kopiju revizije, nikada ne menja original/PDF, i održava EPUB mimetype/manifest/spine/encoding pravila.
- [ ] SAVE-06 Neizmenjeni resursi ostaju bajt-po-bajt očuvani; dokumentovati dozvoljene source serijalizacione razlike izmenjenih resursa.
- [ ] SAVE-07 UI teme, zum, page canvas, lenjir i neutralni reading font ne ulaze u izvoz knjige.
- [ ] SAVE-08 Otvaranje drugog projekta, zamena ulaza, zatvaranje taba/prozora i aplikacije poštuje save/discard/cancel uz sve draftove.
- [ ] SAVE-09 Podržati crash recovery/oporavak nacrta sa jasnim izborom verzije; ne tvrditi da je recovery isto što i korisnički Save.
- [ ] SAVE-10 Zadržati otvaranje starih projekata ili dati jasan kompatibilnosni razlog bez tihog gubitka stanja.

## 15. Light / Dark / System i ikonice — P1 — dodatni zahtev korisnika

- [ ] THEME-01 Uvesti Light, Dark i System izbor; System prati promenu OS teme bez restarta i uz lokalno pamćenje preference.
- [ ] THEME-02 Ukloniti hardkodovane UI boje iz shell-a, panela, menija, editor statusa, popup-a i floating prozora u korist zajedničkih theme resursa.
- [ ] THEME-03 Tema obuhvata code syntax, selekciju, caret, diff tekst/podlogu, minimap, validation i hover/focus/disabled stanja.
- [ ] THEME-04 Posebno kontrolisati document canvas/paper i tekst: omogućiti tamni dokument ili svetli papir u tamnoj aplikaciji, bez promene EPUB-a.
- [ ] THEME-05 Originalni PDF ostaje veran skenu; opcioni noćni prikaz je display-only i ne menja PDF ili dokazni prikaz bez jasne indikacije.
- [ ] THEME-06 Povezati 92 isporučene geometrije sa stvarnim komandama; ne koristiti generisanu PNG tablu kao sprite.
- [ ] THEME-07 Isti SVG koristi `currentColor` ili vektorsku/alfa masku; Avalonia koristi `StreamGeometry` i dinamički Stroke brush. Nema duplih light/dark path fajlova.
- [ ] THEME-08 Za spoljašnji SVG/Image obezbediti renderer/masku ili koristiti native geometriju; ne pretpostaviti da nasleđuje parent foreground.
- [ ] THEME-09 Definisati normal/muted/selected/success/danger/warning/disabled brushes za obe teme; `themes.json` je početna specifikacija.
- [ ] THEME-10 Proveriti oba contact sheet-a i stvarne kontrole na 16/20/24 px, različitim DPI i OS high-contrast temi.
- [ ] THEME-11 Obezbediti najmanje 4.5:1 za normalni UI tekst i 3:1 za relevantne ikone/fokus prema stvarnoj podlozi; disabled stanje je odvojeno.
- [ ] THEME-12 Svaki status koristi oblik/tekst pored boje; svetli i tamni prikaz ne menjaju značenje Accept/Reject/Reviewed/Warning.
- [ ] THEME-13 Sačuvati brand logo kao poseban asset sa proverljivim kontrastom, ne maskirati semantičke ikonice logotipom.
- [ ] THEME-14 Dodati dark-mode ekvivalente ključnih aplikacijskih mokapova posle povezivanja theme resursa; trenutno su dostavljeni dark pregledi ikonica, ne dark runtime aplikacije.

## 16. Pristupačnost, lokalizacija i performanse — P1/P2

- [ ] QUALITY-01 Ribbon, meniji, dokument tabovi, statusni izbori i paneli dostupni su tastaturi sa vidljivim fokusom i logičnim redosledom.
- [ ] QUALITY-02 Ikone imaju smislen accessible name; tooltip nije jedini način razumevanja komande. Code/Split/Design najavljuje aktivni prikaz.
- [ ] QUALITY-03 Najave promene selekcije, problema i završenog Save-a ne spam-uju čitač ekrana pri svakom scroll-u ili kucanju.
- [ ] QUALITY-04 Podržati skaliranje fonta/DPI bez klipovanja sitnih statusnih kontrola; artwork može biti diskretan, hit area ostaje upotrebljiv.
- [ ] QUALITY-05 Centralizovati UI stringove za srpski/engleski i poštovati OS prečice Ctrl/Cmd bez menjanja jezika knjige.
- [ ] QUALITY-06 Dugačke putanje/naslovi imaju truncation i puni dostupni naziv, ne razvlače ribbon ili prekrivaju dokument.
- [ ] QUALITY-07 Učitavanje, paginacija, PDF render, diff i validacija imaju cancellation i progress; zastareli task ne prepisuje noviji rezultat.
- [ ] QUALITY-08 Veliki EPUB i skenirani PDF testirati za responsive scrolling, memoriju i čuvanje, uz objavljene merene budžete pre prihvatanja.
- [ ] QUALITY-09 Windows/Linux/macOS imaju jednako dostupne osnovne tokove, native file dijaloge i ponašanje floating prozora.
- [ ] QUALITY-10 Sve operacije nad knjigom ostaju lokalne; command search, ikone, preview i validacija ne zahtevaju mrežu za osnovni rad.

## Redosled isporuke i prihvatanje

1. **Osnova:** MODE, model lokacije, transakcije/undo, SAVE i VALID. Prvo dokazati
   bezbedan round-trip na postojećim primerima i knjizi sa fusnotama/stranicama.
2. **Shell i teme:** UI M08, WORK, THEME i integracija ikonica. Proveriti oba
   appearance-a i tastaturu pre širenja kontrola po svim ekranima.
3. **Editori:** DESIGN/FLOW i CODE linked split; zatim napredni EDIT/EPUB/FIND.
4. **Poređenje:** DIFF/REVIEW i PDF 3-way sa tačnim sidrima i ručnom verifikacijom.
5. **Završna provera:** podržane kombinacije ispod, performanse i cross-platform
   smoke testovi. Označiti pojedinačne stavke završenim samo uz dokaz u PR-u.

| Workflow | Obavezni dokaz prihvatanja |
|---|---|
| Edit · Design · Current HTML | Unos/formatiranje/fusnota → Code → Save → reopen → Export; očuvana struktura i Undo/Redo. |
| Edit · Design · Entire EPUB | Pages i Continuous kroz najmanje dva spine fajla; granice vidljive, izvoz ih ne dodaje u sadržaj. |
| Edit · Split | Source/Design selekcija i izmena u oba smera; privremeno nevažeći XHTML ne uništava validni model. |
| Compare · Design | Original/revizija ostaju poravnati po smislu pri različitim prelomima; reviewed nije izmena teksta. |
| Compare · Code | Inline/side-by-side i prelazak između fajlova; merge menja samo reviziju i ne upisuje diff dekoracije. |
| PDF 3-way | Tri puna panela, nezavisni zum, kalibracija numeričkog i nenumeričkog markera, nerešena mapa i ručna PDF provera. |
| Promena režima | Dirty draft, selekcija, aktivni dokument i undo sačuvani pri svakom podržanom prelasku. |
| Teme | Light/Dark/System, isti icon paths, čitljiv tekst/diff/caret, floating prozori i neizmenjen sadržaj izvoza. |
| Projekat i greške | Save/reopen starog i novog projekta, otkazan dijalog, nevažeći draft, neuspeo export i oporavak bez gubitka podataka. |

Novi testovi treba da štite ove ishode i očuvanje sadržaja. Vizuelno usaglašavanje
proveravati prema M08, a ne testovima koji samo ponavljaju strukturu kontrola.
