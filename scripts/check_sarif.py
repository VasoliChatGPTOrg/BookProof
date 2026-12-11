#!/usr/bin/env python3
"""Fail closed on any result in required SARIF reports (owner request, #543).

CodeQL uses its default security suite and permits nothing. InspectCode reports from the hint level: a warning or
error is never permitted, and suggestions and hints together are permitted only up to the committed
baseline number, which may shrink and never grow (owner request of 2026-12-06, #543).
"""
import argparse
import collections
import json
from pathlib import Path

RATCHETED_LEVEL = 'note'
BASELINE_KEY = 'permitted_suggestions_and_hints'
# A failed gate names each finding as an annotation with its file and line, so the job log suffices without the
# SARIF artifact (run 807 printed only "12 findings"); this many are listed per report.
LISTED_FINDINGS = 200


def findings(report):
    if report.get('version') != '2.1.0':
        raise ValueError('Expected SARIF 2.1.0')
    runs = report.get('runs')
    if not isinstance(runs, list) or not runs:
        raise ValueError('SARIF has no analysis runs')
    count = 0
    for run in runs:
        if not isinstance(run, dict) or not isinstance(run.get('tool', {}).get('driver'), dict):
            raise ValueError('Invalid SARIF run')
        for invocation in run.get('invocations', []):
            if invocation.get('executionSuccessful') is False:
                raise ValueError('Analysis reported unsuccessful execution')
        results = run.get('results')
        if not isinstance(results, list):
            raise ValueError('SARIF run has no results array')
        if any(not isinstance(result, dict) for result in results):
            raise ValueError('Invalid SARIF result')
        count += len(results)
    return count


def results(report):
    findings(report)
    return [result for run in report['runs'] for result in run['results']]


def annotations(report, limit=LISTED_FINDINGS):
    """GitHub error annotations for the first findings of a report: rule, file, line and message."""
    lines = []
    for result in results(report)[:limit]:
        location = ((result.get('locations') or [{}])[0]).get('physicalLocation') or {}
        path = (location.get('artifactLocation') or {}).get('uri')
        line = (location.get('region') or {}).get('startLine')
        message = ' '.join(((result.get('message') or {}).get('text') or '').split())
        place = ''.join([f' file={path}' if path else '', f',line={line}' if path and line else ''])
        # GitHub retains the message in the log after reaching its annotation limit.
        address = f'{path}:{line}: ' if path and line else f'{path}: ' if path else ''
        lines.append(f"::error{place}::{address}{result.get('ruleId') or 'finding'}: {message}".rstrip())
    return lines


def ratchet(found, permitted):
    """Problems that fail the gate, and the number of suggestions and hints that were counted."""
    blocking = collections.Counter(result.get('ruleId', '') for result in found if result.get('level') != RATCHETED_LEVEL)
    problems = [f'{rule}: {count} findings at warning level or higher; none is permitted.' for rule, count in sorted(blocking.items())]
    hints = sum(1 for result in found if result.get('level') == RATCHETED_LEVEL)
    if hints > permitted:
        problems.append(f'{hints} suggestions and hints, the baseline permits {permitted}. Fix the new ones; the baseline does not grow.')
    return problems, hints


def check_baseline(reports, baseline_path):
    found = [result for path in reports for result in results(json.loads(path.read_text(encoding='utf-8-sig')))]
    permitted = json.loads(baseline_path.read_text(encoding='utf-8'))[BASELINE_KEY]
    problems, hints = ratchet(found, permitted)
    print(f'{hints} suggestions and hints; the baseline permits {permitted}.')
    for rule, count in collections.Counter(result.get('ruleId', '') for result in found).most_common():
        print(f'{count:6} {rule}')
    if hints < permitted:
        print(f'::notice::Lower "{BASELINE_KEY}" in {baseline_path} from {permitted} to {hints}.')
    for line in problems:
        print(f'::error::{line}')
    return int(bool(problems))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('reports', nargs='+', type=Path)
    parser.add_argument('--baseline', type=Path, help='file with the permitted number of suggestions and hints')
    args = parser.parse_args()
    if args.baseline:
        return check_baseline(args.reports, args.baseline)

    total = 0
    for path in args.reports:
        report = json.loads(path.read_text(encoding='utf-8-sig'))
        count = findings(report)
        print(f'{path}: {count} findings')
        for line in annotations(report):
            print(line)
        total += count
    if total:
        print(f'::error::{total} static analysis findings; required count is zero.')
    return int(total != 0)


if __name__ == '__main__':
    raise SystemExit(main())
