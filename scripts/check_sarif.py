#!/usr/bin/env python3
"""Fail closed on any result in required SARIF reports (owner request, #543).

CodeQL uses its default security suite and permits nothing. InspectCode reports from the hint level: a warning or
error is never permitted, and a suggestion or hint is permitted only up to the count its rule has in the committed
baseline, which may shrink and never grow (owner request of 2026-12-06, #543).
"""
import argparse
import collections
import json
from pathlib import Path

RATCHETED_LEVEL = 'note'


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


def rule_counts(found):
    """Suggestions and hints per rule; the levels the baseline may carry."""
    return collections.Counter(result.get('ruleId', '') for result in found if result.get('level') == RATCHETED_LEVEL)


def ratchet(found, baseline):
    """Problems that fail the gate and reductions that the baseline should record."""
    problems = []
    blocking = collections.Counter(result.get('ruleId', '') for result in found if result.get('level') != RATCHETED_LEVEL)
    for rule, count in sorted(blocking.items()):
        problems.append(f'{rule}: {count} findings at warning level or higher; none is permitted.')
    counts = rule_counts(found)
    for rule, count in sorted(counts.items()):
        allowed = baseline.get(rule, 0)
        if count > allowed:
            problems.append(f'{rule}: {count} findings, the baseline permits {allowed}. Fix the new ones; the baseline does not grow.')
    reductions = [f'{rule}: {allowed} -> {counts.get(rule, 0)}' for rule, allowed in sorted(baseline.items()) if counts.get(rule, 0) < allowed]
    return problems, reductions


def check_baseline(reports, baseline_path, update):
    found = [result for path in reports for result in results(json.loads(path.read_text(encoding='utf-8-sig')))]
    if update:
        counts = rule_counts(found)
        baseline_path.write_text(json.dumps(dict(sorted(counts.items())), indent=2) + '\n', encoding='utf-8')
        print(f'{baseline_path}: {sum(counts.values())} findings in {len(counts)} rules recorded.')
        return 0
    baseline = json.loads(baseline_path.read_text(encoding='utf-8'))
    problems, reductions = ratchet(found, baseline)
    print(f'{len(found)} findings; the baseline permits {sum(baseline.values())} in {len(baseline)} rules.')
    for line in reductions:
        print(f'::notice::Lower the baseline in {baseline_path}: {line}')
    for line in problems:
        print(f'::error::{line}')
    return int(bool(problems))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('reports', nargs='+', type=Path)
    parser.add_argument('--baseline', type=Path, help='per-rule counts of permitted suggestions and hints')
    parser.add_argument('--update-baseline', action='store_true', help='rewrite the baseline from the reports')
    args = parser.parse_args()
    if args.baseline:
        return check_baseline(args.reports, args.baseline, args.update_baseline)

    total = 0
    for path in args.reports:
        count = findings(json.loads(path.read_text(encoding='utf-8-sig')))
        print(f'{path}: {count} findings')
        total += count
    if total:
        print(f'::error::{total} static analysis findings; required count is zero.')
    return int(total != 0)


if __name__ == '__main__':
    raise SystemExit(main())
