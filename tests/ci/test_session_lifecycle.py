"""TD-81 (#634): every LatestOperation of StudioWindow is either reset when the session is replaced or states why it is kept.

A session replacement runs RetireLiveWorkspace (the views it rebuilds) and ObserveFileSession (every feature's per-session
state). Each `private readonly LatestOperation _field = new();` in a StudioWindow partial carries a comment line right
above it: `// Session: reset by Method.` where Method is reachable from those two roots and some reachable method cancels
the field, or `// Session: kept, <reason>.` A new operation without that classification fails here, so an omission no
longer depends on an agent reading every feature's currency guard. Operations that left the window in #648 retain
their original replacement policy through a module reset, scoped disposal, or the named longer lifetime below.
"""

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'src/BookProof.App'
ROOTS = ('ObserveFileSession', 'RetireLiveWorkspace')

FIELD = re.compile(r'^\s*private readonly LatestOperation (_\w+) = new\(\);', re.M)
ANNOTATION = re.compile(r'^\s*// Session: (reset by (\w+)\b.*|kept, \S.*)\.\s*$')
METHOD = re.compile(r'^\s*(?:private|internal|public|protected)[^=;(]*?\b(\w+)\s*\([^;{]*\)\s*(=>|\n\s*\{|\{)', re.M)


# #634 and #648. Follow the original operations from dc266caf through their new owners.
RESET = (
    ('DocumentSurfaces', 'ResourcePreviewPresenter', '_resourcePreviewWork', '_resourcePreview?.Clear()', 'Clear'),
    ('EditorSurfaces', 'ChangeNavigator', '_changeWork', '_changeNavigator?.Cancel()', 'Cancel'),
    ('EditorSurfaces', 'UniformComparisonLayout', '_uniformMatchWork', '_uniformLayout?.Reset()', 'Reset'),
    ('Navigation', 'PositionStatusPresenter', '_positionWork', 'PositionIndicator.Cancel()', 'Cancel'),
    ('PdfEvidence', 'ScanTextLayer', '_pdfTextWork', 'ScanText.ForgetPdfText()', 'ForgetPdfText'),
    ('Synchronization', 'NavigationMapCache', '_navigationMapWork', '_maps?.Retire()', 'Retire'),
    ('Synchronization', 'SyncCoordinator', '_syncWork', '_coordinator?.Cancel()', 'Cancel'),
)
SCOPED = (
    ('Findings', 'DraftReviewMonitor', '_refresh'),
    ('Navigation', 'FindSession', '_work'),
)
KEPT = (
    # Preview checks a source stamp. Output uses the snapshot captured at export.
    ('PrintSetup', 'PrintWorkspace', '_printPreviewRefresh'),
    ('PrintSetup', 'PrintWorkspace', '_printOutput'),
    # Each comparison command captures the current comparison when it starts.
    ('Review', 'ChangeTypeAnalysis', '_work'),
    ('Review', 'ReviewWorkflow', '_reviewActions'),
    ('Review', 'ReviewWorkflow', '_reviewBatches'),
    # Recovery reads the current session when its debounce expires. Credentials outlive an individual book.
    ('Shell', 'WorkspaceRecovery', '_recoveryWork'),
    ('Zotero', 'ZoteroConnectionWorkflow', '_zoteroWebWork'),
)


def module_sources(module, owner):
    folder = ROOT / f'src/BookProof.{module}'
    return {path: path.read_text(encoding='utf-8') for path in folder.rglob(f'{owner}*.cs')
            if not {'obj', 'bin'} & set(path.parts) and path.stem.split('.')[0] == owner}


def studio_sources():
    return {path: path.read_text(encoding='utf-8') for path in APP.rglob('*.cs')
            if not {'obj', 'bin'} & set(path.parts) and 'partial class StudioWindow' in path.read_text(encoding='utf-8')}


def method_bodies(sources):
    """The text of every method body of the partials by name; overloads share one entry."""
    bodies = {}
    for text in sources.values():
        for match in METHOD.finditer(text):
            name, opener = match.group(1), match.group(2)
            start = match.end()
            if opener == '=>':
                end = text.find(';\n', start)
            else:
                depth, end = 1, start
                while depth and end < len(text):
                    depth += {'{': 1, '}': -1}.get(text[end], 0)
                    end += 1
            bodies[name] = bodies.get(name, '') + text[start:end]
    return bodies


def reachable(bodies):
    seen, pending = set(), list(ROOTS)
    while pending:
        name = pending.pop()
        if name in seen or name not in bodies:
            continue
        seen.add(name)
        pending.extend(re.findall(r'\b([A-Z]\w*)\s*\(', bodies[name]))
    return seen


class SessionLifecycleTests(unittest.TestCase):
    def test_every_studio_operation_is_reset_on_session_replacement_or_states_why_it_is_kept(self):
        sources = studio_sources()
        bodies = method_bodies(sources)
        self.assertTrue(set(ROOTS) <= bodies.keys(), 'The session replacement roots are missing')
        resets = reachable(bodies)
        fields = set()
        for path, text in sources.items():
            lines = text.splitlines()
            for match in FIELD.finditer(text):
                field = match.group(1)
                fields.add(field)
                line = text.count('\n', 0, match.start())
                annotation = ANNOTATION.match(lines[line - 1]) if line else None
                where = f'{path.relative_to(ROOT)}:{line + 1} {field}'
                self.assertIsNotNone(annotation, f'{where} needs a "// Session: reset by Method." or "// Session: kept, reason." line')
                method = annotation.group(2)
                if method is None:
                    continue
                self.assertIn(method, resets, f'{where}: {method} is not reached from {" or ".join(ROOTS)}')
                self.assertTrue(any(f'{field}.Cancel()' in bodies[name] for name in resets if name in bodies),
                                f'{where}: no method reached on session replacement cancels it')
                self.assertIn(f'{field}.Cancel()', self.closure(bodies, method), f'{where}: {method} does not cancel it')
        # #648. Keep all 22 operations from the original regression under observation after extraction.
        expected = {'_inputReplacement', '_reviewRefresh', '_liveProofing', '_pdfDisplayOperation', '_sourceCompletion', '_sourceWork'}
        self.assertLessEqual(expected, fields)
        migrated = {(module, owner, field) for module, owner, field, *_ in (*RESET, *SCOPED, *KEPT)}
        self.assertEqual(22, len(expected) + len(migrated))

    def test_module_resets_cancel_the_same_work_as_the_retired_window_methods(self):
        # #634. A module exposing Cancel is insufficient if replacement no longer calls it.
        host = method_bodies(studio_sources())
        replacement = ''.join(host[name] for name in reachable(host))
        for module, owner, field, call, method in RESET:
            with self.subTest(module=module, owner=owner, field=field):
                self.assertIn(call, replacement)
                self.assert_operation(module, owner, field, method, 'Cancel')

    def test_session_disposal_releases_scoped_work_and_longer_lived_owners_dispose_their_work(self):
        # #648. Session participants are disposed by the retiring scope. Application services keep their own lifetime.
        host = method_bodies(studio_sources())
        self.assertIn('previous?.Dispose()', self.closure(host, 'ObserveFileSession'))
        observation = method_bodies(module_sources('Shell', 'SessionObservation'))
        scope = method_bodies(module_sources('Modules', 'SessionScope'))
        self.assertIn('Participants.Dispose()', observation['Dispose'])
        self.assertIn('_scope.Dispose()', scope['Dispose'])
        for module, owner, field in SCOPED:
            with self.subTest(module=module, owner=owner):
                registration = ROOT / f'src/BookProof.{module}/{module}Module.cs'
                self.assertIn(f'AddScoped<ISessionParticipant<EditingSession>, {owner}>()', registration.read_text(encoding='utf-8'))
                self.assert_operation(module, owner, field, 'Dispose', 'Dispose')
        for module, owner, field in KEPT:
            with self.subTest(module=module, owner=owner, field=field):
                self.assert_operation(module, owner, field, 'Dispose', 'Dispose')

    def assert_operation(self, module, owner, field, method, action):
        sources = module_sources(module, owner)
        self.assertIn(field, FIELD.findall('\n'.join(sources.values())))
        self.assertIn(f'{field}.{action}()', self.closure(method_bodies(sources), method))

    @staticmethod
    def closure(bodies, method):
        seen, pending, text = set(), [method], ''
        while pending:
            name = pending.pop()
            if name in seen or name not in bodies:
                continue
            seen.add(name)
            text += bodies[name]
            pending.extend(re.findall(r'\b([A-Z]\w*)\s*\(', bodies[name]))
        return text


if __name__ == '__main__':
    unittest.main()
