#!/usr/bin/env python3
"""Generate a combined status table from the active backlog and completion history."""
import argparse
from pathlib import Path
import re

AREAS = {
    'UI': 'Application shell', 'MODE': 'Workspace state', 'WORK': 'Tabs and docking',
    'DESIGN': 'WYSIWYG and rendering', 'FLOW': 'Pages and EPUB flow',
    'CODE': 'Source editor', 'EDIT': 'Content editing', 'DIFF': 'Comparison',
    'PDF': 'PDF reference', 'SYNC': 'Synchronization', 'REVIEW': 'Review queue',
    'EPUB': 'Book structure and resources', 'FIND': 'Find and replace',
    'VALID': 'Validation', 'SAVE': 'Projects and export', 'THEME': 'Themes and icons',
    'QUALITY': 'Accessibility and performance',
}
START = '<!-- checklist-summary:start -->'
END = '<!-- checklist-summary:end -->'
FULL_START = '<!-- full-checklist:start -->'
FULL_END = '<!-- full-checklist:end -->'


def entries(active, history):
    result = {}
    for text, done in ((active, False), (history, True)):
        for state, feature_id, task in re.findall(r'^- \[([ x])\] ([A-Z]+-\d+) (.+)$', text, re.M):
            if (state == 'x') != done:
                raise ValueError('Unexpected feature state: ' + feature_id)
            if feature_id in result:
                raise ValueError('Duplicate feature ID: ' + feature_id)
            result[feature_id] = (done, task)
    if not result:
        raise ValueError('No feature records found')
    return result


def generate(root, check=False):
    active_path = root / 'docs/design/FEATURES.md'
    checklist_path = root / 'docs/design/CHECKLIST.md'
    active = active_path.read_text(encoding='utf-8')
    history = (root / 'docs/design/COMPLETED.md').read_text(encoding='utf-8')
    features = entries(active, history)
    prefixes = list(AREAS) + sorted({key.split('-')[0] for key in features} - AREAS.keys())
    done_count = sum(done for done, _ in features.values())
    remaining = len(features) - done_count
    counts = f'**{done_count} completed · {remaining} remaining · {len(features)} total**'
    summary = [START, counts, '', '[All completed and remaining features](#all-features-completed-and-remaining) · [Standalone table](CHECKLIST.md) · ☑ completed · ☐ remaining', '',
               '| Done | Area | Completed | Remaining |', '|:---:|---|---:|---:|']
    for prefix in prefixes:
        area = [done for key, (done, _) in features.items() if key.split('-')[0] == prefix]
        if not area:
            continue
        pending = len(area) - sum(area)
        summary.append(f'| {"☐" if pending else "☑"} | {AREAS.get(prefix, prefix)} | {sum(area)} | {pending} |')
    summary.append(END)
    block = '\n'.join(summary)
    if START in active or END in active:
        if active.count(START) != 1 or active.count(END) != 1:
            raise ValueError('Expected one complete checklist summary block')
        updated = re.sub(re.escape(START) + r'.*?' + re.escape(END), lambda _: block, active, flags=re.S)
    else:
        title, rest = active.split('\n', 1)
        updated = title + '\n\n' + block + '\n' + rest
    table = ['# Feature checkbox table', '', counts, '',
             '☑ completed · ☐ remaining. Each feature appears once. Status is generated from',
             '[the active backlog](FEATURES.md) and [verified completion history](COMPLETED.md).',
             'Area checkboxes in the backlog are checked when the entire area is complete.', '',
             'Update through the feature workflow; batch checkpoints record verification. `complete_feature.py` refreshes',
             'both tables automatically. Run `python3 scripts/build_feature_checklist.py --check`',
             'to check freshness without changing files.', '',
             '| Done | ID | Area | Feature |', '|:---:|---|---|---|']
    order = {prefix: index for index, prefix in enumerate(prefixes)}
    for feature_id in sorted(features, key=lambda key: (order[key.split('-')[0]], int(key.split('-')[1]))):
        done, task = features[feature_id]
        source = 'COMPLETED.md' if done else 'FEATURES.md'
        task = task.replace('|', '\\|')
        area = AREAS.get(feature_id.split('-')[0], feature_id.split('-')[0])
        table.append(f'| {"☑" if done else "☐"} | [{feature_id}]({source}) | {area} | {task} |')
    rendered = '\n'.join(table) + '\n'
    feature_rows = '\n'.join(table[table.index('| Done | ID | Area | Feature |'):])
    full = FULL_START + '\n## All features: completed and remaining\n\n' + counts + '\n\n☑ completed · ☐ remaining\n\n' + feature_rows + '\n' + FULL_END
    if FULL_START in updated or FULL_END in updated:
        if updated.count(FULL_START) != 1 or updated.count(FULL_END) != 1:
            raise ValueError('Expected one complete full checklist block')
        updated = re.sub(re.escape(FULL_START) + r'.*?' + re.escape(FULL_END), lambda _: full, updated, flags=re.S)
    else:
        updated = updated.rstrip() + '\n\n' + full + '\n'
    if check:
        if active != updated or not checklist_path.exists() or checklist_path.read_text(encoding='utf-8') != rendered:
            raise ValueError('Feature tables are stale; run python3 scripts/build_feature_checklist.py')
    else:
        active_path.write_text(updated, encoding='utf-8')
        checklist_path.write_text(rendered, encoding='utf-8')
    return done_count, remaining, len(features)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    try:
        done, remaining, total = generate(Path(__file__).resolve().parents[1], args.check)
    except ValueError as error:
        raise SystemExit(str(error)) from error
    print(f'{done} completed; {remaining} remaining; {total} unique feature IDs.')
