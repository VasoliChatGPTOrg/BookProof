#!/usr/bin/env python3
"""Fail closed on any result in required SARIF reports (owner request, #543).

InspectCode reports warning and higher; CodeQL uses its default security suite.
No baseline or suppression is applied to the reports here.
"""
import argparse
import json
from pathlib import Path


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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('reports', nargs='+', type=Path)
    args = parser.parse_args()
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
