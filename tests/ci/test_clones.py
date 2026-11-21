"""New duplicated blocks fail CI, and the list of existing ones may only shrink."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / 'scripts' / 'check_clones.py'
sys.path.insert(0, str(ROOT / 'scripts'))
import check_clones

COPIED = '''
    internal static int Total( IReadOnlyList<Order> orders, decimal threshold )
    {
        var total = 0;
        foreach ( var order in orders )
        {
            if ( order.Amount > threshold && order.Customer is { Active: true } customer )
            {
                total += customer.Discount( order.Amount, "standard" );
            }
        }
        return total;
    }
'''


class CloneCheckTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        (self.root / 'src').mkdir()
        (self.root / 'scripts').mkdir()

    def write(self, name, body, scope='src'):
        (self.root / scope).mkdir(exist_ok=True)
        (self.root / scope / name).write_text('namespace Sample;\n\ninternal static class ' + Path(name).stem
                                              + '\n{\n' + body + '}\n', encoding='utf-8')

    def check(self, *arguments):
        result = subprocess.run([sys.executable, str(SCRIPT), '--root', str(self.root), *arguments],
                                capture_output=True, text=True)
        return result.returncode, result.stdout

    def allowlist(self, scope='src'):
        return json.loads((self.root / 'scripts' / check_clones.ALLOWLISTS[scope].name).read_text(encoding='utf-8'))

    def seed_test_baseline(self):
        regions = check_clones.clones(self.root, scopes=('tests',))
        entries = [{key: region[key] for key in ('path', 'tokens', 'code')} for region in regions]
        (self.root / 'scripts' / check_clones.ALLOWLISTS['tests'].name).write_text(json.dumps(entries), encoding='utf-8')

    def test_a_copied_block_fails_until_it_is_explicitly_accepted(self):
        self.write('First.cs', COPIED)
        self.write('Second.cs', COPIED.replace('"standard"', '"premium"'))
        code, output = self.check()
        self.assertEqual(1, code)
        self.assertIn('New duplicated block: src/First.cs', output)
        self.assertIn('New duplicated block: src/Second.cs', output)
        self.assertEqual(1, self.check('--write')[0])
        self.assertEqual(0, self.check('--write', '--accept-new')[0])
        self.assertEqual(['src/First.cs', 'src/Second.cs'], [entry['path'] for entry in self.allowlist()])
        self.assertEqual(0, self.check()[0])

    def test_removed_and_shrunk_clones_must_be_recorded(self):
        self.write('First.cs', COPIED)
        self.write('Second.cs', COPIED)
        self.check('--write', '--accept-new')
        recorded = self.allowlist()[0]['tokens']
        self.write('Second.cs', COPIED.replace('        return total;\n', '        return total * 2 + Math.Max( total, 1 );\n'))
        code, output = self.check()
        self.assertEqual(1, code)
        self.assertIn('listed clones were removed or shrank', output)
        self.assertNotIn('New duplicated block', output)
        self.assertEqual(0, self.check('--write')[0])
        self.assertLess(self.allowlist()[0]['tokens'], recorded)
        self.write('Second.cs', '    internal static int Total() => 0;\n')
        self.assertEqual(1, self.check()[0])
        self.assertEqual(0, self.check('--write')[0])
        self.assertEqual([], self.allowlist())

    def test_renamed_code_and_uniform_lists_are_not_clones(self):
        self.write('First.cs', COPIED)
        self.write('Second.cs', COPIED.replace('order', 'item').replace('total', 'sum'))
        entries = ',\n'.join(f'        "entry-{index}"' for index in range(60))
        self.write('Lists.cs', f'    internal static readonly string[] First = [\n{entries}\n    ];\n'
                               f'    internal static readonly string[] Second = [\n{entries}\n    ];\n')
        self.assertEqual([], check_clones.clones(self.root))

    def test_new_test_clones_fail_even_when_source_clones_are_accepted(self):
        self.write('First.cs', COPIED, 'tests')
        self.write('Second.cs', COPIED, 'tests')
        code, output = self.check('--write', '--accept-new')
        self.assertEqual(1, code)
        self.assertIn('New duplicated block: tests/First.cs', output)
        self.assertEqual([], self.allowlist('tests'))
        self.assertEqual([], self.allowlist())

    def test_test_baseline_can_shrink_but_cannot_expand(self):
        self.write('First.cs', COPIED, 'tests')
        self.write('Second.cs', COPIED, 'tests')
        self.seed_test_baseline()
        recorded = self.allowlist('tests')[0]['tokens']
        self.assertEqual(0, self.check()[0])
        self.write('Second.cs', COPIED.replace('        return total;\n', '        return total * 2 + Math.Max( total, 1 );\n'), 'tests')
        self.assertEqual(1, self.check()[0])
        self.assertEqual(0, self.check('--write')[0])
        self.assertLess(self.allowlist('tests')[0]['tokens'], recorded)
        self.write('Third.cs', COPIED, 'tests')
        self.assertEqual(1, self.check('--write', '--accept-new')[0])

    def test_source_and_test_matches_are_checked_independently(self):
        self.write('First.cs', COPIED)
        self.write('Second.cs', COPIED, 'tests')
        self.assertEqual(0, self.check()[0])

    def test_one_scopes_allowlist_cannot_whitelist_another_scopes_clone(self):
        self.write('First.cs', COPIED, 'tests')
        self.write('Second.cs', COPIED, 'tests')
        self.seed_test_baseline()
        source = self.root / 'scripts' / check_clones.ALLOWLISTS['src'].name
        tests = self.root / 'scripts' / check_clones.ALLOWLISTS['tests'].name
        tests.replace(source)
        self.assertEqual(1, self.check()[0])
        self.assertEqual(1, self.check('--write')[0])
        self.assertEqual([], self.allowlist())
        self.assertEqual([], self.allowlist('tests'))

    def test_tokens_skip_comments_directives_and_whole_literals(self):
        source = '''using System.Text;
using Alias = System.Collections.Generic.List<int>;
#nullable enable
// comment "with quotes"
/* block
   comment */
var text = $"{ ( flag ? "a" : "b" ) } {{ }} {value:N0}" + @"say ""hi""" + """
    raw "quoted" text
    """ + '\\'' + 'x';
using var stream = Open();
'''
        texts = [text for text, _ in check_clones.tokens(source)]
        self.assertEqual(['var', 'text', '=', 'L', '+', 'L', '+', 'L', '+', 'L', '+', 'L', ';',
                          'using', 'var', 'stream', '=', 'Open', '(', ')', ';'], texts)
        self.assertEqual(10, check_clones.tokens(source)[-1][1])


if __name__ == '__main__':
    unittest.main()
