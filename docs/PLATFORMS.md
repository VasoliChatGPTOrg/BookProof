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
  the current monitors' work areas. The window of a document behaves the same way.
- **Window sizes.** The main window starts no larger than the screen. A dialog has
  a size of its own and is never larger than the screen, also at 200 %.
- **Files of the user.** Preferences, recovery versions and spare reports lie in
  `BookProof` in the folder of the system for the data of programs:
  `%LOCALAPPDATA%`, `~/.local/share` or `$XDG_DATA_HOME`, and
  `~/Library/Application Support`. A folder that a new account does not have yet
  is created (`UserData`).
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
  it is not the launcher's file-integrity gate.
- **Native desktop check (#63).** `scripts/native-desktop.cjs` starts the program with
  an empty profile, drives it with the keyboard and asks the system about its windows:
  the main window on the screen, a floated panel and document, the open and save
  dialogs of the system, which window has the keyboard after each of them, and the
  content of the saved project. Then it kills the program with a text that nobody
  saved. The next start must offer that text, and a save must bring it into the
  project. It refuses a Windows profile that already exists and
  ends only its own program. Linux needs `xdotool`, `wmctrl` and a window manager.
  The checks pass on Linux with Openbox. Windows and macOS have the same steps. Their
  parts have run against stand-ins for PowerShell's and System Events' functions, not
  yet on the systems themselves. On macOS a file dialog is a sheet, and the script
  cannot ask for the owner of a window or its entry in the Dock.
- **Known limit on Linux.** Without the file-chooser portal, the open and save dialogs
  are those of GTK in the program itself. A window manager that protects the keyboard
  (Metacity) can open the second one without it. The reader then has to click on the
  dialog. This comes from the user time that Avalonia's GTK dialog keeps.

## Credential storage

Secrets the reader enters, such as a Zotero web API key (#603), are kept only through `ICredentialStore`
(`src/BookProof.Zotero/CredentialStore.cs`). `StudioRuntime` registers the store that
`PlatformCredentialStores.Create()` chooses (`src/BookProof.Zotero.Desktop`); creating it asks the platform
nothing. Every secret is named `BookProof/<service>/<account>`, so a store reads, replaces and removes only BookProof's
own entries and no provider or account reads another's. A secret is never written to a project, an EPUB, a workspace
export, a preference file, a log, a crash report or a message, and no store falls back to weaker storage: where none is
available the key lasts until BookProof closes and the dialog says so.

| Platform | Store | Mechanism | Runtime evidence |
|---|---|---|---|
| Windows | Credential Manager (DPAPI-protected generic credential, this computer only, not roaming) | P/Invoke `CredReadW`, `CredWriteW`, `CredDeleteW` in advapi32 | Windows x64 packaging requires one passing native round trip |
| macOS | Default (login) Keychain, generic password | P/Invoke Security framework `SecKeychain*GenericPassword` | The round trip below runs in the macOS job of the package. macOS may ask to allow access; a refusal is reported |
| Linux | Secret Service (GNOME Keyring, KWallet, KeePassXC …) | libsecret's `secret-tool` client; the secret travels on its standard streams, never in arguments | The round trip below passed with GNOME Keyring 46.1 and `secret-tool` 0.21.4. Available only when `secret-tool` is in `/usr/bin`, `/bin` or `/usr/local/bin` and a Secret Service answers on the session bus |
| Browser, Android, iOS | none | `UnavailableCredentialStore` (`src/BookProof.SingleView/Startup`) | Session-only by construction; the Zotero web API is desktop-only |

No new package or native library is needed: the Windows and macOS stores call system libraries, and the Linux store
runs the system's `secret-tool` rather than speaking D-Bus through Tmds.DBus.Protocol, which stays a transitive
package owned by Avalonia.FreeDesktop. On Linux the store asks the Secret Service once per session whether it
answers, with a lookup of an item nobody stores, which reads no secret and shows no prompt; a request that waits for an
unlock prompt is stopped after two minutes or when cancelled.

**Startup policy.** BookProof contacts neither the store nor the network at startup. The preference file
`zotero-web.json` records only whether the reader chose to remember the key. When they did, the ribbon says a key is
remembered, and the key is read from the store and sent to Zotero first when the reader chooses Refresh. A store that
refuses to give it is reported and nothing is sent.

**Round trip through the real store (#687).** `DesktopStoreSuite.StoreOfThisSystem` asks the store that
`PlatformCredentialStores.Create()` chooses to keep, replace and remove a secret, reads it with a second store as after a
restart, and checks that another account keeps its own. It works under two accounts with random names and removes both.
The test checks which provider the factory selected on each desktop platform before it checks availability.
Selecting a session-only fallback fails the test. Windows and macOS call their native stores directly and a refusal
fails the round trip. A missing Secret Service can skip the Linux module check with `SecretServiceMissing` because
no keyring is installed in the module job. The Linux x64 packaging job runs the same check on a private D-Bus session
with an isolated GNOME Keyring and requires one passing result before publishing the executable.
On 23 December 2026 it passed on Ubuntu 24.04 against GNOME Keyring 46.1 on a private
session bus, with the keyring and `secret-tool` unpacked into a scratch folder.

Everything around the store is specified without a system: the process handling of the Secret Service store against a
fake `secret-tool` (`DesktopStoreSuite`), and what the connection does with a store that is available, missing or refuses
against an in-memory one (`ReferenceChecks.ZoteroWebCredentials`).

## Printing (#418)

Print sends a printer the PDF that Export PDF would write: the pages or sheet sides the preview shows, or the part of them
that the output range names. Every platform prints that one PDF, so a printer never gets another layout than the preview.

| Platform | Through | What is asked where |
| --- | --- | --- |
| Linux, macOS | The CUPS programs `lp`, `lpstat` and `lpoptions` in `/usr/bin`, without a shell; the PDF goes to standard input, so no copy of the book stays on the disk | BookProof's print dialog |
| Windows | The Windows spooler and the printer's driver; PDFium draws each page on the printer's own drawing surface | BookProof's print dialog |
| Browser | The browser's PDF viewer and its print dialog, or a new tab with the PDF where a page cannot print it | The browser's print dialog |
| Android, iOS | None: these builds have no print engine | — |

The dialog offers what the driver of the chosen printer reports: its papers, whether it takes any size and whether it turns
the paper. It starts with the profile's copies and duplex, and says when the pages are larger or smaller than the paper, when the
printer leaves a wider edge blank than the profile's printer margin counts on, and when the paper has to be turned by hand. CUPS does
not report the blank edge, so the dialog says nothing of it there. Where no printer is installed the dialog leads to Export PDF.

While a job is laid out or sent, the status line names it and offers to cancel it. A job that a spooler has accepted is canceled
in the system's print queue.

**What is verified.** No printer was available where this was developed. The CUPS route is specified against stand-ins for its
programs (`PrintModelSuite.Printing`): the listed printers and papers, the exact arguments, the bytes of the PDF, a refusal, and a
queue that does not answer. The Windows route is specified up to the driver (`PrintingTests`): the place, size and turn of a page on the
paper, the driver settings and the order of the pages; the calls into the spooler and the driver have not run on Windows with a
printer. The browser route is checked by the browser smoke test up to the PDF that the browser receives.

## Browser, Android and iOS

The same workspace runs where there are no native windows. `src/BookProof.SingleView` compiles the
application's own sources a second time with its own `Window` type (`SingleViewWindow.cs`): the
workspace fills the platform's one view, and dialogs and floating tool windows open as in-app
layers of `SingleViewHost`, a modal one above a scrim. A surface whose minimum size exceeds the
view is laid out at that minimum and scaled down. The desktop application keeps the native window
and differs in two seams only: `App.Desktop.cs` (lifetime and window chrome) and the platform attributes
in `AssemblyInfo.cs`. Every head, the browser included, reads and renders PDF scans through the same
`Pdf/PdfRasterizer.cs` (#572).

| Target | Head project | State on 2 December 2026 |
|---|---|---|
| Browser (WebAssembly) | `src/BookProof.Browser` | Built and smoke-tested by every full server run; a release run from main publishes it. Live at <https://vasolichatgptorg.github.io/BookProof/app/> (`?demo` opens the sample book and its scan) |
| Android 12+ (arm64, x64) | `src/BookProof.Android` | The mobile workflow builds a debug-signed APK and checks startup on Android 12 AOSP (#575). |
| iOS and iPadOS 17.0+ | `src/BookProof.iOS` | The simulator build passes on GitHub. PDFium 160.0.8193 requires iOS 17. The mobile workflow checks simulator startup on both form factors (#575); signed device execution remains in #518. |
| HarmonyOS NEXT / OpenHarmony | none | Blocked, see [#571](https://github.com/VasoliChatGPTOrg/BookProof/issues/571) (first filed as #401); never part of default builds |

### What differs from the desktop

- **Documents stay local.** The browser site is static files; it makes no request outside its own
  origin and has no server component. The smoke test fails on any cross-origin request.
- **PDF scans.** Every head renders scans with PDFium through PDFtoImage. The browser links PDFium's
  WebAssembly archive (`Sungaila.PDFium.BlazorWebAssembly`, built for the .NET 11 Emscripten toolchain)
  into `dotnet.native.wasm`, so a scan is read, rendered and its text layer read inside the tab and the
  demo opens with its scan. The browser runs .NET on one thread, so rendering a page holds the page for
  about a second; see [PDF scans in the browser](#pdf-scans-in-the-browser-572) for the memory limits.
- **Print (#567).** The browser build carries the PeachPDF print engine and lays out and writes PDFs in the tab.
  A browser exposes no installed fonts, so the head bundles DejaVu Serif and hands it to the engine: CSS generic
  families and the engine's default family fall back to it. The engine adds about 10.5 MB of WebAssembly
  (about 4.6 MB Brotli) and passes the fully trimmed publish. Android and iOS keep the print inspector without
  the engine (#700, #647) and say that print needs the desktop. Print hands the PDF to the browser, see
  [Printing](#printing-418).
- **Picked files (#575).** The pickers of Android and iOS give documents, not paths. Each chosen document gets a working copy in
  the application's own folder (`PickedDocuments`). Commands read and write the copy, and a save then goes into the document. The
  application asks the system to keep the access, so a remembered project opens and saves again after a restart. Where the
  system refuses, the last copy opens and saving says why it asks for a new place. 32 copies are kept.
- **Windows and docking.** There is one view, so floating tool windows are in-app panels and the
  workspace draws no minimize, maximize or close buttons.
- **Safe area (#651).** The view reaches behind the status bar, a camera cutout and the home indicator, and
  continues the workspace's colour there. The workspace and its dialogs stay inside the safe area that the
  platform reports and follow it when the device turns. The headless checks set that area themselves; the
  screenshots of the iOS and Android smoke jobs show the real one.
- **Size.** The browser build is fully trimmed (`TrimMode=full`, #576), the application's own
  assemblies included and none rooted by hand: JSON goes through generated serializer contexts,
  `StudioOptions` through the configuration binding generator and AXAML bindings are compiled.
  With warnings as errors, any trim warning fails the publish. Android and Release iOS simulator
  builds trim assemblies that opt in (`TrimMode=partial`). The iOS simulator keeps all assemblies
  outside Release (`TrimMode=copy`). Neither mobile head has verified full trimming.
  All three heads keep the messages of .NET (`UseSystemResourceKeys=false`, #521), because the interface translates the
  reasons of errors from them. The WebAssembly and Android SDKs would replace the messages by keys. The build grows by
  these texts, which has not been measured, and the default of the iOS SDK has not been checked.
- **A new Android activity (#518).** The activity stays when the person turns the device or changes the language, the
  font size or the display size of the system. For other changes, such as new colours of the system, Android destroys the
  activity and creates another one. The new activity shows the view of the old one, so the workspace keeps its drafts,
  reading positions and undo history. A paragraph that was open for editing in Design is closed.
- **Leaving the screen (#518).** A phone may end an application in the background without a word. The workspace writes
  its recovery version when the application leaves the screen instead of 15 seconds after the last edit, and iOS is
  asked for the time to finish the file. The next start offers that version. The memory that is no longer used then goes
  back to the system, because Android ends the largest application in the background first.
- **Touch layouts (#573).** The view chooses a form factor from its size and input
  (`Shell/WorkspaceFormFactor.cs`): a touch screen is a tablet, a view narrower than 600 DIP (or a touch
  screen whose shorter side is) is a phone, and the desktop browser without touch keeps the desktop layout.
  Android and iOS count as touch from the start, the browser from its first touch. Tablets and phones
  replace layout metrics (`Studio.Layout.TouchMetrics`, and `Studio.Layout.PhoneMetrics` on a phone; the
  shared theme and every module state the values of their own metrics) and mark their windows
  `studio-touch`, so the same StudioWindow, ribbon and dialogs get 40 DIP targets. A phone in portrait is laid out at 100 %: the
  ribbon moves groups that do not fit into **More groups**, one tool panel is shown at a time, the
  status bar stacks its segments, and the title row keeps Undo while Redo (History panel) and Save
  (application menu) stay reachable elsewhere. A phone in landscape keeps the phone metrics but is
  scaled to the 560 DIP phone minimum height.
- **Selecting and scrolling by touch (#573).** A tap places the caret. A hold or a double tap selects a word in
  Code, in Design and in the original, and the handles at its ends extend the selection. A hold also opens the
  context menu, and in Design it opens the paragraph with the word selected. A finger that moves over the text
  scrolls the document, also over a paragraph that is open for editing, and two fingers zoom it.
  A held row of a list or a tree is selected before its menu opens (`RowMenus`).
  `TouchSelection` in `BookProof.UI` owns these gestures and the handles; Code and the text that Design only
  displays adapt it, and an open paragraph has the handles of the platform's own text box.
- **On-screen keyboard (#573).** The workspace takes the height that a docked keyboard covers from itself and keeps
  its scale, so the text does not change its size under the typing. The Android activity
  (`SoftInput.AdjustNothing`) and the page of the browser build (`virtualKeyboard.overlaysContent`) turn off the
  resizing of the system, which would take the same height again. While less than 720 DIP are left
  (`Studio.Layout.Workspace.FoldBelow`), the ribbon shows its tabs alone, and the book tabs, the bottom tools and the status bar
  fold. A ribbon or a tool that has the focus stays, a command that asks for a tool unfolds it, nothing of this is
  saved, and everything returns with the height. The text scrolls until its caret stands above the keyboard.
  A dialog stays above it too and gives the focus back to the text when it closes. A keyboard that floats takes
  no height. Code asks the keyboard for no capitals or suggestions. Avalonia learns about the keyboard of a
  browser only from `navigator.virtualKeyboard`, which only Chromium offers.
- **How touch is verified (#573).** `tests/BookProof.SingleView.Tests` renders the layouts headless and reports
  taps, holds, slides and the rectangle of a keyboard as a platform does. The modules check their own part of it.
  A real finger, the keyboard of a device and its animation need a device or an emulator.
- **Credentials.** No single-view head keeps a secret across sessions (see
  [Credential storage](#credential-storage)); the Zotero web API commands are desktop-only as well.
- **Source and licence.** The published site carries `LICENSE.txt`, `THIRD-PARTY-NOTICES.md` and
  `SOURCE.txt` with the exact source commit, as AGPL-3.0 requires for network use.

### Building and checking

```sh
dotnet workload install wasm-tools
dotnet publish src/BookProof.Browser -c Release -o artifacts/browser/publish
dotnet msbuild build/Browser.proj                                 # static site and versioned ZIP
npm ci --prefix tests/browser                                      # the pinned Playwright and fflate
node tests/browser/smoke.mjs artifacts/browser/site
dotnet test tests/BookProof.SingleView.Tests -c Release   # headless single-view checks
```

The Linux browser job pulls the official Playwright image during WebAssembly publishing.
When updating Playwright, match the locked version and verify the MCR image digest in build.yml.
The container only needs loopback networking and writes captures to artifacts/browser-smoke.
If the pull fails or exceeds four minutes, the runner installs the browsers directly.
Smoke test failures always fail the job.

Set `BOOKPROOF_SINGLE_VIEW_CAPTURES` to an absolute directory to keep the PNG files, control trees and manifest.
The Linux job also runs separate tests with Lexicon, Publishing, References and Zotero omitted one at a time.

The Android mobile job installs the built APK on an Android 12 x64 AOSP emulator without Google Play services.
It checks that BookProof starts and stays in the foreground. The workspace screenshot and log are published as
`BookProof-android-emulator-smoke`.
`BOOKPROOF_ANDROID_IMAGE` names another image (#518), for example `system-images;android-36;google_apis_ps16k;x86_64` for
Android 16 with memory pages of 16 KB. The script refuses an emulator with another API level or page size. At the end
`scripts/mobile-package.cjs` reads the package itself; see [store submission readiness](#store-submission-readiness-518).

The iOS build stores the arm64 simulator app in `simulator.tar` to preserve executable permissions and symlinks.
Separate runners install the same build on an iPhone and an iPad from the newest available iOS runtimes.
Each launches with `--smoke`, checks that the app remains running, and publishes the model, runtime, screenshot
and diagnostics as `BookProof-ios-simulator-smoke-iPhone` or `BookProof-ios-simulator-smoke-iPad`.
`BOOKPROOF_IOS_RUNTIME` (for example `17.5`) asks for one iOS version instead (#518). `scripts/ios-runtime.cjs` downloads its
runtime with `xcodebuild` when the image has none, and a newer simulator cannot stand in for it.
Both must pass. Signed device builds remain open in #575.

Both platforms start the application with an explicit smoke argument, which opens the demo and then runs
`src/BookProof.SingleView/Startup/PackagedWorkflow.cs` inside the installed application. It types into the chapter
through the editor's text input event, checks that the reason for an unclosed tag names the tag, exports an EPUB,
reads it back, opens it in the workspace, opens a scan and checks that the rendered page has ink. It uses the
bundled samples and its own files in the application's temporary folder. No ordinary start reaches it. Each step
writes `BookProof smoke passed: <step>: …`. The last line is `BookProof smoke completed.` or `BookProof smoke
failed: <step>: <reason>`. The jobs keep it as `workflow.txt`, the iOS jobs with `exported.epub`. The headless
single-view suite runs the same class. It does not use the on-screen keyboard.
A check that does not end reports `failed:` itself after its time limit, with the step and the unfinished work.

Two more checks follow (#575, acceptance 3). `PackagedFiles.cs` saves the demo as a project, saves it again, exports it and opens the
export through the real pickers of the system, and leaves an edit without a save. The process is ended, and `PackagedRestart.cs`
has to find the chosen appearance, the offered edit and the document of the project. On Android `smoke_android.sh` reads the window
of the picker and taps. On iOS `simctl` has no taps, so `smoke-ios.cjs` starts the small Xcode test in `tests/ios-pickers`. New evidence:
`files.txt`, `restart.txt`, and pictures of the pickers or `pickers.log`.

### Android without Google services and on Chinese devices (#399)

BookProof uses no Google Play service, Google login or Google file provider. The same APK is meant for every
Android 12+ device; there is no build of its own for a manufacturer.

| System | State on 27 December 2026 |
|---|---|
| Android 12 AOSP, x64 emulator without Google Play services | Run 2742 passed demo startup, editing, export, native file pickers, restart and recovery (#575) |
| Xiaomi MIUI and HyperOS | Untested, no device |
| Oppo ColorOS, OnePlus OxygenOS and ColorOS | Untested, no device |
| Vivo OriginOS and Funtouch OS | Untested, no device |
| Honor MagicOS | Untested, no device |
| Huawei EMUI and HarmonyOS releases that still run an APK | Untested, no device |
| HarmonyOS NEXT and OpenHarmony | The APK does not run there. A native port is blocked (#571); the browser build is untested there |

A result for a device belongs in #707 with its model, system version and build number.

#### The same check on a connected phone or tablet (#707)

`BOOKPROOF_ANDROID_DEVICE` names a connected device, and `smoke_android.sh` runs the workflow of the emulator there: start, edit, export,
file pickers and restart. It needs Bash and the platform tools of the Android SDK, and on macOS also GNU coreutils.

1. On the device, turn on **Developer options** and **USB debugging**, connect it and allow the computer. Xiaomi, Oppo and Vivo also ask
   for **Install via USB**.
2. `adb devices` prints the name of the device.
3. Run the check with that name and the signed APK of a build:

   ```bash
   BOOKPROOF_ANDROID_DEVICE=<name> scripts/smoke_android.sh BookProof.apk device-report
   ```

4. Keep the device unlocked. Three times the check asks for a tap in a file picker: save the project, save the EPUB, open that EPUB.

The check refuses a device on which BookProof is already installed, because it would change the work there, and removes the application at
the end. The two saved files stay in the folder that was chosen. The report names the manufacturer, model, system and build. It has no
picture of the pickers and no log of other applications. No device has run it yet; its steps are tested with simulated commands.

### The published browser site on 23 December 2026 (#399)

The site served version 0.3.0.785 of 6 December (`628b4c82c`, stated in its `SOURCE.txt`), not today's main. The
document workflow of that commit ran against the live address in local Chromium: an EPUB was opened, edited, undone,
exported and reopened, and the 41-chapter book came back as an 86,754-byte EPUB. At 1440 × 900, on an iPad Pro 11 in
both orientations and on a Pixel 7, each as emulated by Playwright, the demo started and the application menu opened
by click or tap. Each visit made 232 requests, all `GET` to the site's own origin and without a body. On the phone,
texts of the status bar overlap in that version; #573 corrected this later. The next release run brings the site to
the state of main.

### Mobile baseline and browser PDF verification (#691)

[Run 2501](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475) on
`601363880` predates partial trimming on the iOS simulator. Compare like-for-like GitHub
artifact ZIP sizes. These include compression and packaging overhead. They do not measure
installed size or performance on a physical device.

| Target | Archive bytes | Startup evidence |
|---|---:|---|
| [Android APK](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/artifacts/17616561722), partial | 202,953,549 | [Android 12 AOSP](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/artifacts/17617511245) cold display 7.855 s, process start to demo loaded 10.032 s |
| [iOS simulator tar](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/artifacts/17616889112), untrimmed | 126,076,279 | [iPhone](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/artifacts/17622181949) and [iPad](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/artifacts/17622410615) passed. The intervals from the first process log to the screenshot were approximately 12 s and 60 s, respectively. They include the smoke test's wait. |
| [Android APKs](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/artifacts/17972724008), partial | 261,931,918 | [Android 12 AOSP](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/artifacts/17973871169) cold display 9.211 s (ActivityTaskManager). The archive includes both APKs. The installed signed APK alone measured 131,341,866 bytes. |
| [iOS simulator tar](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/artifacts/17973890462), partial | 83,550,219 | Launch to first demo observation including polling took 42.340 s on [iPhone](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/artifacts/17974273256) and 36.467 s on [iPad](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097/artifacts/17974042366). |

The last two rows are from [run 2742](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/52095650097)
at `8478932d3`. The simulator app payload decreased from 854,045,701 to 433,655,409 bytes
across revisions (49.2%). Other changes between these builds also affect size. The timing
methods differ between runs. All three targets passed the file picker and restart checks.

For a repeat measurement, use the same artifact names and read `size_in_bytes` from the
run's artifacts API. Compare Android's `launch.log` and `logcat.txt` and the iOS
`simulator.log` timestamps against the ZIP timestamps of `demo.png` (two-second precision).
Check the Release build for trim warnings and both simulator jobs for startup failures.
The [iOS SDK](https://learn.microsoft.com/en-us/dotnet/ios/building-apps/build-properties#trimmode)
maps the old `SdkOnly` mode to `partial`. Device defaults remain unchanged.

The [browser job](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475/job/158254695041)
passed the three-way comparison and text-layer workflow from #572. Firefox opened the
120-page, 200 dpi scan in 6.446 s and WebKit in 5.090 s. Both downloaded the 18,643-byte
`revision.pdf` in the print test, resolving the failure seen in run 2464.

The browser smoke test serves the site under `/BookProof/app/`, as GitHub Pages does, and fails on
runtime errors, failed or cross-origin requests, a blank canvas or an unresponsive application menu.
It also uses the browser picker to open a local EPUB, type and undo a draft edit, export the
committed text as an EPUB download, and reopen it in a fresh workspace. The workflow checks that
file bytes do not leave the browser, exercises touch input and theme switching, and records a
separate result for each installed Playwright engine. An assertion failure on an installed engine fails the job and
keeps that engine's error in `smoke.json`; an engine the job did not install is recorded as `unavailable` with the
reason, never as a pass. Chromium records V8 heap and backing-storage use before opening a larger EPUB
and after its title appears in the workspace. The `smoke.json` artifact records those counters
and both the compressed and uncompressed fixture sizes.

The System appearance check switches the emulated `prefers-color-scheme` to dark and waits, up to
the command timeout, for the header to darken. Each result records `themeRepaintMs`. Builds 828 and
829 failed only in WebKit, which captured the header a fixed 500 ms after the change (#627). Locally,
Chromium needed 760 to 1,070 ms to paint the dark frame after the reopened EPUB was exported.

The scan workflow (`tests/browser/scan-workflow.mjs`) opens `?demo`, runs *Three-way PDF
comparison* from the command palette and waits for a rendered page of the demo scan, then renders the
next and previous page. It opens the sample original without its printed page markers and locks the
PDF + Original sync group: the original can then follow the next scan page only by the scan's text
layer (#224), so the original moving shows that the tab read that layer. Replacing the scan with those
unsaved changes asks for confirmation, and a 120-page synthetic scan at 200 dpi (`scan-fixture.mjs`,
about 22 MiB) opens in its place. `smoke.json` records the demo's and the large scan's memory and timing
under `scanRuns`, one entry per engine. Since #691 the scan workflow and the browser print (#567, `printRuns`)
run in every installed engine, as the document workflow does: the WebAssembly memory is recorded in each, and
the V8 heap and backing-storage counters only in Chromium, whose DevTools protocol reports them (`null` elsewhere).

[Build 728](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47077808634/job/144181099963)
passed the document workflow in Chromium, Firefox and WebKit, plus four viewport checks.
In Chromium the 41-chapter fixture measured 56,420 bytes compressed and 10,571,367 bytes
uncompressed. The reported V8 heap was 10 MiB before opening and 11 MiB when the book
title appeared. Backing storage was 1 MiB at both samples. The values are rounded V8
counters for the page and its backing storage. Renderer process memory and native allocations
are outside these counters. [Build 818](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/47995387436/job/147251366415)
at `801019ed` passed the same workflow in all three engines and measured the same 10 and 11 MiB heap
and 1 MiB backing storage in Chromium.

The test types its edits with key events. Avalonia's browser host (12.2.1) takes text from `keydown`
and `compositionend`, so Playwright's `insertText`, a bare `beforeinput`/`input` pair, never reaches
the editor. Builds 716 and 719 inserted their edit that way, after `</html>`, and exported the chapter
without it; the export itself keeps a typed paragraph edit.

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

### PDF scans in the browser (#572)

PDFtoImage 5.4.0 offers the same synchronous API in its browser build as on the desktop, so
`PdfRasterizer` keeps one member set and no caller changed. What failed on .NET 10 was linking PDFium:
`Sungaila.PDFium.BlazorWebAssembly` 160.0.8193 carries an archive for `net11.0-browser` that links with
Emscripten 6.0.2 (SDK 11.0.100) without warnings. The trimmed site grew from 41.2 to 44.3 MB and its ZIP
from 15.5 to 17.2 MB; `dotnet.native.wasm` from 10.1 to 13.1 MB.

Memory was measured on 8 December 2026 in local headless Chromium (Playwright 1.63, 1440 x 900) with
`scan-fixture.mjs` scans at 300 dpi (about 400 KiB a page, each page its own image, with a text layer).
"WebAssembly memory" is the runtime's linear memory, which only grows, so it is the high-water mark;
the demo with its scan in three-way Compare had 412 MiB. Each scan replaced the demo scan, after which
ten pages were paged through.

| Scan | Pages | Opened and first page shown | Ten more pages | WebAssembly memory after |
|---|---|---|---|---|
| 48.1 MiB | 120 | 6.2 s | 8.5 s | 594 MiB |
| 100.2 MiB | 250 | 7.6 s | 8.7 s | 690 MiB |
| 200.4 MiB | 500 | 11.0 s | 8.7 s | 996 MiB |
| 300.6 MiB (before the 256 MiB limit below) | 750 | 15.0 s | 10.4 s | 1,361 MiB |
| 501.0 MiB (before the limit) | 1,250 | not opened: the .NET runtime exited | | |

The tab's WebAssembly memory ends at 2 GiB (`EmccMaximumHeapSize`). A scan costs about three times its size
there. Before this change the text layer reader copied
the whole scan three more times; 100, 200 and 300 MiB scans then reached 971, 1,472 and 1,979 MiB, and the
300 MiB scan's text layer failed with `OutOfMemoryException`. The reader now lets PDFium read the scan's own
pinned bytes. Since a runtime exit loses the session, the browser refuses scans above 256 MiB with the
localized size message before reading them (`WorkspaceFiles.BrowserMaximumInputMiB`); the 300 MiB scan is now
refused and the workspace keeps its demo scan. Desktop and mobile keep the configured 768 MiB limit. Chromium's
V8 heap briefly holds the chosen file while it is passed to .NET (339 MiB for the 48 MiB scan, back to under
10 MiB once read); that memory is outside the WebAssembly limit.

### Trimmed browser size (#576)

Measured on 8 December 2026 with `python3 scripts/publish_browser.py` (SDK 11.0.100, Linux) on the same
source, `edd7f801`, before and after full trimming; MB are decimal and entries include directories, as the
script prints them. Rebased onto `f332ba69` (#607), the trimmed site measured 41.2 MB (41,157,115 bytes)
and 15.5 MB as a ZIP (15,531,729 bytes), again with no trim warning.

| Browser build | Site | ZIP | Entries | Trim warnings |
|---|---|---|---|---|
| Untrimmed (`PublishTrimmed=false`) | 65.5 MB (65,482,435 bytes) | 24.1 MB (24,094,599 bytes) | 253 | not analyzed |
| `TrimMode=full`, before the fix | | | | 1: IL2026, the one reflection `{Binding}` in `Themes/StudioLayout.axaml` |
| `TrimMode=full` | 41.1 MB (41,072,123 bytes) | 15.5 MB (15,504,141 bytes) | 110 | 0 |

The site shrank by 37 % and the ZIP by 36 %. The largest single file, `dotnet.native.wasm`, went from
11.8 to 10.1 MB; `BookProof.wasm` from 6.3 to 6.0 MB and `BookProof.Core.wasm` from 5.1 to 4.5 MB,
since embedded samples and fonts stay. The trimmed site passed `tests/browser/smoke.mjs` in local
Chromium (four layouts and the document workflow, 86,754-byte large export). Its start screen,
application menu, settings menu and interface language switch rendered pixel-identically to the
untrimmed site. The earlier 55 MB and 21 MB figures predate later features. Android (`TrimMode=partial`,
an APK of about 99 MB) and iOS were not measured: this workspace has no Android SDK or macOS.

On 26 December 2026 (SDK 11.0.101, Linux) the trimmed site measured 81.1 MB and its ZIP 41.8 MB (41,791,388 bytes),
without trim warnings. The 70 interface languages (#521) are 8.9 MB of the ZIP. That build passed
`tests/browser/smoke.mjs` in local Chromium.


`dotnet publish src/BookProof.Android -c Release` needs
the `android` workload (37.2 for SDK 11.0.100), a JDK (the workflow installs Microsoft OpenJDK 21) and the
Android SDK; `dotnet build src/BookProof.iOS`
needs macOS with the Xcode release the installed `ios` workload is built for (workload 27.3 requires Xcode 27.3),
and a device build additionally needs the owner's signing identity. The workflow builds the simulator app on
GitHub's standard `xcode-27` image. The three platform jobs use workload set `11.0.101.2`
from [build 2501](https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/51209798475).
For the same tools locally, append `--version 11.0.101.2` to the workload install command.
The iOS job checks the installed workload against Xcode 27.3 and uses that developer directory for
both the build and simulator launches. Update both pins in `build.yml` together and check all three jobs.

## Runtime per platform (#518)

Recorded on 9 December 2026 from the project files, the workflows' publish commands, MSBuild property evaluation
with SDK 11.0.100 (`dotnet msbuild -getProperty`, Release) and the SDK's own targets. No head sets a runtime property
by hand; every choice below is the SDK default unless the table names the project setting.

| Head | Runtime | Code generation | Trimming | Packaging |
|---|---|---|---|---|
| Desktop (`src/BookProof.App`) | CoreCLR | JIT with tiered compilation; no ReadyToRun or Native AOT | None | `dotnet publish -r <rid> --self-contained true` (build.yml, `scripts/publish.sh`); Windows is one compressed single-file executable that extracts its native libraries, Linux and macOS a folder |
| Browser (`src/BookProof.Browser`) | Mono WebAssembly (`UseMonoRuntime=true`, `browser-wasm`) | Interpreter; no WebAssembly AOT (`RunAOTCompilation` unset). SIMD and WebAssembly exceptions on, one thread | `TrimMode=full`, any trim warning fails the publish | Static site from `build/Browser.proj`; `dotnet.native.wasm` is relinked with Emscripten because PDFium is linked into it |
| Android (`src/BookProof.Android`) | CoreCLR (`_AndroidRuntime=CoreCLR`), the .NET 11 Android default | Composite partial ReadyToRun (`PublishReadyToRun=true` because the Release publish is trimmed); the JIT compiles the rest | `TrimMode=partial` (project setting) | APK (`AndroidPackageFormat=apk`), `android-arm64` and `android-x64`, zip alignment 16 KB |
| iOS (`src/BookProof.iOS`) | CoreCLR: `UseMonoRuntime` defaults to `false` in the targets of `Microsoft.iOS.Sdk.net11.0_27.3` 27.3.11109, read on 23 December 2026 | The same targets set `PublishReadyToRun` and `PublishReadyToRunComposite` to `true` with the `macho` container. Apple platforms forbid a JIT, so the CoreCLR interpreter runs the rest. **Not confirmed in the built app**, because the build log does not name either choice | Simulator uses `partial` for Release and `copy` otherwise. Device build unknown. | Unsigned `iossimulator-arm64` app only; no device build |

Consequences:

- **Startup.** The desktop JIT compiles everything at first use; no ReadyToRun image is published. The browser
  interprets IL, which is the slowest start and steady state of the four and is why work that would leave the UI
  thread on the desktop holds the page. Android starts from precompiled ReadyToRun code where the profile covers it.
  Run 2742 measured Android display and iOS simulator demo observation separately. Their endpoints differ.
- **Memory on Android.** The assemblies stay compressed in the package, the default of the SDK (#708). Uncompressed ones took more
  memory on Android 12, not less: 769 instead of 694 MB on screen and 724 instead of 629 MB in the background (runs 2756 and
  2754), and the package grew.
- **Reflection and trim warnings.** The browser uses full trimming. The trim, single-file and AOT analyzers read the
  code of every head (TD-75, #621): `build/Mobile.props` turns them on for Android and iOS, and `Directory.Build.targets`
  demands them from every project of `net11.0` and `net11.0-browser`. Partial trimming on mobile can still expose
  reflection defects in opted-in libraries. No head uses Native AOT.
- **Changing a choice.** WebAssembly AOT, a fully trimmed Android or iOS build, and Native AOT on any head each need
  their own measured build and run before they replace the defaults above.

## Store submission readiness (#518)

BookProof is not distributed through Google Play or the App Store: the mobile workflow builds a debug-signed APK for
sideloading and emulator tests and an unsigned iOS simulator app (see the table above). The deployment minima in
this document (Android 12, iOS and iPadOS 17.0) say where the app runs; the store requirements below say what an
upload would additionally need. They are readiness notes, not blockers, and nothing here was submitted. Official
sources were read on 9 December 2026 and again, for the target API level, 16 KB pages, the Apple requirements and the SDK list, on
23 December 2026 without a change.

### Google Play

| Requirement | Source | BookProof | State |
|---|---|---|---|
| New apps and updates target Android 16 (API 36) or higher since 31 August 2026 | [Target API level](https://developer.android.com/google/play/requirements/target-sdk) | `targetSdkVersion` defaults to the platform of `net11.0-android`, API 37 (`TargetPlatformVersion=37.0`); the project sets none | Met. Codex read API 37 in the package of build 2501 on 23 December, and `scripts/mobile-package.cjs` checks every package |
| Apps targeting API 35 or higher support 16 KB memory pages on 64-bit devices; updates that do not are refused from 1 February 2027 | [16 KB page sizes](https://developer.android.com/guide/practices/page-sizes) | Every bundled arm64 and x86_64 library has 16 KB (`0x4000`) ELF `LOAD` alignment: SkiaSharp 4.159.0, HarfBuzzSharp 15.0.0.100, PDFium 160.0.8193 and the .NET 11 and Android 37.2.65 runtime libraries, checked with `readelf -lW` in the NuGet and workload packs (the packs' 4 KB `libc`, `libm`, `libdl`, `liblog` and `libz` are link stubs for system libraries, which are not expected in the APK). The SDK zip-aligns to 16 KB (`AndroidZipAlignment=16`) | Met. Codex checked the package of build 2501 with `zipalign -c -P 16` and `readelf` on 23 December, and `scripts/mobile-package.cjs` checks every package. In the libraries of the pinned NuGet packages the read-only area after relocation (RELRO) shares no 16 KB page with a writable segment. Android 16 and 17 with pages of 16 KB passed the whole workflow on 27 December (run 52108656948, #518) |
| Permissions are limited to what the application uses | [Permissions](https://support.google.com/googleplay/android-developer/answer/9888170) | None of the system: files are opened through the system's picker. AndroidX adds `org.bookproof.app.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`, which only the application itself holds | From the manifests of the referenced libraries; `scripts/mobile-package.cjs` checks every package |
| Apps with native code ship a 64-bit library for every 32-bit ABI | [64-bit support](https://developer.android.com/google/play/requirements/64-bit) | `android-arm64` and `android-x64` only, no 32-bit ABI | Met |
| New apps are published as an Android App Bundle (since August 2021) | [App Bundle](https://developer.android.com/guide/app-bundle) | APK only (`AndroidPackageFormat=apk`) | Not met; an upload build would set `aab` |
| A launcher icon | [Adaptive icons](https://developer.android.com/develop/ui/views/launch/icon_design_adaptive) | The mark of `Assets/Brand/bookproof.svg` as a vector, which every launcher shapes and tints | Added with #518; not yet seen on a device |
| Release signing with an upload key | — | Debug-signed only | Not met; needs the owner's key and approval |

Google also verifies the developers of apps that are installed outside Google Play. Since 30 September 2026 this protects
certified devices with Android 8 or higher in Brazil, Indonesia, Singapore and Thailand for apps from participating stores; it
expands to all apps worldwide in 2027 ([developer verification](https://developer.android.com/developer-verification)). The
sideloaded APK of the workflow is debug-signed and registered to nobody. Registration needs the owner's identity and key.

### What a simulator proves (#518)

| Evidence of the workflow | Proves | Does not prove |
|---|---|---|
| Android 12 AOSP emulator, x86_64, software graphics | The APK installs and shows the demo on the oldest supported Android without Google Play services | The arm64 libraries, real graphics, touch, memory limits |
| iPhone and iPad simulators on the newest installed iOS (27.2 in run 2742) | The arm64 simulator app starts and shows the demo on both form factors | The device build with its own trimming and ReadyToRun code; signing, file access of a device, memory limits |
| Android 16 and 17 emulators with pages of 16 KB and Google APIs, and an iPhone SE on iOS 17.5 (run 52108656948, started by hand) | The packages of run 2742 pass the same workflow, the file pickers and the restart | Android with little memory: the emulators had 6144 MB (#708); iOS 17.0 itself |
| Chromium, Firefox and WebKit of Playwright on Linux | Open, edit, export, scan and PDF print in the three engines | Safari on macOS or iOS |

For #708, run `code-quality-review.yml` on main with `mobile_run` set to a successful main push Checks run ID
and `android_low_memory=true`. This selects only Android 16 with 2560 MB and 16 KB pages. The workflow uses the
existing signed APK and records memory on screen and in the background alongside the file picker and restart results.
The regular Android 16 and 17 checks retain 6144 MB.

### App Store

| Requirement | Source | BookProof | State |
|---|---|---|---|
| Uploads are built with Xcode 26 or later and an iOS or iPadOS 26 SDK since 28 April 2026 | [Upcoming requirements](https://developer.apple.com/support/upcoming-requirements/) | The Xcode 27 release of the installed `ios` workload (27.3 in December 2026; the `ios` job of build.yml) | Met by the toolchain; no upload build exists |
| iOS and iPadOS uploads target iOS 13 or later since 9 September 2026 | Same page | iOS 17.0 | Met |
| Required-reason API use, including from third-party SDKs, is declared in a privacy manifest (`PrivacyInfo.xcprivacy`) since 1 May 2024 | Same page; [.NET guidance](https://github.com/dotnet/macios/blob/main/docs/apple-privacy-manifest.md) | `src/BookProof.iOS/Resources/PrivacyInfo.xcprivacy`, from the symbols of the pinned libraries: `stat`, `fstat` and `lstat` (.NET runtime, SkiaSharp, PDFium) for file times, `clock_gettime_nsec_np` (.NET runtime) for the time since the start, `statfs` and `fstatfs` (.NET runtime) for free space, and `UITextInputMode.activeInputModes` (Avalonia) for the keyboards. None of them reads `NSUserDefaults`. The application collects nothing | Declared with #518; `scripts/mobile-package.cjs` checks every simulator application. Apple's own check runs only at an upload |
| Listed third-party SDKs carry their own privacy manifest and signature | [Third-party SDK requirements](https://developer.apple.com/support/third-party-SDK-requirements/) | None of BookProof's native dependencies (SkiaSharp, HarfBuzz, PDFium) or .NET or Avalonia is on the list | Not applicable on 23 December 2026 |
| The application carries its icon in an asset catalog | [App icons](https://developer.apple.com/design/human-interface-guidelines/app-icons) | `Assets.xcassets/AppIcon.appiconset`, one opaque picture of 1024 pixels | Added with #518; not yet seen on a device |
| A signed arm64 device build with a distribution certificate and provisioning profile | — | Simulator build only; signing needs the owner's identity | Not met; needs the owner's approval |
