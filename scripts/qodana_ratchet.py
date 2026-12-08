#!/usr/bin/env python3
"""Hold the Qodana problem count to a baseline that only falls, by a required step on every counted run.

The baseline is the count the last passing run recorded (the QODANA_BASELINE repository variable). A counted run
(a push to main or a manual run) passes only when its count is at most the baseline minus the step; its count then
becomes the next baseline, so a larger fall still leaves the next run owing a full step. The step never asks for
fewer than TOLERATED problems: up to that many do not fail the build, but every one of them is reported as a
problem that must be fixed (owner decision of 2026-12-07). A pull request does not move the baseline and passes
when it exceeds neither the baseline nor the tolerance. The first run, with no baseline recorded, only records its
count.

    python3 scripts/qodana_ratchet.py --sarif qodana.sarif.json --baseline "$QODANA_BASELINE" --event push
"""
import argparse
import json
import os
from pathlib import Path

REQUIRED_STEP = 100
# Problems that do not fail the build yet must still be fixed: each run reports them as owed work.
TOLERATED = 10
OBSERVING_EVENTS = ('pull_request',)
# The SARIF artifact and the Qodana Cloud report are out of reach of some readers of the job log, and Qodana annotates
# only problems that are new against its own previous report, so the log names each counted problem up to this many.
LISTED_PROBLEMS = 200


def problem_count(sarif):
    """Every result of every run in the report counts, whatever its severity."""
    return sum(len(run.get('results') or []) for run in sarif.get('runs') or [])


def describe_problems(sarif, limit=LISTED_PROBLEMS):
    """One line per counted result: its rule, its first location and its message, in report order."""
    lines = []
    for run in sarif.get('runs') or []:
        for result in run.get('results') or []:
            if len(lines) == limit:
                return lines
            location = ((result.get('locations') or [{}])[0]).get('physicalLocation') or {}
            path = (location.get('artifactLocation') or {}).get('uri') or '(no location)'
            line = (location.get('region') or {}).get('startLine')
            message = ' '.join(((result.get('message') or {}).get('text') or '').split())
            lines.append(f"{result.get('ruleId') or '(no rule)'} {path}{f':{line}' if line else ''} {message}".rstrip())
    return lines


def parse_baseline(text):
    """An unset or empty variable means that nothing is recorded yet; anything else must be a count."""
    text = (text or '').strip()
    if not text:
        return None
    if not text.isdigit():
        raise ValueError(f'The recorded baseline {text!r} is not a problem count.')
    return int(text)


def judge(count, baseline, event, step=REQUIRED_STEP, tolerated=TOLERATED):
    """Return (passed, next baseline or None when it stays, explanation)."""
    owed = f' {count} tolerated problems must still be fixed.' if 0 < count <= tolerated else ''
    if baseline is None:
        if event in OBSERVING_EVENTS:
            return True, None, f'{count} problems; no baseline is recorded yet and a pull request does not record one.{owed}'
        return True, count, f'{count} problems recorded as the first baseline.{owed}'
    if event in OBSERVING_EVENTS:
        passed = count <= max(baseline, tolerated)
        return passed, None, f'{count} problems against the baseline {baseline}; a pull request may not exceed it.{owed}'
    allowed = max(tolerated, baseline - step)
    if count > allowed:
        return False, None, (f'{count} problems; the baseline {baseline} requires at most {allowed} '
                             f'(a fall of at least {baseline - allowed}).')
    recorded = count if count <= baseline else None
    return True, recorded, f'{count} problems, down from {baseline}; the next run must reach {max(tolerated, count - step)}.{owed}'


def owes_fixes(count, tolerated=TOLERATED):
    """Tolerated problems pass the build but remain required work."""
    return 0 < count <= tolerated


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--sarif', type=Path, required=True, help='The qodana.sarif.json report of this run')
    parser.add_argument('--baseline', default='', help='The recorded baseline; empty when none is recorded')
    parser.add_argument('--event', default='push', help='The GitHub event name of this run')
    args = parser.parse_args()

    sarif = json.loads(args.sarif.read_text(encoding='utf-8'))
    count = problem_count(sarif)
    for line in describe_problems(sarif):
        print('Qodana problem: ' + line)
    passed, recorded, explanation = judge(count, parse_baseline(args.baseline), args.event)
    print(('Qodana baseline: ' if passed else '::error::Qodana baseline: ') + explanation)
    if passed and owes_fixes(count):
        print(f'::warning::Qodana: {count} tolerated problems remain; they do not fail the build but must be fixed.')

    if output := os.environ.get('GITHUB_OUTPUT'):
        with open(output, 'a', encoding='utf-8') as file:
            file.write(f'count={count}\nrecord={"" if recorded is None else recorded}\n')
    if summary := os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(summary, 'a', encoding='utf-8') as file:
            file.write(f'### Qodana baseline\n\n{explanation}\n')
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
