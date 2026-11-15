#!/usr/bin/env python3
"""Replace obsolete main CI archives for one runtime without touching release assets."""
import argparse
import json
import os
from pathlib import Path
import re
import time
import urllib.error
import urllib.parse
import urllib.request

from package import RUNTIMES

WORKFLOW = '.github/workflows/build.yml'
MAIN = 'main'
EVENTS = {'push', 'workflow_dispatch'}


def eligible_run(run):
    return run.get('head_branch') == MAIN and run.get('event') in EVENTS and (run.get('path') or '').split('@')[0] == WORKFLOW


def obsolete_artifacts(artifacts, current, runtime, lookup_run):
    if runtime not in RUNTIMES or not eligible_run(current):
        raise ValueError('Rotation is restricted to this workflow on main and a known runtime')
    candidates = []
    for artifact in artifacts:
        owner = artifact.get('workflow_run') or {}
        run_id = owner.get('id')
        if artifact.get('name') != 'BookProof-' + runtime or artifact.get('expired') or owner.get('head_branch') != MAIN or not isinstance(run_id, int) or run_id >= current['id']:
            continue
        run = lookup_run(run_id)
        if eligible_run(run) and run.get('created_at', '') and run['created_at'] < current['created_at']:
            candidates.append(artifact)
    return candidates


class GitHub:
    def __init__(self, repository, token):
        if not re.fullmatch(r'[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+', repository):
            raise ValueError('Use an owner/repository name')
        self.base = 'https://api.github.com/repos/' + repository
        self.token = token
        self.last_delete = 0.0

    def request(self, path, method='GET'):
        if method == 'DELETE':
            time.sleep(max(0, 3.5 - (time.monotonic() - self.last_delete)))
            self.last_delete = time.monotonic()
        request = urllib.request.Request(self.base + path, method=method, headers={
            'Authorization': 'Bearer ' + self.token, 'Accept': 'application/vnd.github+json',
            'X-GitHub-Api-Version': '2022-11-28', 'User-Agent': 'BookProof-CI-artifact-rotation',
        })
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                data = response.read()
                return json.loads(data) if data else None
        except urllib.error.HTTPError as error:
            raise RuntimeError(f'GitHub {method} {path} returned HTTP {error.code}') from None

    def artifacts(self, name):
        page = 1
        while True:
            data = self.request('/actions/artifacts?' + urllib.parse.urlencode({'name': name, 'per_page': 100, 'page': page}))
            artifacts = data['artifacts']
            yield from artifacts
            if len(artifacts) < 100:
                break
            page += 1

    def workflow_runs(self, needed):
        found = {}
        page = 1
        while needed - found.keys():
            data = self.request('/actions/workflows/build.yml/runs?' + urllib.parse.urlencode({'branch': MAIN, 'per_page': 100, 'page': page}))
            runs = data['workflow_runs']
            found.update((run['id'], run) for run in runs if run['id'] in needed)
            if len(runs) < 100:
                break
            page += 1
        return found


def rotate(api, run_id, sha, runtime, apply=False):
    current = api.request(f'/actions/runs/{run_id}')
    if current.get('head_sha') != sha or not eligible_run(current):
        raise ValueError('The supplied run is not a matching main distribution run')
    artifacts = list(api.artifacts('BookProof-' + runtime))
    needed = set()
    for artifact in artifacts:
        owner = artifact.get('workflow_run') or {}
        if artifact.get('name') == 'BookProof-' + runtime and not artifact.get('expired') and owner.get('head_branch') == MAIN and isinstance(owner.get('id'), int) and owner['id'] != run_id:
            needed.add(owner['id'])
    runs = api.workflow_runs(needed)
    for artifact in artifacts:
        owner = artifact.get('workflow_run') or {}
        newer = runs.get(owner.get('id'), {})
        if artifact.get('name') == 'BookProof-' + runtime and not artifact.get('expired') and eligible_run(newer) and newer.get('id', 0) > run_id:
            print('A newer main run already published this runtime; this rerun will not replace it.')
            return False
    obsolete = obsolete_artifacts(artifacts, current, runtime, lambda identifier: runs.get(identifier, {}))
    print(f'{len(obsolete)} obsolete {runtime} CI archives; {sum(a["size_in_bytes"] for a in obsolete):,} stored bytes.')
    for artifact in obsolete:
        if apply:
            api.request(f'/actions/artifacts/{int(artifact["id"])}', method='DELETE')
        print(('Deleted' if apply else 'Would delete') + f' artifact {artifact["id"]} from run {artifact["workflow_run"]["id"]}.')
    return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repository', default=os.environ.get('GITHUB_REPOSITORY'), required=not os.environ.get('GITHUB_REPOSITORY'))
    parser.add_argument('--run-id', type=int, default=os.environ.get('GITHUB_RUN_ID'), required=not os.environ.get('GITHUB_RUN_ID'))
    parser.add_argument('--sha', default=os.environ.get('GITHUB_SHA'), required=not os.environ.get('GITHUB_SHA'))
    parser.add_argument('--runtime', choices=RUNTIMES, required=True)
    parser.add_argument('--apply', action='store_true', help='Delete the planned obsolete Actions archives before uploading their replacement')
    args = parser.parse_args()
    if args.run_id <= 0 or not re.fullmatch(r'[0-9a-fA-F]{40}', args.sha):
        parser.error('A valid run ID and commit SHA are required')
    token = os.environ.get('GH_TOKEN')
    if not token:
        parser.error('GH_TOKEN is required; the distribution job needs actions:write')
    publish = rotate(GitHub(args.repository, token), args.run_id, args.sha, args.runtime, args.apply)
    if output := os.environ.get('GITHUB_OUTPUT'):
        with Path(output).open('a', encoding='utf-8') as stream:
            stream.write('publish=' + str(publish).lower() + '\n')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
