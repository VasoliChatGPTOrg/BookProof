#!/usr/bin/env python3
"""Open the periodic code quality review issue unless a review is still open.

The issue takes its title prefix, labels and checklist from the code-quality-review issue template, names the
previous closed review, and becomes a sub-issue of the code quality epic, which carries EPIC_MARKER in its body.
"""
import argparse
import datetime
import re
from pathlib import Path

from build_github import GitHub

ROOT = Path(__file__).resolve().parents[1]
TEMPLATE = ROOT / '.github' / 'ISSUE_TEMPLATE' / 'code-quality-review.md'
REVIEW_LABEL = 'code-quality-review'
EPIC_LABEL = 'epic'
EPIC_MARKER = '<!-- bookproof-epic:code-quality -->'
PREVIOUS_REVIEW = '**Previous review:**'


def template(path=TEMPLATE):
    """The title prefix, labels and body of a Markdown issue template with simple front matter."""
    match = re.match(r'---\n(.*?)\n---\n+', path.read_text(encoding='utf-8'), re.S)
    if match is None:
        raise ValueError(f'{path.name} has no front matter')
    fields = dict(line.split(':', 1) for line in match.group(1).splitlines())
    title = fields['title'].strip().strip('"')
    labels = [label.strip() for label in fields['labels'].split(',') if label.strip()]
    return title, labels, match.string[match.end():]


def issues(api, state, label):
    """Issues, without pull requests, that carry the label, newest first."""
    found = api.request(f'issues?state={state}&labels={label}&per_page=100&sort=created&direction=desc')
    return [issue for issue in found if 'pull_request' not in issue]


def open_review(api, today, dry_run=False):
    """Returns the open review if there is one; otherwise creates the review for this month and links it to the epic."""
    if pending := issues(api, 'open', REVIEW_LABEL):
        print(f'Review #{pending[0]["number"]} is still open; no new review.')
        return pending[0]
    prefix, labels, body = template()
    if previous := issues(api, 'closed', REVIEW_LABEL):
        body = body.replace(PREVIOUS_REVIEW, f'{PREVIOUS_REVIEW} #{previous[0]["number"]}', 1)
    epic = next((issue for issue in issues(api, 'open', EPIC_LABEL) if EPIC_MARKER in (issue.get('body') or '')), None)
    if epic is None:
        raise RuntimeError('No open epic carries the code quality marker')
    title = prefix + today.strftime('%Y-%m')
    if dry_run:
        print(f'Would open "{title}" under epic #{epic["number"]}.')
        return None
    review = api.request('issues', 'POST', {'title': title, 'body': body, 'labels': labels})
    api.request(f'issues/{epic["number"]}/sub_issues', 'POST', {'sub_issue_id': review['id']})
    print(f'Opened review #{review["number"]} under epic #{epic["number"]}.')
    return review


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dry-run', action='store_true', help='Report the review that would be opened')
    args = parser.parse_args()
    open_review(GitHub(), datetime.date.today(), args.dry_run)


if __name__ == '__main__':
    main()
