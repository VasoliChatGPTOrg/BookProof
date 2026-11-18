"""Code size must ignore identifier length and expose formatting compression."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from code_tools import command


class CodeToolsTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tool = command()

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        (self.directory / 'src').mkdir()
        shutil.copyfile(ROOT / '.editorconfig', self.directory / '.editorconfig')

    def git(self, *arguments):
        return subprocess.check_output(['git', *arguments], cwd=self.directory, stderr=subprocess.PIPE)

    def baseline(self, source, name='Sample.cs'):
        path = self.directory / 'src' / name
        path.write_text(source, encoding='utf-8')
        self.git('init', '-q')
        self.git('add', '.')
        self.git('-c', 'user.name=Code metrics', '-c', 'user.email=metrics@example.invalid',
                 'commit', '-qm', 'Baseline fixture')
        return path

    def metrics(self):
        output = subprocess.check_output(self.tool + ['--root', str(self.directory),
            '--baseline', 'HEAD', '--line-limit', '12'])
        data = json.loads(output)
        return data['before']['application'], data['after']['application']

    def style(self, write=False):
        return subprocess.run(self.tool + ['style', '--root', str(self.directory),
            '--write' if write else '--check'], capture_output=True, text=True)

    def test_descriptive_names_and_comments_do_not_increase_code_size(self):
        path = self.baseline('class Sample { int Read(int x) => x + 1; }')
        path.write_text('class Sample { int Read(int sourcePosition) => sourcePosition + 1; } // Explanation', encoding='utf-8')
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        self.assertGreater(path.stat().st_size, len('class Sample { int Read(int x) => x + 1; }'))

    def test_minification_changes_density_but_does_not_remove_tokens(self):
        path = self.baseline('class Sample\n{\n    int Read(int x) => x + 1;\n}\n')
        path.write_text('class Sample{int Read(int x)=>x+1;}', encoding='utf-8')
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        self.assertLess(after['code_lines'], before['code_lines'])
        self.assertGreater(after['lines_above_limit'], before['lines_above_limit'])

    def test_markup_names_and_values_are_single_syntax_units(self):
        path = self.baseline('<Panel><Text Text="Short" /></Panel>', 'Sample.axaml')
        path.write_text('<DocumentWorkspace><Caption Caption="Descriptive text" /></DocumentWorkspace>', encoding='utf-8')
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        self.assertEqual(0, after['csharp_tokens'])
        self.assertEqual(after['syntax_tokens'], after['markup_tokens'])

    def test_assets_and_build_outputs_stay_outside_the_same_scope(self):
        self.baseline('class Sample { }')
        for folder in ('Assets', 'bin', 'obj'):
            directory = self.directory / 'src' / folder
            directory.mkdir()
            (directory / 'Ignored.cs').write_text('class Extra { int Value; }', encoding='utf-8')
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        self.assertEqual(1, after['syntax_files'])

    def test_externalized_resources_and_configuration_remain_in_the_measured_scope(self):
        self.baseline('class Sample { string Caption = "Readable label"; }')
        localization = self.directory / 'src/UiText.resx'
        localization.write_text('<root><data name="Caption"><value>Readable label</value></data></root>', encoding='utf-8')
        settings = self.directory / 'src/appsettings.json'
        settings.write_text('{"Delay": 180, "Mode": "Default"}', encoding='utf-8')
        before, after = self.metrics()
        self.assertGreater(after['syntax_tokens'], before['syntax_tokens'])
        self.assertGreater(after['resource_tokens'], 0)
        self.assertEqual(9, after['configuration_tokens'])
        self.assertEqual(3, after['syntax_files'])

    def test_style_enforces_braces_spacing_and_stable_second_pass(self):
        path = self.baseline('class Sample{int Counter;int Read()=>Counter;void Work(){if(Counter>0)Counter++;if(Counter==0)return;}}')
        self.assertEqual(1, self.style().returncode)
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertIn('Read() => Counter', text)
        self.assertIn('Counter ++;', text)
        self.assertRegex(text, r'if \( Counter > 0 \)\s*\{')
        self.assertRegex(text, r'if \( Counter == 0 \)\s*return;')
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_long_query_steps_each_start_on_a_continuation_line(self):
        path = self.baseline(
            'class Sample{void Read(){var groups=documents.SelectMany(d=>GetBlocks(d.Book)).'
            'SelectMany(e=>e.Classes.Select(token=>(Token:token,Tag:e.Name))).'
            'GroupBy(x=>x.Token,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal);'
            'var shortQuery=documents.Where(d=>d.Ready).Select(d=>d.Name).ToArray();}}'
        )
        self.assertEqual(1, self.style().returncode)
        written = self.style(write=True)
        self.assertEqual(0, written.returncode, written.stderr)
        text = path.read_text()
        for step in ('SelectMany', 'GroupBy', 'OrderBy'):
            self.assertIn('\n            .' + step + '(', text)
        self.assertIn('var shortQuery = documents.Where( d => d.Ready ).Select( d => d.Name ).ToArray();', text)
        checked = self.style()
        self.assertEqual(0, checked.returncode, checked.stderr)

    def test_style_preserves_literal_data_and_markup_content(self):
        literal = 'a+(b)=>c:[]{}'
        path = self.baseline('class Sample{string Value="' + literal + '";}')
        markup = self.directory / 'src' / 'Sample.axaml'
        markup.write_text('<Panel><Caption>Literal text</Caption></Panel>', encoding='utf-8')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn('"' + literal + '"', path.read_text())
        self.assertIn('<Caption>Literal text</Caption>', markup.read_text())

    def test_style_keeps_auto_properties_inline_and_distinguishes_lambda_and_pointer_arrows(self):
        path = self.baseline('''class Sample {
public object Value
{
get; private set;
} = new( );
public int[] Values {get;set;} = [ ];
bool Ready(bool value)=>! value;
System.Func<int,int> Increment = value=>value+1;
unsafe void Visit(Node* node){node ->Read( );}
int Custom {get {return 1;} set {Work(value);}}
int Commented {
// Preserve this accessor comment.
get; set;
}
}''')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertIn('public object Value { get; private set; } = new();', text)
        self.assertIn('public int[] Values { get; set; } = [];', text)
        self.assertIn('Ready( bool value ) => !value', text)
        self.assertIn('value => value + 1', text)
        self.assertIn('node->Read();', text)
        self.assertRegex(text, r'get\s*\n\s*\{\s*return 1;')
        self.assertIn('// Preserve this accessor comment.', text)
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_nested_initializers_and_callbacks_have_stable_layout(self):
        path = self.baseline('class Sample{void Build(){Add(new Box{Template=new Template((item,_)=>{var row=new Row{Caption="Title",Children={new Text{Value="Caption"}}};Place(row,new Text{Value="Shortcut",Classes={"muted"}},0,1);return row;})});}}')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        lines = path.read_text().splitlines()
        for index, line in enumerate(lines[:-1]):
            if line.strip() in ('Children =', 'Classes ='):
                self.assertEqual(len(line) - len(line.lstrip()), len(lines[index + 1]) - len(lines[index + 1].lstrip()))

    def test_ternary_colons_are_spaced_without_changing_namespace_or_named_separators(self):
        path = self.baseline('''class Sample:Base {
global::System.String Caption(bool original,bool invalid)=>original?invalid?"Read-only · Invalid source":"Read-only":"Editable";
void Call(){Run(name: "value");}
string Literal = "line:column";
}''')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertIn('original ? invalid ? "Read-only · Invalid source" : "Read-only" : "Editable"', text)
        self.assertIn('global::System.String', text)
        self.assertIn('class Sample : Base', text)
        self.assertIn('Run( name: "value" )', text)
        self.assertIn('"line:column"', text)
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_short_collections_stay_inline_without_flattening_comments_or_control_bodies(self):
        path = self.baseline('''class Sample {
List<int> Lines = new List<int>
{
0
};
int[] Values = new int[] {0,1,2,3};
List<int> Larger = new() {0,1,2,3,4};
List<int> Explained = new() {
// Preserve this element comment.
0
};
void Work(){if(true){Call();}}
}''')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertIn('new List<int> { 0 };', text)
        self.assertIn('new int[] { 0, 1, 2, 3 };', text)
        self.assertRegex(text, r'Larger = new\(\)\s*\n\s*\{')
        self.assertRegex(text, r'if \( true \)\s*\n\s*\{\s*Call\(\);')
        self.assertIn('// Preserve this element comment.', text)
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_custom_accessors_and_working_members_keep_readable_separation(self):
        path = self.baseline('''class Sample {
static object InkProperty;
public object Ink {get=>GetValue(InkProperty);set=>SetValue(InkProperty,value);}
public object Stored {get;set{field=value;}}
public int Count {get;set;}
public int Limit {get;set;}
void Work(){Call();}
void Finish(){Call();}
}''')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertRegex(text, r'InkProperty;\n\n    public object Ink')
        self.assertRegex(text, r'get => GetValue\( InkProperty \);\n\s+set => SetValue\( InkProperty, value \);')
        self.assertIn('field = value;', text)
        self.assertIn('public int Count { get; set; }\n    public int Limit { get; set; }', text)
        self.assertRegex(text, r'\n    }\n\n    void Finish')
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_wrapped_arguments_and_parameters_keep_continuation_indentation(self):
        path = self.baseline('''class Sample {
void Work(
int first,
int second) {
var result = Format(
first,
second);
}
}''')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        text = path.read_text()
        self.assertIn('void Work(\n        int first,\n        int second )', text)
        self.assertIn('var result = Format(\n            first,\n            second );', text)
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_wrapped_collection_elements_keep_their_owning_initializer_indentation(self):
        elements = ','.join(f'Names.Element{index}' for index in range(16))
        path = self.baseline('class Sample{object First = new[]{' + elements + '};'
                             'object[] Second = [' + elements + '];}')
        result = self.style(write=True)
        self.assertEqual(0, result.returncode, result.stderr)
        element_lines = [line for line in path.read_text().splitlines() if 'Names.Element' in line]
        self.assertGreater(len(element_lines), 16)
        self.assertTrue(all(line.startswith('        Names.Element') for line in element_lines[1:16]))
        self.assertTrue(all(line.startswith('        Names.Element') for line in element_lines[17:]))
        before, after = self.metrics()
        self.assertEqual(before['syntax_tokens'], after['syntax_tokens'])
        result = self.style()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)


if __name__ == '__main__':
    unittest.main()
