'use strict';

const assert = require('node:assert/strict');
const {test} = require('node:test');
const {execFileSync} = require('node:child_process');
const {mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync, unlinkSync} = require('node:fs');
const {join, dirname} = require('node:path');
const {tmpdir} = require('node:os');
const {eligible, scope, integrationFiles, converge, clean} = require('../../../scripts/cleanup.cjs');

const owner = 'BookProof.Module.A';
const modules = [{id: owner, project: 'src/A/A.csproj', tests: [{project: 'tests/A/Tests.csproj'}]}];

// #666. The integration formatter must retain files omitted from the package cleanup.
test('integration keeps excluded and generated inputs without repeating module work', () => {
  const owned = ['src/A/A.cs', 'tests/A/Test.cs', 'src/A/Main.axaml'];
  const rest = ['src/A/GlobalUsings.cs', 'src/A/Assets/Template.axaml', 'src/A/Generated.g.cs',
    'src/App/B.cs', 'tests/Integration/Test.cs', 'tools/BookProof.CodeMetrics/Program.cs'];
  const paths = [...owned, ...rest, 'src/A/A.csproj'];
  assert.deepEqual(scope(paths, modules, owner, 'tests'), [owned[1]]);
  assert.deepEqual(scope(paths, modules, 'integration', 'all'), rest.slice(3));
  assert.deepEqual(integrationFiles(paths, modules), rest.toSorted());
  assert.deepEqual(integrationFiles(paths, []), [...owned, ...rest].sort());
  for (const path of ['external/PeachPDF/A.cs', 'samples/A.cs', 'docs/A.cs', 'src/A/bin/X.cs', 'src/A/X.g.i.cs',
    'src/A/X.Generated.cs', 'src/A/X.Designer.cs', 'src/A/StudioWindow.CommandMenus.cs', 'src/A.csproj',
    '.editorconfig', 'BookProof.slnx.DotSettings']) assert.equal(eligible(path), false, path);
});

test('only a repeated consecutive candidate passes cleanup', () => {
  const candidates = ['first', 'second', 'second'];
  assert.equal(converge(() => candidates.shift()), 'second');
  assert.equal(candidates.length, 0);
  const cycle = ['one', 'two', 'one'];
  assert.throws(() => converge(() => cycle.shift()), /cycle/);
  assert.throws(() => converge(index => String(index)), /fixed point/);
});

function fixture(t, source = 'src/A/A.cs') {
  const root = mkdtempSync(join(tmpdir(), 'cleanup-test-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const write = (file, data) => {
    mkdirSync(dirname(join(root, file)), {recursive: true});
    writeFileSync(join(root, file), data);
  };
  write('build/modules.json', JSON.stringify({modules}));
  write(source, 'class Original {}\n');
  write('src/B/B.cs', 'class Sibling {}\n');
  const git = (...args) => execFileSync('git', args, {cwd: root});
  git('init', '-q');
  git('add', '.');
  git('-c', 'user.name=Test', '-c', 'user.email=test@example.org', 'commit', '-qm', 'fixture');
  const options = {solution: 'Source.slnx', jb: 'jb', owner, part: 'source', patch: join(root, 'source.patch')};
  return {root, options, write};
}

// #670. An isolated generated-only project still needs the Debug inspection model.
test('generated-only project builds once with no edits', t => {
  const {root, options} = fixture(t, 'src/A/A.g.cs');
  const calls = [];
  clean(root, options, (...args) => calls.push(args));
  assert.deepEqual(calls, [['dotnet', 'build', 'Source.slnx', '-c', 'Debug', '-m:1']]);
  assert.equal(readFileSync(options.patch).length, 0);
});

test('only allowed Roslyn fixes run and a stable patch requires Release verification', t => {
  const {root, options, write} = fixture(t);
  const calls = [];
  clean(root, options, (...args) => {
    calls.push(args);
    if (args.includes('--write')) write('src/A/A.cs', 'class Original { }\n');
  });
  assert.equal(calls.filter(args => args.includes('Debug')).length, 2);
  const format = calls.find(args => args.includes('--diagnostics'));
  assert.deepEqual(format.slice(format.indexOf('--diagnostics') + 1, format.indexOf('--include')),
    ['IDE0001', 'IDE0002', 'IDE0004', 'IDE0005', 'IDE0047']);
  assert.ok(calls.at(-2).includes('Release'));
  assert.ok(calls.at(-1).includes('--check'));
  assert.match(readFileSync(options.patch, 'utf8'), /class Original \{ \}/);
});

for (const action of ['delete', 'sibling', 'verification']) {
  test('cleanup refuses a ' + action + ' change but keeps the diagnostic patch', t => {
    const {root, options, write} = fixture(t);
    assert.throws(() => clean(root, options, (...args) => {
      if (args.includes('--write')) {
        if (action === 'delete') unlinkSync(join(root, 'src/A/A.cs'));
        else write(action === 'sibling' ? 'src/B/B.cs' : 'src/A/A.cs', 'class Edited {}\n');
      }
      if (args.includes('--check')) write('src/A/A.cs', 'class Other {}\n');
    }), /excluded path|Verification changed/);
    assert.ok(readFileSync(options.patch).length);
  });
}
