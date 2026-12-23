const {test} = require('node:test');
const assert = require('node:assert/strict');
const {globSync, readFileSync} = require('node:fs');
const {inventory, packages, pins, render, singleView, tools} = require('../../../scripts/dependency-report.cjs');

// #491 and #519. The linked SingleView projects need their own inventories. Restore once per target.
test('every inventory includes all NuGet filters and rejects incomplete reports', () => {
  assert.deepEqual(singleView(), ['src/BookProof.SingleView/BookProof.SingleView.csproj',
    'tests/BookProof.SingleView.Tests/BookProof.SingleView.Tests.csproj']);
  const calls = [];
  inventory('BookProof.slnx', (tool, args) => {
    calls.push([tool, ...args]);
    return '{"projects":[{}]}';
  });
  assert.equal(calls.length, 4);
  for (const args of calls) assert.deepEqual(args.slice(0, 8),
    ['dotnet', 'package', 'list', '--project', 'BookProof.slnx', '--include-transitive', '--format', 'json']);
  assert.deepEqual(calls.map(args => args.slice(8)), [[], ...['--outdated', '--vulnerable', '--deprecated'].map(kind => ['--no-restore', kind])]);
  assert.throws(() => inventory('missing', () => '{"projects":[]}'), /Incomplete/);
});

// #519. Merge advisories only for the same version and keep direct ownership across multiple projects.
test('NuGet findings retain affected projects and versions', () => {
  const direct = {id: 'Svg.Skia', resolvedVersion: '4.9.1'};
  const dependency = {id: 'ExCSS', resolvedVersion: '4.3.1', vulnerabilities: [{severity: 'High', advisoryurl: 'https://example.test/1'}]};
  const listing = (path, framework) => ({projects: [{path, frameworks: [framework]}]});
  const rows = packages([listing('App.csproj', {topLevelPackages: [direct], transitivePackages: [dependency]}),
    listing('SingleView.csproj', {transitivePackages: [dependency, {...direct, latestVersion: '5.2.5'}]}),
    listing('App.csproj', {topLevelPackages: [{...direct, deprecationReasons: ['Legacy'], alternativePackage: {id: 'Next'}}]}),
    listing('Tools.csproj', {transitivePackages: [{...dependency, resolvedVersion: '5', vulnerabilities: []}]})]);
  assert.equal(rows.length, 3);
  assert.deepEqual([...rows[0].findings], ['High https://example.test/1']);
  assert.equal(rows[0].direct, false);
  assert.equal(rows[1].findings.size, 0);
  assert.deepEqual([...rows[2].findings], ['deprecated (Legacy), use Next']);
  const report = render(rows, [], [], []);
  assert.ok(report.includes('| Svg.Skia | 4.9.1 | 5.2.5 | direct | App, SingleView |'));
  assert.ok(report.includes('3 restored packages, 1 with a newer release, 2 with findings.'));
});

// #519. Pin native libraries and the SDK and inventory each action across workflows.
test('the monthly report shows release pins and distinguishes current packages from findings', () => {
  const versions = pins('<AvaloniaVersion>12.2.1</AvaloniaVersion><Version>$(BuildVersion)</Version><LangVersion>15.0</LangVersion>', {version: '11.0.100'});
  assert.deepEqual(versions, [['AvaloniaVersion', '12.2.1'], ['LangVersion', '15.0'], ['SDK (global.json)', '11.0.100']]);
  const actions = tools({'build.yml': "- uses: actions/setup-node@v7\n  node-version: '26'", 'mobile.yml': '- uses: actions/setup-node@v7'});
  assert.equal(actions.length, 2);
  actions[0].latest = 'v7.0.1';
  const report = render([], versions, actions, []);
  assert.ok(report.includes('NuGet reports no vulnerable or deprecated package.'));
  assert.ok(report.includes('| actions/setup-node | v7 | v7.0.1 | build.yml, mobile.yml |'));
  assert.ok(report.includes('| node toolchain | 26 |  | build.yml |'));
});

// #519. Qodana uses calendar releases. Other actions use major releases. Browser dependencies must match the lock.
test('workflow actions, toolchains and browser versions are pinned', () => {
  const used = tools(Object.fromEntries(globSync('.github/workflows/*.yml').map(file => [file, readFileSync(file, 'utf8')])));
  assert.ok(used.length);
  for (const {name, version} of used) {
    assert.doesNotMatch(version, /x/i, name);
    if (name.includes('/')) assert.match(version, /^v(\d+|20\d\d\.\d+)$/, name);
  }
  const lock = require('../../../tests/browser/package-lock.json');
  for (const [name, version] of Object.entries(require('../../../tests/browser/package.json').devDependencies)) {
    assert.match(version, /^\d+\.\d+\.\d+$/);
    assert.equal(lock.packages['node_modules/' + name].version, version);
  }
});
