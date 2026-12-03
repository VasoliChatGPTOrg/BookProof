"""Retain what is needed of the Actions history and of the automated releases.

Runs, per workflow: the newest successful run, the newest failed run when it is newer than that success (or when the
workflow has never succeeded), every run that has not completed, the run that is doing the cleanup, and explicit keeps
(a `[keep]` title or an ID in BOOKPROOF_KEEP_RUNS). Everything else is deleted, in every workflow including this one.

Releases: the newest automated release and the two before it stay; older automated releases are deleted, so there are
never three or more old ones. Drafts belong to builds in progress and version releases (`v…`) are never touched.
"""
import argparse
import os
import re
import time

from build_github import GitHub

# Conclusions that say a run found a problem; cancelled and skipped runs explain nothing and are not retained.
FAILED = {'failure', 'timed_out', 'startup_failure', 'action_required'}
OLD_RELEASES_KEPT = 2
AUTOMATED_RELEASE_TAGS = ('build-', 'windows-test-')


def keep_ids(value):
    tokens = value.replace(',', ' ').split()
    if any(not re.fullmatch(r'[1-9][0-9]*', token) for token in tokens):
        raise ValueError('BOOKPROOF_KEEP_RUNS must contain numeric Actions run IDs separated by spaces or commas')
    return {int(token) for token in tokens}


def marked(run, keep):
    return run['id'] in keep or '[keep]' in run['display_title'].lower()


def retained(runs):
    """IDs of one workflow's runs that show its state: the newest success and a newer failure, if there is one."""
    finished = sorted((run for run in runs if run['status'] == 'completed'), key=lambda run: run['run_number'], reverse=True)
    success = next((run for run in finished if run['conclusion'] == 'success'), None)
    failure = next((run for run in finished if run['conclusion'] in FAILED), None)
    kept = {success['id']} if success else set()
    if failure and (not success or failure['run_number'] > success['run_number']):
        kept.add(failure['id'])
    return kept


def candidates(runs, keep):
    """Completed runs of every workflow that nothing retains, newest first."""
    workflows = {}
    for run in runs:
        workflows.setdefault(run['workflow_id'], []).append(run)
    kept = set().union(*(retained(group) for group in workflows.values())) if workflows else set()
    return sorted((run for run in runs if run['status'] == 'completed' and run['id'] not in kept and not marked(run, keep)),
                  key=lambda run: (run['workflow_id'], -run['run_number']))


def old_releases(releases):
    """Published automated releases beyond the newest and the old ones that stay."""
    automated = sorted((release for release in releases if not release['draft'] and release['tag_name'].startswith(AUTOMATED_RELEASE_TAGS)),
                       key=lambda release: release['created_at'], reverse=True)
    return automated[1 + OLD_RELEASES_KEPT:]


def clean(api, keep, apply):
    runs = {run['id']: run for run in api.pages('actions/runs', 'workflow_runs')}
    selected = candidates(runs.values(), keep)
    print(f'{len(selected)} of {len(runs)} runs eligible for cleanup.')
    for run in selected:
        path = f"actions/runs/{run['id']}"
        if not apply:
            print(f"Would delete run {run['id']} of {run['name']} ({run['conclusion']})")
            continue
        current = api.find(path)
        if not current or current['workflow_id'] != run['workflow_id'] or current['status'] != 'completed':
            continue
        if current['run_attempt'] != run['run_attempt'] or marked(current, keep):
            continue
        api.request(path, 'DELETE')
        print(f"Deleted run {run['id']} of {run['name']} ({run['conclusion']})", flush=True)
        time.sleep(1)


def clean_releases(api, apply):
    releases = list(api.pages('releases'))
    selected = old_releases(releases)
    print(f'{len(selected)} of {len(releases)} releases eligible for cleanup.')
    for release in selected:
        if not apply:
            print(f"Would delete release {release['tag_name']}")
            continue
        current = api.find(f"releases/{release['id']}")
        if not current or current['draft'] or current['tag_name'] != release['tag_name']:
            continue
        api.request(f"releases/{release['id']}", 'DELETE')
        print(f"Deleted release {release['tag_name']}", flush=True)
        time.sleep(1)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    # The run doing the cleanup is still in progress and is kept by that; its ID also protects a rerun of it.
    current_run = os.environ.get('GITHUB_RUN_ID', '')
    github = GitHub()
    clean(github, keep_ids(os.environ.get('BOOKPROOF_KEEP_RUNS', '') + ' ' + current_run), args.apply)
    clean_releases(github, args.apply)
