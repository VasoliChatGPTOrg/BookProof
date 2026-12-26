'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {hash} = require('node:crypto');
const {mkdir, mkdtemp, readFile, rm, writeFile} = require('node:fs/promises');
const {tmpdir} = require('node:os');
const {join} = require('node:path');
const {resolve, verifyEdition, verifyReadingReceipt, publish} = require('./product.cjs');
const registry = require('../../../build/modules.json');

async function fixture(t) {
  const feed = await mkdtemp(join(tmpdir(), 'bp-package-'));
  t.after(() => rm(feed, {recursive: true, force: true}));
  const data = 'locked package bytes';
  const archive = join(feed, 'core.nupkg');
  await writeFile(archive, data);
  const core = {id: 'BookProof.Module.Core', version: '1.0.0-ci.habc',
    source_commit: 'a'.repeat(40), sha256: hash('sha256', data)};
  const entry = {...core, package: 'core.nupkg'};
  const lock = {modules: [entry, {id: 'BookProof.Module.Print'}]};
  const key = core.id + '/' + core.version;
  const library = {type: 'package', sha512: hash('sha512', data, 'base64')};
  const assets = {targets: {'net11.0': {[key]: {}}, 'net11.0/win-x64': {[key]: {}}}, libraries: {[key]: library}};
  return {core, entry, library, archive, assets, feed, lock, read: runtime => resolve(assets, lock, registry, feed, runtime)};
}

// #664. A package can serve multiple targets and retain the original build SHA.
test('only selected restore targets contribute to the manifest', async t => {
  const {read, core} = await fixture(t);
  assert.deepEqual(await read(), {targets: {'net11.0': [core.id], 'net11.0/win-x64': [core.id]}, modules: [core], nuget: []});
  assert.deepEqual((await read('win-x64')).targets, {'net11.0/win-x64': [core.id]});
  await assert.rejects(read('win-arm64'), /No restore target/);
});

// #675, #673. Include external NuGet restores only for selected targets, with the digest from NuGet.
test('third-party inventory excludes source projects and unselected runtime packages', async t => {
  const {assets, read} = await fixture(t);
  const key = 'Library/1.0.0';
  const bytes = Buffer.alloc(64, 42);
  assets.libraries[key] = {type: 'package', sha512: bytes.toString('base64')};
  assets.libraries['Host/1'] = {type: 'project'};
  assets.targets['net11.0'][key] = {};
  assets.targets['net11.0']['Host/1'] = {};
  assert.deepEqual((await read('win-x64')).nuget, []);
  assets.targets['net11.0/win-x64'][key] = {};
  assert.deepEqual((await read()).nuget, [{id: 'Library', version: '1.0.0', sha512: bytes.toString('hex')}]);
  assets.libraries[key].sha512 = 'invalid';
  await assert.rejects(read(), /NuGet digest/);
});

// #664. Host project references are allowed. Restoring a registered module from source bypasses verification.
test('source projects are recognized with Windows paths too', async t => {
  const {read, assets} = await fixture(t);
  const project = {type: 'project', msbuildProject: '../BookProof.SingleView/BookProof.SingleView.csproj'};
  assets.libraries['BookProof/1.0.0'] = project;
  assets.targets['net11.0']['BookProof/1.0.0'] = {};
  assert.equal((await read()).modules.length, 1);
  project.msbuildProject = '..\\BookProof.Core\\BookProof.Core.csproj';
  await assert.rejects(read(), /restored from source/);
});

// #663 and #664. The tested bytes, version and NuGet restore digest must all agree.
test('reject drift in the lock, restore and feed independently', async t => {
  const {read, core, entry, library, archive} = await fixture(t);
  entry.version = '1.0.0-ci.hdef';
  await assert.rejects(read(), /Unverified module/);
  entry.version = core.version;
  library.sha512 = 'other';
  await assert.rejects(read(), /different archive/);
  await writeFile(archive, 'changed');
  await assert.rejects(read(), /archive changed/);
});

// #603 and #700. Portable targets require PrintSetup and exclude the native desktop implementations.
test('a complete platform target cannot mask an incomplete sibling', () => {
  const desktop = registry.modules.map(item => item.id);
  const portable = desktop.filter(id => !['BookProof.Module.Print', 'BookProof.Module.Zotero.Desktop'].includes(id));
  const app = names => verifyEdition('App', {'net11.0/win-x64': names}, registry, 'win-x64');
  const web = names => verifyEdition('Browser', {'net11.0-browser': names, 'net11.0-browser/browser-wasm': names}, registry);
  const ios = names => verifyEdition('iOS', {'net11.0-ios/iossimulator-arm64': names}, registry);
  const android = (names, arm = names) => verifyEdition('Android', {
    'net11.0-android': names, 'net11.0-android/android-x64': names, 'net11.0-android/android-arm64': arm
  }, registry);
  app(desktop);
  // #567 and verification run 2387. The browser ships the print engine with bundled fonts, but no native credential store.
  const browser = desktop.filter(id => id !== 'BookProof.Module.Zotero.Desktop');
  web(browser);
  assert.throws(() => web(portable), /missing modules.*Module.Print/);
  assert.throws(() => web(desktop), /unexpected modules.*Zotero.Desktop/);
  for (const check of [android, ios]) {
    check(portable);
    assert.throws(() => check(browser), /unexpected modules.*Module.Print/);
    assert.throws(() => check(desktop), /unexpected modules.*Zotero.Desktop/);
  }
  const arm64 = portable.filter(id => id !== 'BookProof.Module.PrintSetup');
  assert.throws(() => android(portable, arm64), /arm64: missing modules.*PrintSetup/);
  assert.throws(() => app(portable), /missing modules.*Module.Print/);
});

// #671 and #672. Even verified authoring packages must stay out of the trimmed reader.
test('Reading contains exactly its declared runtime dependencies', () => {
  const reader = registry.contracts.find(item => item.id === 'reading-edition').dependencies;
  const check = names => verifyEdition('Reading.Contracts', {'net11.0/linux-x64': names}, registry);
  check(reader);
  const extended = [...reader, 'BookProof.Module.EditorSurfaces'];
  assert.throws(() => check(extended), /unexpected modules.*EditorSurfaces/);
});

// #664 and #675. Retain the original source SHA and lock digest for each real restore, including BOM-prefixed NuGet assets.
test('publish writes the platform manifest and summarizes the verified target', async t => {
  const {core, feed, assets, lock} = await fixture(t);
  const cwd = process.cwd();
  process.chdir(feed);
  try {
    await mkdir('.bookproof/modules/feed', {recursive: true});
    await mkdir('src/BookProof.App/obj', {recursive: true});
    await mkdir('build');
    const input = {...registry, workspaces: {}, functional_owners: {Core: [core.id]}};
    await writeFile('build/modules.json', JSON.stringify(input));
    await writeFile('.bookproof/modules/feed/core.nupkg', 'locked package bytes');
    // #675. Windows reserializes the same verified Linux lock with CRLF during restore.
    const original = JSON.stringify(lock, null, 2);
    await mkdir('.bookproof/incoming');
    await writeFile('.bookproof/incoming/composition.lock.json', original);
    await writeFile('.bookproof/modules/composition.lock.json', original.replaceAll('\n', '\r\n'));
    await writeFile('src/BookProof.App/obj/project.assets.json', '\uFEFF' + JSON.stringify(assets));
    const summary = {addHeading() { return this; }, addTable(rows) { this.rows = rows; return this; }, async write() {}};
    const exec = {getExecOutput: async tool => ({stdout: tool === 'git' ? 'b'.repeat(40) : '11.0.100'})};
    const record = () => publish({core: {summary}, exec}, {PLATFORM: 'App', RUNTIME: 'win-x64', BUILD_VERSION: '1.2.3'});
    await record();
    const output = JSON.parse(await readFile('artifacts/composition/BookProof-Full-win-x64.json'));
    assert.deepEqual(output.modules, [core]);
    assert.equal(output.commit, 'b'.repeat(40));
    assert.equal(output.composition_sha256, hash('sha256', original));
    assert.deepEqual(summary.rows[1], ['net11.0/win-x64', '1']);
    await writeFile('.bookproof/incoming/composition.lock.json', JSON.stringify({...lock, schema: 99}));
    await assert.rejects(record, /Composition lock changed/);
  } finally {
    process.chdir(cwd);
  }
});

// #675. Preserve the actual trimmed Linux run across unrelated Full changes, never a different Reading feed.
test('Reading evidence retains its origin and rejects stale, incomplete or duplicate package records', () => {
  const names = registry.contracts.find(item => item.id === 'reading-edition').dependencies;
  const modules = names.map(id => ({id, version: '1.0.0', sha256: hash('sha256', id)}));
  const receipt = {schema: 1, edition: 'Reading', platform: 'Reading.Contracts', commit: 'original', version: '1.0.0',
    targets: {'net11.0/linux-x64': names}, modules};
  const feed = [...structuredClone(modules), {id: 'BookProof.Module.Print', version: '2.0.0'}];
  const check = changes => verifyReadingReceipt({...receipt, ...changes}, feed, registry);
  check({});
  assert.equal(receipt.commit, 'original');
  assert.throws(() => check({targets: {'net11.0': names}}), /Wrong runtime/);
  assert.throws(() => check({targets: {...receipt.targets, 'net11.0/win-x64': names}}), /Wrong runtime/);
  assert.throws(() => check({targets: {'net11.0-android/linux-x64': names}}), /Wrong runtime/);
  assert.throws(() => check({modules: modules.slice(1)}), /Incomplete/);
  assert.throws(() => check({modules: [...modules, modules[0]]}), /mismatch/);
  feed[0].sha256 = hash('sha256', 'changed');
  assert.throws(() => check({}), /mismatch/);
});
