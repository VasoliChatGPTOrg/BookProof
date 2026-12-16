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
from clean_build_runs import candidates, clean, clean_artifacts, clean_releases, keep_ids, old_releases, retained, standalone_workflows
from publish_release import asset_names, discard, prepare, publish, publish_preview, release_tag, upload
from package import RUNTIMES
from build_github import GitHub


def run(number, *, status='completed', result='success', title='BookProof main', workflow=22):
    return dict(id=number, run_number=number, run_attempt=1, workflow_id=workflow, name=f'workflow {workflow}',
                status=status, conclusion=result, display_title=title)


def release(number, tag, *, draft=False):
    return dict(id=number, tag_name=tag, draft=draft, created_at=f'2026-01-{number:02d}T00:00:00Z')


class RetentionTests(unittest.TestCase):
    def test_each_workflow_keeps_its_newest_success_a_newer_failure_keeps_and_active_runs(self):
        runs = [run(1), run(2, result='failure'), run(3), run(4, result='failure'), run(5, result='cancelled'),
                run(6, result='failure'), run(7, status='in_progress'), run(8, title='Old [keep]', result='failure'),
                # A second workflow whose newest run succeeded keeps no failure.
                run(21, workflow=30, result='failure'), run(22, workflow=30), run(23, workflow=30),
                # A workflow that never succeeded keeps its newest failure.
                run(41, workflow=40, result='failure'), run(42, workflow=40, result='failure'), run(43, workflow=40, result='skipped'),
                # The cleanup workflow itself: older runs go, the run in progress and an explicit keep stay.
                run(61, workflow=50), run(62, workflow=50), run(63, workflow=50, status='in_progress'), run(60, workflow=50)]
        # Run 8 is the newest failure after the success, so the older failures go even though it is also an explicit keep.
        self.assertEqual([6, 5, 4, 2, 1, 22, 21, 43, 41, 61], [r['id'] for r in candidates(runs, keep_ids('60, 41000\n88'))])
        self.assertEqual({3, 8}, retained([r for r in runs if r['workflow_id'] == 22]))
        self.assertEqual({23}, retained([r for r in runs if r['workflow_id'] == 30]))
        self.assertEqual({42}, retained([r for r in runs if r['workflow_id'] == 40]))
        self.assertEqual([], candidates([], set()))
        with self.assertRaises(ValueError):
            keep_ids('3, oops')

    def test_retired_workflows_do_not_keep_completed_runs(self):
        active = {'.github/workflows/build.yml'}
        runs = [run(1) | {'path': '.github/workflows/build.yml', 'head_branch': 'main'},
                run(2) | {'path': '.github/workflows/build.yml', 'head_branch': 'feature'},
                run(3, workflow=30) | {'path': '.github/workflows/mobile.yml'},
                run(4, workflow=30, status='in_progress') | {'path': '.github/workflows/mobile.yml'},
                run(5, workflow=30, title='[keep]') | {'path': '.github/workflows/mobile.yml'}]
        self.assertEqual({2, 3}, {item['id'] for item in candidates(runs, set(), active)})

    def test_current_workflows_exclude_callable_only_qodana(self):
        active = standalone_workflows(Path(__file__).resolve().parents[2])
        self.assertIn('.github/workflows/build.yml', active)
        self.assertIn('.github/workflows/clean-builds.yml', active)
        self.assertNotIn('.github/workflows/qodana.yml', active)
        self.assertNotIn('.github/workflows/mobile.yml', active)
        self.assertNotIn('.github/workflows/verify-macos.yml', active)

    def test_artifact_cleanup_protects_listed_active_and_kept_runs(self):
        api = Mock()
        api.pages.side_effect = [[run(1), run(2, status='in_progress')],
                                 [{'id': i, 'name': 'artifact', 'workflow_run': {'id': i}}
                                  for i in range(1, 6)]]
        api.find.side_effect = [run(4), None]
        with redirect_stdout(io.StringIO()), patch('clean_build_runs.time.sleep'):
            clean_artifacts(api, {3}, apply=True)
        api.request.assert_called_once_with('actions/artifacts/5', 'DELETE')

    def test_dry_run_and_reruns_do_not_delete_protected_builds(self):
        api = Mock()
        api.pages.return_value = [run(n) for n in range(1, 7)]
        api.find.side_effect = [None, run(4) | {'workflow_id': 23}, run(3, status='queued'),
                                run(2) | {'run_attempt': 2}, run(1)]
        with redirect_stdout(io.StringIO()), patch('clean_build_runs.time.sleep'):
            clean(api, set(), apply=False)
            api.find.assert_not_called()
            clean(api, set(), apply=True)
        api.pages.assert_called_with('actions/runs', 'workflow_runs')
        deletes = [entry.args[0] for entry in api.request.call_args_list if entry.args[-1] == 'DELETE']
        self.assertEqual(['actions/runs/1'], deletes)

    def test_old_automated_releases_never_reach_three_while_drafts_and_versions_stay(self):
        releases = [release(1, 'build-0.1.0.1'), release(2, 'v0.1.0'), release(3, 'windows-test-0.1.0.3'), release(4, 'build-0.1.0.4'),
                    release(5, 'build-0.1.0.5'), release(6, 'build-0.1.0.6'), release(7, 'build-0.1.0.7', draft=True)]
        self.assertEqual([3, 1], [item['id'] for item in old_releases(releases)])
        self.assertEqual([], old_releases(releases[3:]))
        api = Mock()
        api.pages.return_value = releases
        api.find.side_effect = [release(3, 'windows-test-0.1.0.3', draft=True), release(1, 'build-0.1.0.1')]
        with redirect_stdout(io.StringIO()), patch('clean_build_runs.time.sleep'):
            clean_releases(api, apply=False)
            api.request.assert_not_called()
            clean_releases(api, apply=True)
        api.request.assert_called_once_with('releases/1', 'DELETE')

    def test_cleanup_workflow_may_delete_runs_and_releases_and_protects_its_own_run(self):
        root = Path(__file__).resolve().parents[2]
        workflow = (root / '.github/workflows/clean-builds.yml').read_text(encoding='utf-8')
        self.assertIn('contents: write', workflow)
        self.assertIn('actions: write', workflow)
        self.assertIn('default: true', workflow)
        self.assertIn('workflow_run:', workflow)
        self.assertIn("os.environ.get('GITHUB_RUN_ID', '')", (root / 'scripts/clean_build_runs.py').read_text(encoding='utf-8'))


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
            result = publish_preview(api, '1.2.3.4', 'abc', 'checks', Path('downloads'), 'main')
            prepare_build.assert_called_once_with(api, 'windows-test-1.2.3.4', '1.2.3.4', 'abc', 'checks')
            upload_build.assert_called_once_with(api, draft, Path('downloads'), [asset['name']])
            self.assertEqual(url, result)
            metadata = api.request.call_args.args[2]
            self.assertTrue(metadata['prerelease'])
            self.assertEqual('false', metadata['make_latest'])
            self.assertIn('checks', metadata['body'])

    # Issue #628: builds 809 and 820 got HTTP 403 "Resource not accessible by integration" creating the preview
    # release because main had changed build.yml after the built commit; a workflow token cannot tag such a commit.
    # The preview must name the drift and create nothing, so the verified executable falls back to a run artifact.
    def test_manual_preview_refuses_a_commit_whose_workflows_main_has_since_changed(self):
        api = Mock()
        api.request.return_value = dict(files=[dict(filename='.github/workflows/build.yml'), dict(filename='src/App.cs')])
        with patch('publish_release.prepare') as prepare_build, patch('publish_release.upload') as upload_build:
            with self.assertRaises(ValueError) as refused:
                publish_preview(api, '1.2.3.4', 'abc', 'checks', Path('downloads'), 'main')
        api.request.assert_called_once_with('compare/abc...main')
        prepare_build.assert_not_called()
        upload_build.assert_not_called()
        self.assertIn('.github/workflows/build.yml', str(refused.exception))
        self.assertNotIn('src/App.cs', str(refused.exception))
        workflow = (Path(__file__).resolve().parents[2] / '.github/workflows/build.yml').read_text(encoding='utf-8')
        preview = workflow.split('- name: Publish Windows x64 download for manual testing', 1)[1].split('- uses:', 1)[0]
        self.assertIn('DEFAULT_BRANCH: ${{ github.event.repository.default_branch }}', preview)

    def test_failed_packaging_discards_only_an_unpublished_draft(self):
        api = Mock()
        discard(api, {'id': 12, 'draft': True, 'tag_name': 'build-0.2.0.17'})
        api.request.assert_called_once_with('releases/12', 'DELETE')
        api.reset_mock()
        with self.assertRaises(ValueError):
            discard(api, {'id': 13, 'draft': False, 'tag_name': 'build-0.2.0.16'})
        api.request.assert_not_called()

    # #674. Measure the same isolated process as the distribution check, with no second launch or sidecar files.
    def test_distribution_measurement_covers_one_standalone_launch(self):
        workflow = (Path(__file__).resolve().parents[2] / '.github/workflows/build.yml').read_text(encoding='utf-8')
        check = workflow.split('- name: Verify the standalone Windows executable', 1)[1].split('- name:', 1)[0]
        self.assertEqual(1, check.count('Start-Process'))
        stages = ['Stopwatch]::StartNew()', 'Start-Process', '$verification.Stop()', 'The executable needs adjacent files',
                  '$exe.Length', '$verification.ElapsedMilliseconds']
        positions = [check.index(stage) for stage in stages]
        self.assertEqual(sorted(positions), positions)

    def test_verified_windows_preview_remains_downloadable_when_release_publication_fails(self):
        workflow = (Path(__file__).resolve().parents[2] / '.github/workflows/build.yml').read_text(encoding='utf-8')
        verification = workflow.split('- name: Verify the standalone Windows executable', 1)[1].split('- name:', 1)[0]
        self.assertIn('id: verify-windows', verification)
        preview = workflow.split('- name: Publish Windows x64 download for manual testing', 1)[1]
        artifact = preview.split('- uses: actions/upload-artifact', 1)[1].split('\n  release:', 1)[0]
        self.assertIn("needs.checks.result == 'failure' && steps.verify-windows.outcome == 'success'", artifact)
        self.assertIn("steps.preview.outcome != 'success'", artifact)
        self.assertIn('path: artifacts/downloads/*', artifact)

    # Build 759: x86 verification failed after x64 passed and the draft was discarded.
    def test_verified_windows_x64_survives_another_runtimes_failed_verification(self):
        workflow = (Path(__file__).resolve().parents[2] / '.github/workflows/build.yml').read_text(encoding='utf-8')
        backup = workflow.split('- name: Retain verified Windows x64 for manual testing if another package fails', 1)[1].split('- name:', 1)[0]
        self.assertIn("matrix.rid == 'win-x64' && steps.verify-windows.outcome == 'success'", backup)
        self.assertIn('path: artifacts/downloads/BookProof-*-win-x64.exe', backup)
        self.assertIn('continue-on-error: true', backup)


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
