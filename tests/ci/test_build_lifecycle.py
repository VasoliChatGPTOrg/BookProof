"""Build history retention and all-or-nothing public releases."""
from contextlib import redirect_stdout
import hashlib
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts'))
from clean_build_runs import candidates, clean, keep_ids
from publish_release import asset_names, discard, prepare, publish, publish_preview, release_tag, upload
from package import RUNTIMES
from build_github import GitHub


def run(number, *, status='completed', result='success', title='BookProof main'):
    return dict(id=number, run_number=number, run_attempt=1, workflow_id=22,
                status=status, conclusion=result, display_title=title)


class RetentionTests(unittest.TestCase):
    def test_retains_six_most_recent_completions_keeps_and_active_runs(self):
        runs = [run(13, status='queued'), run(2, result='failure'), run(4, title='Build [keep]'),
                run(1, result='cancelled'), run(3), run(12, status='in_progress'),
                run(5), run(6, result='failure'), run(7), run(8), run(9), run(10), run(11, result='failure')]
        self.assertEqual([5, 2, 1], [r['id'] for r in candidates(runs, keep_ids('3, 41\n88'))])
        self.assertEqual([], candidates(runs[-4:], set()))
        with self.assertRaises(ValueError):
            keep_ids('3, oops')

    def test_dry_run_and_reruns_do_not_delete_protected_builds(self):
        api = Mock()
        api.request.return_value = {'id': 22}
        api.pages.return_value = [run(n) for n in range(1, 12)]
        api.find.side_effect = [None, run(4) | {'workflow_id': 23}, run(3, status='queued'),
                                run(2) | {'run_attempt': 2}, run(1)]
        with redirect_stdout(io.StringIO()), patch('clean_build_runs.time.sleep'):
            clean(api, set(), apply=False)
            api.find.assert_not_called()
            clean(api, set(), apply=True)
        deletes = [entry.args[0] for entry in api.request.call_args_list if entry.args[-1] == 'DELETE']
        self.assertEqual(['actions/runs/1'], deletes)


class ReleaseTests(unittest.TestCase):
    version = '0.2.0.17'

    def test_tag_and_existing_release_are_bound_to_source(self):
        self.assertEqual('build-0.2.0.17', release_tag('refs/heads/main', self.version))
        self.assertEqual('v0.2.0', release_tag('refs/tags/v0.2.0', self.version))
        api = Mock()
        api.find.return_value = None
        draft = {'draft': True, 'tag_name': 'build-0.2.0.17', 'target_commitish': 'abc'}
        api.pages.return_value = [draft]
        self.assertEqual(draft, prepare(api, draft['tag_name'], self.version, 'abc', 'run'))
        with self.assertRaises(ValueError):
            prepare(api, draft['tag_name'], self.version, 'different', 'run')
        api.request.assert_not_called()

    def test_only_complete_verified_asset_set_can_be_published(self):
        expected = [name for rid in RUNTIMES for name in asset_names(self.version, rid)]
        self.assertEqual(11, len(set(expected)))
        self.assertEqual(3, sum(name.endswith('.exe') for name in expected))
        release = {'id': 71, 'draft': True, 'assets': [{'name': name, 'size': 1, 'state': 'uploaded'} for name in expected]}
        api = Mock()
        api.request.return_value = {'html_url': 'release-url'}
        release['assets'][0]['state'] = 'starter'
        with self.assertRaises(ValueError):
            publish(api, release, self.version)
        api.request.assert_not_called()
        release['assets'][0]['state'] = 'uploaded'
        self.assertEqual('release-url', publish(api, release, self.version))
        self.assertEqual('PATCH', api.request.call_args.args[1])

    def test_upload_retries_only_replace_unfinished_or_changed_draft_files(self):
        api = Mock()
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / 'file.exe').write_bytes(b'abc')
            asset = dict(id=7, name='file.exe', size=3, state='uploaded',
                         digest='sha256:' + hashlib.sha256(b'abc').hexdigest())
            release = dict(id=10, draft=True, assets=[asset])
            upload(api, release, root, ['file.exe'])
            api.request.assert_not_called()
            asset['state'] = 'starter'
            api.request.return_value = {'state': 'uploaded', 'size': 3}
            upload(api, release, root, ['file.exe'])
            self.assertEqual(['DELETE', 'POST'], [entry.args[1] for entry in api.request.call_args_list])
            release['draft'] = False
            api.reset_mock()
            with self.assertRaises(ValueError):
                upload(api, release, root, ['file.exe'])
            api.request.assert_not_called()

    def test_manual_preview_publishes_only_the_verified_x64_executable_and_keeps_latest(self):
        api = Mock()
        url = 'https://example.test/windows-x64.exe'
        asset = dict(name='BookProof-1.2.3.4-win-x64.exe', browser_download_url=url)
        draft = dict(id=42, draft=True, assets=[])
        with patch('publish_release.prepare', return_value=draft) as prepare_build, patch('publish_release.upload') as upload_build:
            api.request.return_value = dict(assets=[asset])
            result = publish_preview(api, '1.2.3.4', 'abc', 'checks', Path('downloads'))
            prepare_build.assert_called_once_with(api, 'windows-test-1.2.3.4', '1.2.3.4', 'abc', 'checks')
            upload_build.assert_called_once_with(api, draft, Path('downloads'), [asset['name']])
            self.assertEqual(url, result)
            metadata = api.request.call_args.args[2]
            self.assertTrue(metadata['prerelease'])
            self.assertEqual('false', metadata['make_latest'])
            self.assertIn('checks', metadata['body'])

    def test_failed_packaging_discards_only_an_unpublished_draft(self):
        api = Mock()
        discard(api, {'id': 12, 'draft': True, 'tag_name': 'build-0.2.0.17'})
        api.request.assert_called_once_with('releases/12', 'DELETE')
        api.reset_mock()
        with self.assertRaises(ValueError):
            discard(api, {'id': 13, 'draft': False, 'tag_name': 'build-0.2.0.16'})
        api.request.assert_not_called()

    def test_verified_windows_preview_remains_downloadable_when_release_publication_fails(self):
        workflow = (Path(__file__).resolve().parents[2] / '.github/workflows/build.yml').read_text(encoding='utf-8')
        verification = workflow.split('- name: Verify the standalone Windows executable', 1)[1].split('- name:', 1)[0]
        self.assertIn('id: verify-windows', verification)
        preview = workflow.split('- name: Publish Windows x64 download for manual testing', 1)[1]
        artifact = preview.split('- uses: actions/upload-artifact', 1)[1].split('\n  release:', 1)[0]
        self.assertIn("needs.test.result == 'failure' && steps.verify-windows.outcome == 'success'", artifact)
        self.assertIn("steps.preview.outcome != 'success'", artifact)
        self.assertIn('path: artifacts/downloads/*', artifact)


class GitHubRequestTests(unittest.TestCase):
    def test_refused_requests_report_github_explanation_and_keep_their_status(self):
        from urllib.error import HTTPError
        refusal = HTTPError('https://api.github.com/repos/o/r/releases', 403, 'Forbidden', {},
                            io.BytesIO(b'{"message":"Resource not accessible by integration"}'))
        with patch('build_github.urlopen', side_effect=refusal):
            with self.assertRaises(HTTPError) as raised:
                GitHub.send(Mock())
        self.assertEqual(403, raised.exception.code)
        self.assertIn('Resource not accessible by integration', str(raised.exception))
