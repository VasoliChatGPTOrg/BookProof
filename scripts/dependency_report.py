#!/usr/bin/env python3
"""Report how current and how safe BookProof's dependencies are.

The report lists every NuGet package the solution restores, direct and transitive, with its resolved and latest
stable version, the vulnerabilities and deprecations NuGet knows of, the versions pinned in Directory.Build.props and
global.json, the actions and toolchains of the workflows, and the npm packages of the browser checks. It states what
is installed and what is available; docs/DEPENDENCIES.md records which versions are selected and why.
"""
import argparse
import json
import re
import subprocess
import sys
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = ROOT / 'BookProof.slnx'
# The single-view projects link the desktop sources and stay out of the solution (TD-45); they restore packages of
# their own, so the report lists them by path.
SEPARATE_PROJECTS = (ROOT / 'src' / 'BookProof.SingleView' / 'BookProof.SingleView.csproj',
                     ROOT / 'tests' / 'BookProof.SingleView.Tests' / 'BookProof.SingleView.Tests.csproj')
PROPS = ROOT / 'Directory.Build.props'
GLOBAL_JSON = ROOT / 'global.json'
WORKFLOWS = ROOT / '.github' / 'workflows'
BROWSER_CHECKS = ROOT / 'tests' / 'browser' / 'package.json'
# The inventory lists every restored package; the other listings add the latest version and NuGet's findings.
LISTINGS = ('inventory', 'outdated', 'vulnerable', 'deprecated')
ACTION_USE = re.compile(r'uses:\s*([\w.-]+/[\w.-]+)@([\w.-]+)')
TOOLCHAIN = re.compile(r'(node|java|python)-version:\s*[\'"]?([^\'"\s]+)')
VERSION_PIN = re.compile(r'<(\w+Version)>(\d[^<$]*)</\1>')
RELEASE_TAG = re.compile(r'refs/tags/(v\d+(?:\.\d+)*)$')


@dataclass
class Package:
    """One NuGet package at one resolved version and where it is restored."""
    id: str
    resolved: str
    latest: str = ''
    direct: bool = False
    projects: set = field(default_factory=set)
    findings: list = field(default_factory=list)

    @property
    def outdated(self):
        return bool(self.latest) and self.latest != self.resolved


def dotnet_listing(kind, targets=(SOLUTION, *SEPARATE_PROJECTS)):
    """The projects of `dotnet list package` for one kind of listing over every target, transitive packages included."""
    filters = [] if kind == 'inventory' else [f'--{kind}']
    projects = []
    for target in targets:
        command = ['dotnet', 'list', str(target), 'package', *filters, '--include-transitive', '--format', 'json']
        completed = subprocess.run(command, capture_output=True, text=True, check=True)
        projects.extend(json.loads(completed.stdout).get('projects', []))
    return {'projects': projects}


def packages(listings):
    """Every restored package by identifier and version, with its latest version and NuGet's findings."""
    found = {}
    for kind, listing in listings.items():
        for project in listing.get('projects', []):
            name = Path(project['path']).stem
            for framework in project.get('frameworks', []):
                for direct, group in ((True, 'topLevelPackages'), (False, 'transitivePackages')):
                    for entry in framework.get(group, []):
                        key = (entry['id'], entry['resolvedVersion'])
                        package = found.setdefault(key, Package(entry['id'], entry['resolvedVersion']))
                        package.direct |= direct
                        package.projects.add(name)
                        if kind == 'outdated':
                            package.latest = entry.get('latestVersion', '')
                        if kind in ('inventory', 'outdated'):
                            continue
                        package.findings.extend(finding for finding in findings(entry) if finding not in package.findings)
    return sorted(found.values(), key=lambda package: (package.id.lower(), package.resolved))


def findings(entry):
    """The vulnerabilities and deprecation reasons NuGet reports for a listed package."""
    reported = [f"{item.get('severity', 'unknown')} {item.get('advisoryurl', '')}".strip()
                for item in entry.get('vulnerabilities', [])]
    if entry.get('deprecationReasons'):
        alternative = entry.get('alternativePackage', {}).get('id')
        reasons = ', '.join(entry['deprecationReasons'])
        reported.append(f'deprecated ({reasons})' + (f', use {alternative}' if alternative else ''))
    return reported


def pins(props_text, global_json_text):
    """The versions named once for the whole build: the props version properties and the pinned SDK."""
    named = dict(VERSION_PIN.findall(props_text))
    named['SDK (global.json)'] = json.loads(global_json_text)['sdk']['version']
    return named


def workflow_tools(texts):
    """The actions and toolchain versions the workflows name, each with the workflows that name it."""
    used = {}
    for workflow, text in texts.items():
        for name, version in ACTION_USE.findall(text) + [(f'{tool} toolchain', version) for tool, version in TOOLCHAIN.findall(text)]:
            used.setdefault((name, version), set()).add(workflow)
    return used


def latest_action(repository):
    """The newest release tag of an action, read anonymously from its git repository; empty when unreachable."""
    completed = subprocess.run(['git', 'ls-remote', '--tags', f'https://github.com/{repository}'],
                               capture_output=True, text=True)
    tags = [match.group(1) for line in completed.stdout.splitlines() if (match := RELEASE_TAG.search(line))]
    return max(tags, key=lambda tag: tuple(int(part) for part in tag[1:].split('.')), default='')


def latest_npm(name):
    """The latest version of an npm package from the registry; empty when unreachable."""
    completed = subprocess.run(['npm', 'view', name, 'version'], capture_output=True, text=True)
    return completed.stdout.strip()


def table(header, rows):
    lines = ['| ' + ' | '.join(header) + ' |', '|' + '---|' * len(header)]
    lines += ['| ' + ' | '.join(str(cell) for cell in row) + ' |' for row in rows]
    return '\n'.join(lines)


def render(restored, pinned, actions, npm, latest_actions=None, latest_packages=None):
    """The report as Markdown: findings first, then everything that has a newer release, then the full inventory."""
    latest_actions = latest_actions or {}
    latest_packages = latest_packages or {}
    flagged = [package for package in restored if package.findings]
    newer = [package for package in restored if package.outdated]
    sections = ['# Dependency report', '']
    sections += ['## Vulnerable and deprecated packages', '',
                 table(['Package', 'Version', 'Findings', 'Projects'],
                       [(package.id, package.resolved, '; '.join(package.findings), ', '.join(sorted(package.projects)))
                        for package in flagged]) if flagged else 'NuGet reports no vulnerable or deprecated package.', '']
    sections += ['## Packages with a newer release', '',
                 table(['Package', 'Resolved', 'Latest', 'Kind', 'Projects'],
                       [(package.id, package.resolved, package.latest, 'direct' if package.direct else 'transitive',
                         ', '.join(sorted(package.projects))) for package in newer]) if newer else 'Every package is current.', '']
    sections += ['## Pinned versions', '', table(['Pin', 'Version'], sorted(pinned.items())), '']
    sections += ['## Workflow actions and toolchains', '',
                 table(['Action or toolchain', 'Pinned', 'Latest release', 'Workflows'],
                       [(name, version, latest_actions.get(name, ''), ', '.join(sorted(workflows)))
                        for (name, version), workflows in sorted(actions.items())]), '']
    sections += ['## Browser check packages', '',
                 table(['Package', 'Pinned', 'Latest'], [(name, version, latest_packages.get(name, '')) for name, version in sorted(npm.items())]), '']
    sections += [f'{len(restored)} restored packages, {len(newer)} with a newer release, {len(flagged)} with findings.', '']
    return '\n'.join(sections)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('--output', type=Path, help='write the Markdown report here instead of standard output')
    parser.add_argument('--offline', action='store_true', help='do not look up the latest actions and npm packages')
    parser.add_argument('--fail-on-findings', action='store_true', help='exit with 1 when a package is vulnerable or deprecated')
    arguments = parser.parse_args(argv)

    restored = packages({kind: dotnet_listing(kind) for kind in LISTINGS})
    pinned = pins(PROPS.read_text(encoding='utf-8'), GLOBAL_JSON.read_text(encoding='utf-8'))
    actions = workflow_tools({path.name: path.read_text(encoding='utf-8') for path in sorted(WORKFLOWS.glob('*.yml'))})
    npm = json.loads(BROWSER_CHECKS.read_text(encoding='utf-8'))['devDependencies']
    latest_actions = {} if arguments.offline else {name: latest_action(name) for name, _ in actions if '/' in name}
    latest_packages = {} if arguments.offline else {name: latest_npm(name) for name in npm}

    report = render(restored, pinned, actions, npm, latest_actions, latest_packages)
    if arguments.output:
        arguments.output.write_text(report, encoding='utf-8')
    else:
        sys.stdout.write(report)
    return 1 if arguments.fail_on_findings and any(package.findings for package in restored) else 0


if __name__ == '__main__':
    sys.exit(main())
