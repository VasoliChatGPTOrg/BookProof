"""The monthly review opens once, carries the full checklist and joins the code quality epic."""
import datetime
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
import open_quality_review as review

SECTIONS = ('Measurements', 'Repetition and ownership', 'Boundaries and dependencies', 'State, concurrency and data safety',
            'Types, contracts and policies', 'User interface and text', 'Errors and diagnostics', 'Tests',
            'Build, dependencies and delivery', 'Performance and resources', 'Privacy and local operation',
            'Documentation and skills', 'Closing')


class FakeGitHub:
    def __init__(self, open_reviews=(), closed_reviews=(), epics=()):
        self.lists = {('open', review.REVIEW_LABEL): list(open_reviews), ('closed', review.REVIEW_LABEL): list(closed_reviews),
                      ('open', review.EPIC_LABEL): list(epics)}
        self.posts = []

    def request(self, path, method='GET', payload=None):
        if method == 'POST':
            self.posts.append((path, payload))
            return {'number': 300, 'id': 9000} if path == 'issues' else {}
        state = path.split('state=')[1].split('&')[0]
        label = path.split('labels=')[1].split('&')[0]
        return self.lists[(state, label)]


EPIC = {'number': 200, 'body': 'Epic text\n' + review.EPIC_MARKER}


class QualityReviewTests(unittest.TestCase):
    def test_template_lists_every_review_area_and_the_finding_template(self):
        prefix, labels, body = review.template()
        self.assertEqual(('Code quality review · ', [review.REVIEW_LABEL]), (prefix, labels))
        for section in SECTIONS:
            self.assertIn(f'\n## {section}\n', body)
        self.assertIn('template=technical-debt.yml', body)
        self.assertIn(review.PREVIOUS_REVIEW, body)
        self.assertTrue((ROOT / '.github' / 'ISSUE_TEMPLATE' / 'technical-debt.yml').exists())

    def test_an_open_review_prevents_a_second_one(self):
        api = FakeGitHub(open_reviews=[{'number': 250}], epics=[EPIC])
        self.assertEqual(250, review.open_review(api, datetime.date(2026, 12, 1))['number'])
        self.assertEqual([], api.posts)

    def test_new_review_names_the_previous_one_and_joins_the_epic(self):
        api = FakeGitHub(closed_reviews=[{'number': 250}, {'number': 210}], epics=[{'number': 185, 'body': 'Other'}, EPIC])
        review.open_review(api, datetime.date(2026, 12, 1))
        (create, issue), (link, sub_issue) = api.posts
        self.assertEqual(('issues', 'Code quality review · 2026-12', [review.REVIEW_LABEL]), (create, issue['title'], issue['labels']))
        self.assertIn(f'{review.PREVIOUS_REVIEW} #250', issue['body'])
        self.assertEqual(('issues/200/sub_issues', {'sub_issue_id': 9000}), (link, sub_issue))

    def test_missing_epic_and_dry_run_create_nothing(self):
        with self.assertRaises(RuntimeError):
            review.open_review(FakeGitHub(), datetime.date(2026, 12, 1))
        api = FakeGitHub(epics=[EPIC])
        self.assertIsNone(review.open_review(api, datetime.date(2026, 12, 1), dry_run=True))
        self.assertEqual([], api.posts)


if __name__ == '__main__':
    unittest.main()
