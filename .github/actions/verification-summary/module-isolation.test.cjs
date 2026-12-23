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
define('Automation', 'BookModel Composition Core Generators Markup Preferences Preparation PrintModel Projects ReviewEngine Ribbon.Contracts SourceModel Typography UI Validation WorkspaceModel');
define('BlockEditing', 'BookModel Core DocumentModel Generators Markup Projects SourceModel Validation WorkspaceModel');
define('BookModel', 'Core Generators Markup PortableStorage');
define('Composition', 'Generators');
define('Core', '');
define('DocumentModel', 'BookModel Core Generators Markup SourceModel');
define('DocumentNavigation', 'BookModel Core DocumentModel Generators Markup Projection Projects SourceModel TextComparison Validation WorkspaceModel');
define('DocumentSurfaces', 'BookModel Composition Core DocumentModel DocumentNavigation Generators Markup Projection Projects TextComparison UI Validation WorkspaceModel');
define('EditorSurfaces', 'BookModel Composition Core DocumentModel DocumentNavigation DocumentSurfaces Markup Projection Projects SourceModel TextComparison UI Validation WorkspaceModel');
define('EpubNavigation', 'BookModel Core Generators Markup Projection Projects Validation WorkspaceModel');
define('EpubStructure', 'BookModel Composition Core DocumentModel EpubNavigation Generators Markup Projects Ribbon.Contracts SourceModel UI Validation WorkspaceModel');
define('Findings', 'BookModel Composition Core Generators Markup PortableStorage Projection Projects ReviewEngine TextComparison UI Validation WorkspaceModel');
define('Formatting', 'BookModel Composition Core DocumentModel DocumentSurfaces EditorSurfaces EpubNavigation Generators Markup PortableStorage Projects Ribbon.Contracts SourceEditing SourceModel StyleEngine TextComparison Typography UI Validation WorkspaceModel');
define('Generators', '');
define('Lexicon', 'Composition Generators Preferences Ribbon.Contracts Shell SourceModel Typography UI WorkspaceModel');
define('Markup', 'Generators');
define('Navigation', 'BookModel Composition Core DocumentModel DocumentNavigation EpubNavigation Generators Markup Projection Projects Ribbon.Contracts Ribbon.Session SourceModel TextComparison UI Validation WorkspaceModel');
define('Notes', 'BlockEditing BookModel Core Generators Markup Projects SourceModel Validation WorkspaceModel');
define('PdfEvidence', 'BookModel Composition Core DocumentNavigation Generators Markup Projection Projects TextComparison UI Validation WorkspaceModel');
define('PortableStorage', 'Core Generators');
define('Preferences', 'PortableStorage');
define('Preparation', 'BlockEditing BookModel Core DocumentModel EpubNavigation Generators Markup PortableStorage PrintModel Projects SourceModel StyleEngine Typography Validation WorkspaceModel');
define('Print', 'BookModel Core DocumentModel EpubNavigation Generators Markup Notes Preparation PrintModel Projection Projects SourceModel Validation WorkspaceModel');
define('PrintModel', 'BookModel Core DocumentModel Generators Markup PortableStorage SourceModel WorkspaceModel');
define('PrintSetup', 'BookModel Composition Core Generators PdfEvidence Preferences PrintModel Projects UI WorkspaceModel');
define('Projection', 'BookModel Core Generators Markup');
define('Projects', 'BookModel Core Generators Markup PortableStorage Projection SourceModel Validation WorkspaceModel');
define('Proofing', 'BookModel Composition Core Findings Generators Markup PortableStorage Preferences Projects Ribbon.Contracts Ribbon.Session SourceModel Typography UI Validation WorkspaceModel');
define('Publishing', 'BookModel Composition Core EpubNavigation Generators Markup Projects Ribbon.Contracts UI Validation WorkspaceModel');
define('Reading', 'BookModel Composition Core DocumentSurfaces EpubNavigation Generators Markup Preferences Projects Ribbon.Contracts UI Validation WorkspaceModel');
define('References', 'BlockEditing BookModel Composition Core DocumentModel EpubNavigation Generators Markup Preferences Projection Projects Ribbon.Contracts SourceModel UI Validation WorkspaceModel');
define('Review', 'BookModel Composition Core Generators Markup PortableStorage Projection Projects ReviewEngine Ribbon.Contracts Synchronization TextComparison UI Validation WorkspaceModel');
define('TextComparison', 'BookModel Core Projection');
define('ReviewEngine', 'BookModel Core Generators Markup Projection Projects TextComparison Validation WorkspaceModel');
define('Ribbon', 'Composition Core Generators Markup Projects Ribbon.Contracts Ribbon.Session UI Validation WorkspaceModel');
define('Ribbon.Contracts', 'Core Generators PortableStorage WorkspaceModel');
define('Ribbon.Session', 'BookModel Core Projects SourceModel');
define('RichContent', 'BlockEditing BookModel Composition Core DocumentModel EpubNavigation Generators Markup Notes Projection Projects Ribbon.Contracts SourceModel StyleEngine UI Validation WorkspaceModel');
define('Shell', 'BookModel Composition Core Generators Markup PortableStorage Preferences Projects Ribbon.Contracts Ribbon.Session UI Validation WorkspaceModel');
define('SourceEditing', 'BlockEditing BookModel Composition Core DocumentModel DocumentNavigation Generators Markup Projects Ribbon.Contracts SourceModel StyleEngine Typography UI Validation WorkspaceModel');
define('SourceModel', 'BookModel Core Generators Markup');
define('StyleEngine', 'BookModel Core DocumentModel Generators Markup PortableStorage Projection Projects SourceModel Validation WorkspaceModel');
define('Synchronization', 'BookModel Composition Core DocumentNavigation Generators Markup Projection Projects Validation WorkspaceModel');
define('Typography', 'BookModel Core DocumentModel Generators Markup SourceModel WorkspaceModel');
define('UI', 'Generators');
define('Validation', 'BookModel Core Generators Markup Projection SourceModel');
define('WorkspaceModel', 'BookModel Core Generators Markup PortableStorage SourceModel');
define('Zotero', 'BookModel Composition Core Generators Markup Preferences Projects References Ribbon.Contracts UI Validation WorkspaceModel');
define('Zotero.Desktop', 'Generators Zotero');

// #647. Layouts depend on portable descriptors, never on another layout or its command implementation.
// #649. A layout with texts of its own also needs the catalog generator.
for (const name of Object.keys(registry.workspaces)) {
  const ribbon = names('Edit Compare Reading Print Publishing Automation').includes(name);
  define('Workspaces.' + name, 'Composition WorkspaceModel' + (name === 'Print' ? ' PrintModel' : '') + (names('Edit Compare').includes(name) ? ' Generators' : '') + (ribbon ? ' Ribbon.Contracts' : ''));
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

// #668 and #678. Shared undo crosses search, page markers, style and review without coupling their builds.
test('review transactions track participating producers and shared fixtures without rebuilding unrelated packages', () => {
  const contract = snapshot => snapshot.contracts.find(item => item.id === 'review-transactions').key;
  for (const name of ['EpubNavigation', 'StyleEngine', 'ReviewEngine', 'DocumentNavigation', 'RichContent', 'TextComparison']) {
    const path = 'src/BookProof.' + name + '/Change.cs';
    const after = plan(registry, {...files, [path]: ['100644', 'changed']});
    assert.notEqual(contract(after), contract(original));
    if (name === 'ReviewEngine') {
      for (const producer of ['EpubNavigation', 'StyleEngine', 'DocumentNavigation', 'DocumentSurfaces', 'RichContent']) {
        const key = snapshot => snapshot.modules.find(item => item.id === id(producer)).fingerprint;
        assert.equal(key(after), key(original), producer);
      }
    }
  }
  const path = 'tests/BookProof.ReviewEngine.TestFixtures/ComparisonFixtures.cs';
  const after = plan(registry, {...files, [path]: ['100644', 'changed']});
  assert.notEqual(contract(after), contract(original));
  assert.deepEqual(after.modules.map(item => item.version), original.modules.map(item => item.version));
});

// #667. A session change must recheck draft application without rebuilding the document model.
test('document design follows project edits independently of document-only tests', () => {
  const contract = result => result.contracts.find(entry => entry.id === 'document-design').key;
  const model = result => result.modules.find(entry => entry.id === id('DocumentModel')).fingerprint;
  for (const path of ['src/BookProof.Projects/Session.cs', 'src/BookProof.Projection/Projection.cs',
    'tests/BookProof.TestFixtures/BookFixtureSuite.cs']) {
    const after = plan(registry, {...files, [path]: ['100644', 'edited']});
    assert.equal(model(after), model(original), path);
    assert.notEqual(contract(after), contract(original), path);
  }
});

// #643 and #647. Session changes belong to search and panels. Layout-only packages stay reusable.
test('editing sessions leave portable ribbon layouts reusable', () => {
  const after = plan(registry, {...files, 'src/BookProof.Projects/Editing/EditingSession.cs': ['100644', 'edited']});
  const version = (result, name) => result.modules.find(entry => entry.id === id(name)).version;
  assert.notEqual(version(after, 'Ribbon.Session'), version(original, 'Ribbon.Session'));
  for (const name of ['Ribbon.Contracts', 'Workspaces.Edit', 'Workspaces.Compare', 'Workspaces.Reading',
    'Workspaces.Publishing', 'Workspaces.Automation', 'Workspaces.Print']) {
    assert.equal(version(after, name), version(original, name), name);
  }
});

// #677. Session and persistence scenarios run with Formatting. Both suites use document inputs.
test('typography only follows document fixtures while formatting also follows sessions', () => {
  const fingerprint = (result, name) => result.modules.find(entry => entry.id === id(name)).fingerprint;
  for (const file of ['BookFixtureSuite.Sessions.cs', 'DocumentFixtures.cs']) {
    const path = (file === 'DocumentFixtures.cs' ? 'tests/BookProof.Document.TestFixtures/' : 'tests/BookProof.TestFixtures/') + file;
    const after = plan(registry, {...files, [path]: ['100644', 'edited']});
    assert.notEqual(fingerprint(after, 'Formatting'), fingerprint(original, 'Formatting'), path);
    assert.equal(fingerprint(after, 'Typography') !== fingerprint(original, 'Typography'), file === 'DocumentFixtures.cs', path);
  }
});

// #675. Moving linked helpers must not republish production libraries or reuse the old test result.
test('document fixture library preserves production keys and invalidates all consuming tests', () => {
  const folder = 'tests/BookProof.Document.TestFixtures';
  const previous = structuredClone(registry);
  const consumers = new Set();
  for (const entry of previous.modules) {
    if (!entry.inputs?.includes(folder)) continue;
    consumers.add(entry.id);
    const links = [];
    if (!entry.inputs.includes('tests/BookProof.TestFixtures')) links.push('tests/BookProof.TestFixtures/DocumentFixtures.cs');
    if (entry.id === id('PrintModel')) links.push('tests/BookProof.TestFixtures/PortableBookFixtures.cs');
    entry.inputs.splice(entry.inputs.indexOf(folder), 1, ...links);
  }
  assert.ok(consumers.has(id('BookModel')) && consumers.has(id('PrintModel')) && consumers.has(id('Projects')));
  const before = plan(previous, files);
  const edited = plan(registry, {...files, [folder + '/DocumentFixtures.cs']: ['100644', 'edited']});
  for (const [i, entry] of original.modules.entries()) {
    for (const field of ['local', 'configuration', 'binary', 'version']) {
      assert.equal(before.modules[i][field], entry[field], entry.id);
      assert.equal(edited.modules[i][field], entry[field], entry.id);
    }
    assert.equal(before.modules[i].fingerprint !== entry.fingerprint, consumers.has(entry.id), entry.id);
    assert.equal(edited.modules[i].fingerprint !== entry.fingerprint, consumers.has(entry.id), entry.id);
  }
});

// #675 and #703. Each shared host is compiled once and invalidates only its own consumers.
test('shared comparison and selection helpers preserve binaries and recheck the affected suites', () => {
  for (const [owner, consumer, file] of [
    ['ReviewEngine', 'Review', 'ComparisonFixtures.cs'],
    ['SourceEditing', 'Formatting', 'DesignSelectionHost.cs']
  ]) {
    const folder = 'tests/BookProof.' + owner + '.TestFixtures';
    const previous = structuredClone(registry);
    for (const entry of previous.modules) {
      const index = entry.inputs?.indexOf(folder) ?? -1;
      if (index < 0) continue;
      if (entry.id === id(owner)) entry.inputs.splice(index, 1);
      else entry.inputs[index] = 'tests/BookProof.' + owner + '.Tests/' + file;
    }
    const before = plan(previous, files);
    const edited = plan(registry, {...files, [folder + '/' + file]: ['100644', 'edited']});
    for (const [i, entry] of original.modules.entries()) {
      for (const field of ['local', 'configuration', 'binary', 'version']) {
        assert.equal(before.modules[i][field], entry[field], entry.id);
        assert.equal(edited.modules[i][field], entry[field], entry.id);
      }
      assert.equal(edited.modules[i].fingerprint !== entry.fingerprint, [id(owner), id(consumer)].includes(entry.id), entry.id);
    }
    for (const [i, contract] of original.contracts.entries()) {
      assert.equal(edited.contracts[i].key !== contract.key, owner === 'ReviewEngine' && contract.id === 'review-transactions', contract.id);
    }
  }
});
