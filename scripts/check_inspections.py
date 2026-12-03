#!/usr/bin/env python3
"""Run the ReSharper inspections over BookProof.slnx and compare their counts with a baseline that may only shrink.

The pinned JetBrains.ReSharper.GlobalTools in .config/dotnet-tools.json runs `jb inspectcode` at the HINT level, so
every reported inspection counts. The shared profile is .editorconfig, with BookProof.slnx.DotSettings for what
.editorconfig cannot express; personal settings layers are never read. The SARIF report is reduced to counts per
project and inspection and compared with scripts/inspection-baseline.json:

- an inspection that is not listed for its project, or a count above the listed one, fails;
- a listed count that fell, or an inspection that disappeared, is reported, and --write records it;
- --write only lowers or removes entries, so the baseline can never accept a new finding.

A reduction does not fail, because a full inspection takes long enough that every change would otherwise need one;
recording it keeps the allowance from hiding new findings later.

An empty baseline means the command requires zero findings. --report reads an existing SARIF file instead of
running the inspection, for repeated comparisons and for the tests.
"""
import argparse
import json
from pathlib import Path, PurePosixPath
import subprocess
import sys
import tempfile
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[1]
BASELINE = ROOT / 'scripts' / 'inspection-baseline.json'
SOLUTION = 'BookProof.slnx'
SEVERITY = 'HINT'
# Only the repository's shared settings count: a developer's global or personal layers never change the result.
IGNORED_SETTINGS_LAYERS = 'GlobalAll;GlobalPerProduct;SolutionPersonal;ProjectPersonal'
# Generated and build output files are not source; their findings belong to the generator.
EXCLUDED_PARTS = {'bin', 'obj'}


def run_inspection(root, output, dotnet='dotnet'):
    """Restores the pinned tool and writes a SARIF report of every finding at the HINT level."""
    output.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run([dotnet, 'tool', 'restore'], cwd=root, check=True)
    subprocess.run([dotnet, 'jb', 'inspectcode', SOLUTION, f'--severity={SEVERITY}', '--format=Sarif',
                    f'--output={output}', f'--disable-settings-layers:{IGNORED_SETTINGS_LAYERS}',
                    '--properties:Configuration=Release'], cwd=root, check=True)


def project_of(path):
    """The project directory that owns a repository-relative path, such as src/BookProof.Core."""
    parts = PurePosixPath(path).parts
    if len(parts) > 2 and parts[0] in ('src', 'tests', 'tools'):
        return '/'.join(parts[:2])
    return parts[0] if len(parts) > 1 else '.'


def finding_path(result):
    """The repository-relative file of a SARIF result, or None for a finding without a file."""
    for location in result.get('locations', []):
        uri = location.get('physicalLocation', {}).get('artifactLocation', {}).get('uri')
        if uri:
            return unquote(uri).removeprefix('file://').lstrip('/') if '://' in uri else unquote(uri)
    return None


def counts(report):
    """Counts SARIF results by project and inspection, ignoring build output."""
    totals = {}
    for run in report.get('runs', []):
        for result in run.get('results', []):
            path = finding_path(result) or '.'
            if EXCLUDED_PARTS.intersection(PurePosixPath(path).parts):
                continue
            project = totals.setdefault(project_of(path), {})
            project[result['ruleId']] = project.get(result['ruleId'], 0) + 1
    return {name: dict(sorted(rules.items())) for name, rules in sorted(totals.items())}


def compare(actual, allowed):
    """Returns ( grown, shrunk ): entries above their allowance, and allowances above what remains."""
    grown, shrunk = [], []
    for project in sorted(set(actual) | set(allowed)):
        found, listed = actual.get(project, {}), allowed.get(project, {})
        for rule in sorted(set(found) | set(listed)):
            count, limit = found.get(rule, 0), listed.get(rule, 0)
            if count > limit:
                grown.append((project, rule, count, limit))
            elif count < limit:
                shrunk.append((project, rule, count, limit))
    return grown, shrunk


def recorded(actual, allowed):
    """The baseline after recording every reduction; growth is never recorded."""
    result = {}
    for project, rules in allowed.items():
        kept = {rule: min(limit, actual.get(project, {}).get(rule, 0)) for rule, limit in rules.items()}
        kept = {rule: count for rule, count in sorted(kept.items()) if count}
        if kept:
            result[project] = kept
    return dict(sorted(result.items()))


def total(entries):
    return sum(sum(rules.values()) for rules in entries.values())


def check(actual, baseline_path, write=False):
    allowed = json.loads(baseline_path.read_text(encoding='utf-8')) if baseline_path.exists() else {}
    grown, shrunk = compare(actual, allowed)
    for project, rule, count, limit in grown:
        print(f'New inspection findings: {project} {rule} reports {count}, the baseline allows {limit}.')
    if write and shrunk:
        baseline_path.write_text(json.dumps(recorded(actual, allowed), indent=2) + '\n', encoding='utf-8')
        print(f'Recorded {len(shrunk)} reduced or removed inspection entries.')
    elif shrunk:
        for project, rule, count, limit in shrunk:
            print(f'Fewer inspection findings: {project} {rule} reports {count}, the baseline lists {limit}.')
        print('Run scripts/check_inspections.py --write to record the reduction, so the allowance cannot hide new findings.')
    print(f'{total(actual)} inspection findings in {sum(map(len, actual.values()))} project rules; '
          f'the baseline allows {total(allowed)}.')
    return 1 if grown else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--write', action='store_true', help='Record reduced and removed findings in the baseline')
    parser.add_argument('--report', type=Path, help='Compare an existing SARIF report instead of running the inspection')
    parser.add_argument('--keep-report', type=Path, help='Also save the SARIF report of this run at this path')
    parser.add_argument('--baseline', type=Path, default=BASELINE)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--dotnet', default='dotnet', help='.NET SDK executable')
    args = parser.parse_args()
    if args.report:
        report_path = args.report
    else:
        report_path = args.keep_report or Path(tempfile.mkdtemp()) / 'inspection.sarif'
        run_inspection(args.root, report_path.resolve(), args.dotnet)
    report = json.loads(report_path.read_text(encoding='utf-8-sig'))
    return check(counts(report), args.baseline, args.write)


if __name__ == '__main__':
    sys.exit(main())
