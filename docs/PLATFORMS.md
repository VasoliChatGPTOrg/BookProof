# Platform behavior

BookProof ships one Avalonia workspace for Windows, Linux and macOS
(`win-x64`, `win-arm64`, `win-x86`, `linux-x64`, `linux-arm64`, `osx-x64` and
`osx-arm64`). The core workflows (open, edit, compare, review, validate, save
and export) use the same commands, panels and project format everywhere. The
platform-specific parts are kept small and named here.

## Runtime requirements

Every package bundles the .NET 11 runtime, which sets the oldest processor and operating system
BookProof starts on. .NET 11 raised the x86 and x64 instruction baseline from x86-64-v1 to
x86-64-v2 (SSE4.2 and POPCNT) on Windows, Linux and macOS, so processors older than Intel Nehalem
or AMD Bulldozer stop at launch with "The current CPU is missing one or more of the baseline
instruction sets". Windows ARM64 needs Armv8.0-A with LSE atomics; Linux ARM64 and Apple silicon
keep their earlier baseline. The supported systems are those of the .NET 11 support matrix:
Windows 10 LTSC (1607, 1809 and 21H2), Windows 11 25H2 and later (24H2 Enterprise and LTSC),
macOS 15 and later, and glibc distributions such as Ubuntu 22.04, Debian 13 and RHEL 8 and later.
These are the systems .NET 10 supported, except the Windows 11 releases already out of servicing. All seven
runtimes keep shipping; x86 Windows remains supported by .NET 11.

## Conventions

- **Command key.** Shortcuts written with the command key use Ctrl on Windows
  and Linux and Cmd on macOS (`ShortcutConvention`). Catalog text names
  shortcuts through that convention rather than a fixed modifier.
- **Search.** The top-row search and double Shift open Search Everywhere on
  all categories. Command search opens on Actions with Ctrl+Shift+P or Ctrl+Q on
  Windows and Linux, and Cmd+Shift+P on macOS, where Cmd+Q stays the system
  Quit. Ctrl/Cmd+F is the active document's Find.
- **File dialogs.** Open and save use the window's native storage provider
  (Windows common dialogs, GTK or the desktop portal on Linux, NSOpenPanel and
  NSSavePanel on macOS). Save dialogs suggest a name and the format's default
  extension. When a dialog returns a name without that extension, BookProof adds
  it unless a file with the extended name already exists; in that case it keeps
  the name the dialog confirmed, so no unconfirmed file is replaced.
- **Floating tool windows.** A floated panel is a window owned by its
  workspace: it stays above and with that window and does not add a taskbar
  entry. Closing it redocks the panel, and saved positions are restored inside
  the current monitors' work areas.
- **Crash and error reports.** Reports are written beside the executable on
  Windows and Linux and beside `BookProof.app` on macOS, with the user data and
  temporary folders as fallbacks (see [CRASH-REPORTS.md](CRASH-REPORTS.md)).

## Verification

- **Linux:** every build runs the Release build, formatting, clone checks, and
  the complete Core, GUI (headless Avalonia), packaging and CI policy suites,
  then publishes and verifies the `linux-x64` distribution's dependencies.
- **Windows:** every build publishes the Windows packages on the Windows runner
  and starts the standalone `win-x64` and `win-x86` executables in a separate
  folder with `--verify-distribution`, which checks the version metadata,
  single-file layout and crash-report location.
- **macOS:** both macOS packages are unsigned application bundles. First run
  `BookProof.sh` in Terminal: it verifies the SHA-256 manifest of the final app's
  files, including managed/native binaries and `Info.plist`. For a quarantined
  download, it asks before removing quarantine from that app
  bundle. Declining, a noninteractive launch or an integrity failure keeps the
  app blocked. Later launches use the approved copy without another prompt.
  Developer ID signing and Apple notarization remain required for releases that
  open without first-launch approval.

  The manually dispatched **Verify macOS release launch** workflow downloads an
  exact published tag and checks its SHA-256 on native Intel and ARM64 runners.
  It exercises refusal of altered bundle metadata, a quarantined noninteractive refusal,
  explicit consent, native `--verify-distribution`, bundle/managed versions,
  crash-report paths, repeated launch and the normal Launch Services app entry.
  The Linux packaging suite uses the real `shasum` to check file integrity and
  substitutes only the macOS platform/quarantine tools. The embedded .NET apphost
  signature predates the generated bundle and cannot establish its resource seal;
  it is not the launcher's file-integrity gate. Native dialogs, Cmd shortcuts and floating
  windows retain their separate manual platform checks in #63.

## Browser, Android and iOS

The same workspace runs where there are no native windows. `src/BookProof.SingleView` compiles the
application's own sources a second time with its own `Window` type (`SingleViewWindow.cs`): the
workspace fills the platform's one view, and dialogs and floating tool windows open as in-app
layers of `SingleViewHost`, a modal one above a scrim. A surface whose minimum size exceeds the
view is laid out at that minimum and scaled down. The desktop application keeps the native window
and differs in three seams only: `App.Desktop.cs` (lifetime and window chrome), `Pdf/PdfRasterizer.cs`
(native PDF calls) and the platform attributes in `AssemblyInfo.cs`.

| Target | Head project | State on 2 December 2026 |
|---|---|---|
| Browser (WebAssembly) | `src/BookProof.Browser` | Built, smoke-tested in Chromium and published by every tested main build; live at <https://vasolichatgptorg.github.io/BookProof/app/> (`?demo` opens the sample book) |
| Android 12+ (arm64, x64) | `src/BookProof.Android` | A debug-signed APK builds in the mobile workflow; not yet run on an emulator or device |
| iOS and iPadOS 17.0+ | `src/BookProof.iOS` | The simulator build passes on GitHub. PDFium 160.0.8193 requires iOS 17. Simulator launch and signed device execution remain in #518. |
| HarmonyOS NEXT / OpenHarmony | none | Blocked, see [#401](https://github.com/VasoliChatGPTOrg/BookProof/issues/401); never part of default builds |

### What differs from the desktop

- **Documents stay local.** The browser site is static files; it makes no request outside its own
  origin and has no server component. The smoke test fails on any cross-origin request.
- **PDF scans.** Android and iOS use the native renderer. The browser has no synchronous PDF
  renderer yet: loading a scan is refused with a localized message and the demo opens without its
  scan. Compare against a scan needs the desktop or a mobile application until that is implemented.
- **Windows and docking.** There is one view, so floating tool windows are in-app panels and the
  workspace draws no minimize, maximize or close buttons.
- **Size.** The browser and Android builds do not trim the application's own assemblies because
  preferences and some bindings use reflection. The site is about 55 MB
  uncompressed and 21 MB as a ZIP.
- **Phones.** The workspace is scaled to fit a narrow screen. That keeps every command reachable
  but is not yet a touch-first layout.
- **Source and licence.** The published site carries `LICENSE.txt`, `THIRD-PARTY-NOTICES.md` and
  `SOURCE.txt` with the exact source commit, as AGPL-3.0 requires for network use.

### Building and checking

```sh
dotnet workload install wasm-tools
python3 scripts/publish_browser.py --output artifacts/browser      # static site and versioned ZIP
python3 -m http.server --directory artifacts/browser/site          # then open http://localhost:8000/?demo
npm ci --prefix tests/browser                                      # the pinned Playwright and fflate
node tests/browser/smoke.mjs artifacts/browser/site
dotnet run --project tests/BookProof.SingleView.Tests -c Release   # headless single-view checks
```

The browser smoke test serves the site under `/BookProof/app/`, as GitHub Pages does, and fails on
runtime errors, failed or cross-origin requests, a blank canvas or an unresponsive application menu.
It also uses the browser picker to open a local EPUB, type and undo a draft edit, export the
committed text as an EPUB download, and reopen it in a fresh workspace. The workflow checks that
file bytes do not leave the browser, exercises touch input and theme switching, and records a
separate result for each installed Playwright engine. Engines unavailable on the runner are
reported as skipped. Chromium records V8 heap and backing-storage use before opening a larger EPUB
and after its title appears in the workspace. The `smoke.json` artifact records those counters
and both the compressed and uncompressed fixture sizes.

[Build 728](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47077808634/job/144181099963)
passed the document workflow in Chromium, Firefox and WebKit, plus four viewport checks.
In Chromium the 41-chapter fixture measured 56,420 bytes compressed and 10,571,367 bytes
uncompressed. The reported V8 heap was 10 MiB before opening and 11 MiB when the book
title appeared. Backing storage was 1 MiB at both samples. The values are rounded V8
counters for the page and its backing storage. Renderer process memory and native allocations
are outside these counters.

[Build 742](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47129890826/job/144367960432)
also verified the 41-chapter EPUB download in Chromium, Firefox and WebKit. The smoke test
waits for the large book's title to paint before starting the export, then compares every
archive entry with the input. Each browser downloaded an 86,754-byte EPUB with identical
uncompressed entry contents and no upload requests.

The large export then opens the downloaded copy in a fresh workspace, and `smoke.json` records
how long the download took (`largeExportMs`). The browser runs .NET on its only thread, so work
that a desktop build moves to the thread pool still holds the page there. The status bar's position
lookup used to rebuild the navigation map during the export's own refresh. For the 41-chapter fixture
that rebuild reparsed every document, took 11 to 14 seconds and grew the managed heap from about 200
to 800 MiB, and the download waited behind it. Position lookups now wait until a file write ends.
In local Chromium the same download takes about 3 seconds.


`dotnet publish src/BookProof.Android -c Release` needs
the `android` workload (37.2 for SDK 11.0.100), a JDK (the workflow installs Microsoft OpenJDK 21) and the
Android SDK; `dotnet build src/BookProof.iOS`
needs macOS with Xcode 27.2, the version the `ios` workload (SDK 27.2) is built for, and a device build
additionally needs the owner's signing identity. The mobile workflow builds the simulator app on GitHub's
standard `xcode-27` image with Xcode 27.2 selected, so no Xcode version check is skipped.
