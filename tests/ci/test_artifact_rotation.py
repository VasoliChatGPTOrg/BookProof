"""Protect historical releases and current/newer builds while reclaiming obsolete CI storage."""
import contextlib
import io
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts'))
from rotate_ci_artifacts import WORKFLOW, obsolete_artifacts, rotate

SHA = 'a' * 40
CURRENT = dict(id=20, head_branch='main', event='push', path=WORKFLOW, head_sha=SHA, created_at='2026-11-15T20:00:00Z')


def artifact(identifier=1, run=10, name='BookProof-win-x64', branch='main', expired=False):
    return dict(id=identifier, name=name, expired=expired, size_in_bytes=100, workflow_run=dict(id=run, head_branch=branch))


class FakeGitHub:
    def __init__(self, head=SHA, second_head=None):
        self.head = head
        self.second_head = second_head
        self.head_reads = 0
        self.deleted = []

    def request(self, path, method='GET'):
        if method == 'DELETE':
            self.deleted.append(path)
            return None
        if path == '/git/ref/heads/main':
            self.head_reads += 1
            return {'object': {'sha': self.second_head if self.head_reads > 1 and self.second_head else self.head}}
        if path == '/actions/runs/20':
            return CURRENT
        if path == '/actions/runs/10':
            return CURRENT | dict(id=10, created_at='2026-11-14T20:00:00Z')
        raise AssertionError(path)

    def artifacts(self, name):
        return [artifact(), artifact(2, 20), artifact(3, 21), artifact(4, 8, branch='v0.3.0')]

    def workflow_runs(self, needed):
        return {identifier: self.request(f'/actions/runs/{identifier}') for identifier in needed}


class RotationTests(unittest.TestCase):
    def test_only_older_matching_main_workflow_runtime_is_selected(self):
        runs = {10: CURRENT | dict(id=10, created_at='2026-11-14T00:00:00Z'),
                11: CURRENT | dict(id=11, event='pull_request', created_at='2026-11-14T00:00:00Z'),
                12: CURRENT | dict(id=12, path='.github/workflows/other.yml', created_at='2026-11-14T00:00:00Z')}
        items = [artifact(), artifact(2, 11), artifact(3, 12), artifact(4, 20), artifact(5, 21),
                 artifact(6, 10, name='BookProof-linux-x64'), artifact(7, 10, expired=True),
                 artifact(8, 10, branch='feature'), artifact(9, 10, branch='v0.3.0'), artifact(10) | {'workflow_run': None}]
        self.assertEqual([a['id'] for a in obsolete_artifacts(items, CURRENT, 'win-x64', runs.__getitem__)], [1])

    def test_dry_run_does_not_delete_and_apply_keeps_current_newer_and_tags(self):
        api = FakeGitHub()
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertTrue(rotate(api, 20, SHA, 'win-x64'))
            self.assertEqual(api.deleted, [])
            self.assertTrue(rotate(api, 20, SHA, 'win-x64', apply=True))
        self.assertEqual(api.deleted, ['/actions/artifacts/1'])

    def test_superseded_run_cannot_delete_or_publish(self):
        api = FakeGitHub(head='b' * 40)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertFalse(rotate(api, 20, SHA, 'win-x64', apply=True))
        self.assertEqual(api.deleted, [])

    def test_head_change_during_rotation_prevents_publication(self):
        api = FakeGitHub(second_head='b' * 40)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertFalse(rotate(api, 20, SHA, 'win-x64', apply=True))

    def test_wrong_run_or_runtime_is_rejected(self):
        with self.assertRaises(ValueError):
            rotate(FakeGitHub(), 20, 'c' * 40, 'win-x64', apply=True)
        with self.assertRaises(ValueError):
            obsolete_artifacts([], CURRENT, 'unknown', lambda _: CURRENT)
        with self.assertRaises(ValueError):
            obsolete_artifacts([], CURRENT | dict(head_branch='feature'), 'win-x64', lambda _: CURRENT)


if __name__ == '__main__':
    unittest.main()
