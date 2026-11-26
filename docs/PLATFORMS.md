# Platform behavior

BookProof ships one Avalonia workspace for Windows, Linux and macOS
(`win-x64`, `win-arm64`, `win-x86`, `linux-x64`, `linux-arm64`, `osx-x64` and
`osx-arm64`). The core workflows (open, edit, compare, review, validate, save
and export) use the same commands, panels and project format everywhere. The
platform-specific parts are kept small and named here.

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
- **macOS:** both macOS packages are published and packaged as unsigned
  application bundles, but no macOS runner executes them. Native dialogs,
  Cmd shortcuts, floating windows and bundle crash-report placement on macOS are
  checked by hand before a release.
