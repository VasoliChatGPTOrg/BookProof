'use strict';

// #666. Only a stable patch from the original checkout may enter the publication job.
const {execFileSync} = require('node:child_process');
const {mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join, posix} = require('node:path');
const {parseArgs} = require('node:util');
const diagnostics = ['IDE0001', 'IDE0002', 'IDE0004', 'IDE0005', 'IDE0047'];
const policy = require('../tools/BookProof.CodeMetrics/cleanup.json');

function eligible(path) {
  const parts = path.split('/');
  const name = parts.at(-1);
  if (!['src', 'tests', 'tools'].includes(parts[0]) || parts.some(part => ['external', 'bin', 'obj'].includes(part))) return false;
  if (parts[0] === 'src' && name.endsWith('.axaml')) return true;
  return name.endsWith('.cs') && !policy.sharedExceptions.includes(name) &&
    !policy.generatedSuffixes.some(suffix => name.toLowerCase().endsWith(suffix));
}

function scope(paths, modules, owner, part) {
  const integrated = owner === 'integration';
  const entries = integrated ? modules : modules.filter(item => item.id === owner);
  if (!integrated && !entries.length) throw new Error('Unknown cleanup owner: ' + owner);
  const projects = entries.flatMap(item => part === 'source' ? [item] : part === 'tests' ? item.tests : [item, ...item.tests]);
  const roots = projects.map(item => posix.dirname(item.project) + '/');
  return paths.filter(path => roots.some(root => path.startsWith(root)) !== integrated);
}

function formatted(paths) {
  return paths.filter(path => eligible(path) && !path.split('/').includes('Assets')).sort();
}

function integrationFiles(paths, modules) {
  const integrated = new Set(scope(paths, modules, 'integration', 'all'));
  const checked = new Set(formatted(paths.filter(path => !integrated.has(path))));
  return paths.filter(path => !checked.has(path) && (path.endsWith('.cs') ||
    path.startsWith('src/') && path.endsWith('.axaml'))).sort();
}

function converge(pass) {
  const seen = new Map([['', 0]]);
  for (let attempt = 1; attempt <= 4; attempt++) {
    console.log('Deterministic cleanup pass ' + attempt + '/4');
    const candidate = pass(attempt);
    if (seen.get(candidate) === attempt - 1) return candidate;
    if (seen.has(candidate)) throw new Error('Cleanup cycle at pass ' + attempt);
    seen.set(candidate, attempt);
  }
  throw new Error('Cleanup did not reach a fixed point after four passes');
}

function tracked(root) {
  const git = (...args) => execFileSync('git', args, {cwd: root, encoding: 'utf8', maxBuffer: 67108864});
  const paths = git('ls-files', '-z', '--', 'src', 'tests', 'tools').split('\0').filter(Boolean);
  const {modules} = JSON.parse(readFileSync(join(root, 'build/modules.json'), 'utf8'));
  return {git, paths, modules};
}

function writeIntegrationFiles(root) {
  const {paths, modules} = tracked(root);
  writeFileSync(join(root, '.bookproof/modules/integration-format.txt'), integrationFiles(paths, modules).join('\n'));
}

function clean(root, {owner, part = 'all', solution, patch, jb}, run) {
  if (!['source', 'tests', 'all'].includes(part) || (owner === 'integration') !== (part === 'all')) {
    throw new Error('Invalid cleanup scope');
  }
  const {git, paths, modules} = tracked(root);
  if (git('status', '--porcelain', '--untracked-files=no')) throw new Error('Cleanup requires a clean tracked working tree');
  const owned = scope(paths, modules, owner, part);
  const allowed = new Set(owned.filter(eligible));
  const sources = [...allowed].filter(path => path.endsWith('.cs') && !path.startsWith('tools/'));
  const diff = () => git('diff', '--binary', 'HEAD');
  function checked() {
    const changes = git('diff', '--name-status', '--no-renames', '-z', 'HEAD').split('\0');
    for (let i = 0; i < changes.length - 1; i += 2) {
      if (changes[i] !== 'M' || !allowed.has(changes[i + 1])) throw new Error('Cleanup touched excluded path: ' + changes[i + 1]);
    }
    if (git('diff', '--summary', 'HEAD')) throw new Error('Cleanup changed file modes');
    git('diff', '--check', 'HEAD');
    return diff();
  }
  const temp = mkdtempSync(join(tmpdir(), 'bookproof-cleanup-'));
  const list = join(temp, 'files.txt');
  try {
    writeFileSync(list, formatted(owned).join('\n'));
    const build = () => run('dotnet', 'build', solution, '-c', 'Debug', '-m:1');
    const style = mode => run('dotnet', 'run', '--project', 'tools/BookProof.CodeMetrics', '-c', 'Release',
      '--', 'style', '--root', '.', mode, '--files-from', list);
    if (!allowed.size) {
      if (part !== 'all') build();
      checked();
      return;
    }
    const candidate = converge(() => {
      build();
      if (sources.length) {
        run(jb, 'cleanupcode', solution, '--profile=BookProof Safe',
          '--include=' + sources.map(path => '**/' + path).join(';'), '--no-updates');
        run('dotnet', 'format', 'style', solution, '--no-restore', '--severity', 'info',
          '--diagnostics', ...diagnostics, '--include', ...sources.map(path => join(root, path)));
      }
      style('--write');
      return checked();
    });
    if (candidate) {
      run('dotnet', 'build', solution, '-c', 'Release', '-m:1');
      if (owner === 'integration') run('dotnet', 'build', 'tests/BookProof.SingleView.Tests', '-c', 'Release', '-m:1');
      style('--check');
      if (checked() !== candidate) throw new Error('Verification changed the candidate patch');
    }
  } finally {
    rmSync(temp, {recursive: true, force: true});
    writeFileSync(patch, diff());
  }
}

module.exports = {eligible, scope, integrationFiles, writeIntegrationFiles, converge, clean};
if (require.main === module) {
  const options = Object.fromEntries(['solution', 'owner', 'part', 'patch', 'jb'].map(key => [key, {type: 'string'}]));
  const {values} = parseArgs({options});
  clean(process.cwd(), values, (tool, ...args) => execFileSync(tool, args, {stdio: 'inherit'}));
}
