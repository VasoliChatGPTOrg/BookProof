"""Retain what is needed of the Actions history and of the automated releases.

Runs, per workflow: the newest successful run, the newest failed run when it is newer than that success (or when the
workflow has never succeeded), every run that has not completed, the run that is doing the cleanup, and explicit keeps
(a `[keep]` title or an ID in BOOKPROOF_KEEP_RUNS). Everything else is deleted, including completed runs of retired or callable-only workflows. Main results take precedence over feature branch runs; cleanup-review runs have their own retention group. Orphaned artifacts are removed after confirming their parent run no longer exists.

Releases: the newest automated release and the two before it stay; older automated releases are deleted, so there are
never three or more old ones. Drafts belong to builds in progress and version releases (`v…`) are never touched.
"""
import argparse
from pathlib import Path
from urllib.error import HTTPError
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


def standalone_workflows(root):
    """Current independent workflows; callable-only YAML has no independent runs to retain."""
    paths = set()
    for path in (root / '.github/workflows').glob('*'):
        if path.suffix not in ('.yml', '.yaml'):
            continue
        source = path.read_text(encoding='utf-8')
        on = re.search(r'^on:[^\n]*\n((?:[ \t]+[^\n]*\n|\n|#[^\n]*\n)*)', source, re.MULTILINE)
        triggers = set(re.findall(r'^  ([\w-]+):', on.group(1), re.MULTILINE)) if on else set()
        if triggers != {'workflow_call'}:
            paths.add(path.relative_to(root).as_posix())
    return paths


def retired(run, active):
    path = run.get('path', '').split('@', 1)[0]
    return active is not None and path.startswith('.github/workflows/') and path not in active


def review(run):
    return '[cleanup-review]' in run.get('display_title', '').lower()


def marked(run, keep):
    return run['id'] in keep or '[keep]' in run['display_title'].lower()


def retained(runs):
    """IDs of one workflow's runs that show its state: the newest success and a newer failure, if there is one."""
    finished = sorted((run for run in runs if run['status'] == 'completed'), key=lambda run: run['run_number'], reverse=True)
    main = [run for run in finished if run.get('head_branch') == 'main']
    if any(run['conclusion'] in FAILED | {'success'} for run in main):
        finished = main
    success = next((run for run in finished if run['conclusion'] == 'success'), None)
    failure = next((run for run in finished if run['conclusion'] in FAILED), None)
    kept = {success['id']} if success else set()
    if failure and (not success or failure['run_number'] > success['run_number']):
        kept.add(failure['id'])
    return kept


def candidates(runs, keep, active=None):
    """Completed runs of every workflow that nothing retains, newest first."""
    workflows = {}
    for run in runs:
        if not retired(run, active):
            workflows.setdefault((run['workflow_id'], review(run)), []).append(run)
    kept = set().union(*(retained(group) for group in workflows.values())) if workflows else set()
    return sorted((run for run in runs if run['status'] == 'completed' and run['id'] not in kept and not marked(run, keep)),
                  key=lambda run: (run['workflow_id'], -run['run_number']))


def old_releases(releases):
    """Published automated releases beyond the newest and the old ones that stay."""
    automated = sorted((release for release in releases if not release['draft'] and release['tag_name'].startswith(AUTOMATED_RELEASE_TAGS)),
                       key=lambda release: release['created_at'], reverse=True)
    return automated[1 + OLD_RELEASES_KEPT:]


def delete(api, path):
    try:
        api.request(path, 'DELETE')
        return True
    except HTTPError as error:
        if error.code != 404:
            raise
        return False


def clean(api, keep, apply, active=None):
    runs = {run['id']: run for run in api.pages('actions/runs', 'workflow_runs')}
    selected = candidates(runs.values(), keep, active)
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
        if not delete(api, path):
            continue
        print(f"Deleted run {run['id']} of {run['name']} ({run['conclusion']})", flush=True)
        time.sleep(1)


def clean_artifacts(api, keep, apply):
    """Remove orphan artifacts only after confirming their run no longer exists."""
    runs = {run['id'] for run in api.pages('actions/runs', 'workflow_runs')}
    artifacts = list(api.pages('actions/artifacts', 'artifacts'))
    orphaned = [artifact for artifact in artifacts
                if (artifact.get('workflow_run') or {}).get('id')
                and artifact['workflow_run']['id'] not in runs | keep]
    print(f'{len(orphaned)} of {len(artifacts)} artifacts have no listed run; checking individually.')
    for artifact in orphaned:
        run_id = artifact['workflow_run']['id']
        if api.find(f'actions/runs/{run_id}') is not None:
            continue
        path = f"actions/artifacts/{artifact['id']}"
        print(f"{'Deleting' if apply else 'Would delete'} orphan artifact {artifact['id']} ({artifact['name']})")
        if apply:
            delete(api, path)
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
        if not delete(api, f"releases/{release['id']}"):
            continue
        print(f"Deleted release {release['tag_name']}", flush=True)
        time.sleep(1)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    # The run doing the cleanup is still in progress and is kept by that; its ID also protects a rerun of it.
    current_run = os.environ.get('GITHUB_RUN_ID', '')
    github = GitHub()
    keep = keep_ids(os.environ.get('BOOKPROOF_KEEP_RUNS', '') + ' ' + current_run)
    active = standalone_workflows(Path(__file__).resolve().parents[1])
    if not active:
        raise RuntimeError('No current standalone workflows found; refusing to delete history')
    clean(github, keep, args.apply, active)
    clean_artifacts(github, keep, args.apply)
    clean_releases(github, args.apply)
