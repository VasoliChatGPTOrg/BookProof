"""TD-81 (#634): every LatestOperation of StudioWindow is either reset when the session is replaced or states why it is kept.

A session replacement runs RetireLiveWorkspace (the views it rebuilds) and ObserveFileSession (every feature's per-session
state). Each `private readonly LatestOperation _field = new();` in a StudioWindow partial carries a comment line right
above it: `// Session: reset by Method.` where Method is reachable from those two roots and some reachable method cancels
the field, or `// Session: kept, <reason>.` A new operation without that classification fails here, so an omission no
longer depends on an agent reading every feature's currency guard.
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
        fields = 0
        for path, text in sources.items():
            lines = text.splitlines()
            for match in FIELD.finditer(text):
                fields += 1
                field = match.group(1)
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
        self.assertGreaterEqual(fields, 20)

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
