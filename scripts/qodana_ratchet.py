#!/usr/bin/env python3
"""Hold the Qodana problem count to a baseline that only falls, by a required step on every counted run.

The baseline is the count the last passing run recorded (the QODANA_BASELINE repository variable). A counted run
(a push to main or a manual run) passes only when its count is at most the baseline minus the step, or zero once
fewer problems than one step remain; its count then becomes the next baseline, so a larger fall still leaves the
next run owing a full step. A pull request does not move the baseline and passes when it does not exceed it.
The first run, with no baseline recorded, only records its count.

    python3 scripts/qodana_ratchet.py --sarif qodana.sarif.json --baseline "$QODANA_BASELINE" --event push
"""
import argparse
import json
import os
from pathlib import Path

REQUIRED_STEP = 100
OBSERVING_EVENTS = ('pull_request',)


def problem_count(sarif):
    """Every result of every run in the report counts, whatever its severity."""
    return sum(len(run.get('results') or []) for run in sarif.get('runs') or [])


def parse_baseline(text):
    """An unset or empty variable means that nothing is recorded yet; anything else must be a count."""
    text = (text or '').strip()
    if not text:
        return None
    if not text.isdigit():
        raise ValueError(f'The recorded baseline {text!r} is not a problem count.')
    return int(text)


def judge(count, baseline, event, step=REQUIRED_STEP):
    """Return (passed, next baseline or None when it stays, explanation)."""
    if baseline is None:
        if event in OBSERVING_EVENTS:
            return True, None, f'{count} problems; no baseline is recorded yet and a pull request does not record one.'
        return True, count, f'{count} problems recorded as the first baseline.'
    if event in OBSERVING_EVENTS:
        passed = count <= baseline
        return passed, None, f'{count} problems against the baseline {baseline}; a pull request may not exceed it.'
    allowed = max(0, baseline - step)
    if count > allowed:
        return False, None, (f'{count} problems; the baseline {baseline} requires at most {allowed} '
                             f'(a fall of at least {min(step, baseline)}).')
    return True, count, f'{count} problems, down from {baseline}; the next run must reach {max(0, count - step)}.'


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--sarif', type=Path, required=True, help='The qodana.sarif.json report of this run')
    parser.add_argument('--baseline', default='', help='The recorded baseline; empty when none is recorded')
    parser.add_argument('--event', default='push', help='The GitHub event name of this run')
    args = parser.parse_args()

    count = problem_count(json.loads(args.sarif.read_text(encoding='utf-8')))
    passed, recorded, explanation = judge(count, parse_baseline(args.baseline), args.event)
    print(('Qodana baseline: ' if passed else '::error::Qodana baseline: ') + explanation)

    if output := os.environ.get('GITHUB_OUTPUT'):
        with open(output, 'a', encoding='utf-8') as file:
            file.write(f'count={count}\nrecord={"" if recorded is None else recorded}\n')
    if summary := os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(summary, 'a', encoding='utf-8') as file:
            file.write(f'### Qodana baseline\n\n{explanation}\n')
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
