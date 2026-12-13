#!/usr/bin/env python3
"""Describe the registered C# owners and the exact packages selected by the module workflow."""
import argparse
from collections import Counter
import json
from pathlib import Path

from auto_cleanup import git, integration_format_paths, owned_paths
from module_build import REGISTRY, ROOT, SOURCE_REPOSITORY, WORK, dependency_closure


def scope_report(root, paths, registry):
    """Measure each tracked C# file once, including sources linked by multiple platform heads."""
    sizes = {path: sum(bool(line.strip()) for line in (root / path).read_text(encoding='utf-8-sig').splitlines())
             for path in set(paths) if path.endswith('.cs')}
    integration = set(owned_paths(sizes, 'integration', registry))
    formatted = set(integration_format_paths(sizes, registry))
    application = {path for path in sizes if path.startswith('src/')}
    owners = {m['id']: owned_paths(sizes, m['id'], registry) for m in registry['modules']}
    outside_core = application.difference(owners.get('BookProof.Module.Core', ()),
                                          owners.get('BookProof.Module.Generators', ()))
    rows = ['### C# ownership', '',
            f'{len(owners)} registered packages own {application_share(application, integration, sizes)}.']
    if outside_core != application:
        rows.append(f'Outside Core and Generators, packages own {application_share(outside_core, integration, sizes)}.')
    producers = {name for name, files in owners.items() if any(sizes[p] for p in files if p in application)}
    if plan := registry.get('functional_owners'):
        rows.extend(functional_coverage(plan, producers))
    if workspaces := registry.get('workspaces'):
        packaged = [name for name, package in workspaces.items() if package in producers]
        rows.extend(['', f'**{len(packaged)} of {len(workspaces)} built-in workspaces ({len(packaged) / len(workspaces):.1%})** '
                     'have dedicated packages.'])
        if packaged:
            rows.append(f'Workspace packages cover {", ".join(packaged)}.')
        rows.extend(missing_coverage(workspaces, packaged, 'workspace'))
    rows.extend(['This measures the source split. Feature acceptance is tracked separately.', '',
                 '| Owner | Application | Tests | Tools |', '| --- | ---: | ---: | ---: |'])
    rows.extend(owner_row(name, paths, sizes) for name, paths in owners.items())
    rows.append(owner_row('Integration', integration, sizes))
    rows.extend(['', f'The integration formatter covers **{sum(sizes[path] for path in formatted):,}** nonblank C# lines '
                 f'in {len(formatted):,} files, including {len(formatted - integration):,} files retained for formatting only.',
                 'Counts include comments and exclude generated build output.'])
    rows.extend(host_breakdown(application & integration, sizes, sum(sizes[p] for p in application)))
    rows.extend(dependency_impact(registry['modules']))
    return '\n'.join(rows)


def dependency_impact(modules):
    """Measure propagation of a change confined to one package, before cache lookup."""
    if not modules:
        return
    graph = {m['id'].lower(): {'resolved_dependencies': [d.lower() for d in m.get('dependencies', [])]}
             for m in modules}
    consumers = Counter(name for module in graph.values() for name in dependency_closure(module, graph))
    yield ''
    yield '#### Package version impact'
    yield ''
    yield f'**{len(graph) - len(consumers)} of {len(graph)}** packages have no downstream package consumers.'
    if not consumers:
        return
    yield 'A change confined to one shared package also changes each dependent version once.'
    yield 'Shared inputs and cache availability can affect the actual CI workload.'
    yield ''
    yield '| Changed package | Versions affected, including itself |'
    yield '| --- | ---: |'
    names = [m['id'] for m in modules if m['id'].lower() in consumers]
    for name in sorted(names, key=lambda item: (-consumers[item.lower()], item)):
        yield f'| {name} | {consumers[name.lower()] + 1} |'


def functional_coverage(plan, producers):
    """Count a proposed owner once even when several packages deliver it."""
    started = [name for name, packages in plan.items() if not producers.isdisjoint(packages)]
    yield ''
    yield (f'**{len(started)} of {len(plan)} functional owners ({len(started) / len(plan):.1%})** '
           'have packaged application code, including partial extractions.')
    if started:
        yield f'Packaged code belongs to {", ".join(started)}.'
    yield from missing_coverage(plan, started, 'functional area')


def missing_coverage(plan, started, kind):
    """Keep inventory order and distinguish a missing feature from a missing layout."""
    pending = [name for name in plan if name not in started]
    if not pending:
        return
    noun = kind if len(pending) == 1 else kind + 's'
    yield ''
    yield f'<details><summary>{len(pending)} {noun} without packaged application code</summary>'
    yield ''
    for name in pending:
        yield f'- {name}'
    yield ''
    yield '</details>'
    yield ''


def application_share(paths, integration, sizes):
    """Use the same source scope for the packaged line count and its denominator."""
    total = sum(sizes[path] for path in paths)
    extracted = sum(sizes[path] for path in paths - integration)
    share = f'{extracted / total:.1%}' if total else 'n/a'
    return f'**{extracted:,} of {total:,} application lines ({share})**'


def host_area(path):
    """Match the MOD-01 inventory using the source path, including every linked file only once."""
    project, _, relative = path.removeprefix('src/').partition('/')
    folder, separator, _ = relative.partition('/')
    if project in ('BookProof.SingleView', 'BookProof.Android', 'BookProof.Browser', 'BookProof.iOS') or (
            project == 'BookProof.App' and (not separator or folder == 'Startup')):
        return 'Desktop root, Startup and platform heads'
    if project != 'BookProof.App':
        return 'Other projects'
    return folder if folder in ('Studio', 'Dialogs') else 'Other desktop folders'


def area_table(areas):
    """Order by remaining work, breaking ties consistently across file enumeration orders."""
    yield ''
    yield '| Source location | Files | C# lines |'
    yield '| --- | ---: | ---: |'
    for area, counts in sorted(areas.items(), key=lambda item: (-sum(item[1]), item[0])):
        yield f'| {area} | {len(counts):,} | {sum(counts):,} |'


def host_breakdown(paths, sizes, application_lines):
    """Describe the source that has not yet moved to a registered package."""
    areas = {}
    window = {}
    for path in paths:
        area = host_area(path)
        areas.setdefault(area, []).append(sizes[path])
        if area == 'Studio' and Path(path).name.startswith('StudioWindow.'):
            relative = path.removeprefix('src/BookProof.App/Studio/')
            folder, separator, _ = relative.partition('/')
            window.setdefault(folder if separator else 'Studio root', []).append(sizes[path])
    total = sum(sizes[path] for path in paths)
    rows = ['', '### Application code in integration', '',
            f'**{total:,}** nonblank application lines in {len(paths):,} files remain outside registered packages.']
    if application_lines:
        rows.append(f'This is **{total / application_lines:.1%} of application code**.')
    if areas:
        rows.extend(area_table(areas))
        rows.extend(['', 'Startup and platform files are a reference point. Other folders still contain routing and lifecycle code.'])
    if window:
        lines = sum(map(sum, window.values()))
        files = sum(map(len, window.values()))
        share = f'{lines / total:.1%}' if total else 'n/a'
        rows.extend(['', '#### StudioWindow by folder', '',
                     f'The Studio row includes **{lines:,}** lines in {files:,} StudioWindow files ({share} of integration).'])
        rows.extend(area_table(window))
    return rows


def owner_row(owner, paths, sizes):
    values = [sum(sizes[path] for path in paths if path.startswith(folder)) for folder in ('src/', 'tests/', 'tools/')]
    return f'| {owner} | ' + ' | '.join(f'{value:,}' for value in values) + ' |'


def package_report(entries, commit):
    """The verified lock records a package's source SHA even when a retry reuses the very same commit."""
    reused = sum(entry['source_commit'] != commit for entry in entries)
    rows = [f'### Verified packages ({len(entries)})', '',
            f'Reused **{reused} of {len(entries)}** packages from other commits. The source SHA identifies the tested binary.',
            'A cleanup commit appears only when verified corrections change files.', '',
            '| Package | Source commit | Origin |', '| --- | --- | --- |']
    for entry in entries:
        source = entry['source_commit']
        origin = 'Current commit' if source == commit else 'Reused'
        rows.append(f"| {entry['id']} | [`{source[:8]}`]({SOURCE_REPOSITORY}/commit/{source}) | {origin} |")
    return '\n'.join(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', choices=('scope', 'packages'))
    args = parser.parse_args()
    if args.report == 'scope':
        paths = git('ls-files', '-z', '--', 'src', 'tests', 'tools').decode().split('\0')
        print(scope_report(ROOT, paths, json.loads((ROOT / REGISTRY).read_text())))
    else:
        lock = json.loads((ROOT / WORK / 'composition.lock.json').read_text())
        print(package_report(lock['modules'], git('rev-parse', 'HEAD').decode().strip()))


if __name__ == '__main__':
    main()
