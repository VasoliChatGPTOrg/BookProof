# Agent tooling for GUI work

This page records which tools an AI coding agent can use to build, render and inspect BookProof's
Avalonia GUI, what each costs and how to enable it. It is development infrastructure; none of it ships
in the application. The capability list that `scripts/preflight.py` probes is
[`.agents/capabilities.json`](../.agents/capabilities.json).

## Project-level checks

Use the SDK selected by `global.json`. Inspect the configuration the compiler will see
before launching a solution build. For example, to check the Designer workspace test host,
run these commands from the repository root.

```sh
dotnet msbuild tests/BookProof.Workspaces.Designer.Tests -getProperty:IsTestProject,VSTestLogger,RunSettingsFilePath
dotnet test tests/BookProof.Workspaces.Designer.Tests -c Release
dotnet run --project tools/BookProof.CodeMetrics -c Release -- style --root . --check --files-from paths.txt
```

The optional formatter list contains one repository-relative path per line. Omit
`--files-from paths.txt` for a full check. CI passes the list from the verified
composition so that integration retains files excluded from module cleanup.

For semantic diagnostics, run `csharp-ls diagnose` from a restored project directory
when the language server is available. A single local measurement with csharp-ls 0.30
and SDK 11.0.100 took 8.9 seconds for the Designer test project. This measurement
covers that project configuration only. Use the matching platform build to verify
linked sources and the module job to verify consumption of a packaged dependency.

## Workspace preflight

Run this in every new workspace, worktree, container, VM or cloud session before starting work, and
again when the environment changes. A tool installed in another session or on the owner's workstation
says nothing about the current one.

```sh
python3 scripts/preflight.py                # baseline development requirements
python3 scripts/preflight.py --task gui     # also rendering and inspection capabilities
python3 scripts/preflight.py --task gui --deep   # also build and render one real capture
```

`--task browser`, `--task android` and `--task ios` add the platform toolchains; they are never probed
for unrelated work. Each capability is reported as `working`, `unverified`, `misconfigured` or
`unavailable`. `working` means a real probe succeeded, not that a file or executable name exists.
The command exits with 1 and prints **USER ACTION REQUIRED** when a required capability of the
requested task is missing; the agent must then ask the user with the printed request text. Optional
missing capabilities are listed separately and are requested only when the assigned work needs them.
The machine-specific report is written to `artifacts/preflight/report.json`, which Git ignores.
Never commit per-machine status, licence keys or credentials.

## Inventory

| Item | State in the repository |
|---|---|
| UI framework | Avalonia 12.1.6 (`Directory.Build.props`), Fluent theme, AvaloniaEdit 12.0.0 |
| SDK and language | .NET SDK 11.0.100 pinned in `global.json`, C# 15, `net11.0` target |
| Rendering in tests | `Avalonia.Headless` with Skia (`UseHeadlessDrawing = false`) in `tests/BookProof.App.Tests` |
| Agent instructions | Root `AGENTS.md`; skills in `.agents/skills/` (see [coding skills](CODING-SKILLS.md)) |
| MCP configuration | `.mcp.json` declares the free Avalonia documentation server |
| CI | GitHub-hosted `ubuntu-latest` and `windows-latest`; the `linux-checks` job publishes the `gui-captures` artifact |

## Tools

### Headless rendering (free, the default)

`dotnet run --project tests/BookProof.App.Tests -c Release -- --capture-gui` builds the GUI test program and renders the real `StudioWindow` with
the bundled demo book. It needs no display, licence or network access beyond NuGet restore, and runs
on Linux, Windows and macOS. Output in `artifacts/gui-captures/`:

- `<name>.png` for every documented surface, every ribbon tab in each application theme, and the
  light theme at narrow (1040), normal (1440) and wide (1920) widths;
- `<name>.tree.json` with the bounds, visible bounds, enabled/checked/focused state, classes and
  accessible name of each named or interactive control;
- `manifest.json` listing every capture with its theme, pixel and logical size, render scaling and the
  number of clipped and unnamed interactive controls.

The GUI suite applies the same report as a regression: every ribbon tab at the three widths, both
comparison layouts and the style editor must have no control clipped by a fixed ancestor and no
command or input without an accessible name. A synthetic fixture proves that the report flags a
clipped command and an unlabeled input and accepts scrolled content.

### Visual regression baselines

`dotnet run --project tests/BookProof.App.Tests -c Release --no-build -- --compare-gui` compares the captures with the approved baselines in
`tests/BookProof.App.Tests/Baselines/<platform>/`. A pixel differs when a channel moves by more than
24. A capture matches when at most 0.1% of its pixels differ and no 64 × 64 region contains more
than 204 differing pixels. Regions overlap by 32 pixels to detect localized changes across their
boundaries. On a mismatch, the `linux-checks` job publishes the actual, expected and magenta-marked difference
images along with `comparison.json` as the `gui-differences` artifact.

A baseline changes only after a person has reviewed the new capture:
`dotnet run --project tests/BookProof.App.Tests -c Release --no-build -- --approve-gui <name> [<name> ...]`, committed with the change that caused
it. Baselines are per platform because fonts and rasterization differ between operating systems;
only `linux` baselines exist, so Windows and macOS runs report the comparison as skipped. The initial
baselines record the production state of 2 December 2026, not an approval of its design.

It cannot show native window chrome, native file dialogs, operating-system input methods or floating
windows on a real desktop.

### Single-view and browser checks

`tests/BookProof.SingleView.Tests` renders the build that browser, Android and iOS share at tablet,
phone and browser sizes without a display. `tests/browser/smoke.mjs` loads the published
WebAssembly site in Chromium through Playwright. See [platforms](PLATFORMS.md) for the commands and
what each proves.

### Avalonia Build MCP (free)

A remote HTTP MCP server, `avalonia-docs`, at `https://docs-mcp.avaloniaui.net/mcp`. It searches the
official documentation and API reference and returns Avalonia's expert rules and migration helpers. It
needs no licence key or local installation.

- Claude Code: the checked-in `.mcp.json` declares it; approve the server when the client asks. The
  manual equivalent is `claude mcp add --transport http avalonia-docs https://docs-mcp.avaloniaui.net/mcp`,
  verified with `claude mcp list`.
- Claude Desktop: Customize → Connectors → Add custom connector, name `avalonia-docs`, the URL above.
- Codex: Avalonia documents no Codex setup. Add an HTTP MCP server with the same name and URL to the
  Codex configuration; treat it as unverified until a documentation search returns results.
- A cloud container must allow the host `docs-mcp.avaloniaui.net` in its network settings.
- Verify by asking the agent to search the Avalonia documentation for a topic; results with source
  links mean it works.

Source: <https://docs.avaloniaui.net/tools/ai-tools/build-mcp>.

### Avalonia DevTools MCP (paid, owner approval required)

A local stdio MCP server (`avdt mcp`, server name `avalonia_devtools`) that attaches to a running
application: visual tree, element screenshots, properties, styles, resources, pseudo-classes and input.

- It is a paid feature of the Avalonia Plus licence and is not included in the Free or Community
  licences. Check the current price at <https://avaloniaui.net/pricing>. Do not buy, start a trial or
  install it without the repository owner's approval.
- Installation after approval: `dotnet tool install --global AvaloniaUI.DeveloperTools`, the licence key
  in the `AVALONIA_TOOLS_LICENSE_KEY` environment variable outside the repository, and
  `claude mcp add --scope user avalonia_devtools -- avdt mcp`.
- The application must reference `AvaloniaUI.DiagnosticsSupport` in Debug builds only and call
  `.WithDeveloperTools()`. That package reference is not in the repository and is added only with the
  approval above.
- It needs a running application with a display: Windows 10+, macOS 13+ or Linux with X11. Whether it
  works in a headless container is not documented and is unverified here.

Source: <https://docs.avaloniaui.net/tools/developer-tools/mcp>.

No normal build, test or release depends on a paid tool.

## Status in a cloud session (2 December 2026)

Verified in a Linux cloud container with `python3 scripts/preflight.py --task gui --deep`:

| Capability | Result |
|---|---|
| .NET SDK 11.0.100 and runtime 10.0 | Working after the owner allowed the host `builds.dotnet.microsoft.com` |
| Release build | Working, zero warnings |
| Headless rendering | Working: real `StudioWindow` captures with manifest and control reports |
| Native desktop | Unavailable: the container is headless |
| Avalonia Build MCP | Working: after the owner allowed `docs-mcp.avaloniaui.net`, a new session loaded `.mcp.json` and the client lists the `avalonia-docs` tools; a documentation search supplied the Avalonia 12 Android lifetime used by the mobile head |
| Avalonia DevTools MCP | Not installed: paid, awaiting an owner decision |

This table is a dated record, not a claim about any other workspace; run the preflight for the current state.
