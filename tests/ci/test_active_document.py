"""TD-83 (#636, audit #527): only the active document owner writes the active side, path and remembered resources.

Ten direct writes in eight StudioWindow partials each set a different subset of State.ActiveSide, State.ActivePath and
State.ActiveResources, so a new document could become active without being remembered for its side. The owner partial
Documents/Selection/StudioWindow.ActiveDocument.cs now holds every such write in the application; this check keeps it so.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'src/BookProof.App'
OWNER = APP / 'Studio/Documents/Selection/StudioWindow.ActiveDocument.cs'
WRITE = re.compile(r'\bState\.(?:ActiveSide|ActivePath)\s*=(?!=)|\bState\.ActiveResources\s*\[[^\]]*\]\s*=(?!=)')


class ActiveDocumentOwnerTests(unittest.TestCase):
    def test_only_the_owner_writes_the_active_document(self):
        writers = []
        for path in APP.rglob('*.cs'):
            if {'obj', 'bin'} & set(path.parts) or path == OWNER:
                continue
            for number, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
                if WRITE.search(line):
                    writers.append(f'{path.relative_to(ROOT)}:{number}: {line.strip()}')
        self.assertEqual([], writers, 'Write the active document through StudioWindow.ActiveDocument.cs')
        self.assertTrue(WRITE.search(OWNER.read_text(encoding='utf-8')), 'The owner no longer writes the active document')


if __name__ == '__main__':
    unittest.main()
