"""Retain the newest six completed desktop builds, active runs and explicit keeps."""
import argparse
import os
import re
import time

from build_github import GitHub

RECENT_BUILDS = 6
WORKFLOW_FILE = 'build.yml'


def keep_ids(value):
    tokens = value.replace(',', ' ').split()
    if any(not re.fullmatch(r'[1-9][0-9]*', token) for token in tokens):
        raise ValueError('BOOKPROOF_KEEP_RUNS must contain numeric Actions run IDs separated by spaces or commas')
    return {int(token) for token in tokens}


def marked(run, keep):
    return run['id'] in keep or '[keep]' in run['display_title'].lower()


def candidates(runs, keep):
    finished = sorted((run for run in runs if run['status'] == 'completed'),
                      key=lambda run: run['run_number'], reverse=True)
    return [run for run in finished[RECENT_BUILDS:] if not marked(run, keep)]


def clean(api, keep, apply):
    workflow = api.request(f'actions/workflows/{WORKFLOW_FILE}')
    runs = {run['id']: run for run in api.pages(f"actions/workflows/{workflow['id']}/runs", 'workflow_runs')}
    selected = candidates(runs.values(), keep)
    print(f'{len(selected)} of {len(runs)} {WORKFLOW_FILE} runs eligible for cleanup.')
    for run in selected:
        path = f"actions/runs/{run['id']}"
        if not apply:
            print(f"Would delete run {run['id']} ({run['conclusion']})")
            continue
        current = api.find(path)
        if not current or current['workflow_id'] != workflow['id'] or current['status'] != 'completed':
            continue
        if current['run_attempt'] != run['run_attempt'] or marked(current, keep):
            continue
        api.request(path, 'DELETE')
        print(f"Deleted run {run['id']} ({run['conclusion']})", flush=True)
        time.sleep(1)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    clean(GitHub(), keep_ids(os.environ.get('BOOKPROOF_KEEP_RUNS', '')), args.apply)
