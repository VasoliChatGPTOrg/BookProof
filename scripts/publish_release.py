"""Publish the verified packages from one immutable desktop workflow run."""
import argparse
import hashlib
import os
from pathlib import Path
from urllib.parse import quote

from build_github import GitHub
from package import RUNTIMES


def asset_names(version, runtime):
    stem = f'BookProof-{version}-{runtime}'
    if runtime.startswith('win-'):
        return [stem + '.exe']
    archive = stem + ('.tar.gz' if runtime.startswith('linux-') else '.zip')
    return [archive, archive + '.sha256']


def release_tag(ref, version):
    return ref.removeprefix('refs/tags/') if ref.startswith('refs/tags/v') else f'build-{version}'


def prepare(api, tag, version, sha, run_url):
    encoded = quote(tag, safe='')
    existing = api.find(f'releases/tags/{encoded}')
    if not existing:
        existing = next((item for item in api.pages('releases') if item['tag_name'] == tag), None)
    if existing:
        target = existing['target_commitish'] if existing['draft'] else api.request(f'commits/{encoded}')['sha']
        if target != sha:
            raise ValueError(f'Release {tag} belongs to another commit')
        return existing
    return api.request('releases', 'POST', {'tag_name': tag, 'target_commitish': sha, 'draft': True,
                       'name': f'BookProof {version}', 'body': f'Built from `{sha}`. [Build and tests]({run_url}).'})


def upload(api, release, directory, names):
    existing = {asset['name']: asset for asset in release['assets']}
    for name in names:
        file = directory / name
        if not file.is_file() or file.stat().st_size == 0:
            raise ValueError(f'Missing packaged file {file}')
        previous = existing.get(name)
        if previous:
            if not release['draft'] and previous['state'] == 'uploaded':
                continue
            with file.open('rb') as stream:
                digest = 'sha256:' + hashlib.file_digest(stream, 'sha256').hexdigest()
            if previous['state'] == 'uploaded' and previous.get('digest') == digest:
                continue
            if release['draft']:
                api.request(f"releases/assets/{previous['id']}", 'DELETE')
        if not release['draft']:
            raise ValueError(f'Published release is missing {name}')
        asset = api.request(f"releases/{release['id']}/assets?name={quote(name)}", 'POST', file=file)
        if asset['state'] != 'uploaded' or asset['size'] != file.stat().st_size:
            raise ValueError(f'Incomplete release upload for {name}')


def discard(api, release):
    """Deletes an incomplete draft so a failed build never leaves a partial download set."""
    if not release['draft']:
        raise ValueError(f"Release {release['tag_name']} is already public")
    api.request(f"releases/{release['id']}", 'DELETE')


def publish(api, release, version):
    expected = {name for runtime in RUNTIMES for name in asset_names(version, runtime)}
    ready = {asset['name'] for asset in release['assets'] if asset['state'] == 'uploaded' and asset['size'] > 0}
    if missing := expected - ready:
        raise ValueError('Missing verified release files: ' + ', '.join(sorted(missing)))
    if release['draft']:
        release = api.request(f"releases/{release['id']}", 'PATCH', {'draft': False, 'make_latest': 'legacy'})
    return release['html_url']


WORKFLOW_DIRECTORY = '.github/workflows/'


def changed_workflows(api, sha, branch):
    """Lists the workflow files that differ between the built commit and the tip of the default branch.

    GitHub refuses a repository token that creates a release tag on a commit whose workflow files differ from the
    default branch (HTTP 403 "Resource not accessible by integration"): the tag would publish other workflows, which
    needs the workflows permission a workflow token never has. Builds 809 and 820 (#628) met this after a newer
    workflow change reached main while they ran.
    """
    comparison = api.request(f"compare/{sha}...{quote(branch, safe='')}")
    return sorted(item['filename'] for item in comparison.get('files', []) if item['filename'].startswith(WORKFLOW_DIRECTORY))


def publish_preview(api, version, sha, run_url, directory, branch):
    if workflows := changed_workflows(api, sha, branch):
        raise ValueError(f'{branch} changed {", ".join(workflows)} after {sha} was built; a workflow token cannot tag this commit, '
                         'so the verified executable stays on the run as an artifact')
    tag = f'windows-test-{version}'
    release = prepare(api, tag, version, sha, run_url)
    upload(api, release, directory, asset_names(version, 'win-x64'))
    if release['draft']:
        release = api.request(f"releases/{release['id']}", 'PATCH', {
            'draft': False, 'prerelease': True, 'make_latest': 'false',
            'name': f'BookProof {version} Windows x64 manual test',
            'body': f'Automated checks failed for `{sha}`. [View checks]({run_url}).'
        })
    return release['assets'][0]['browser_download_url']


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('prepare', 'upload', 'publish', 'preview'))
    parser.add_argument('--runtime', choices=RUNTIMES)
    parser.add_argument('--directory', type=Path, default=Path('artifacts/downloads'),
                        help='Directory with the verified packages of --runtime')
    args = parser.parse_args()
    api = GitHub()
    version = os.environ['BUILD_VERSION']
    tag = release_tag(os.environ['GITHUB_REF'], version)
    if args.action in ('prepare', 'preview'):
        url = f"https://github.com/{api.repository}/actions/runs/{os.environ['GITHUB_RUN_ID']}"
        if args.action == 'preview':
            download = publish_preview(api, version, os.environ['GITHUB_SHA'], url, args.directory, os.environ['DEFAULT_BRANCH'])
            with Path(os.environ['GITHUB_STEP_SUMMARY']).open('a', encoding='utf-8') as summary:
                print(f'[Download Windows x64 for manual testing]({download})', file=summary)
            return
        release = prepare(api, tag, version, os.environ['GITHUB_SHA'], url)
        with Path(os.environ['GITHUB_OUTPUT']).open('a', encoding='utf-8') as output:
            print(f"release_id={release['id']}", file=output)
        return
    release = api.request(f"releases/{int(os.environ['RELEASE_ID'])}")
    if release['tag_name'] != tag:
        raise ValueError('Release ID does not belong to this build')
    if args.action == 'upload':
        upload(api, release, args.directory, asset_names(version, args.runtime))
    elif os.environ.get('PACKAGES_RESULT', 'success') != 'success':
        discard(api, release)
        raise SystemExit(f'Desktop packaging ended with {os.environ["PACKAGES_RESULT"]}; the incomplete draft was discarded.')
    else:
        url = publish(api, release, version)
        with Path(os.environ['GITHUB_STEP_SUMMARY']).open('a', encoding='utf-8') as summary:
            print(f'[Download BookProof {version}]({url})', file=summary)
        print(url)


if __name__ == '__main__':
    main()
