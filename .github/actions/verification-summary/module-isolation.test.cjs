'use strict';

const assert = require('node:assert/strict');
const {test} = require('node:test');
const {posix} = require('node:path');
const {plan} = require('../../../scripts/module-plan.cjs');
const registry = require('../../../build/modules.json');

const id = name => 'BookProof.Module.' + name;
const names = text => text.split(' ').filter(Boolean);
const dependencies = new Map();
const define = (owners, uses) => {
  for (const name of names(owners)) dependencies.set(id(name), names(uses).map(id));
};

// #644, #646, #648 and #649. Keep the package boundaries explicit. The runtime registry must not be its own oracle.
define('Generators', '');
define('Composition UI Core', 'Generators');
define('Typography DocumentNavigation EpubNavigation BlockEditing Preferences ReviewEngine Ribbon.Contracts', 'Core');
define('Notes', 'Core BlockEditing');
define('PrintModel', 'Core Generators');
define('Preparation', 'Core BlockEditing EpubNavigation PrintModel Typography Generators');
define('Print', 'Core EpubNavigation PrintModel Preparation Notes Generators');
define('Zotero.Desktop', 'Core Zotero');
define('Synchronization', 'Composition Core DocumentNavigation');
define('EditorSurfaces', 'Composition Core DocumentNavigation DocumentSurfaces UI');
define('Ribbon', 'Composition Core Ribbon.Contracts UI');

const feature = (name, uses) => define(name, 'Composition Core ' + uses + ' Generators UI');
feature('DocumentSurfaces PdfEvidence', 'DocumentNavigation');
feature('EpubStructure', 'EpubNavigation');
feature('Findings', 'ReviewEngine');
feature('Shell', 'Preferences Ribbon.Contracts');
feature('References', 'BlockEditing EpubNavigation Preferences');
feature('Zotero', 'References Preferences');
feature('Automation', 'Preparation PrintModel Typography ReviewEngine Preferences Ribbon.Contracts');
feature('Formatting', 'Typography DocumentSurfaces EditorSurfaces SourceEditing EpubNavigation Ribbon.Contracts');
feature('Lexicon', 'Ribbon.Contracts Shell Preferences Typography');
feature('Navigation', 'DocumentNavigation EpubNavigation ReviewEngine Ribbon.Contracts');
feature('PrintSetup', 'PrintModel PdfEvidence Preferences');
feature('Proofing', 'Findings Typography Preferences Ribbon.Contracts');
feature('Publishing', 'EpubNavigation Ribbon.Contracts');
feature('Reading', 'EpubNavigation DocumentSurfaces Ribbon.Contracts Preferences');
feature('Review', 'ReviewEngine Ribbon.Contracts Synchronization');
feature('RichContent', 'Notes BlockEditing DocumentNavigation EpubNavigation');
feature('SourceEditing', 'DocumentNavigation Typography BlockEditing Ribbon.Contracts');

// #647. Layouts depend on portable descriptors, never on another layout or its command implementation.
for (const name of Object.keys(registry.workspaces)) {
  const ribbon = names('Edit Compare Reading Print Publishing Automation').includes(name);
  define('Workspaces.' + name, 'Composition Core' + (name === 'Print' ? ' PrintModel' : '') + (ribbon ? ' Ribbon.Contracts' : ''));
}

function consumers(roots) {
  const result = new Set(roots.map(id));
  for (const name of result) {
    for (const [owner, inputs] of dependencies) if (inputs.includes(name)) result.add(owner);
  }
  return result;
}

// #665. Use an isolated Git index fixture with every registered project and contract.
const projects = [...registry.modules.flatMap(entry => [entry, ...entry.tests]), ...registry.contracts];
const files = Object.fromEntries(projects.map(entry => [entry.project, ['100644', 'original']]));
const original = plan(registry, files);
function change(path, data, expected) {
  const after = plan(registry, {...files, [path]: data});
  const changed = after.modules.filter((entry, index) => entry.version !== original.modules[index].version).map(item => item.id);
  assert.deepEqual(new Set(changed), expected, path);
  for (const [index, contract] of after.contracts.entries()) {
    assert.equal(contract.key !== original.contracts[index].key, contract.dependencies.some(name => expected.has(name)) ||
      (contract.inputs ?? []).includes(posix.dirname(path)), contract.id);
  }
  return after;
}

test('every package has an explicit dependency boundary', () => {
  assert.deepEqual(new Set(registry.modules.map(item => item.id)), new Set(dependencies.keys()));
  for (const [name, owner] of Object.entries(registry.workspaces)) assert.equal(owner, id('Workspaces.' + name));
});

for (const entry of registry.modules) {
  test(entry.id + ' source and test edits affect only registered consumers', () => {
    assert.deepEqual(new Set(entry.dependencies), new Set(dependencies.get(entry.id)));
    const name = entry.id.slice(id('').length);
    const project = 'BookProof.' + (name === 'Composition' ? 'Modules' : name);
    assert.equal(entry.project, 'src/' + project + '/' + project + '.csproj');
    assert.deepEqual(entry.tests.map(test => test.project), ['tests/' + project + '.Tests/' + project + '.Tests.csproj']);
    const expected = consumers([name]);
    change(posix.dirname(entry.project) + '/Nested/Change.cs', ['100644', 'changed'], expected);
    // #670. Only the owner's test evidence expires. Downstream versions stay pinned.
    for (const item of entry.tests) {
      const after = change(posix.dirname(item.project) + '/Nested/Change.cs', ['100644', 'changed'], new Set());
      const expired = after.modules.filter((m, i) => m.fingerprint !== original.modules[i].fingerprint);
      assert.deepEqual(expired.map(m => m.id), [entry.id]);
    }
  });
}

// #659 and #663. Shared fixtures only invalidate their consumers. A changed notice affects all packages.
test('fixtures, shared notices and submodule pins have separate scopes', () => {
  for (const path of ['tests/BookProof.Zotero.TestFixtures/ZoteroTestResponse.cs',
    'tests/BookProof.Catalog.TestFixtures/SerbianCatalogChecks.cs', 'build/test-host/Test.props']) {
    const after = change(path, ['100644', 'changed'], new Set());
    const expired = after.modules.filter((m, i) => m.fingerprint !== original.modules[i].fingerprint);
    const owners = registry.modules.filter(m => m.inputs?.includes(posix.dirname(path)));
    assert.ok(owners.length);
    assert.deepEqual(new Set(expired.map(m => m.id)), new Set(owners.map(m => m.id)));
  }
  change('THIRD-PARTY-NOTICES.md', ['100644', 'changed'], new Set(dependencies.keys()));
  change('Directory.Build.targets', ['100644', 'changed'], new Set(dependencies.keys()));
  const print = change('external/PeachPDF', ['160000', 'changed'], consumers(['Print']));
  assert.deepEqual(print.modules.filter(entry => entry.submodules.length).map(entry => entry.id), [id('Print')]);
});
