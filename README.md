# BookProof

C#/.NET desktop aplikacija za proveru AI obradenih OCR knjiga. Avalonia interfejs za Windows, Linux i macOS. Obrada knjiga i PDF-a je lokalna. Aplikacija ne poziva LLM i ne šalje knjige na server.

## Novi interfejs i status implementacije

**Novi native UI je podrazumevani interfejs aplikacije.** Pokretanje bez posebnih
argumenata otvara novi radni prostor; `--demo` u njega učitava demonstracione
knjige i PDF. Ribbon, editori, tabovi, inspektor i donji paneli razvijaju se u tom
istom interfejsu. Prvi UI commit je postavio sve UX elemente, a akcije se povezuju
jedna po jedna kroz feature komite.

[Katalog mokapova](docs/design/README.md) određuje vizuelni smer, a
[TODO feature set](docs/design/FEATURES.md) prati preostali rad. Završene stavke
uklanjaju se iz aktivne liste i beleže sa dokazima u
[COMPLETED.md](docs/design/COMPLETED.md). Prisustvo UX komande nije samo po sebi
potvrda da je njena funkcionalnost završena.

[BookProof Outline](src/BookProof.App/Assets/Icons/README.md) sadrži 92 SVG
ikonice, Avalonia geometrije i svetli/tamni pregled zajedničkog seta.
`--mockup compare|edit|split|code|pdf` ostaje razvojna alatka za izolovane
vizuelne provere bez akcija nad knjigom; nije potreban za korišćenje novog UI-ja.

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

## Preuzimanje i buildovi

GitHub Actions workflow **Build desktop apps** pri svakom push-u, pull request-u i ručnom pokretanju prvo proverava aplikaciju i testove, pa gradi sve podržane desktop pakete:

| Sistem | Arhitekture | Format |
| --- | --- | --- |
| Windows | x64, ARM64, x86 | ZIP sa `BookProof.exe` i `BookProof.cmd` |
| Linux (glibc) | x64, ARM64 | tar.gz sa izvršnim `BookProof` i `BookProof.sh` |
| macOS | Intel x64, Apple Silicon ARM64 | ZIP sa `BookProof.app` i `BookProof.sh` |

Paketi su **self-contained**: .NET Runtime i SDK nisu potrebni na korisničkom računaru. Arhivu prvo u celosti raspakovati. `samples/`, licence i uputstvo `START-HERE.txt` su uključeni. Svaki paket ima SHA-256 kontrolnu sumu.

**Novi GUI je u verziji 0.3.0.** Arhive verzije 0.2 sadrže prethodni UI.
Za novi UI preuzeti artefakt uspešnog **main** builda verzije **0.3.0**;
stara preuzeta arhiva se ne ažurira git push-om.

Za razvojne buildove otvoriti **Actions → Build desktop apps → uspešan run → Artifacts** i preuzeti paket za svoj sistem. Actions artefakti se čuvaju 30 dana i zahtevaju pristup repozitorijumu. Tag oblika `v0.3.0` pokreće iste buildove i objavljuje sve arhive i kontrolne sume na GitHub **Releases**, gde ostaju dostupne i nakon isteka Actions artefakata. Release se objavljuje tek kad testovi i svih sedam buildova prođu.

Na Windowsu pokrenuti `BookProof.exe` ili `BookProof.cmd`; na Linuxu `./BookProof.sh`; na macOS-u otvoriti `BookProof.app` ili pokrenuti `./BookProof.sh`. Argument `--demo` učitava primere. Linux zahteva grafički desktop sa X11/XWayland i fontconfig/X11 sistemskim bibliotekama. macOS paketi nisu potpisani niti notarizovani. Buildovi za druge arhitekture mogu da se kompajliraju sa jednog računara, ali izvršavanje treba proveriti na ciljnom sistemu.

Za lokalno izdavanje:

```sh
sh scripts/publish.sh linux-x64
python3 scripts/package.py --runtime linux-x64 --publish-dir artifacts/linux-x64
```

Na Windowsu može i `./scripts/publish.ps1 -Runtime win-arm64`, pa `python scripts/package.py --runtime win-arm64 --publish-dir artifacts/win-arm64`. Python 3.11+ je potreban samo za pakovanje, ne za rad aplikacije.

## Rad u novom interfejsu

**File** otvara original, reviziju i projekat. Jedna revizija može se uređivati bez
originala; **View → Mode** menja Edit/Compare. **Code / Split / Design** u lokalnom
statusu ispod dokumenta odnosi se na aktivni EPUB izvor. **View → Presentation**
bira Pages/Continuous i Current HTML/Entire EPUB; lenjir nije obavezna traka.

U Design prikazu dvostruki klik otvara uređivanje pasusa. Source i Design koriste
zajedničke nacrte; `Ctrl+Enter`/`Cmd+Enter` primenjuje validne nacrte. Neispravan
source ostaje nacrt uz poslednji validan preview. **Save** čuva projekat,
**Export EPUB** izvozi novu reviziju prema aktivnom validacionom profilu.
**View → Theme** bira Light/Dark/System.

Changes i Correction prate izabranu izmenu. Mark reviewed/Mark pending menja samo
review stanje, a Apply & next primenjuje korekciju pre prelaska. Neizmenjeni EPUB
resursi i read-only original ostaju sačuvani. Zatvaranje i zamena ulaza pitaju za
čuvanje, odbacivanje ili odustajanje kad postoje izmene.

[Pun backlog](docs/design/FEATURES.md) je autoritativan za preostale funkcije,
uključujući dalju migraciju docking-a, PDF tokova, naprednog formatiranja i
inspektora. [Raniji tokovi i jezgrena semantika](docs/LEGACY-WORKFLOWS.md) čuvaju
opis prethodnog UI-ja tokom migracije.

## Provere i arhitektura

```sh
dotnet build BookProof.slnx -m:1
dotnet run --project tests/BookProof.Tests
dotnet run --project tests/BookProof.App.Tests
python3 -m unittest discover -s tests/packaging -v
dotnet run --project tests/BookProof.Tests -- "/path/to/Kant.epub"
```

Test runner proverava razlike nezavisne od markup-a, Unicode, inline granice reči, crtice, fusnote i njihovo premeštanje, pokvarene veze, skrivene sadržaje, ručne korekcije, putanje arhive, projektni round-trip i kalibraciju PDF-a. Dodatni test sa dostavljenim Kantovim EPUB-om proverava 80 referenci, 80 tela fusnota i 393 oznake stranica, kao i očuvanje svih neizmenjenih resursa.

`BookProof.Core` sadrži parser, tekstualnu projekciju sa vezom do DOM čvorova, DiffPlex adapter, korekcije, inspektor, mapiranje stranica i projektni format. `BookProof.App` sadrži Avalonia GUI, nativni tekstualni prikaz i PDFium/Skia rasterizaciju. Interfejs i logika su u C# i XAML-u; nema Electron-a, web servera ni JavaScript aplikacije u omotaču.

## Zavisnosti

Avalonia 12.1.5, AngleSharp 1.10.0, AngleSharp.Css 1.4.0, DiffPlex 1.9.0, PDFtoImage 5.2.0, PDFium 152.0.7961 i tranzitivne SkiaSharp/HarfBuzz biblioteke. PDFtoImage 5.2 koristi SkiaSharp 3 ABI, kompatibilan sa ovom verzijom Avalonia-e; PDFium je zasebno pinovan na noviju verziju. Font za tekst knjige je ugrađeni DejaVu Serif. Pregled licenci je u `THIRD-PARTY-NOTICES.md`.
