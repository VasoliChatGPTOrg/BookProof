"""TD-86 (#639, audit #527): callers name the intent of a workspace refresh instead of passing a capture flag.

RefreshAfterStructureChangeAsync captures every pane's reading position before the rebuild; RefreshAfterDraftEditAsync
keeps the position the editing pane holds. Both are documented in Documents/StudioWindow.Live.cs, the only place that may
call the shared RefreshLiveAsync, so a new command cannot pick a capture mode by copying a neighbouring handler.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'src/BookProof.App'
OWNER = APP / 'Studio/Documents/StudioWindow.Live.cs'
CALL = re.compile(r'\bRefreshLiveAsync\s*\(')


class RefreshIntentTests(unittest.TestCase):
    def test_only_the_owner_calls_the_shared_refresh(self):
        callers = [f'{path.relative_to(ROOT)}:{number}: {line.strip()}'
                   for path in APP.rglob('*.cs') if not {'obj', 'bin'} & set(path.parts) and path != OWNER
                   for number, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1) if CALL.search(line)]
        self.assertEqual([], callers, 'Call RefreshAfterStructureChangeAsync or RefreshAfterDraftEditAsync')
        owner = OWNER.read_text(encoding='utf-8')
        self.assertIn('RefreshAfterStructureChangeAsync() => RefreshLiveAsync( captureLocations: true )', owner)
        self.assertIn('RefreshAfterDraftEditAsync() => RefreshLiveAsync( captureLocations: false )', owner)


if __name__ == '__main__':
    unittest.main()
