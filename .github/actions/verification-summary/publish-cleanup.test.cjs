'use strict';

const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const {mkdtempSync, mkdirSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join, dirname} = require('node:path');
const {test} = require('node:test');
const {publish, eligible} = require('../../../scripts/publish-module-cleanup.cjs');

// #666. A real, disposable local remote exercises concurrent pushes without using repository credentials.
function checkout(t, target = 'A') {
  const directory = mkdtempSync(join(tmpdir(), 'module-publish-'));
  t.after(() => rmSync(directory, {recursive: true, force: true}));
  const root = join(directory, 'repo');
  const patches = join(directory, 'patches');
  const owner = 'BookProof.Module.A';
  const write = (path, data) => {
    mkdirSync(dirname(path), {recursive: true});
    writeFileSync(path, data);
  };
  const git = (...args) => execFileSync('git', args, {cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe']});
  const modules = ['A', 'B', 'C'].map(name => ({
    id: 'BookProof.Module.' + name, project: 'src/' + name + '/Source.csproj', version: '1.0.0',
    dependencies: name === 'A' ? ['BookProof.Module.C'] : [],
    tests: [{project: 'tests/' + name + '/Tests.csproj', kind: 'test'}]
  }));
  write(join(root, 'build/modules.json'), JSON.stringify({schema: 1, modules}));
  for (const entry of modules) {
    write(join(root, entry.project), '<Project/>');
    write(join(root, entry.tests[0].project), '<Project/>');
    write(join(root, dirname(entry.project), 'File.cs'), 'class Original {}\n');
  }
  git('init', '-q', '-b', 'main');
  git('config', 'user.name', 'test');
  git('config', 'user.email', 'test@example.org');
  git('add', '.');
  git('commit', '-qm', 'original');
  const original = git('rev-parse', 'HEAD').trim();
  const remote = join(directory, 'remote.git');
  git('clone', '-q', '--bare', '.', remote);
  git('remote', 'add', 'origin', remote);
  write(join(root, 'src', target, 'File.cs'), 'class Formatted {}\n');
  write(join(patches, owner, 'source.patch'), git('diff'));
  write(join(patches, owner, 'source.ready'), 'verified\n');
  git('restore', '.');
  const ref = 'refs/heads/main';
  return {git, root, original, tip: () => git('ls-remote', 'origin', ref).split(/\s/)[0],
    push: () => publish(root, patches, owner, ref, original)};
}

for (const changed of ['A', 'B', 'C']) {
  test('cleanup on A after an edit to ' + changed, t => {
    const {root, original, git, tip, push} = checkout(t);
    const file = 'src/' + changed + '/File.cs';
    writeFileSync(join(root, file), 'class Concurrent {}\n');
    git('commit', '-qam', 'parallel edit');
    git('push', 'origin', 'main');
    const newer = tip();
    git('checkout', '-q', '--detach', original);
    push();
    assert.equal(tip() !== newer, changed === 'B');
    assert.equal(git('show', tip() + ':' + file), 'class Concurrent {}\n');
    if (changed === 'B') assert.equal(git('show', tip() + ':src/A/File.cs'), 'class Formatted {}\n');
  });
}

test('a verified marker cannot authorize a sibling project or generated file', t => {
  const {push, original, tip} = checkout(t, 'B');
  assert.throws(push, /excluded path/);
  assert.equal(tip(), original);
  for (const path of ['src/A/X.g.cs', 'src/A/GlobalUsings.cs', 'src/A/obj/File.cs', 'tests/A/File.axaml']) {
    assert.equal(eligible(path), false);
  }
  assert.equal(eligible('src/A/Main.axaml'), true);
});
