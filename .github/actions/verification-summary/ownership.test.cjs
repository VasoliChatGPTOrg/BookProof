'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {report} = require('./ownership.cjs');

const owner = (id, dependencies = []) => ({id, dependencies, project: 'src/' + id + '/app.csproj',
  tests: [{project: 'tests/' + id + '/tests.csproj'}]});
const measure = (registry, paths) => report(registry, paths, () => '\ufeffone\r\n \r\ntwo\n');

// #644 and #647. Every package except the generator is attributed exactly once.
test('inventory, functional owners and workspace producers agree', () => {
  const registry = require('../../../build/modules.json');
  const section = readFileSync('docs/design/MODULE-INVENTORY-644.md', 'utf8')
    .split('## 5. Proposed module owners')[1].split('```mermaid')[0];
  const owners = section.split('\n').filter(row => row.startsWith('| **')).map(row => row.split('**')[1]);
  assert.deepEqual(owners.filter(name => name !== 'Heads').sort(), Object.keys(registry.functional_owners).sort());
  const producers = [...Object.values(registry.functional_owners).flat(), ...Object.values(registry.workspaces)];
  assert.deepEqual(producers.sort(), registry.modules.map(m => m.id).filter(id => id !== 'BookProof.Module.Generators').sort());
});

// #666. A diamond has three distinct consumers, even with mixed-case dependency names.
test('version impact counts shared transitive consumers once and orders equal rows', () => {
  const output = measure({modules: [owner('E'), owner('D', ['B', 'C']), owner('C', ['A']), owner('B', ['a']), owner('A')]}, []);
  assert.ok(output.includes('**2 of 5** packages have no downstream package consumers.'));
  assert.ok(output.endsWith('| A | 4 |\n| B | 2 |\n| C | 2 |'));
});

// #644. Test-only packages, empty files and shared features do not inflate workspace coverage.
test('functional and workspace coverage are independent and require application lines', () => {
  const registry = {modules: ['A', 'B', 'C', 'D'].map(id => owner(id)),
    functional_owners: {Print: ['A', 'B'], Reading: ['C']}, workspaces: {Reading: 'D', Review: null}};
  const sources = ['src/A/a.cs', 'src/B/b.cs', 'tests/C/test.cs', 'src/D/d.cs'];
  const output = measure(registry, sources);
  assert.ok(output.includes('**1 of 2 functional owners (50.0%)**'));
  assert.ok(output.includes('Packaged code belongs to Print.'));
  assert.ok(output.includes('**1 of 2 built-in workspaces (50.0%)**'));
  assert.ok(output.includes('Workspace packages cover Reading.'));
  assert.ok(output.includes('1 functional area without packaged application code</summary>\n\n- Reading'));
  assert.ok(output.includes('1 workspace without packaged application code</summary>\n\n- Review'));
  assert.ok(measure(registry, sources.slice(0, 3)).includes('0 of 2 built-in workspaces'));
  assert.ok(report(registry, sources, () => ' ').includes('2 functional areas without packaged application code</summary>\n\n- Print\n- Reading'));
  assert.ok(!measure({...registry, workspaces: {Reading: 'D'}}, [...sources, 'src/C/c.cs']).includes('without packaged application code'));
});

// #644. The integration formatter also handles excluded package sources without acquiring ownership.
test('shared paths, generated files and formatter exceptions are counted once', () => {
  const output = measure({modules: [owner('A')]}, ['src/A/a.cs', 'src/A/a.cs', 'src/A/GlobalUsings.cs',
    'src/A/File.G.cs', 'tests/A/test.cs', 'src/AB/main.cs', 'tools/t.cs', 'tests/host/t.cs', 'src/image.svg']);
  for (const text of ['6 of 8 application lines (75.0%)', '| A | 6 | 2 | 0 |', '| Integration | 2 | 2 | 2 |',
    '**10** nonblank C# lines in 5 files, including 2 files retained for formatting only']) assert.ok(output.includes(text), text);
});

// #644. Show the host remainder separately from the StudioWindow subset.
test('host breakdown excludes packaged code and includes all four heads', () => {
  const paths = ['Android/a', 'Browser/b', 'SingleView/c', 'iOS/d', 'App/main', 'App/Startup/init', 'App/Dialogs/d',
    'App/Studio/StudioWindow.Root', 'App/Studio/Editing/StudioWindow.Edit', 'App/Studio/Other',
    'App/Views/view', 'Other/file'].map(name => 'src/BookProof.' + name + '.cs');
  const output = measure({modules: []}, paths);
  for (const text of ['**24** nonblank application lines in 12 files', '| Desktop root, Startup and platform heads | 6 | 12 |',
    '| Studio | 3 | 6 |', '| Dialogs | 1 | 2 |', '| Other desktop folders | 1 | 2 |', '| Other projects | 1 | 2 |',
    '**4** lines in 2 StudioWindow files (16.7% of integration)', '| Editing | 1 | 2 |', '| Studio root | 1 | 2 |'])
    assert.ok(output.includes(text), text);
  const packaged = measure({modules: [owner('BookProof.App/Studio/Editing')]}, paths);
  assert.ok(packaged.includes('**22** nonblank application lines in 11 files'));
  assert.ok(!packaged.includes('| Editing |'));
});

// #643. Stable base libraries and build tools must not mask the feature split.
test('the feature denominator excludes Core and Generators', () => {
  const ids = ['BookProof.Module.Core', 'BookProof.Module.Generators', 'Feature'];
  const output = measure({modules: ids.map(id => owner(id))}, [...ids.map(id => 'src/' + id + '/file.cs'), 'src/App/main.cs']);
  assert.ok(output.includes('6 of 8 application lines (75.0%)'));
  assert.ok(output.includes('Outside Core and Generators, packages own **2 of 4 application lines (50.0%)**.'));
});

// #644. Empty checkouts have no inferred completion.
test('empty source sets still produce an integration row', () => {
  const output = measure({modules: []}, []);
  assert.ok(output.includes('0 of 0 application lines (n/a)'));
  assert.ok(output.includes('| Integration | 0 | 0 | 0 |'));
  assert.ok(!output.includes('| Source location |'));
  assert.ok(!output.includes('StudioWindow'));
});
