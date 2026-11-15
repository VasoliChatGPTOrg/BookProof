#!/usr/bin/env python3
"""Move a verified feature out of the active TODO list without losing its history."""
import argparse
from pathlib import Path
import re
from build_feature_checklist import generate

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('feature_id')
parser.add_argument('--evidence', required=True)
args = parser.parse_args()
active = root / 'docs/design/FEATURES.md'
completed = root / 'docs/design/COMPLETED.md'
text = active.read_text(encoding="utf-8")
pattern = re.compile(r'^- \[ \] ' + re.escape(args.feature_id) + r'\s+.+$', re.M)
match = pattern.search(text)
if not match:
    raise SystemExit('Expected exactly one active feature: ' + args.feature_id)
if len(pattern.findall(text)) != 1:
    raise SystemExit('Duplicate feature ID')
entry = match.group().replace('[ ]', '[x]', 1)
history = completed.read_text(encoding="utf-8") if completed.exists() else '# Completed features\n\nItems move out of the [active TODO list](FEATURES.md) only after verification.\n\n'
if re.search(r'^- \[x\] ' + re.escape(args.feature_id) + r'\s', history, re.M):
    raise SystemExit('Feature already recorded as complete')
completed.write_text(history + entry + '\n  - Evidence: ' + args.evidence + '\n\n', encoding='utf-8')
active.write_text(text[:match.start()] + text[match.end()+1:], encoding='utf-8')
generate(root)
remaining = len(re.findall(r"^- \[ \] ", active.read_text(encoding="utf-8"), re.M))
print(f"Moved {args.feature_id}; {remaining} TODOs remain.")
