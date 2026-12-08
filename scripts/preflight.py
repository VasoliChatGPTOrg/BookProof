#!/usr/bin/env python3
"""Probe what this agent workspace can do and name the user actions that missing capabilities need.

Run it in every new workspace, worktree, container or runner session before starting work:

    python3 scripts/preflight.py                 baseline development requirements
    python3 scripts/preflight.py --task gui      also the GUI rendering and inspection capabilities
    python3 scripts/preflight.py --deep          also build the solution and render one real capture

The capability list is .agents/capabilities.json. Results are machine-specific: the JSON report goes to
artifacts/preflight/report.json, which Git ignores. The exit code is 1 when a required capability of the
requested scopes is unavailable or misconfigured.
"""
import argparse
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / '.agents/capabilities.json'
REPORT = ROOT / 'artifacts/preflight/report.json'
TASK_SCOPES = {'baseline': ['baseline'], 'gui': ['baseline', 'gui'], 'browser': ['baseline', 'gui', 'browser'],
               'android': ['baseline', 'gui', 'android'], 'ios': ['baseline', 'gui', 'ios']}
WORKING, UNVERIFIED, MISCONFIGURED, UNAVAILABLE = 'working', 'unverified', 'misconfigured', 'unavailable'
BLOCKING = (MISCONFIGURED, UNAVAILABLE)
DOCS_MCP_URL = 'https://docs-mcp.avaloniaui.net/mcp'
PROBE_TIMEOUT_SECONDS = 20
DEEP_TIMEOUT_SECONDS = 900
SUBMODULE_COMMAND = 'git submodule update --init --recursive'


def run(arguments, timeout=PROBE_TIMEOUT_SECONDS):
    """Return (exit code, combined output); a missing or hanging tool is a failed probe, not a crash."""
    try:
        result = subprocess.run(arguments, cwd=ROOT, capture_output=True, text=True, timeout=timeout)
        return result.returncode, result.stdout + result.stderr
    except (OSError, subprocess.TimeoutExpired) as error:
        return 1, str(error)


def declared_submodules():
    """The paths .gitmodules lists; read from the file so the answer does not depend on a working git."""
    modules = ROOT / '.gitmodules'
    if not modules.is_file():
        return []
    return re.findall(r'^\s*path\s*=\s*(\S+)\s*$', modules.read_text(encoding='utf-8'), re.MULTILINE)


def last_line(output):
    lines = [line.strip() for line in output.splitlines() if line.strip()]
    return lines[-1] if lines else 'no output'


class Probes:
    def __init__(self, deep, offline):
        self.deep = deep
        self.offline = offline
        self.dotnet = os.environ.get('BOOKPROOF_DOTNET') or shutil.which('dotnet')
        self._results = {}

    def probe(self, name):
        if name not in self._results:
            kind, _, argument = name.partition(':')
            method = getattr(self, 'probe_' + kind.replace('-', '_'), None)
            if method is None:
                self._results[name] = (MISCONFIGURED, 'The manifest names an unknown probe.')
            else:
                self._results[name] = method(argument) if argument else method()
        return self._results[name]

    def tool(self, executable, *arguments):
        path = shutil.which(executable)
        if not path:
            return UNAVAILABLE, f'`{executable}` is not on PATH.'
        code, output = run([path, *arguments])
        return (WORKING, last_line(output)) if code == 0 else (MISCONFIGURED, last_line(output))

    def probe_git(self):
        return self.tool('git', '--version')

    def probe_gh(self):
        return self.tool('gh', '--version')

    def probe_submodules(self):
        """A declared submodule that was never initialized is an empty directory; the build needs its sources."""
        declared = declared_submodules()
        empty = [path for path in declared if not (ROOT / path).is_dir() or not any((ROOT / path).iterdir())]
        if empty:
            return MISCONFIGURED, f'Not initialized: {", ".join(empty)}. Run `{SUBMODULE_COMMAND}` in the repository root.'
        return WORKING, ', '.join(declared) if declared else 'The repository declares no submodules.'

    def pinned_sdk(self):
        return json.loads((ROOT / 'global.json').read_text(encoding='utf-8'))['sdk']['version']

    def probe_dotnet_sdk(self):
        if not self.dotnet:
            return UNAVAILABLE, '`dotnet` is not on PATH and BOOKPROOF_DOTNET is not set.'
        pinned = self.pinned_sdk()
        code, output = run([self.dotnet, '--list-sdks'])
        if code:
            return MISCONFIGURED, last_line(output)
        installed = [line.split()[0] for line in output.splitlines() if line.strip()]
        # global.json rolls forward to the latest patch of the pinned feature band.
        band = pinned[:-2]
        matches = [version for version in installed if version.startswith(band) and version >= pinned]
        if matches:
            return WORKING, 'SDK ' + matches[-1]
        return MISCONFIGURED, f'global.json pins SDK {pinned}; installed: {", ".join(installed) or "none"}.'

    def probe_dotnet_runtime(self):
        if not self.dotnet:
            return UNAVAILABLE, '`dotnet` is not available.'
        code, output = run([self.dotnet, '--list-runtimes'])
        runtimes = [line.split()[1] for line in output.splitlines() if line.startswith('Microsoft.NETCore.App ')]
        matches = [version for version in runtimes if version.startswith('11.')]
        if code == 0 and matches:
            return WORKING, 'Microsoft.NETCore.App ' + matches[-1]
        return MISCONFIGURED, 'No Microsoft.NETCore.App 11.x runtime; installed: ' + (', '.join(runtimes) or 'none') + '.'

    def probe_build(self):
        sdk, detail = self.probe('dotnet-sdk')
        if sdk != WORKING:
            return UNAVAILABLE, 'Needs the pinned .NET SDK: ' + detail
        sources, detail = self.probe('submodules')
        if sources != WORKING:
            return UNAVAILABLE, 'Needs the submodule sources: ' + detail
        if not self.deep:
            return UNVERIFIED, 'Not built in this run; pass --deep to restore and compile.'
        code, output = run([self.dotnet, 'build', str(ROOT / 'BookProof.slnx'), '-c', 'Release', '--nologo', '-v:q'], DEEP_TIMEOUT_SECONDS)
        if code == 0:
            # The single-view checks stay out of the solution (TD-45).
            code, output = run([self.dotnet, 'build', str(ROOT / 'tests/BookProof.SingleView.Tests'), '-c', 'Release', '--nologo', '-v:q'],
                               DEEP_TIMEOUT_SECONDS)
        if code == 0:
            return WORKING, 'Release build succeeded.'
        errors = [line.strip() for line in output.splitlines() if ' error ' in line]
        return MISCONFIGURED, errors[0] if errors else last_line(output)

    def probe_headless_rendering(self):
        build, detail = self.probe('build')
        if build in BLOCKING:
            return UNAVAILABLE, 'Needs a working build: ' + detail
        if not self.deep:
            return UNVERIFIED, 'Not rendered in this run; pass --deep to render one real capture.'
        with tempfile.TemporaryDirectory(prefix='bookproof-preflight-') as directory:
            code, output = run([self.dotnet, 'run', '--project', str(ROOT / 'tests/BookProof.App.Tests'), '-c', 'Release', '--no-build',
                                '--', '--capture-ribbon', directory], DEEP_TIMEOUT_SECONDS)
            images = list(Path(directory).glob('*.png'))
            if code == 0 and images and all(image.stat().st_size > 0 for image in images):
                return WORKING, f'Rendered {len(images)} PNG captures of the real StudioWindow.'
            return MISCONFIGURED, last_line(output)

    def probe_native_desktop(self):
        system = platform.system()
        if system in ('Windows', 'Darwin'):
            return UNVERIFIED, system + ' session; confirm that an interactive desktop is attached.'
        if os.environ.get('DISPLAY') or os.environ.get('WAYLAND_DISPLAY'):
            return UNVERIFIED, 'A display variable is set; confirm that a window can open.'
        return UNAVAILABLE, 'No DISPLAY or WAYLAND_DISPLAY: this workspace is headless.'

    def probe_skills(self):
        names = sorted(path.parent.name for path in (ROOT / '.agents/skills').glob('*/SKILL.md'))
        homes = [ROOT / '.claude/skills', Path.home() / '.claude/skills', Path.home() / '.agents/skills']
        installed = [name for name in names if any((home / name / 'SKILL.md').is_file() for home in homes)]
        if len(installed) == len(names):
            return WORKING, f'{len(names)} skills are installed for this client.'
        return UNVERIFIED, (f'{len(names)} skills are checked in under .agents/skills (read natively by Codex); '
                            f'{len(installed)} are installed under a Claude skills folder. Confirm them in the client\'s skill list.')

    def probe_avalonia_docs_mcp(self):
        declared = (ROOT / '.mcp.json').is_file() and 'avalonia-docs' in (ROOT / '.mcp.json').read_text(encoding='utf-8')
        if not declared:
            return MISCONFIGURED, '.mcp.json does not declare the avalonia-docs server.'
        if self.offline:
            return UNVERIFIED, 'Declared in .mcp.json; reachability was not probed (--offline).'
        body = json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': 'initialize', 'params': {
            'protocolVersion': '2025-03-26', 'capabilities': {}, 'clientInfo': {'name': 'preflight', 'version': '1'}}}).encode()
        request = urllib.request.Request(DOCS_MCP_URL, data=body, method='POST', headers={
            'Content-Type': 'application/json', 'Accept': 'application/json, text/event-stream', 'User-Agent': 'mcp-preflight/1'})
        try:
            with urllib.request.urlopen(request, timeout=PROBE_TIMEOUT_SECONDS) as response:
                answered = 'serverInfo' in response.read(4096).decode('utf-8', 'replace')
        except (urllib.error.URLError, OSError) as error:
            return UNAVAILABLE, f'Declared in .mcp.json, but {DOCS_MCP_URL} is not reachable from this workspace: {error}'
        if answered:
            return UNVERIFIED, 'The server answers from this workspace; confirm that the client lists its tools.'
        return MISCONFIGURED, 'The server did not answer an MCP initialize request.'

    def probe_avalonia_devtools_mcp(self):
        if not shutil.which('avdt'):
            return UNAVAILABLE, 'The `avdt` tool is not installed. It is a paid feature; ask the owner before installing.'
        if not os.environ.get('AVALONIA_TOOLS_LICENSE_KEY'):
            return MISCONFIGURED, '`avdt` is installed but AVALONIA_TOOLS_LICENSE_KEY is not set.'
        return UNVERIFIED, '`avdt` and a licence key are present; confirm by attaching to a running Debug build.'

    def probe_playwright(self):
        node = shutil.which('node')
        if not node:
            return UNAVAILABLE, '`node` is not on PATH.'
        script = "const { chromium } = require('playwright'); chromium.launch().then(b => b.close()).then(() => console.log('chromium ok'));"
        code, output = run([node, '-e', script], 60)
        return (WORKING, 'Playwright launched Chromium.') if code == 0 else (UNAVAILABLE, last_line(output))

    def probe_workload(self, workload):
        if not self.dotnet:
            return UNAVAILABLE, '`dotnet` is not available.'
        code, output = run([self.dotnet, 'workload', 'list'], 60)
        installed = any(line.split()[:1] == [workload] for line in output.splitlines())
        return (WORKING, f'Workload {workload} is installed.') if code == 0 and installed else (UNAVAILABLE, f'Workload {workload} is not installed.')

    def probe_android_sdk(self):
        missing = [name for name, present in (('java', shutil.which('java')), ('ANDROID_HOME', os.environ.get('ANDROID_HOME'))) if not present]
        return (UNVERIFIED, 'A JDK and ANDROID_HOME are present; no build was attempted.') if not missing else (UNAVAILABLE, 'Missing: ' + ', '.join(missing) + '.')

    def probe_ios_toolchain(self):
        if platform.system() != 'Darwin':
            return UNAVAILABLE, 'iOS builds need a macOS host with Xcode.'
        status, detail = self.tool('xcodebuild', '-version')
        return (status, detail) if status != WORKING else self.probe('workload:ios')


def evaluate(manifest, scopes, probes):
    results = []
    for capability in manifest['capabilities']:
        if capability['scope'] not in scopes:
            continue
        status, detail = probes.probe(capability['probe'])
        results.append({**capability, 'status': status, 'detail': detail})
    return results


def user_actions(results):
    """Required capabilities that do not work need the user; optional ones are only reported."""
    return [item for item in results if item['required'] and item['status'] in BLOCKING]


def print_report(results, task, scopes):
    print(f'BookProof workspace preflight · task {task} · scopes {", ".join(scopes)}')
    for item in results:
        kind = 'required' if item['required'] else 'optional'
        print(f'  [{item["status"]:<13}] {item["id"]} ({item["scope"]}, {kind}): {item["detail"]}')

    actions = user_actions(results)
    optional = [item for item in results if not item['required'] and item['status'] in BLOCKING]
    if actions:
        print('\nUSER ACTION REQUIRED — ask the user for each of these before depending on it:')
        for item in actions:
            print(f'  - {item["id"]}: {item["purpose"]}')
            print(f'    Request: {item["request"]}')
            if item.get('cost'):
                print(f'    Cost: {item["cost"]}')
    if optional:
        print('\nOptional capabilities that are missing (request them only when the assigned work needs them):')
        for item in optional:
            print(f'  - {item["id"]}: {item["request"]}' + (f' Cost: {item["cost"]}' if item.get('cost') else ''))
    unverified = [item['id'] for item in results if item['status'] == UNVERIFIED]
    if unverified:
        print('\nUnverified (do not claim these as working): ' + ', '.join(unverified))
    if not actions:
        print('\nNo user action is required for this task.')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--task', choices=sorted(TASK_SCOPES), default='baseline', help='The kind of work this workspace is about to do')
    parser.add_argument('--deep', action='store_true', help='Build the solution and render a real capture instead of only locating the tools')
    parser.add_argument('--offline', action='store_true', help='Skip network reachability probes')
    parser.add_argument('--report', type=Path, default=REPORT, help='Where to write the machine-specific JSON report')
    args = parser.parse_args()

    manifest = json.loads(MANIFEST.read_text(encoding='utf-8'))
    scopes = TASK_SCOPES[args.task]
    results = evaluate(manifest, scopes, Probes(args.deep, args.offline))
    print_report(results, args.task, scopes)

    args.report.parent.mkdir(parents=True, exist_ok=True)
    summary = [{key: item[key] for key in ('id', 'scope', 'required', 'status', 'detail')} for item in results]
    args.report.write_text(json.dumps({'task': args.task, 'deep': args.deep, 'platform': platform.platform(),
                                       'userActions': [item['id'] for item in user_actions(results)],
                                       'capabilities': summary}, indent=2) + '\n', encoding='utf-8')
    return 1 if user_actions(results) else 0


if __name__ == '__main__':
    raise SystemExit(main())
